// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace WindowDockHub
{
    public class EmbeddedPane
    {
        private const string PaneClassName = "WindowDockHub.Pane";
        private const string EdgeClassName = "WindowDockHub.EdgeOverlay";
        private const int EDGE_BORDER_DIP = 6;
        private const int EDGE_CORNER_DIP = 12;

        public static bool IsDarkTheme = true;
        public static bool ModalOpen = false;
        public static bool ClientDragActive = false;
        public static Action<EmbeddedPane> OnParentNotifyNeedsFocus;

        private static bool _classesRegistered;
        private static readonly Dictionary<IntPtr, EmbeddedPane> _paneMap = new Dictionary<IntPtr, EmbeddedPane>();
        // Hold static delegates so GC never collects native window callbacks
        private static NativeMethods.WndProcDelegate _paneProcDelegate;
        private static NativeMethods.WndProcDelegate _edgeProcDelegate;

        public string AppId;
        public string ProcessName;
        public IntPtr HostHwnd;
        public IntPtr PaneHwnd;
        public IntPtr EdgeOverlayHwnd;
        public IntPtr ChildHwnd;
        public uint ChildPid;
        public bool SuppressTopResizeEdge;

        public IntPtr OrigParent;
        public long OrigStyle;
        public long OrigExStyle;
        public RectPx OrigRect;

        private bool _hasLastScreenPos;
        private int _lastScreenX;
        private int _lastScreenY;

        private static void EnsureClassesRegistered()
        {
            if (_classesRegistered) return;
            IntPtr hInst = NativeMethods.GetModuleHandleW(null);

            _paneProcDelegate = new NativeMethods.WndProcDelegate(PaneWndProc);
            NativeMethods.WNDCLASSW wcPane = new NativeMethods.WNDCLASSW();
            wcPane.lpfnWndProc = _paneProcDelegate;
            wcPane.hInstance = hInst;
            wcPane.lpszClassName = PaneClassName;
            wcPane.hCursor = NativeMethods.LoadCursorW(IntPtr.Zero, new IntPtr(32512)); // IDC_ARROW
            wcPane.hbrBackground = NativeMethods.CreateSolidBrush(PaneBgColorRef());
            NativeMethods.RegisterClassW(ref wcPane);

            _edgeProcDelegate = new NativeMethods.WndProcDelegate(EdgeWndProc);
            NativeMethods.WNDCLASSW wcEdge = new NativeMethods.WNDCLASSW();
            wcEdge.lpfnWndProc = _edgeProcDelegate;
            wcEdge.hInstance = hInst;
            wcEdge.lpszClassName = EdgeClassName;
            wcEdge.hCursor = NativeMethods.LoadCursorW(IntPtr.Zero, new IntPtr(32512));
            NativeMethods.RegisterClassW(ref wcEdge);

            _classesRegistered = true;
        }

        private static uint PaneBgColorRef()
        {
            // 0x00BBGGRR
            return IsDarkTheme ? 0x00181514u : 0x00FBF4F0u;
        }

        private static int EdgeResizeCode(int x, int y, int width, int height, double scale, bool suppressTop)
        {
            if (x < 0 || y < 0 || x >= width || y >= height || width <= 0 || height <= 0)
                return 0;

            int border = Math.Max(EDGE_BORDER_DIP, (int)Math.Round(EDGE_BORDER_DIP * scale));
            int corner = Math.Max(EDGE_CORNER_DIP, (int)Math.Round(EDGE_CORNER_DIP * scale));

            bool onTop = !suppressTop && y < border;
            bool onBottom = y >= height - border;
            bool onRight = x >= width - border;

            if (!suppressTop && onTop && x >= width - corner) return NativeMethods.HTTOPRIGHT;
            if (onBottom && x >= width - corner) return NativeMethods.HTBOTTOMRIGHT;
            if (!suppressTop && onRight && y < corner) return NativeMethods.HTTOPRIGHT;
            if (onRight && y >= height - corner) return NativeMethods.HTBOTTOMRIGHT;
            if (onTop) return NativeMethods.HTTOP;
            if (onBottom) return NativeMethods.HTBOTTOM;
            if (onRight) return NativeMethods.HTRIGHT;
            return 0;
        }

        private static IntPtr GetCursorIdForHit(int hit)
        {
            if (hit == NativeMethods.HTLEFT || hit == NativeMethods.HTRIGHT) return new IntPtr(32644); // IDC_SIZEWE
            if (hit == NativeMethods.HTTOP || hit == NativeMethods.HTBOTTOM) return new IntPtr(32645); // IDC_SIZENS
            if (hit == NativeMethods.HTTOPLEFT || hit == NativeMethods.HTBOTTOMRIGHT) return new IntPtr(32642); // IDC_SIZENWSE
            if (hit == NativeMethods.HTTOPRIGHT || hit == NativeMethods.HTBOTTOMLEFT) return new IntPtr(32643); // IDC_SIZENESW
            return IntPtr.Zero;
        }

        private static IntPtr PaneWndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == NativeMethods.WM_ERASEBKGND)
            {
                IntPtr hdc = wParam;
                NativeMethods.RECT r;
                if (hdc != IntPtr.Zero && NativeMethods.GetClientRect(hwnd, out r))
                {
                    IntPtr brush = NativeMethods.CreateSolidBrush(PaneBgColorRef());
                    NativeMethods.FillRect(hdc, ref r, brush);
                    NativeMethods.DeleteObject(brush);
                }
                return new IntPtr(1);
            }
            if (msg == NativeMethods.WM_PAINT)
            {
                NativeMethods.PAINTSTRUCT ps;
                IntPtr hdc = NativeMethods.BeginPaint(hwnd, out ps);
                IntPtr brush = NativeMethods.CreateSolidBrush(PaneBgColorRef());
                NativeMethods.FillRect(hdc, ref ps.rcPaint, brush);
                NativeMethods.DeleteObject(brush);
                NativeMethods.EndPaint(hwnd, ref ps);
                return IntPtr.Zero;
            }
            if (msg == NativeMethods.WM_SETFOCUS)
            {
                EmbeddedPane ep;
                if (_paneMap.TryGetValue(hwnd, out ep) && ep != null && ep.IsValid && !ModalOpen && !ClientDragActive)
                {
                    Action<EmbeddedPane> cb = OnParentNotifyNeedsFocus;
                    if (cb != null) cb(ep);
                }
                return IntPtr.Zero;
            }
            if (msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                EmbeddedPane ep;
                if (_paneMap.TryGetValue(hwnd, out ep) && ep != null && ep.IsValid && !ModalOpen && !ClientDragActive)
                {
                    ep.SyncScreenPos(true);
                    Action<EmbeddedPane> cb = OnParentNotifyNeedsFocus;
                    if (cb != null) cb(ep);
                }
                return new IntPtr(NativeMethods.MA_ACTIVATE);
            }
            if (msg == NativeMethods.WM_PARENTNOTIFY)
            {
                uint ev = (uint)(wParam.ToInt64() & 0xFFFF);
                if (ev == NativeMethods.WM_LBUTTONDOWN || ev == NativeMethods.WM_RBUTTONDOWN || ev == NativeMethods.WM_MBUTTONDOWN)
                {
                    EmbeddedPane ep;
                    if (_paneMap.TryGetValue(hwnd, out ep) && ep != null && ep.IsValid)
                    {
                        int px = (short)(lParam.ToInt64() & 0xFFFF);
                        int py = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
                        bool inEdge = false;
                        if (ep.EdgeOverlayHwnd != IntPtr.Zero && NativeMethods.IsWindowVisible(ep.EdgeOverlayHwnd))
                        {
                            NativeMethods.RECT cr;
                            if (NativeMethods.GetClientRect(hwnd, out cr))
                            {
                                double scale = NativeMethods.GetDpiScaleForWindow(hwnd);
                                if (EdgeResizeCode(px, py, cr.Right, cr.Bottom, scale, ep.SuppressTopResizeEdge) != 0)
                                    inEdge = true;
                            }
                        }
                        if (!inEdge && !ModalOpen && !ClientDragActive)
                        {
                            IntPtr host = ep.HostHwnd;
                            IntPtr child = ep.ChildHwnd;
                            if (host != IntPtr.Zero &&
                                NativeMethods.IsWindowVisible(hwnd) &&
                                NativeMethods.IsWindowVisible(host) &&
                                !NativeMethods.IsIconic(host) &&
                                NativeMethods.IsWindowEnabled(host) &&
                                NativeMethods.IsWindowVisible(child) &&
                                !NativeMethods.IsHungAppWindow(child))
                            {
                                // Do NOT synchronously call FocusChild() inside WM_PARENTNOTIFY(WM_LBUTTONDOWN),
                                // because attaching threads & calling SetFocus mid-click interrupts Chromium/Electron's
                                // TSF document manager handoff and can lock Chinese IME into English-only mode.
                                // Force-sync screen coords on active click so IME & Omnibox anchors stay exact.
                                ep.SyncScreenPos(true);
                                if (IsChromiumTopWindow(child) || !ep.HasCorrectKeyboardFocus())
                                {
                                    Action<EmbeddedPane> cb = OnParentNotifyNeedsFocus;
                                    if (cb != null) cb(ep);
                                }
                            }
                        }
                    }
                }
            }
            return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        private static int EdgeOverlayHitTest(IntPtr edgeHwnd, IntPtr lParam)
        {
            IntPtr pane = NativeMethods.GetParent(edgeHwnd);
            if (pane == IntPtr.Zero) return 0;
            IntPtr host = NativeMethods.GetParent(pane);
            if (host == IntPtr.Zero || NativeMethods.IsZoomed(host)) return 0;

            int sx = (short)(lParam.ToInt64() & 0xFFFF);
            int sy = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
            NativeMethods.POINT pt = new NativeMethods.POINT { X = sx, Y = sy };
            if (!NativeMethods.ScreenToClient(pane, ref pt)) return 0;

            NativeMethods.RECT cr;
            if (!NativeMethods.GetClientRect(pane, out cr)) return 0;

            double scale = NativeMethods.GetDpiScaleForWindow(pane);
            EmbeddedPane ep;
            bool suppressTop = _paneMap.TryGetValue(pane, out ep) && ep != null && ep.SuppressTopResizeEdge;
            return EdgeResizeCode(pt.X, pt.Y, cr.Right, cr.Bottom, scale, suppressTop);
        }

        private static IntPtr EdgeWndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == NativeMethods.WM_ERASEBKGND)
            {
                return new IntPtr(1);
            }
            if (msg == NativeMethods.WM_PAINT)
            {
                NativeMethods.PAINTSTRUCT ps;
                NativeMethods.BeginPaint(hwnd, out ps);
                NativeMethods.EndPaint(hwnd, ref ps);
                return IntPtr.Zero;
            }
            if (msg == NativeMethods.WM_PRINT || msg == NativeMethods.WM_PRINTCLIENT)
            {
                return IntPtr.Zero;
            }
            if (msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                return new IntPtr(NativeMethods.MA_NOACTIVATE);
            }
            if (msg == NativeMethods.WM_NCHITTEST)
            {
                int hit = EdgeOverlayHitTest(hwnd, lParam);
                return new IntPtr(hit != 0 ? hit : NativeMethods.HTCLIENT);
            }
            if (msg == NativeMethods.WM_SETCURSOR)
            {
                int hit = (int)(lParam.ToInt64() & 0xFFFF);
                IntPtr curId = GetCursorIdForHit(hit);
                if (curId != IntPtr.Zero)
                {
                    NativeMethods.SetCursor(NativeMethods.LoadCursorW(IntPtr.Zero, curId));
                    return new IntPtr(1);
                }
            }
            if (msg == NativeMethods.WM_NCLBUTTONDOWN)
            {
                int hit = wParam.ToInt32();
                if (GetCursorIdForHit(hit) != IntPtr.Zero)
                {
                    IntPtr pane = NativeMethods.GetParent(hwnd);
                    IntPtr host = pane != IntPtr.Zero ? NativeMethods.GetParent(pane) : IntPtr.Zero;
                    if (host != IntPtr.Zero && NativeMethods.IsWindow(host))
                    {
                        NativeMethods.SendMessage(host, NativeMethods.WM_NCLBUTTONDOWN, wParam, lParam);
                        return IntPtr.Zero;
                    }
                }
            }
            return NativeMethods.DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        private static IntPtr CreateEdgeOverlay(IntPtr paneHwnd)
        {
            IntPtr overlay = NativeMethods.CreateWindowExW(
                NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_NOACTIVATE,
                EdgeClassName,
                string.Empty,
                NativeMethods.WS_CHILD | NativeMethods.WS_CLIPSIBLINGS,
                0,
                0,
                1,
                1,
                paneHwnd,
                IntPtr.Zero,
                NativeMethods.GetModuleHandleW(null),
                IntPtr.Zero);

            if (overlay == IntPtr.Zero) return IntPtr.Zero;

            // Force nearly invisible layered child; NEVER fall back to an opaque window strip
            if (!NativeMethods.SetLayeredWindowAttributes(overlay, 0, 1, NativeMethods.LWA_ALPHA))
            {
                NativeMethods.DestroyWindow(overlay);
                return IntPtr.Zero;
            }

            NativeMethods.SetWindowPos(
                overlay,
                NativeMethods.HWND_TOP,
                0,
                0,
                0,
                0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            return overlay;
        }

        public static EmbeddedPane Embed(IntPtr hostHwnd, IntPtr targetHwnd, string appId, string procName)
        {
            if (hostHwnd == IntPtr.Zero || targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
                return null;

            EnsureClassesRegistered();

            uint pid;
            uint targetTid = NativeMethods.GetWindowThreadProcessId(targetHwnd, out pid);

            // Switch thread DPI awareness context to match target window so SetParent succeeds cleanly
            IntPtr targetDpiCtx = IntPtr.Zero;
            IntPtr prevDpiCtx = IntPtr.Zero;
            try
            {
                targetDpiCtx = NativeMethods.GetWindowDpiAwarenessContext(targetHwnd);
                if (targetDpiCtx != IntPtr.Zero)
                    prevDpiCtx = NativeMethods.SetThreadDpiAwarenessContext(targetDpiCtx);
            }
            catch { }

            IntPtr paneHwnd = IntPtr.Zero;
            try
            {
                paneHwnd = NativeMethods.CreateWindowExW(
                    0,
                    PaneClassName,
                    string.Empty,
                    NativeMethods.WS_CHILD | NativeMethods.WS_CLIPCHILDREN | NativeMethods.WS_CLIPSIBLINGS,
                    0,
                    0,
                    1,
                    1,
                    hostHwnd,
                    IntPtr.Zero,
                    NativeMethods.GetModuleHandleW(null),
                    IntPtr.Zero);
            }
            finally
            {
                try
                {
                    if (prevDpiCtx != IntPtr.Zero)
                        NativeMethods.SetThreadDpiAwarenessContext(prevDpiCtx);
                }
                catch { }
            }

            if (paneHwnd == IntPtr.Zero)
            {
                Logger.Error("CreateWindowExW pane failed for " + procName, null);
                return null;
            }

            EmbeddedPane ep = new EmbeddedPane();
            ep.AppId = appId;
            ep.ProcessName = procName;
            ep.HostHwnd = hostHwnd;
            ep.PaneHwnd = paneHwnd;
            ep.ChildHwnd = targetHwnd;
            ep.ChildPid = pid;
            ep.OrigParent = NativeMethods.GetParent(targetHwnd);

            long rawStyle = NativeMethods.GetWindowLongPtrValue(targetHwnd, NativeMethods.GWL_STYLE);
            ep.OrigStyle = rawStyle & ~((long)(NativeMethods.WS_MINIMIZE | NativeMethods.WS_MAXIMIZE));
            ep.OrigExStyle = NativeMethods.GetWindowLongPtrValue(targetHwnd, NativeMethods.GWL_EXSTYLE);

            RectPx vis;
            if (NativeMethods.GetVisibleRect(targetHwnd, out vis) && vis.IsValidWindowRect())
                ep.OrigRect = vis;
            else
                ep.OrigRect = new RectPx(120, 80, 1320, 880);

            if (NativeMethods.IsIconic(targetHwnd) || NativeMethods.IsZoomed(targetHwnd))
            {
                NativeMethods.ShowWindow(targetHwnd, NativeMethods.SW_RESTORE);
            }

            // Persist recovery record BEFORE mutating styles/parent
            EmbeddedWindowEntry rec = new EmbeddedWindowEntry();
            rec.HwndValue = targetHwnd.ToInt64();
            rec.Pid = pid;
            rec.OrigStyle = ep.OrigStyle;
            rec.OrigExStyle = ep.OrigExStyle;
            rec.OrigLeft = ep.OrigRect.Left;
            rec.OrigTop = ep.OrigRect.Top;
            rec.OrigWidth = ep.OrigRect.Width;
            rec.OrigHeight = ep.OrigRect.Height;
            rec.ProcessName = procName;
            HiddenStateStore.AddEmbedded(rec);

            // Pre-activate while target is still top-level so Chromium/Electron TSF Chinese IME initializes properly
            IntPtr prevFg = IntPtr.Zero;
            try
            {
                if (NativeMethods.IsWindowVisible(hostHwnd) && !NativeMethods.IsIconic(hostHwnd) && NativeMethods.IsWindowVisible(targetHwnd))
                {
                    NativeMethods.GUITHREADINFO info = new NativeMethods.GUITHREADINFO();
                    info.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.GUITHREADINFO));
                    bool alreadyActive = targetTid != 0 && NativeMethods.GetGUIThreadInfo(targetTid, ref info) && info.hwndActive == targetHwnd;
                    IntPtr fg = NativeMethods.GetForegroundWindow();
                    IntPtr active = NativeMethods.GetActiveWindow();
                    bool hostOwnsFg = (fg == IntPtr.Zero) || (fg == hostHwnd) || (NativeMethods.GetWindow(fg, NativeMethods.GW_OWNER) == hostHwnd) || (active == hostHwnd);

                    if (!alreadyActive && hostOwnsFg && fg != targetHwnd)
                    {
                        uint curTid = NativeMethods.GetCurrentThreadId();
                        bool attached = (targetTid != 0 && targetTid != curTid) && NativeMethods.AttachThreadInput(curTid, targetTid, true);
                        try
                        {
                            if (attached || targetTid == curTid)
                            {
                                NativeMethods.SetActiveWindow(targetHwnd);
                                if (NativeMethods.GetFocus() != targetHwnd)
                                    NativeMethods.SetFocus(targetHwnd);
                                prevFg = fg != IntPtr.Zero ? fg : active;
                            }
                        }
                        finally
                        {
                            if (attached) NativeMethods.AttachThreadInput(curTid, targetTid, false);
                        }
                    }
                }
            }
            catch { }

            // Strip top-level chrome; keep WS_MAXIMIZEBOX so double-click titlebar still signals maximize/restore
            long stripStyle = NativeMethods.WS_POPUP | NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME |
                              NativeMethods.WS_SYSMENU | NativeMethods.WS_MINIMIZEBOX | NativeMethods.WS_BORDER | NativeMethods.WS_DLGFRAME;
            long childStyle = (ep.OrigStyle & ~stripStyle) | NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE | NativeMethods.WS_MAXIMIZEBOX;

            long stripEx = NativeMethods.WS_EX_APPWINDOW | NativeMethods.WS_EX_WINDOWEDGE | NativeMethods.WS_EX_CLIENTEDGE |
                           NativeMethods.WS_EX_DLGMODALFRAME | NativeMethods.WS_EX_STATICEDGE;
            long childEx = (ep.OrigExStyle & ~stripEx) | NativeMethods.WS_EX_TOOLWINDOW;

            NativeMethods.SetWindowLongPtrValue(targetHwnd, NativeMethods.GWL_STYLE, childStyle);
            NativeMethods.SetWindowLongPtrValue(targetHwnd, NativeMethods.GWL_EXSTYLE, childEx);
            NativeMethods.SetParent(targetHwnd, paneHwnd);

            if (NativeMethods.GetParent(targetHwnd) != paneHwnd)
            {
                Logger.Error("SetParent failed for " + procName + " hwnd=" + targetHwnd, null);
                RestorePrevForeground(prevFg, hostHwnd);
                ep.RestoreAndCleanup(true);
                return null;
            }

            try
            {
                int policy = NativeMethods.DWMNCRP_DISABLED;
                NativeMethods.DwmSetWindowAttribute(targetHwnd, NativeMethods.DWMWA_NCRENDERING_POLICY, ref policy, sizeof(int));
            }
            catch { }

            NativeMethods.SetWindowPos(
                targetHwnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER |
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

            TaskbarHelper.HideFromTaskbar(targetHwnd);

            ep.EdgeOverlayHwnd = CreateEdgeOverlay(paneHwnd);
            _paneMap[paneHwnd] = ep;

            RestorePrevForeground(prevFg, hostHwnd);

            Logger.Info("Embedded window into host pane: " + procName + " child=" + targetHwnd + " pane=" + paneHwnd + " host=" + hostHwnd + " edge=" + ep.EdgeOverlayHwnd);
            return ep;
        }

        private static void RestorePrevForeground(IntPtr prevFg, IntPtr hostHwnd)
        {
            if (prevFg != IntPtr.Zero && NativeMethods.IsWindow(prevFg))
            {
                try
                {
                    NativeMethods.SetForegroundWindow(prevFg);
                    if (prevFg == hostHwnd || NativeMethods.GetWindow(prevFg, NativeMethods.GW_OWNER) == hostHwnd)
                        NativeMethods.SetActiveWindow(prevFg);
                }
                catch { }
            }
        }

        public bool IsValid
        {
            get { return ChildHwnd != IntPtr.Zero && NativeMethods.IsWindow(ChildHwnd) && PaneHwnd != IntPtr.Zero && NativeMethods.IsWindow(PaneHwnd); }
        }

        public Bitmap CaptureSnapshot()
        {
            if (!IsValid) return null;
            try
            {
                return TaskbarThumbnailHelper.CaptureVisibleWindowBitmap(ChildHwnd);
            }
            catch
            {
                return null;
            }
        }

        public void RefreshTheme()
        {
            if (PaneHwnd != IntPtr.Zero && NativeMethods.IsWindow(PaneHwnd))
            {
                NativeMethods.InvalidateRect(PaneHwnd, IntPtr.Zero, true);
            }
        }

        public bool Place(RectPx area, bool visible, bool active, bool resizing)
        {
            if (!IsValid) return true;

            if (!visible)
            {
                SyncEdgeOverlay(false);
                NativeMethods.ShowWindow(PaneHwnd, NativeMethods.SW_HIDE);
                return true;
            }

            int w = Math.Max(2, area.Width);
            int h = Math.Max(2, area.Height);
            long paneStyle = NativeMethods.GetWindowLongPtrValue(PaneHwnd, NativeMethods.GWL_STYLE);
            uint showFlag = (paneStyle & NativeMethods.WS_VISIBLE) == 0 ? NativeMethods.SWP_SHOWWINDOW : 0;
            uint zFlags = resizing
                ? (NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOCOPYBITS)
                : (NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOCOPYBITS);

            NativeMethods.SetWindowPos(
                PaneHwnd,
                active ? NativeMethods.HWND_TOP : NativeMethods.HWND_BOTTOM,
                area.Left,
                area.Top,
                w,
                h,
                zFlags | showFlag);

            bool aligned = FitChildAsync();
            SyncEdgeOverlay(active && visible && !NativeMethods.IsZoomed(HostHwnd));
            if (aligned && active && visible && !resizing)
            {
                SyncScreenPos(true);
            }
            return aligned;
        }

        public bool GetContentRect(out RectPx rect)
        {
            return NativeMethods.GetClientScreenRect(ChildHwnd, out rect);
        }

        // Returns true if child client rect already matches pane rect (and WM_MOVE synced);
        // returns false if an async SetWindowPos was posted and caller should retry via FIT_TIMER.
        public bool FitChildAsync()
        {
            if (!IsValid || NativeMethods.IsHungAppWindow(ChildHwnd)) return true;

            NativeMethods.RECT cr;
            if (!NativeMethods.GetClientRect(PaneHwnd, out cr)) return true;
            int paneW = cr.Right - cr.Left;
            int paneH = cr.Bottom - cr.Top;
            if (paneW <= 1 || paneH <= 1) return true;

            long cs = NativeMethods.GetWindowLongPtrValue(ChildHwnd, NativeMethods.GWL_STYLE);
            if ((cs & NativeMethods.WS_VISIBLE) == 0)
                NativeMethods.ShowWindowAsync(ChildHwnd, NativeMethods.SW_SHOW);

            if (NativeMethods.IsIconic(ChildHwnd) || NativeMethods.IsZoomed(ChildHwnd))
                NativeMethods.ShowWindowAsync(ChildHwnd, NativeMethods.SW_RESTORE);

            RectPx paneClientScreen;
            RectPx contentRect;
            if (NativeMethods.GetClientScreenRect(PaneHwnd, out paneClientScreen) &&
                GetContentRect(out contentRect) &&
                contentRect.EqualsRect(paneClientScreen))
            {
                SyncScreenPos(false);
                return true;
            }

            FrameDelta ins = NativeMethods.GetNcInsets(ChildHwnd);
            _hasLastScreenPos = false;

            // Pure async SetWindowPos prevents cross-process resize deadlocks;
            // use exact physical ClientRect pixels to eliminate 1-2px DPI rounding seams.
            NativeMethods.SetWindowPos(
                ChildHwnd,
                IntPtr.Zero,
                -ins.Left,
                -ins.Top,
                paneW + ins.Left + ins.Right,
                paneH + ins.Top + ins.Bottom,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_ASYNCWINDOWPOS);
            return false;
        }

        public void SyncScreenPos(bool force)
        {
            if (!IsValid || NativeMethods.IsHungAppWindow(ChildHwnd)) return;
            if (NativeMethods.IsIconic(HostHwnd) || !NativeMethods.IsWindowVisible(HostHwnd)) return;
            if (!NativeMethods.IsWindowVisible(PaneHwnd) || !NativeMethods.IsWindowVisible(ChildHwnd)) return;

            NativeMethods.POINT pt = new NativeMethods.POINT();
            pt.X = 0;
            pt.Y = 0;
            if (!NativeMethods.ClientToScreen(ChildHwnd, ref pt)) return;
            if (pt.X <= -10000 || pt.Y <= -10000) return;

            if (!force && _hasLastScreenPos && _lastScreenX == pt.X && _lastScreenY == pt.Y) return;
            _hasLastScreenPos = true;
            _lastScreenX = pt.X;
            _lastScreenY = pt.Y;
            // Send pure screen-absolute WM_MOVE only; NEVER follow with SetWindowPos(SWP_FRAMECHANGED),
            // which dispatches parent-relative WM_MOVE(0,0) and resets Chromium/Electron IME anchors to (0,0).
            NativeMethods.PostMessage(ChildHwnd, NativeMethods.WM_MOVE, IntPtr.Zero, NativeMethods.PackLParam(pt.X, pt.Y));
        }

        public void SyncPendingScreenPos()
        {
            if (_hasLastScreenPos || !IsValid || NativeMethods.IsHungAppWindow(ChildHwnd)) return;
            RectPx paneRect;
            RectPx contentRect;
            if (NativeMethods.GetRawRect(PaneHwnd, out paneRect) &&
                paneRect.Width > 1 && paneRect.Height > 1 &&
                GetContentRect(out contentRect) && contentRect.EqualsRect(paneRect))
            {
                SyncScreenPos(false);
            }
        }

        public void SyncEdgeOverlay(bool show)
        {
            if (EdgeOverlayHwnd == IntPtr.Zero || !NativeMethods.IsWindow(EdgeOverlayHwnd)) return;
            if (!show || !IsValid)
            {
                if (NativeMethods.IsWindowVisible(EdgeOverlayHwnd))
                    NativeMethods.ShowWindow(EdgeOverlayHwnd, NativeMethods.SW_HIDE);
                return;
            }

            NativeMethods.RECT cr;
            if (!NativeMethods.GetClientRect(PaneHwnd, out cr) || cr.Right <= 24 || cr.Bottom <= 24)
            {
                NativeMethods.ShowWindow(EdgeOverlayHwnd, NativeMethods.SW_HIDE);
                return;
            }

            double scale = NativeMethods.GetDpiScaleForWindow(PaneHwnd);
            int border = Math.Max(EDGE_BORDER_DIP, (int)Math.Round(EDGE_BORDER_DIP * scale));
            int topBorder = SuppressTopResizeEdge ? 0 : border;
            IntPtr outer = NativeMethods.CreateRectRgn(0, 0, cr.Right, cr.Bottom);
            IntPtr inner = NativeMethods.CreateRectRgn(0, topBorder, cr.Right - border, cr.Bottom - border);
            if (outer != IntPtr.Zero && inner != IntPtr.Zero)
            {
                NativeMethods.CombineRgn(outer, outer, inner, NativeMethods.RGN_DIFF);
                NativeMethods.DeleteObject(inner);
                NativeMethods.SetWindowRgn(EdgeOverlayHwnd, outer, false);
            }
            else
            {
                if (inner != IntPtr.Zero) NativeMethods.DeleteObject(inner);
                if (outer != IntPtr.Zero) NativeMethods.DeleteObject(outer);
                return;
            }

            NativeMethods.SetWindowPos(
                EdgeOverlayHwnd,
                NativeMethods.HWND_TOP,
                0,
                0,
                cr.Right,
                cr.Bottom,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }

        public bool GetMoveOffset(out int dx, out int dy)
        {
            dx = 0;
            dy = 0;
            if (!IsValid || NativeMethods.IsHungAppWindow(ChildHwnd)) return false;

            RectPx paneRect;
            RectPx contentRect;
            if (NativeMethods.GetRawRect(PaneHwnd, out paneRect) && GetContentRect(out contentRect))
            {
                int dw = Math.Abs(contentRect.Width - paneRect.Width);
                int dh = Math.Abs(contentRect.Height - paneRect.Height);
                int ox = contentRect.Left - paneRect.Left;
                int oy = contentRect.Top - paneRect.Top;
                if (dw <= 2 && dh <= 2 && (Math.Abs(ox) >= 3 || Math.Abs(oy) >= 3))
                {
                    dx = ox;
                    dy = oy;
                    return true;
                }
            }
            return false;
        }

        public void CancelDragAndFit()
        {
            if (!IsValid) return;
            if (!NativeMethods.IsHungAppWindow(ChildHwnd))
                NativeMethods.PostMessage(ChildHwnd, NativeMethods.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);
            FitChildAsync();
        }

        private static string GetWindowClassNameSafe(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return string.Empty;
            try
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
                int len = NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
                return len > 0 ? sb.ToString() : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool IsChromiumTopWindow(IntPtr hwnd)
        {
            string cls = GetWindowClassNameSafe(hwnd);
            return cls.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsLegacyOrDummyChild(IntPtr hwnd)
        {
            string cls = GetWindowClassNameSafe(hwnd);
            return string.Equals(cls, "Chrome_RenderWidgetHostHWND", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(cls, "Intermediate D3D Window", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsWindowInSubtree(IntPtr root, IntPtr candidate)
        {
            return root != IntPtr.Zero && candidate != IntPtr.Zero &&
                   (candidate == root || NativeMethods.IsChild(root, candidate));
        }

        public bool HasCorrectKeyboardFocus()
        {
            if (!IsValid) return false;
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (HostHwnd != IntPtr.Zero && fg != HostHwnd && !IsWindowInSubtree(ChildHwnd, fg))
                    return false;

                // If host thread still owns keyboard focus on HostHwnd/PaneHwnd, force handoff to child
                uint hostTid = NativeMethods.GetCurrentThreadId();
                if (hostTid != 0)
                {
                    NativeMethods.GUITHREADINFO hostInfo = new NativeMethods.GUITHREADINFO();
                    hostInfo.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.GUITHREADINFO));
                    if (NativeMethods.GetGUIThreadInfo(hostTid, ref hostInfo))
                    {
                        if (hostInfo.hwndFocus == HostHwnd || hostInfo.hwndFocus == PaneHwnd)
                            return false;
                    }
                }

                uint pid;
                uint targetTid = NativeMethods.GetWindowThreadProcessId(ChildHwnd, out pid);
                if (targetTid == 0) return false;
                NativeMethods.GUITHREADINFO info = new NativeMethods.GUITHREADINFO();
                info.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.GUITHREADINFO));
                if (NativeMethods.GetGUIThreadInfo(targetTid, ref info))
                {
                    if (IsChromiumTopWindow(ChildHwnd))
                    {
                        // Modern Chromium/Electron owns ui::InputMethodWinTSF on Chrome_WidgetWin_1;
                        // focus landing on Chrome_RenderWidgetHostHWND breaks TSF GetTextExt and sends IME to (0,0).
                        return info.hwndFocus == ChildHwnd;
                    }
                    return IsWindowInSubtree(ChildHwnd, info.hwndFocus) && !IsLegacyOrDummyChild(info.hwndFocus);
                }
            }
            catch { }
            return false;
        }

        public bool HasKeyboardFocusInSubtree()
        {
            return HasCorrectKeyboardFocus();
        }

        private static IntPtr FindPreferredFocusTarget(IntPtr rootChild, uint targetTid)
        {
            if (rootChild == IntPtr.Zero || !NativeMethods.IsWindow(rootChild))
                return IntPtr.Zero;

            // Always focus the owning Chrome_WidgetWin_* window so TSF/IME TextInputClient stays attached.
            if (IsChromiumTopWindow(rootChild))
                return rootChild;

            try
            {
                if (targetTid != 0)
                {
                    NativeMethods.GUITHREADINFO info = new NativeMethods.GUITHREADINFO();
                    info.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.GUITHREADINFO));
                    if (NativeMethods.GetGUIThreadInfo(targetTid, ref info) &&
                        IsWindowInSubtree(rootChild, info.hwndFocus) &&
                        NativeMethods.IsWindow(info.hwndFocus) &&
                        NativeMethods.IsWindowVisible(info.hwndFocus) &&
                        NativeMethods.IsWindowEnabled(info.hwndFocus) &&
                        !IsLegacyOrDummyChild(info.hwndFocus))
                    {
                        return info.hwndFocus;
                    }
                }
            }
            catch { }

            // Non-Chromium apps (e.g. WeChat 4.x Qt, Win32): prefer a visible, enabled non-dummy child input control
            try
            {
                IntPtr best = IntPtr.Zero;
                int bestArea = -1;
                NativeMethods.EnumChildWindows(rootChild, delegate(IntPtr ch, IntPtr lp)
                {
                    if (ch == IntPtr.Zero || !NativeMethods.IsWindowVisible(ch) || !NativeMethods.IsWindowEnabled(ch))
                        return true;
                    if (IsLegacyOrDummyChild(ch))
                        return true;
                    string cls = GetWindowClassNameSafe(ch);
                    if (cls.IndexOf("Edit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cls.IndexOf("RichEdit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cls.IndexOf("Scintilla", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        best = ch;
                        return false;
                    }
                    NativeMethods.RECT cr;
                    if (NativeMethods.GetClientRect(ch, out cr))
                    {
                        int area = Math.Max(0, cr.Right - cr.Left) * Math.Max(0, cr.Bottom - cr.Top);
                        if (area > bestArea && area >= 20000)
                        {
                            bestArea = area;
                            best = ch;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
                if (best != IntPtr.Zero) return best;
            }
            catch { }

            return rootChild;
        }

        private static void WakeImeContext(IntPtr targetHwnd)
        {
            if (targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd)) return;
            // Modern Chromium/Electron owns ui::InputMethodWinTSF and intentionally disables legacy IMM32.
            // Cross-process ImmAssociateContextEx(IACE_DEFAULT) + WM_IME_SETCONTEXT corrupts TSF focus state
            // and causes intermittent English-only lockup. Only apply IMM32 wake to non-Chromium windows.
            if (IsChromiumTopWindow(targetHwnd)) return;
            try
            {
                IntPtr himc = NativeMethods.ImmGetContext(targetHwnd);
                if (himc == IntPtr.Zero)
                {
                    NativeMethods.ImmAssociateContextEx(targetHwnd, IntPtr.Zero, NativeMethods.IACE_DEFAULT);
                }
                else
                {
                    NativeMethods.ImmReleaseContext(targetHwnd, himc);
                }
                NativeMethods.PostMessage(
                    targetHwnd,
                    NativeMethods.WM_IME_SETCONTEXT,
                    new IntPtr(1),
                    new IntPtr(NativeMethods.ISC_SHOWUIALL));
            }
            catch { }
        }

        public bool RefreshInputFocusAndIme()
        {
            if (!IsValid || NativeMethods.IsHungAppWindow(ChildHwnd)) return false;
            if (!NativeMethods.IsWindowVisible(PaneHwnd) || !NativeMethods.IsWindowVisible(ChildHwnd)) return false;
            if (ModalOpen || ClientDragActive) return false;
            try
            {
                uint pid;
                uint targetTid = NativeMethods.GetWindowThreadProcessId(ChildHwnd, out pid);
                uint curTid = NativeMethods.GetCurrentThreadId();
                IntPtr focusTarget = FindPreferredFocusTarget(ChildHwnd, targetTid);

                // Briefly park focus on host pane to deliver a clean WM_KILLFOCUS -> WM_SETFOCUS cycle
                // so Chromium/Electron TSF rebuilds ITfDocumentMgr without detaching/re-embedding the window.
                try { NativeMethods.SetFocus(PaneHwnd); } catch { }

                bool attached = false;
                bool focused = false;
                try
                {
                    if (targetTid != 0 && targetTid != curTid)
                        attached = NativeMethods.AttachThreadInput(curTid, targetTid, true);

                    if (focusTarget != IntPtr.Zero)
                        NativeMethods.SetFocus(focusTarget);

                    IntPtr after = NativeMethods.GetFocus();
                    focused = IsChromiumTopWindow(ChildHwnd)
                        ? (after == ChildHwnd)
                        : (IsWindowInSubtree(ChildHwnd, after) && !IsLegacyOrDummyChild(after));
                    if (!focused && focusTarget != ChildHwnd)
                    {
                        NativeMethods.SetFocus(ChildHwnd);
                        after = NativeMethods.GetFocus();
                        focused = IsWindowInSubtree(ChildHwnd, after);
                    }
                }
                finally
                {
                    if (attached)
                        NativeMethods.AttachThreadInput(curTid, targetTid, false);
                }

                if (focused)
                {
                    NativeMethods.PostMessage(ChildHwnd, NativeMethods.WM_NCACTIVATE, new IntPtr(1), IntPtr.Zero);
                }

                if (!IsChromiumTopWindow(ChildHwnd))
                {
                    WakeImeContext(focusTarget);
                    if (focusTarget != ChildHwnd)
                        WakeImeContext(ChildHwnd);
                }

                SyncScreenPos(true);
                return focused;
            }
            catch
            {
                return false;
            }
        }

        public bool FocusChild()
        {
            return FocusChild(true);
        }

        public bool FocusChild(bool forceSyncPos)
        {
            if (!IsValid || NativeMethods.IsHungAppWindow(ChildHwnd)) return false;
            if (!NativeMethods.IsWindowVisible(PaneHwnd) || !NativeMethods.IsWindowVisible(ChildHwnd)) return false;
            if (ModalOpen || ClientDragActive) return false;
            try
            {
                // Ensure host owns foreground input queue before cross-thread SetFocus;
                // otherwise Win32 silently rejects SetFocus into embedded Chrome Omnibox.
                if (HostHwnd != IntPtr.Zero)
                {
                    IntPtr fgNow = NativeMethods.GetForegroundWindow();
                    if (fgNow != HostHwnd && !IsWindowInSubtree(ChildHwnd, fgNow))
                    {
                        uint fgPid = 0;
                        if (fgNow != IntPtr.Zero) NativeMethods.GetWindowThreadProcessId(fgNow, out fgPid);
                        if (fgPid != ChildPid)
                        {
                            try { NativeMethods.SetForegroundWindow(HostHwnd); } catch { }
                        }
                    }
                }

                uint pid;
                uint targetTid = NativeMethods.GetWindowThreadProcessId(ChildHwnd, out pid);
                uint curTid = NativeMethods.GetCurrentThreadId();
                IntPtr focusTarget = FindPreferredFocusTarget(ChildHwnd, targetTid);

                // Skip redundant AttachThreadInput/SetFocus only when host+child both confirm exact focus
                bool alreadyFocused = HasCorrectKeyboardFocus() && focusTarget != IntPtr.Zero;
                bool focused = alreadyFocused;
                if (!alreadyFocused)
                {
                    bool attached = false;
                    try
                    {
                        if (targetTid != 0 && targetTid != curTid)
                            attached = NativeMethods.AttachThreadInput(curTid, targetTid, true);

                        if (focusTarget != IntPtr.Zero)
                            NativeMethods.SetFocus(focusTarget);

                        IntPtr after = NativeMethods.GetFocus();
                        focused = IsChromiumTopWindow(ChildHwnd)
                            ? (after == ChildHwnd)
                            : (IsWindowInSubtree(ChildHwnd, after) && !IsLegacyOrDummyChild(after));
                        if (!focused && focusTarget != ChildHwnd)
                        {
                            NativeMethods.SetFocus(ChildHwnd);
                            after = NativeMethods.GetFocus();
                            focused = IsWindowInSubtree(ChildHwnd, after);
                        }
                    }
                    finally
                    {
                        if (attached)
                            NativeMethods.AttachThreadInput(curTid, targetTid, false);
                    }

                    // Only send WM_NCACTIVATE, NEVER WM_ACTIVATE to WS_CHILD Chromium windows (prevents TSFBridge issues)
                    if (focused)
                    {
                        NativeMethods.PostMessage(ChildHwnd, NativeMethods.WM_NCACTIVATE, new IntPtr(1), IntPtr.Zero);
                    }

                    // Only run legacy IMM32 wake on non-Chromium windows; Chromium/Electron manages TSF natively.
                    if (!IsChromiumTopWindow(ChildHwnd))
                    {
                        WakeImeContext(focusTarget);
                        if (focusTarget != ChildHwnd)
                            WakeImeContext(ChildHwnd);
                    }
                }

                SyncScreenPos(forceSyncPos);
                return focused;
            }
            catch
            {
                return false;
            }
        }

        public bool TryAnchorImmCompositionWindow(IntPtr targetHwnd)
        {
            if (!IsValid) return false;
            if (targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
                targetHwnd = ChildHwnd;

            NativeMethods.RECT childRect;
            if (!NativeMethods.GetClientRect(ChildHwnd, out childRect)) return false;
            int childW = childRect.Right - childRect.Left;
            int childH = childRect.Bottom - childRect.Top;
            if (childW <= 40 || childH <= 40) return false;

            double dpi = NativeMethods.GetDpiScaleForWindow(PaneHwnd);
            if (dpi <= 0.01) dpi = 1.0;

            NativeMethods.POINT anchorPt = new NativeMethods.POINT();
            anchorPt.X = Math.Max(24, Math.Min(childW - 80, (int)Math.Round(36.0 * dpi)));
            anchorPt.Y = Math.Max(24, childH - (int)Math.Round(100.0 * dpi));

            if (targetHwnd != ChildHwnd)
            {
                if (NativeMethods.ClientToScreen(ChildHwnd, ref anchorPt) &&
                    NativeMethods.ScreenToClient(targetHwnd, ref anchorPt))
                {
                    NativeMethods.RECT tRect;
                    if (NativeMethods.GetClientRect(targetHwnd, out tRect))
                    {
                        int tw = tRect.Right - tRect.Left;
                        int th = tRect.Bottom - tRect.Top;
                        if (tw > 20 && th > 20)
                        {
                            if (anchorPt.X < 4) anchorPt.X = 4;
                            if (anchorPt.Y < 4) anchorPt.Y = 4;
                            if (anchorPt.X > tw - 4) anchorPt.X = tw - 4;
                            if (anchorPt.Y > th - 4) anchorPt.Y = th - 4;
                        }
                    }
                }
            }

            IntPtr himc = IntPtr.Zero;
            try
            {
                himc = NativeMethods.ImmGetContext(targetHwnd);
                if (himc == IntPtr.Zero && !IsChromiumTopWindow(ChildHwnd))
                {
                    NativeMethods.ImmAssociateContextEx(targetHwnd, IntPtr.Zero, NativeMethods.IACE_DEFAULT);
                    himc = NativeMethods.ImmGetContext(targetHwnd);
                }
                if (himc == IntPtr.Zero) return false;

                NativeMethods.COMPOSITIONFORM cf = new NativeMethods.COMPOSITIONFORM();
                cf.dwStyle = NativeMethods.CFS_FORCE_POSITION;
                cf.ptCurrentPos = anchorPt;
                bool okComp = NativeMethods.ImmSetCompositionWindow(himc, ref cf);

                NativeMethods.CANDIDATEFORM cand = new NativeMethods.CANDIDATEFORM();
                cand.dwIndex = 0;
                cand.dwStyle = NativeMethods.CFS_CANDIDATEPOS;
                cand.ptCurrentPos = anchorPt;
                NativeMethods.ImmSetCandidateWindow(himc, ref cand);
                return okComp;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (himc != IntPtr.Zero)
                {
                    try { NativeMethods.ImmReleaseContext(targetHwnd, himc); } catch { }
                }
            }
        }

        public bool CheckAndRepairImeState(out bool focusInvalid, out bool caretOutOfBounds, out bool immFixed)
        {
            focusInvalid = false;
            caretOutOfBounds = false;
            immFixed = false;
            if (!IsValid || NativeMethods.IsHungAppWindow(ChildHwnd)) return false;

            try
            {
                uint pid;
                uint targetTid = NativeMethods.GetWindowThreadProcessId(ChildHwnd, out pid);
                NativeMethods.GUITHREADINFO gti = new NativeMethods.GUITHREADINFO();
                gti.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.GUITHREADINFO));
                bool gotGti = targetTid != 0 && NativeMethods.GetGUIThreadInfo(targetTid, ref gti);

                focusInvalid = !gotGti ||
                               gti.hwndFocus == IntPtr.Zero ||
                               !IsWindowInSubtree(ChildHwnd, gti.hwndFocus) ||
                               IsLegacyOrDummyChild(gti.hwndFocus);

                RectPx paneScreen;
                bool hasPaneRect = NativeMethods.GetClientScreenRect(PaneHwnd, out paneScreen);
                bool caretZero = (gti.rcCaret.Left == 0 && gti.rcCaret.Top == 0 && gti.rcCaret.Right == 0 && gti.rcCaret.Bottom == 0);

                if (gotGti && hasPaneRect && gti.hwndCaret != IntPtr.Zero && NativeMethods.IsWindow(gti.hwndCaret))
                {
                    if (!caretZero)
                    {
                        NativeMethods.POINT pt = new NativeMethods.POINT { X = gti.rcCaret.Left, Y = gti.rcCaret.Top };
                        if (NativeMethods.ClientToScreen(gti.hwndCaret, ref pt))
                        {
                            if (pt.X < paneScreen.Left - 24 || pt.X > paneScreen.Right + 24 ||
                                pt.Y < paneScreen.Top - 24 || pt.Y > paneScreen.Bottom + 24)
                            {
                                caretOutOfBounds = true;
                            }
                        }
                    }
                    else
                    {
                        NativeMethods.POINT origin = new NativeMethods.POINT { X = 0, Y = 0 };
                        if (NativeMethods.ClientToScreen(gti.hwndCaret, ref origin))
                        {
                            if ((origin.X == 0 && origin.Y == 0) ||
                                origin.X < paneScreen.Left - 24 || origin.X > paneScreen.Right + 24 ||
                                origin.Y < paneScreen.Top - 24 || origin.Y > paneScreen.Bottom + 24)
                            {
                                caretOutOfBounds = true;
                            }
                        }
                    }
                }

                bool isChromium = IsChromiumTopWindow(ChildHwnd);
                if (focusInvalid || caretOutOfBounds || (!isChromium && caretZero))
                {
                    SyncScreenPos(true);
                    IntPtr anchorTarget = (!focusInvalid && gotGti && gti.hwndFocus != IntPtr.Zero) ? gti.hwndFocus : ChildHwnd;
                    immFixed = TryAnchorImmCompositionWindow(anchorTarget);
                    if (!immFixed && anchorTarget != ChildHwnd)
                        immFixed = TryAnchorImmCompositionWindow(ChildHwnd);
                }

                if (focusInvalid) return true;
                if (caretOutOfBounds) return true;
                if (!isChromium && caretZero && !immFixed) return true;
                return false;
            }
            catch
            {
                return false;
            }
        }

        public void RestoreAndCleanup(bool showAsStandalone)
        {
            if (PaneHwnd != IntPtr.Zero)
                _paneMap.Remove(PaneHwnd);

            if (ChildHwnd != IntPtr.Zero && NativeMethods.IsWindow(ChildHwnd))
            {
                try
                {
                    if (!NativeMethods.IsHungAppWindow(ChildHwnd))
                        NativeMethods.PostMessage(ChildHwnd, NativeMethods.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);

                    if (PaneHwnd != IntPtr.Zero) NativeMethods.ShowWindow(PaneHwnd, NativeMethods.SW_HIDE);

                    IntPtr targetParent = (OrigParent != IntPtr.Zero && NativeMethods.IsWindow(OrigParent) && OrigParent != PaneHwnd)
                        ? OrigParent
                        : IntPtr.Zero;
                    NativeMethods.SetParent(ChildHwnd, targetParent);

                    int pol = NativeMethods.DWMNCRP_USEWINDOWSTYLE;
                    NativeMethods.DwmSetWindowAttribute(ChildHwnd, NativeMethods.DWMWA_NCRENDERING_POLICY, ref pol, sizeof(int));

                    long baseStyle = OrigStyle & ~((long)NativeMethods.WS_CHILD);
                    if ((baseStyle & (long)NativeMethods.WS_POPUP) == 0 && (baseStyle & (long)NativeMethods.WS_CAPTION) == 0)
                    {
                        baseStyle |= (long)NativeMethods.WS_OVERLAPPEDWINDOW;
                    }
                    long style = showAsStandalone ? (baseStyle | (long)NativeMethods.WS_VISIBLE) : (baseStyle & ~((long)NativeMethods.WS_VISIBLE));
                    NativeMethods.SetWindowLongPtrValue(ChildHwnd, NativeMethods.GWL_EXSTYLE, OrigExStyle);
                    NativeMethods.SetWindowLongPtrValue(ChildHwnd, NativeMethods.GWL_STYLE, style);

                    int w = OrigRect.Width >= 200 ? OrigRect.Width : 1200;
                    int h = OrigRect.Height >= 150 ? OrigRect.Height : 800;
                    int x = OrigRect.Left < -10000 ? 120 : OrigRect.Left;
                    int y = OrigRect.Top < -10000 ? 80 : OrigRect.Top;

                    NativeMethods.SetWindowPos(
                        ChildHwnd,
                        IntPtr.Zero,
                        x,
                        y,
                        w,
                        h,
                        NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_NOZORDER |
                        (showAsStandalone ? NativeMethods.SWP_SHOWWINDOW : NativeMethods.SWP_HIDEWINDOW));

                    if (showAsStandalone)
                    {
                        if (NativeMethods.IsIconic(ChildHwnd))
                            NativeMethods.ShowWindow(ChildHwnd, NativeMethods.SW_RESTORE);
                        NativeMethods.ShowWindow(ChildHwnd, NativeMethods.SW_SHOW);
                    }

                    TaskbarHelper.RestoreToTaskbar(ChildHwnd);
                    HiddenStateStore.RemoveEmbedded(ChildHwnd);
                }
                catch (Exception ex)
                {
                    Logger.Error("RestoreAndCleanup failed for " + ProcessName, ex);
                }
            }

            if (EdgeOverlayHwnd != IntPtr.Zero && NativeMethods.IsWindow(EdgeOverlayHwnd))
            {
                NativeMethods.DestroyWindow(EdgeOverlayHwnd);
                EdgeOverlayHwnd = IntPtr.Zero;
            }
            if (PaneHwnd != IntPtr.Zero && NativeMethods.IsWindow(PaneHwnd))
            {
                NativeMethods.DestroyWindow(PaneHwnd);
                PaneHwnd = IntPtr.Zero;
            }
            ChildHwnd = IntPtr.Zero;
        }
    }
}
