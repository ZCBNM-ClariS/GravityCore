using System;
using System.Collections.Generic;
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

        private static int EdgeResizeCode(int x, int y, int width, int height, double scale)
        {
            if (x < 0 || y < 0 || x >= width || y >= height || width <= 0 || height <= 0)
                return 0;

            int border = Math.Max(EDGE_BORDER_DIP, (int)Math.Round(EDGE_BORDER_DIP * scale));
            int corner = Math.Max(EDGE_CORNER_DIP, (int)Math.Round(EDGE_CORNER_DIP * scale));

            bool onTop = y < border;
            bool onBottom = y >= height - border;
            bool onRight = x >= width - border;

            if (onTop && x >= width - corner) return NativeMethods.HTTOPRIGHT;
            if (onBottom && x >= width - corner) return NativeMethods.HTBOTTOMRIGHT;
            if (onRight && y < corner) return NativeMethods.HTTOPRIGHT;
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
                                if (EdgeResizeCode(px, py, cr.Right, cr.Bottom, scale) != 0)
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
                                IntPtr cur = NativeMethods.GetFocus();
                                bool alreadyFocused = (cur == child) || (cur != IntPtr.Zero && NativeMethods.IsChild(child, cur));
                                if (!alreadyFocused)
                                {
                                    NativeMethods.SetFocus(child);
                                }
                                ep.SyncScreenPos(false);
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
            return EdgeResizeCode(pt.X, pt.Y, cr.Right, cr.Bottom, scale);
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

            RectPx paneRect;
            if (!NativeMethods.GetRawRect(PaneHwnd, out paneRect)) return true;
            if (paneRect.Width <= 1 || paneRect.Height <= 1) return true;

            long cs = NativeMethods.GetWindowLongPtrValue(ChildHwnd, NativeMethods.GWL_STYLE);
            if ((cs & NativeMethods.WS_VISIBLE) == 0)
                NativeMethods.ShowWindowAsync(ChildHwnd, NativeMethods.SW_SHOW);

            if (NativeMethods.IsIconic(ChildHwnd) || NativeMethods.IsZoomed(ChildHwnd))
                NativeMethods.ShowWindowAsync(ChildHwnd, NativeMethods.SW_RESTORE);

            RectPx contentRect;
            if (GetContentRect(out contentRect) && contentRect.EqualsRect(paneRect))
            {
                SyncScreenPos(false);
                return true;
            }

            FrameDelta ins = NativeMethods.GetNcInsets(ChildHwnd);
            _hasLastScreenPos = false;

            // Pure async SetWindowPos prevents cross-process resize deadlocks
            NativeMethods.SetWindowPos(
                ChildHwnd,
                IntPtr.Zero,
                -ins.Left,
                -ins.Top,
                paneRect.Width + ins.Left + ins.Right,
                paneRect.Height + ins.Top + ins.Bottom,
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_ASYNCWINDOWPOS);
            return false;
        }

        public void SyncScreenPos(bool force)
        {
            if (!IsValid || NativeMethods.IsHungAppWindow(ChildHwnd)) return;
            if (NativeMethods.IsIconic(HostHwnd) || !NativeMethods.IsWindowVisible(HostHwnd)) return;

            NativeMethods.POINT pt = new NativeMethods.POINT();
            pt.X = 0;
            pt.Y = 0;
            if (!NativeMethods.ClientToScreen(ChildHwnd, ref pt)) return;

            if (!force && _hasLastScreenPos && _lastScreenX == pt.X && _lastScreenY == pt.Y) return;
            _hasLastScreenPos = true;
            _lastScreenX = pt.X;
            _lastScreenY = pt.Y;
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
            IntPtr outer = NativeMethods.CreateRectRgn(0, 0, cr.Right, cr.Bottom);
            IntPtr inner = NativeMethods.CreateRectRgn(0, border, cr.Right - border, cr.Bottom - border);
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

        public bool FocusChild()
        {
            if (!IsValid || NativeMethods.IsHungAppWindow(ChildHwnd)) return false;
            if (!NativeMethods.IsWindowVisible(PaneHwnd) || !NativeMethods.IsWindowVisible(ChildHwnd)) return false;
            try
            {
                IntPtr cur = NativeMethods.GetFocus();
                bool focused = (cur == ChildHwnd) || (cur != IntPtr.Zero && NativeMethods.IsChild(ChildHwnd, cur));
                if (!focused)
                {
                    NativeMethods.SetFocus(ChildHwnd);
                    IntPtr after = NativeMethods.GetFocus();
                    focused = (after == ChildHwnd) || (after != IntPtr.Zero && NativeMethods.IsChild(ChildHwnd, after));
                }
                // Only send WM_NCACTIVATE, NEVER WM_ACTIVATE to WS_CHILD Chromium windows (prevents TSFBridge issues)
                if (focused)
                {
                    NativeMethods.PostMessage(ChildHwnd, NativeMethods.WM_NCACTIVATE, new IntPtr(1), IntPtr.Zero);
                }
                SyncScreenPos(false);
                return focused;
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

                    IntPtr targetParent = (OrigParent != IntPtr.Zero && NativeMethods.IsWindow(OrigParent))
                        ? OrigParent
                        : IntPtr.Zero;
                    NativeMethods.SetParent(ChildHwnd, targetParent);

                    int pol = NativeMethods.DWMNCRP_USEWINDOWSTYLE;
                    NativeMethods.DwmSetWindowAttribute(ChildHwnd, NativeMethods.DWMWA_NCRENDERING_POLICY, ref pol, sizeof(int));

                    long style = showAsStandalone ? (OrigStyle | NativeMethods.WS_VISIBLE) : (OrigStyle & ~NativeMethods.WS_VISIBLE);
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
                        NativeMethods.ShowWindow(ChildHwnd, NativeMethods.SW_SHOW);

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
