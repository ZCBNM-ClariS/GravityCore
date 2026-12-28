// GravityCore v1.2.5 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace WindowDockHub
{
    public static class WinOcrHelper
    {
        private static bool _engineInitTried;
        private static OcrEngine _engine;
        private static readonly object _initLock = new object();

        private static OcrEngine GetEngine()
        {
            lock (_initLock)
            {
                if (_engineInitTried) return _engine;
                _engineInitTried = true;
                try
                {
                    OcrEngine eng = null;
                    try
                    {
                        Language zh = new Language("zh-Hans-CN");
                        if (OcrEngine.IsLanguageSupported(zh))
                            eng = OcrEngine.TryCreateFromLanguage(zh);
                    }
                    catch { }
                    if (eng == null)
                    {
                        try { eng = OcrEngine.TryCreateFromUserProfileLanguages(); } catch { }
                    }
                    if (eng == null)
                    {
                        try
                        {
                            IReadOnlyList<Language> avail = OcrEngine.AvailableRecognizerLanguages;
                            if (avail != null && avail.Count > 0)
                                eng = OcrEngine.TryCreateFromLanguage(avail[0]);
                        }
                        catch { }
                    }
                    _engine = eng;
                    if (_engine != null)
                        Logger.Info("WinOcrHelper initialized OcrEngine lang=" + _engine.RecognizerLanguage.LanguageTag);
                    else
                        Logger.Info("WinOcrHelper: no OCR language pack available on this machine.");
                }
                catch (Exception ex)
                {
                    Logger.Info("WinOcrHelper init failed: " + ex.Message);
                    _engine = null;
                }
                return _engine;
            }
        }

        public static List<string> TryRecognizeWindowText(IntPtr hwnd, out string debugNote)
        {
            return TryRecognizeWindowText(hwnd, null, out debugNote);
        }

        public static List<string> TryRecognizeWindowText(IntPtr hwnd, string expectedProcessName, out string debugNote)
        {
            debugNote = string.Empty;
            List<string> lines = new List<string>();

            // 1. Basic HWND validity & hung/minimized checks
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
            {
                debugNote = "skip:invalid-hwnd";
                return lines;
            }
            if (NativeMethods.IsHungAppWindow(hwnd))
            {
                debugNote = "skip:hung-hwnd";
                return lines;
            }
            if (NativeMethods.IsIconic(hwnd))
            {
                debugNote = "skip:minimized";
                return lines;
            }

            // 2. Determine whether target is an embedded WS_CHILD window or a standalone top-level window
            IntPtr rootHwnd = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
            bool isEmbeddedChild = (rootHwnd != IntPtr.Zero && rootHwnd != hwnd && NativeMethods.IsChild(rootHwnd, hwnd));

            if (isEmbeddedChild)
            {
                if (!NativeMethods.IsWindowVisible(rootHwnd) || NativeMethods.IsIconic(rootHwnd))
                {
                    debugNote = "skip:host-hidden-or-minimized";
                    return lines;
                }
                if (!NativeMethods.IsWindowVisible(hwnd))
                {
                    debugNote = "skip:embedded-not-visible";
                    return lines;
                }
            }
            else
            {
                if (!NativeMethods.IsWindowVisible(hwnd))
                {
                    debugNote = "skip:window-hidden";
                    return lines;
                }
            }

            // 3. Process ownership double-check (must be a chat process and match expected process family if given)
            string actualProc = NormalizeProcessName(NativeMethods.GetProcessNameByWindow(hwnd));
            string expectedNorm = NormalizeProcessName(expectedProcessName);
            if (string.IsNullOrEmpty(actualProc) || !WindowRoleClassifier.IsChatProcess(actualProc))
            {
                debugNote = "skip:proc-mismatch(actual=" + (string.IsNullOrEmpty(actualProc) ? "none" : actualProc) +
                            ",expected=" + (string.IsNullOrEmpty(expectedNorm) ? "any-chat" : expectedNorm) + ")";
                return lines;
            }
            if (!string.IsNullOrEmpty(expectedNorm) && !AreProcessesCompatible(actualProc, expectedNorm))
            {
                debugNote = "skip:proc-mismatch(actual=" + actualProc + ",expected=" + expectedNorm + ")";
                return lines;
            }

            // 4. Compute DPI-aware middle message display area (exclude title bar, sidebar chrome, composer input box)
            RectPx clientRect;
            if (!NativeMethods.GetClientScreenRect(hwnd, out clientRect) || clientRect.Width < 120 || clientRect.Height < 160)
            {
                NativeMethods.RECT wr;
                if (!NativeMethods.GetWindowRect(hwnd, out wr))
                {
                    debugNote = "skip:rect-invalid";
                    return lines;
                }
                clientRect = new RectPx(wr.Left, wr.Top, wr.Right, wr.Bottom);
            }
            if (clientRect.Width < 120 || clientRect.Height < 160 || clientRect.Width > 4096 || clientRect.Height > 4096)
            {
                debugNote = "skip:rect-invalid(" + clientRect.Width + "x" + clientRect.Height + ")";
                return lines;
            }

            double scale = NativeMethods.GetDpiScaleForWindow(hwnd);
            if (scale < 1.0) scale = 1.0;
            if (scale > 3.0) scale = 3.0;

            int topCrop = clientRect.Height > 240 ? Math.Min((int)Math.Round(56.0 * scale), (int)(clientRect.Height * 0.20)) : 0;
            int botCrop = clientRect.Height > 320 ? Math.Min((int)Math.Round(155.0 * scale), (int)(clientRect.Height * 0.34)) : 0;
            int sideCrop = clientRect.Width > 140 ? Math.Min((int)Math.Round(12.0 * scale), (int)(clientRect.Width * 0.08)) : 0;

            int msgLeft = clientRect.Left + sideCrop;
            int msgTop = clientRect.Top + topCrop;
            int msgW = clientRect.Width - sideCrop * 2;
            int msgH = clientRect.Height - topCrop - botCrop;

            if (msgW < 60 || msgH < 60)
            {
                debugNote = "skip:crop-too-small(" + msgW + "x" + msgH + ")";
                return lines;
            }

            // 5. For embedded/child views, verify via multi-point WindowFromPoint that the message area is NOT occluded
            if (isEmbeddedChild)
            {
                string occlusionNote;
                if (!VerifyPointsHitTarget(hwnd, actualProc, msgLeft, msgTop, msgW, msgH, out occlusionNote))
                {
                    debugNote = occlusionNote;
                    return lines;
                }
            }

            OcrEngine eng = GetEngine();
            if (eng == null)
            {
                debugNote = "skip:no-ocr-engine";
                return lines;
            }

            string tmpPng = null;
            Bitmap cropped = null;
            string captureMode = isEmbeddedChild ? "pw-host-crop" : "pw-direct";

            try
            {
                // 6. Capture strictly via PrintWindow(PW_RENDERFULLCONTENT). NEVER fall back to CopyFromScreen.
                if (isEmbeddedChild)
                {
                    NativeMethods.RECT rootRect;
                    if (!NativeMethods.GetWindowRect(rootHwnd, out rootRect))
                    {
                        debugNote = "skip:host-rect-failed";
                        return lines;
                    }

                    Bitmap hostBmp = CapturePrintWindowBitmap(rootHwnd);
                    if (hostBmp == null)
                    {
                        debugNote = "skip:printwindow-host-failed";
                        return lines;
                    }
                    try
                    {
                        int relX = msgLeft - rootRect.Left;
                        int relY = msgTop - rootRect.Top;
                        if (relX < 0 || relY < 0 || relX + msgW > hostBmp.Width || relY + msgH > hostBmp.Height)
                        {
                            debugNote = string.Format("skip:embedded-crop-oob(rel={0},{1},sz={2}x{3},host={4}x{5})",
                                relX, relY, msgW, msgH, hostBmp.Width, hostBmp.Height);
                            return lines;
                        }
                        Rectangle cropRect = new Rectangle(relX, relY, msgW, msgH);
                        cropped = hostBmp.Clone(cropRect, PixelFormat.Format32bppArgb);
                    }
                    finally
                    {
                        hostBmp.Dispose();
                    }
                }
                else
                {
                    NativeMethods.RECT winRect;
                    if (!NativeMethods.GetWindowRect(hwnd, out winRect))
                    {
                        debugNote = "skip:win-rect-failed";
                        return lines;
                    }

                    Bitmap fullBmp = CapturePrintWindowBitmap(hwnd);
                    if (fullBmp == null)
                    {
                        debugNote = "skip:printwindow-failed";
                        return lines;
                    }
                    try
                    {
                        int relX = Math.Max(0, msgLeft - winRect.Left);
                        int relY = Math.Max(0, msgTop - winRect.Top);
                        int cropW = Math.Min(msgW, fullBmp.Width - relX);
                        int cropH = Math.Min(msgH, fullBmp.Height - relY);
                        if (cropW < 60 || cropH < 60)
                        {
                            debugNote = "skip:crop-too-small(" + cropW + "x" + cropH + ")";
                            return lines;
                        }
                        Rectangle cropRect = new Rectangle(relX, relY, cropW, cropH);
                        cropped = fullBmp.Clone(cropRect, PixelFormat.Format32bppArgb);
                        msgW = cropW;
                        msgH = cropH;
                    }
                    finally
                    {
                        fullBmp.Dispose();
                    }
                }

                // 7. Reject black or uniform blank frames
                string frameReason;
                if (IsBlackOrUniformFrame(cropped, out frameReason))
                {
                    debugNote = "skip:" + frameReason + "(" + captureMode + ")";
                    return lines;
                }

                tmpPng = Path.Combine(Path.GetTempPath(), "gc_ocr_" + Guid.NewGuid().ToString("N") + ".png");
                cropped.Save(tmpPng, ImageFormat.Png);
            }
            catch (Exception ex)
            {
                debugNote = "skip:capture-ex:" + ex.GetType().Name + ":" + ex.Message;
                return lines;
            }
            finally
            {
                if (cropped != null)
                {
                    cropped.Dispose();
                    cropped = null;
                }
            }

            try
            {
                StorageFile sfile = WaitAsync(StorageFile.GetFileFromPathAsync(tmpPng), 5000);
                if (sfile == null)
                {
                    debugNote = "skip:storagefile-null";
                    return lines;
                }

                using (IRandomAccessStream stream = WaitAsync(sfile.OpenAsync(FileAccessMode.Read), 5000))
                {
                    if (stream == null)
                    {
                        debugNote = "skip:stream-null";
                        return lines;
                    }
                    BitmapDecoder decoder = WaitAsync(BitmapDecoder.CreateAsync(stream), 5000);
                    if (decoder == null)
                    {
                        debugNote = "skip:decoder-null";
                        return lines;
                    }
                    using (SoftwareBitmap sb = WaitAsync(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied), 5000))
                    {
                        if (sb == null)
                        {
                            debugNote = "skip:softwarebitmap-null";
                            return lines;
                        }
                        OcrResult res = WaitAsync(eng.RecognizeAsync(sb), 8000);
                        if (res == null || res.Lines == null)
                        {
                            debugNote = "skip:ocr-result-null";
                            return lines;
                        }

                        for (int i = 0; i < res.Lines.Count; i++)
                        {
                            string txt = res.Lines[i].Text;
                            if (!string.IsNullOrEmpty(txt))
                            {
                                string cleaned = txt.Trim();
                                if (cleaned.Length >= 2)
                                    lines.Add(cleaned);
                            }
                        }
                        debugNote = string.Format(
                            "ok({0},proc={1},crop={2}x{3},lines={4},lang={5})",
                            captureMode,
                            actualProc,
                            msgW,
                            msgH,
                            lines.Count,
                            eng.RecognizerLanguage.LanguageTag);
                    }
                }
            }
            catch (Exception ex)
            {
                debugNote = "skip:ex:" + ex.GetType().Name + ":" + ex.Message;
            }
            finally
            {
                if (!string.IsNullOrEmpty(tmpPng))
                {
                    try { if (File.Exists(tmpPng)) File.Delete(tmpPng); } catch { }
                }
            }
            return lines;
        }

        private static bool VerifyPointsHitTarget(
            IntPtr targetHwnd,
            string targetProcNorm,
            int msgLeft,
            int msgTop,
            int msgW,
            int msgH,
            out string occlusionNote)
        {
            occlusionNote = string.Empty;
            double[] rx = new double[] { 0.50, 0.25, 0.75, 0.25, 0.75 };
            double[] ry = new double[] { 0.50, 0.25, 0.25, 0.75, 0.75 };

            bool centerOk = false;
            int hitCount = 0;
            string blockerInfo = string.Empty;

            for (int i = 0; i < rx.Length; i++)
            {
                NativeMethods.POINT pt = new NativeMethods.POINT();
                pt.X = msgLeft + (int)Math.Round(msgW * rx[i]);
                pt.Y = msgTop + (int)Math.Round(msgH * ry[i]);

                IntPtr hit = NativeMethods.WindowFromPoint(pt);
                bool inTarget = (hit != IntPtr.Zero) && (hit == targetHwnd || NativeMethods.IsChild(targetHwnd, hit));
                if (inTarget)
                {
                    hitCount++;
                    if (i == 0) centerOk = true;
                }
                else
                {
                    string hitProc = hit != IntPtr.Zero ? NormalizeProcessName(NativeMethods.GetProcessNameByWindow(hit)) : "null";
                    if (string.IsNullOrEmpty(blockerInfo))
                    {
                        string hitCls = hit != IntPtr.Zero ? NativeMethods.GetWindowClassText(hit) : "null";
                        blockerInfo = hitProc + ":" + hitCls;
                    }
                    // If ANY sample point lands on a different process (e.g. AI app, browser, sidebar host), abort immediately
                    if (hit == IntPtr.Zero || string.IsNullOrEmpty(hitProc) || !AreProcessesCompatible(hitProc, targetProcNorm))
                    {
                        occlusionNote = string.Format(
                            "skip:occluded(centerOk={0},hits={1}/5,blocker={2})",
                            centerOk, hitCount, blockerInfo);
                        return false;
                    }
                }
            }

            if (!centerOk || hitCount < 4)
            {
                occlusionNote = string.Format(
                    "skip:occluded(centerOk={0},hits={1}/5,blocker={2})",
                    centerOk, hitCount, string.IsNullOrEmpty(blockerInfo) ? "unknown" : blockerInfo);
                return false;
            }
            return true;
        }

        private static bool IsBlackOrUniformFrame(Bitmap bmp, out string reason)
        {
            reason = string.Empty;
            if (bmp == null || bmp.Width <= 0 || bmp.Height <= 0)
            {
                reason = "black-frame";
                return true;
            }

            Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData data = null;
            try
            {
                data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = Math.Abs(data.Stride);
                int totalBytes = stride * bmp.Height;
                byte[] buf = new byte[totalBytes];
                Marshal.Copy(data.Scan0, buf, 0, totalBytes);

                int stepX = Math.Max(6, bmp.Width / 48);
                int stepY = Math.Max(6, bmp.Height / 48);

                int sampled = 0;
                int blackCount = 0;
                int uniformCount = 0;
                bool hasFirst = false;
                byte r0 = 0, g0 = 0, b0 = 0;

                for (int y = 0; y < bmp.Height; y += stepY)
                {
                    int rowOff = y * stride;
                    for (int x = 0; x < bmp.Width; x += stepX)
                    {
                        int off = rowOff + x * 4;
                        if (off + 2 >= buf.Length) continue;
                        byte b = buf[off];
                        byte g = buf[off + 1];
                        byte r = buf[off + 2];

                        if (!hasFirst)
                        {
                            r0 = r; g0 = g; b0 = b;
                            hasFirst = true;
                        }

                        sampled++;
                        if (r < 10 && g < 10 && b < 10)
                            blackCount++;
                        if (Math.Abs(r - r0) <= 3 && Math.Abs(g - g0) <= 3 && Math.Abs(b - b0) <= 3)
                            uniformCount++;
                    }
                }

                if (sampled == 0)
                {
                    reason = "black-frame";
                    return true;
                }
                if ((double)blackCount / sampled > 0.985)
                {
                    reason = "black-frame";
                    return true;
                }
                if ((double)uniformCount / sampled > 0.995)
                {
                    reason = "blank-frame";
                    return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (data != null)
                {
                    try { bmp.UnlockBits(data); } catch { }
                }
            }
        }

        private static string NormalizeProcessName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            string s = name.Trim();
            if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - 4);
            return s.ToLowerInvariant();
        }

        private static bool AreProcessesCompatible(string actualNorm, string expectedNorm)
        {
            if (string.Equals(actualNorm, expectedNorm, StringComparison.OrdinalIgnoreCase))
                return true;
            bool actualWx = (actualNorm == "weixin" || actualNorm == "wechat");
            bool expectedWx = (expectedNorm == "weixin" || expectedNorm == "wechat");
            if (actualWx && expectedWx) return true;
            return false;
        }

        private static Bitmap CapturePrintWindowBitmap(IntPtr hwnd)
        {
            NativeMethods.RECT r;
            if (!NativeMethods.GetWindowRect(hwnd, out r)) return null;
            int w = r.Right - r.Left;
            int h = r.Bottom - r.Top;
            if (w < 60 || h < 60 || w > 4096 || h > 4096) return null;

            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                bool ok = false;
                try
                {
                    ok = NativeMethods.PrintWindow(hwnd, hdc, NativeMethods.PW_RENDERFULLCONTENT);
                }
                catch { }
                finally
                {
                    g.ReleaseHdc(hdc);
                }
                if (!ok)
                {
                    bmp.Dispose();
                    return null;
                }
            }
            return bmp;
        }

        private static T WaitAsync<T>(IAsyncOperation<T> op, int timeoutMs)
        {
            if (op == null) return default(T);
            using (ManualResetEventSlim ev = new ManualResetEventSlim(false))
            {
                T result = default(T);
                Exception captured = null;
                op.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus status)
                {
                    try
                    {
                        if (status == AsyncStatus.Completed)
                            result = asyncInfo.GetResults();
                        else if (status == AsyncStatus.Error)
                            captured = asyncInfo.ErrorCode;
                    }
                    catch (Exception ex)
                    {
                        captured = ex;
                    }
                    finally
                    {
                        try { ev.Set(); } catch { }
                    }
                };
                if (!ev.Wait(timeoutMs))
                {
                    try { op.Cancel(); } catch { }
                    throw new TimeoutException("WinRT OCR operation timed out");
                }
                if (captured != null) throw captured;
                return result;
            }
        }
    }
}
