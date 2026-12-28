// GravityCore v1.2.3 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace WindowDockHub
{
    public class ChatImageDecodeResult
    {
        public bool Success { get; set; }
        public string Extension { get; set; }
        public byte[] Data { get; set; }
        public bool WasEncrypted { get; set; }
        public byte XorKey { get; set; }
        public bool NeedsV2AesKey { get; set; }
        public string FormatTag { get; set; }
    }

    public static class ChatImageDecoder
    {
        private static readonly byte[] SigJpeg = new byte[] { 0xFF, 0xD8, 0xFF };
        private static readonly byte[] SigPng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] SigGif = new byte[] { 0x47, 0x49, 0x46, 0x38 };
        private static readonly byte[] SigRiff = new byte[] { 0x52, 0x49, 0x46, 0x46 };
        private static readonly byte[] SigWebp = new byte[] { 0x57, 0x45, 0x42, 0x50 };
        private static readonly byte[] SigBmp = new byte[] { 0x42, 0x4D };

        private static readonly byte[] SigWeChatV1 = new byte[] { 0x07, 0x08, 0x56, 0x31, 0x08, 0x07 };
        private static readonly byte[] SigWeChatV2 = new byte[] { 0x07, 0x08, 0x56, 0x32, 0x08, 0x07 };
        private static readonly byte[] WeChatV1Key = Encoding.ASCII.GetBytes("cfcd208495d565ef");

        private static readonly byte[] TrailerJpeg = new byte[] { 0xFF, 0xD9 };
        private static readonly byte[] TrailerPngCrc = new byte[] { 0xAE, 0x42, 0x60, 0x82 };
        private static readonly byte[] TrailerGif = new byte[] { 0x00, 0x3B };

        public static bool IsStandardImageExtension(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return false;
            string e = ext.ToLowerInvariant();
            return e == ".jpg" || e == ".jpeg" || e == ".png" || e == ".webp" || e == ".gif";
        }

        public static bool IsCandidateImageExtension(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return true; // allow extensionless cache files
            string e = ext.ToLowerInvariant();
            return e == ".jpg" || e == ".jpeg" || e == ".png" || e == ".webp" || e == ".gif" ||
                   e == ".bmp" || e == ".dat" || e == ".img" || e == ".cache";
        }

        public static ChatImageDecodeResult TryDecodeFile(string path)
        {
            return TryDecodeFile(path, null);
        }

        public static ChatImageDecodeResult TryDecodeFile(string path, string weChatV2AesKey)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            byte[] raw;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (fs.Length < 12) return null;
                raw = new byte[fs.Length];
                int offset = 0;
                while (offset < raw.Length)
                {
                    int read = fs.Read(raw, offset, raw.Length - offset);
                    if (read <= 0) break;
                    offset += read;
                }
            }
            return TryDecodeBytes(raw, Path.GetExtension(path), weChatV2AesKey);
        }

        public static ChatImageDecodeResult TryDecodeBytes(byte[] raw, string origExt)
        {
            return TryDecodeBytes(raw, origExt, null);
        }

        public static ChatImageDecodeResult TryDecodeBytes(byte[] raw, string origExt, string weChatV2AesKey)
        {
            if (raw == null || raw.Length < 12) return null;

            string plainExt = DetectPlainFormat(raw);
            if (!string.IsNullOrEmpty(plainExt))
            {
                ChatImageDecodeResult ok = new ChatImageDecodeResult();
                ok.Success = true;
                ok.Extension = plainExt;
                ok.Data = raw;
                ok.WasEncrypted = false;
                ok.XorKey = 0;
                ok.FormatTag = "plain";
                return ok;
            }

            // WeChat 4.x V1 / V2 hybrid encrypted .dat format (15-byte header + AES-128-ECB head + plain middle + XOR tail)
            if (raw.Length >= 15)
            {
                bool isV1 = MatchesPlain(raw, 0, SigWeChatV1);
                bool isV2 = !isV1 && MatchesPlain(raw, 0, SigWeChatV2);
                if (isV1 || isV2)
                {
                    return TryDecodeWeChatV1OrV2(raw, isV2, weChatV2AesKey);
                }
            }

            // Generic single-byte XOR detection for encrypted cache files (WeChat 3.x .dat / obfuscated images)
            if (raw.Length < 32) return null;

            byte xorKey;
            string xorExt = DetectXorFormat(raw, out xorKey);
            if (!string.IsNullOrEmpty(xorExt) && xorKey != 0)
            {
                byte[] decoded = new byte[raw.Length];
                for (int i = 0; i < raw.Length; i++)
                {
                    decoded[i] = (byte)(raw[i] ^ xorKey);
                }

                // Double check decoded header integrity
                string verifyExt = DetectPlainFormat(decoded);
                if (string.IsNullOrEmpty(verifyExt)) return null;

                ChatImageDecodeResult res = new ChatImageDecodeResult();
                res.Success = true;
                res.Extension = verifyExt;
                res.Data = decoded;
                res.WasEncrypted = true;
                res.XorKey = xorKey;
                res.FormatTag = "xor";
                return res;
            }

            return null;
        }

        private static ChatImageDecodeResult TryDecodeWeChatV1OrV2(byte[] raw, bool isV2, string weChatV2AesKey)
        {
            const int headerLen = 15;
            if (raw.Length < headerLen) return null;

            uint aesPlainLenU = ReadUInt32LE(raw, 6);
            uint xorLenU = ReadUInt32LE(raw, 10);
            if (aesPlainLenU > (uint)int.MaxValue || xorLenU > (uint)int.MaxValue)
                return null;

            int aesPlainLen = (int)aesPlainLenU;
            int xorLen = (int)xorLenU;

            // PKCS7 padded AES-128-ECB block size: (plainLen / 16 + 1) * 16; fallback to exact block alignment if needed
            int aesCipherLen = 0;
            if (aesPlainLen > 0)
            {
                long padded = ((long)(aesPlainLen / 16) + 1) * 16;
                if (headerLen + padded + xorLen <= raw.Length)
                {
                    aesCipherLen = (int)padded;
                }
                else if (aesPlainLen % 16 == 0 && headerLen + (long)aesPlainLen + xorLen <= raw.Length)
                {
                    aesCipherLen = aesPlainLen;
                }
                else
                {
                    return null;
                }
            }

            int midStart = headerLen + aesCipherLen;
            int midLen = raw.Length - midStart - xorLen;
            if (midLen < 0) return null;

            List<byte[]> candidateKeys = new List<byte[]>();
            if (!isV2)
            {
                candidateKeys.Add(WeChatV1Key);
            }
            else
            {
                BuildV2CandidateKeys(weChatV2AesKey, candidateKeys);
                if (candidateKeys.Count == 0)
                {
                    ChatImageDecodeResult needKey = new ChatImageDecodeResult();
                    needKey.Success = false;
                    needKey.NeedsV2AesKey = true;
                    needKey.WasEncrypted = true;
                    needKey.FormatTag = "v2";
                    return needKey;
                }
            }

            byte[] aesCipher = null;
            if (aesCipherLen > 0)
            {
                aesCipher = new byte[aesCipherLen];
                Buffer.BlockCopy(raw, headerLen, aesCipher, 0, aesCipherLen);
            }

            byte[] decryptedHead = null;
            string detectedExt = string.Empty;

            if (aesCipherLen == 0)
            {
                byte[] probe = new byte[Math.Min(16, raw.Length - headerLen)];
                Buffer.BlockCopy(raw, headerLen, probe, 0, probe.Length);
                detectedExt = DetectPlainFormat(probe);
                decryptedHead = new byte[0];
            }
            else
            {
                for (int k = 0; k < candidateKeys.Count; k++)
                {
                    byte[] plain = TryDecryptAes128Ecb(aesCipher, candidateKeys[k], aesPlainLen);
                    if (plain == null || plain.Length == 0) continue;
                    string ext = DetectPlainFormat(plain);
                    if (!string.IsNullOrEmpty(ext))
                    {
                        decryptedHead = plain;
                        detectedExt = ext;
                        break;
                    }
                }
            }

            if (decryptedHead == null || string.IsNullOrEmpty(detectedExt))
            {
                if (isV2)
                {
                    ChatImageDecodeResult badKey = new ChatImageDecodeResult();
                    badKey.Success = false;
                    badKey.NeedsV2AesKey = true;
                    badKey.WasEncrypted = true;
                    badKey.FormatTag = "v2";
                    return badKey;
                }
                return null;
            }

            byte xorKey = 0;
            if (xorLen > 0)
            {
                int tailStart = raw.Length - xorLen;
                xorKey = DeriveTailXorKey(raw, tailStart, xorLen, detectedExt);
            }

            int totalOutLen = decryptedHead.Length + midLen + xorLen;
            byte[] outBytes = new byte[totalOutLen];
            if (decryptedHead.Length > 0)
                Buffer.BlockCopy(decryptedHead, 0, outBytes, 0, decryptedHead.Length);
            if (midLen > 0)
                Buffer.BlockCopy(raw, midStart, outBytes, decryptedHead.Length, midLen);
            if (xorLen > 0)
            {
                int srcOff = raw.Length - xorLen;
                int dstOff = decryptedHead.Length + midLen;
                for (int i = 0; i < xorLen; i++)
                {
                    outBytes[dstOff + i] = (byte)(raw[srcOff + i] ^ xorKey);
                }
            }

            string verifyExt = DetectPlainFormat(outBytes);
            if (string.IsNullOrEmpty(verifyExt)) return null;

            ChatImageDecodeResult res = new ChatImageDecodeResult();
            res.Success = true;
            res.Extension = verifyExt;
            res.Data = outBytes;
            res.WasEncrypted = true;
            res.XorKey = xorKey;
            res.NeedsV2AesKey = false;
            res.FormatTag = isV2 ? "v2" : "v1";
            return res;
        }

        private static void BuildV2CandidateKeys(string rawKey, List<byte[]> outKeys)
        {
            if (string.IsNullOrEmpty(rawKey)) return;
            string k = rawKey.Trim();
            if (k.Length == 0) return;

            if (k.Length == 16)
            {
                outKeys.Add(Encoding.ASCII.GetBytes(k));
            }
            else if (k.Length == 32)
            {
                byte[] hexBytes;
                if (TryParseHex(k, out hexBytes) && hexBytes.Length == 16)
                {
                    outKeys.Add(hexBytes);
                }
                outKeys.Add(Encoding.ASCII.GetBytes(k.Substring(0, 16)));
            }
            else if (k.Length > 16)
            {
                outKeys.Add(Encoding.ASCII.GetBytes(k.Substring(0, 16)));
            }
        }

        private static bool TryParseHex(string hex, out byte[] bytes)
        {
            bytes = null;
            if (string.IsNullOrEmpty(hex) || (hex.Length % 2) != 0) return false;
            byte[] res = new byte[hex.Length / 2];
            for (int i = 0; i < res.Length; i++)
            {
                int hi = HexVal(hex[i * 2]);
                int lo = HexVal(hex[i * 2 + 1]);
                if (hi < 0 || lo < 0) return false;
                res[i] = (byte)((hi << 4) | lo);
            }
            bytes = res;
            return true;
        }

        private static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        private static byte[] TryDecryptAes128Ecb(byte[] cipher, byte[] key, int expectedPlainLen)
        {
            if (cipher == null || key == null || key.Length != 16 || cipher.Length == 0 || (cipher.Length % 16) != 0)
                return null;

            // Attempt PKCS7 first
            try
            {
                using (Aes aes = Aes.Create())
                {
                    aes.Mode = CipherMode.ECB;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = key;
                    using (ICryptoTransform dec = aes.CreateDecryptor())
                    {
                        byte[] plain = dec.TransformFinalBlock(cipher, 0, cipher.Length);
                        if (plain != null && plain.Length > 0 && !string.IsNullOrEmpty(DetectPlainFormat(plain)))
                            return plain;
                    }
                }
            }
            catch { }

            // Fallback: No padding + truncate to expectedPlainLen
            try
            {
                using (Aes aes = Aes.Create())
                {
                    aes.Mode = CipherMode.ECB;
                    aes.Padding = PaddingMode.None;
                    aes.Key = key;
                    using (ICryptoTransform dec = aes.CreateDecryptor())
                    {
                        byte[] plain = dec.TransformFinalBlock(cipher, 0, cipher.Length);
                        if (plain == null || plain.Length == 0) return null;
                        int take = (expectedPlainLen > 0 && expectedPlainLen <= plain.Length) ? expectedPlainLen : plain.Length;
                        if (take != plain.Length)
                        {
                            byte[] trimmed = new byte[take];
                            Buffer.BlockCopy(plain, 0, trimmed, 0, take);
                            plain = trimmed;
                        }
                        if (!string.IsNullOrEmpty(DetectPlainFormat(plain)))
                            return plain;
                    }
                }
            }
            catch { }

            return null;
        }

        private static byte DeriveTailXorKey(byte[] raw, int tailStart, int xorLen, string ext)
        {
            if (xorLen <= 0 || tailStart < 0 || tailStart + xorLen > raw.Length) return 0;
            int end = tailStart + xorLen;

            if (ext == ".jpg" && xorLen >= 2)
            {
                byte k0 = (byte)(raw[end - 2] ^ TrailerJpeg[0]);
                byte k1 = (byte)(raw[end - 1] ^ TrailerJpeg[1]);
                if (k0 == k1) return k0;
            }
            else if (ext == ".png" && xorLen >= 4)
            {
                byte k0 = (byte)(raw[end - 4] ^ TrailerPngCrc[0]);
                bool match = true;
                for (int i = 1; i < 4; i++)
                {
                    if ((byte)(raw[end - 4 + i] ^ TrailerPngCrc[i]) != k0)
                    {
                        match = false;
                        break;
                    }
                }
                if (match) return k0;
            }
            else if (ext == ".gif")
            {
                if (xorLen >= 2)
                {
                    byte k0 = (byte)(raw[end - 2] ^ TrailerGif[0]);
                    byte k1 = (byte)(raw[end - 1] ^ TrailerGif[1]);
                    if (k0 == k1) return k0;
                }
                return (byte)(raw[end - 1] ^ TrailerGif[1]);
            }

            // Fallback: check common trailers even if header format differs (e.g. WebP / BMP)
            if (xorLen >= 2)
            {
                byte j0 = (byte)(raw[end - 2] ^ TrailerJpeg[0]);
                byte j1 = (byte)(raw[end - 1] ^ TrailerJpeg[1]);
                if (j0 == j1) return j0;
            }
            if (xorLen >= 4)
            {
                byte p0 = (byte)(raw[end - 4] ^ TrailerPngCrc[0]);
                bool match = true;
                for (int i = 1; i < 4; i++)
                {
                    if ((byte)(raw[end - 4 + i] ^ TrailerPngCrc[i]) != p0)
                    {
                        match = false;
                        break;
                    }
                }
                if (match) return p0;
            }

            return 0xFF;
        }

        public static string DetectPlainFormat(byte[] data)
        {
            if (data == null || data.Length < 12) return string.Empty;
            if (MatchesPlain(data, 0, SigJpeg)) return ".jpg";
            if (MatchesPlain(data, 0, SigPng)) return ".png";
            if (MatchesPlain(data, 0, SigGif)) return ".gif";
            if (MatchesPlain(data, 0, SigRiff) && MatchesPlain(data, 8, SigWebp)) return ".webp";
            if (MatchesPlain(data, 0, SigBmp)) return ".bmp";
            return string.Empty;
        }

        private static string DetectXorFormat(byte[] data, out byte xorKey)
        {
            xorKey = 0;
            if (data == null || data.Length < 32) return string.Empty;

            if (TryMatchXor(data, SigPng, out xorKey)) return ".png";
            if (TryMatchXor(data, SigGif, out xorKey)) return ".gif";

            byte webpKey = (byte)(data[0] ^ SigRiff[0]);
            if (webpKey != 0 &&
                MatchesXorAt(data, 0, SigRiff, webpKey) &&
                MatchesXorAt(data, 8, SigWebp, webpKey))
            {
                xorKey = webpKey;
                return ".webp";
            }

            if (TryMatchXor(data, SigJpeg, out xorKey))
            {
                // Require plausible JPEG 4th marker byte (0xE0..0xEF, 0xDB, 0xC0, 0xC4, 0xFE) to avoid false positives
                byte b3 = (byte)(data[3] ^ xorKey);
                bool plausible = (b3 >= 0xE0 && b3 <= 0xEF) || b3 == 0xDB || b3 == 0xC0 || b3 == 0xC2 || b3 == 0xC4 || b3 == 0xFE;
                if (plausible) return ".jpg";
                xorKey = 0;
            }

            return string.Empty;
        }

        private static bool MatchesPlain(byte[] data, int offset, byte[] sig)
        {
            if (data.Length < offset + sig.Length) return false;
            for (int i = 0; i < sig.Length; i++)
            {
                if (data[offset + i] != sig[i]) return false;
            }
            return true;
        }

        private static bool TryMatchXor(byte[] data, byte[] sig, out byte key)
        {
            key = (byte)(data[0] ^ sig[0]);
            if (key == 0) return false;
            return MatchesXorAt(data, 0, sig, key);
        }

        private static bool MatchesXorAt(byte[] data, int offset, byte[] sig, byte key)
        {
            if (data.Length < offset + sig.Length) return false;
            for (int i = 0; i < sig.Length; i++)
            {
                if ((byte)(data[offset + i] ^ key) != sig[i]) return false;
            }
            return true;
        }

        public static string ComputeSha256Hex(byte[] data)
        {
            if (data == null || data.Length == 0) return string.Empty;
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                char[] chars = new char[hash.Length * 2];
                const string hex = "0123456789abcdef";
                for (int i = 0; i < hash.Length; i++)
                {
                    chars[i * 2] = hex[hash[i] >> 4];
                    chars[i * 2 + 1] = hex[hash[i] & 0x0F];
                }
                return new string(chars);
            }
        }

        private static uint ReadUInt32LE(byte[] buf, int offset)
        {
            return (uint)buf[offset]
                | ((uint)buf[offset + 1] << 8)
                | ((uint)buf[offset + 2] << 16)
                | ((uint)buf[offset + 3] << 24);
        }
    }
}
