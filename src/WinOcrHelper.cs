// GravityCore v1.2.4 - Copyright (c) 2026 ClariS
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
            debugNote = string.Empty;
            List<string> lines = new List<string>();
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
            {
                debugNote = "invalid-hwnd";
                return lines;
            }

            OcrEngine eng = GetEngine();
            if (eng == null)
            {
                debugNote = "no-ocr-engine";
                return lines;
            }

            string tmpPng = null;
            try
            {
                Bitmap fullBmp = CaptureWindowBitmap(hwnd);
                if (fullBmp == null)
                {
                    debugNote = "printwindow-failed";
                    return lines;
                }

                Bitmap cropped = null;
                try
                {
                    // Crop out window title bar (top ~48px) and composer input box (bottom ~135px)
                    int w = fullBmp.Width;
                    int h = fullBmp.Height;
                    int topCrop = h > 260 ? 48 : 0;
                    int botCrop = h > 360 ? 135 : 0;
                    int sideCrop = w > 120 ? 8 : 0;
                    Rectangle cropRect = new Rectangle(
                        sideCrop,
                        topCrop,
                        Math.Max(1, w - sideCrop * 2),
                        Math.Max(1, h - topCrop - botCrop));

                    if (cropRect.Width < 40 || cropRect.Height < 40)
                    {
                        debugNote = "crop-too-small";
                        return lines;
                    }

                    cropped = fullBmp.Clone(cropRect, PixelFormat.Format32bppArgb);
                    tmpPng = Path.Combine(Path.GetTempPath(), "gc_ocr_" + Guid.NewGuid().ToString("N") + ".png");
                    cropped.Save(tmpPng, ImageFormat.Png);
                }
                finally
                {
                    fullBmp.Dispose();
                    if (cropped != null) cropped.Dispose();
                }

                StorageFile sfile = WaitAsync(StorageFile.GetFileFromPathAsync(tmpPng), 5000);
                if (sfile == null)
                {
                    debugNote = "storagefile-null";
                    return lines;
                }

                using (IRandomAccessStream stream = WaitAsync(sfile.OpenAsync(FileAccessMode.Read), 5000))
                {
                    if (stream == null)
                    {
                        debugNote = "stream-null";
                        return lines;
                    }
                    BitmapDecoder decoder = WaitAsync(BitmapDecoder.CreateAsync(stream), 5000);
                    if (decoder == null)
                    {
                        debugNote = "decoder-null";
                        return lines;
                    }
                    using (SoftwareBitmap sb = WaitAsync(decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied), 5000))
                    {
                        if (sb == null)
                        {
                            debugNote = "softwarebitmap-null";
                            return lines;
                        }
                        OcrResult res = WaitAsync(eng.RecognizeAsync(sb), 8000);
                        if (res == null || res.Lines == null)
                        {
                            debugNote = "ocr-result-null";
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
                        debugNote = "ok(lines=" + lines.Count + ",lang=" + eng.RecognizerLanguage.LanguageTag + ")";
                    }
                }
            }
            catch (Exception ex)
            {
                debugNote = "ex:" + ex.GetType().Name + ":" + ex.Message;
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

        private static Bitmap CaptureWindowBitmap(IntPtr hwnd)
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
