// GravityCore v1.1.7 - Copyright (c) 2026 ClariS
using System;
using System.IO;
using System.Security.Cryptography;

namespace WindowDockHub
{
    public class ChatImageDecodeResult
    {
        public bool Success { get; set; }
        public string Extension { get; set; }
        public byte[] Data { get; set; }
        public bool WasEncrypted { get; set; }
        public byte XorKey { get; set; }
    }

    public static class ChatImageDecoder
    {
        private static readonly byte[] SigJpeg = new byte[] { 0xFF, 0xD8, 0xFF };
        private static readonly byte[] SigPng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] SigGif = new byte[] { 0x47, 0x49, 0x46, 0x38 };
        private static readonly byte[] SigRiff = new byte[] { 0x52, 0x49, 0x46, 0x46 };
        private static readonly byte[] SigWebp = new byte[] { 0x57, 0x45, 0x42, 0x50 };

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
            return TryDecodeBytes(raw, Path.GetExtension(path));
        }

        public static ChatImageDecodeResult TryDecodeBytes(byte[] raw, string origExt)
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
                return ok;
            }

            // Generic single-byte XOR detection for encrypted cache files (.dat / obfuscated images)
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
                return res;
            }

            return null;
        }

        public static string DetectPlainFormat(byte[] data)
        {
            if (data == null || data.Length < 12) return string.Empty;
            if (MatchesPlain(data, 0, SigJpeg)) return ".jpg";
            if (MatchesPlain(data, 0, SigPng)) return ".png";
            if (MatchesPlain(data, 0, SigGif)) return ".gif";
            if (MatchesPlain(data, 0, SigRiff) && MatchesPlain(data, 8, SigWebp)) return ".webp";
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
    }
}
