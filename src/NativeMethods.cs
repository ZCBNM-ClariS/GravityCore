// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WindowDockHub
{
    public struct RectPx
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public RectPx(int left, int top, int right, int bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public int Width
        {
            get { return Right - Left; }
        }

        public int Height
        {
            get { return Bottom - Top; }
        }

        public bool IsValidWindowRect()
        {
            if (Left < -10000 || Top < -10000) return false;
            if (Width < 120 || Height < 120) return false;
            return true;
        }

        public bool EqualsRect(RectPx other)
        {
            return Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;
        }

        public override string ToString()
        {
            return string.Format("({0},{1},{2},{3}) [{4}x{5}]", Left, Top, Right, Bottom, Width, Height);
        }
    }

    public struct FrameDelta
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    public class WindowInfo
    {
        public IntPtr Hwnd;
        public uint Pid;
        public string ProcessName;
        public string ExecutablePath;
        public string Title;
        public string ClassName;
        public bool IsMinimized;
        public bool IsVisible;
    }

    public static class NativeMethods
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        public delegate void WinEventDelegate(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime);

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;

        public const uint WS_VISIBLE = 0x10000000;
        public const uint WS_CHILD = 0x40000000;
        public const uint WS_POPUP = 0x80000000;
        public const uint WS_CLIPCHILDREN = 0x02000000;
        public const uint WS_CLIPSIBLINGS = 0x04000000;
        public const uint WS_CAPTION = 0x00C00000;
        public const uint WS_BORDER = 0x00800000;
        public const uint WS_DLGFRAME = 0x00400000;
        public const uint WS_SYSMENU = 0x00080000;
        public const uint WS_THICKFRAME = 0x00040000;
        public const uint WS_MINIMIZE = 0x20000000;
        public const uint WS_MAXIMIZE = 0x01000000;
        public const uint WS_MINIMIZEBOX = 0x00020000;
        public const uint WS_MAXIMIZEBOX = 0x00010000;
        public const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;

        public const uint WS_EX_TRANSPARENT = 0x00000020;
        public const uint WS_EX_TOOLWINDOW = 0x00000080;
        public const uint WS_EX_APPWINDOW = 0x00040000;
        public const uint WS_EX_LAYERED = 0x00080000;
        public const uint WS_EX_NOACTIVATE = 0x08000000;
        public const uint WS_EX_WINDOWEDGE = 0x00000100;
        public const uint WS_EX_CLIENTEDGE = 0x00000200;
        public const uint WS_EX_DLGMODALFRAME = 0x00000001;
        public const uint WS_EX_STATICEDGE = 0x00020000;
        public const uint LWA_ALPHA = 0x00000002;

        public const int SW_HIDE = 0;
        public const int SW_SHOWNORMAL = 1;
        public const int SW_SHOWMINIMIZED = 2;
        public const int SW_MAXIMIZE = 3;
        public const int SW_SHOWNOACTIVATE = 4;
        public const int SW_SHOW = 5;
        public const int SW_MINIMIZE = 6;
        public const int SW_SHOWMINNOACTIVE = 7;
        public const int SW_SHOWNA = 8;
        public const int SW_RESTORE = 9;

        public static readonly IntPtr HWND_TOP = IntPtr.Zero;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xffff);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOREDRAW = 0x0008;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_HIDEWINDOW = 0x0080;
        public const uint SWP_NOCOPYBITS = 0x0100;
        public const uint SWP_ASYNCWINDOWPOS = 0x4000;

        public const uint GW_HWNDNEXT = 2;
        public const uint GW_HWNDPREV = 3;
        public const uint GW_OWNER = 4;
        public const uint GW_CHILD = 5;

        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint EVENT_SYSTEM_MOVESIZESTART = 0x000A;
        public const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
        public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
        public const uint EVENT_OBJECT_DESTROY = 0x8001;
        public const uint EVENT_OBJECT_SHOW = 0x8002;
        public const uint EVENT_OBJECT_HIDE = 0x8003;
        public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        public const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        public const int OBJID_WINDOW = 0;

        public const int DWMWA_NCRENDERING_POLICY = 2;
        public const int DWMNCRP_USEWINDOWSTYLE = 0;
        public const int DWMNCRP_DISABLED = 1;
        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWA_CAPTION_COLOR = 35;
        public const uint DWMWA_COLOR_NONE = 0xFFFFFFFEu;
        public const int DWMWCP_ROUND = 2;

        public const uint WM_MOVE = 0x0003;
        public const uint WM_SIZE = 0x0005;
        public const uint WM_ACTIVATE = 0x0006;
        public const uint WM_SETFOCUS = 0x0007;
        public const uint WM_PAINT = 0x000F;
        public const uint WM_CLOSE = 0x0010;
        public const uint WM_CANCELMODE = 0x001F;
        public const uint WM_MOUSEACTIVATE = 0x0021;
        public const int MA_ACTIVATE = 1;
        public const int MA_NOACTIVATE = 3;
        public const uint WM_GETMINMAXINFO = 0x0024;
        public const uint WM_NCCALCSIZE = 0x0083;
        public const uint WM_NCHITTEST = 0x0084;
        public const uint WM_NCACTIVATE = 0x0086;
        public const uint WM_NCLBUTTONDOWN = 0x00A1;
        public const uint WM_HOTKEY = 0x0312;
        public const uint WM_SYSCOMMAND = 0x0112;
        public const uint WM_EXITSIZEMOVE = 0x0232;
        public const uint WM_ENTERSIZEMOVE = 0x0231;
        public const uint WM_DPICHANGED = 0x02E0;
        public const uint WM_ERASEBKGND = 0x0014;
        public const uint WM_MOUSEMOVE = 0x0200;
        public const uint WM_LBUTTONDOWN = 0x0201;
        public const uint WM_RBUTTONDOWN = 0x0204;
        public const uint WM_MBUTTONDOWN = 0x0207;
        public const uint WM_MOUSEWHEEL = 0x020A;
        public const uint WM_KEYDOWN = 0x0100;
        public const uint WM_KEYUP = 0x0101;
        public const uint WM_SYSKEYDOWN = 0x0104;
        public const uint WM_SYSKEYUP = 0x0105;
        public const int WH_KEYBOARD_LL = 13;
        public const int WH_MOUSE_LL = 14;
        public const int VK_SHIFT = 0x10;
        public const int VK_LSHIFT = 0xA0;
        public const int VK_RSHIFT = 0xA1;
        public const int VK_LMENU = 0xA4;
        public const int VK_RMENU = 0xA5;
        public const int VK_MENU = 0x12;
        public const int VK_PROCESSKEY = 0xE5;
        public const uint IACE_DEFAULT = 0x0010;
        public const uint WM_IME_SETCONTEXT = 0x0281;
        public const int ISC_SHOWUIALL = unchecked((int)0xC000000F);
        public const uint PROCESS_SET_INFORMATION = 0x0200;
        public const uint PROCESS_SET_QUOTA = 0x0100;
        public const uint BELOW_NORMAL_PRIORITY_CLASS = 0x00004000;
        public const uint NORMAL_PRIORITY_CLASS = 0x00000020;
        public const uint PROCESS_POWER_THROTTLING_CURRENT_VERSION = 1;
        public const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;
        public const int ProcessPowerThrottling = 4;
        public const uint WM_PARENTNOTIFY = 0x0210;
        public const uint WM_PRINT = 0x0317;
        public const uint WM_PRINTCLIENT = 0x0318;
        public const uint WM_DWMCOMPOSITIONCHANGED = 0x031E;
        public const uint WM_SETCURSOR = 0x0020;
        public const int SC_MAXIMIZE = 0xF030;
        public const int SC_RESTORE = 0xF120;
        public const int SC_MINIMIZE = 0xF020;

        public const int HTCLIENT = 1;
        public const int HTCAPTION = 2;
        public const int HTLEFT = 10;
        public const int HTRIGHT = 11;
        public const int HTTOP = 12;
        public const int HTTOPLEFT = 13;
        public const int HTTOPRIGHT = 14;
        public const int HTBOTTOM = 15;
        public const int HTBOTTOMLEFT = 16;
        public const int HTBOTTOMRIGHT = 17;

        public const int GA_ROOT = 2;
        public const int RGN_DIFF = 4;
        public const int SM_SWAPBUTTON = 23;
        public const int SM_CXSIZEFRAME = 32;
        public const int SM_CYSIZEFRAME = 33;
        public const int SM_CXPADDEDBORDER = 92;
        public const int VK_LBUTTON = 0x01;
        public const int VK_RBUTTON = 0x02;
        public const uint RDW_INVALIDATE = 0x0001;
        public const uint RDW_ERASE = 0x0004;
        public const uint RDW_ALLCHILDREN = 0x0080;
        public const int DPI_HOSTING_BEHAVIOR_INVALID = -1;
        public const int DPI_HOSTING_BEHAVIOR_MIXED = 2;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        public const uint MONITOR_DEFAULTTONEAREST = 2;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        public static long GetWindowLongPtrValue(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8)
                return GetWindowLongPtr64(hWnd, nIndex).ToInt64();
            return GetWindowLong32(hWnd, nIndex);
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        public static long SetWindowLongPtrValue(IntPtr hWnd, int nIndex, long dwNewLong)
        {
            if (IntPtr.Size == 8)
                return SetWindowLongPtr64(hWnd, nIndex, new IntPtr(dwNewLong)).ToInt64();
            return SetWindowLong32(hWnd, nIndex, (int)dwNewLong);
        }

        public delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WNDCLASSW
        {
            public uint style;
            public WndProcDelegate lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string lpszMenuName;
            public string lpszClassName;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern ushort RegisterClassW(ref WNDCLASSW lpWndClass);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateWindowExW(
            uint dwExStyle,
            string lpClassName,
            string lpWindowName,
            uint dwStyle,
            int X,
            int Y,
            int nWidth,
            int nHeight,
            IntPtr hWndParent,
            IntPtr hMenu,
            IntPtr hInstance,
            IntPtr lpParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll")]
        public static extern IntPtr GetParent(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll")]
        public static extern bool IsChild(IntPtr hWndParent, IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool IsHungAppWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        public static extern IntPtr LoadCursorW(IntPtr hInstance, IntPtr lpCursorName);

        [DllImport("user32.dll")]
        public static extern IntPtr SetCursor(IntPtr hCursor);

        [DllImport("user32.dll")]
        public static extern IntPtr SetActiveWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr SetFocus(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetActiveWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetFocus();

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

        [DllImport("gdi32.dll")]
        public static extern int CombineRgn(IntPtr hrgnDst, IntPtr hrgnSrc1, IntPtr hrgnSrc2, int iMode);

        [DllImport("user32.dll")]
        public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport("user32.dll")]
        public static extern int SetThreadDpiHostingBehavior(int value);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        public static extern bool EqualRect(ref RECT lprc1, ref RECT lprc2);

        [DllImport("user32.dll")]
        public static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        [StructLayout(LayoutKind.Sequential)]
        public struct PAINTSTRUCT
        {
            public IntPtr hdc;
            public int fErase;
            public RECT rcPaint;
            public int fRestore;
            public int fIncUpdate;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] rgbReserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public uint cbSize;
            public uint flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr BeginPaint(IntPtr hwnd, out PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        public static extern bool EndPaint(IntPtr hwnd, ref PAINTSTRUCT lpPaint);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateSolidBrush(uint crColor);

        [DllImport("user32.dll")]
        public static extern int FillRect(IntPtr hDC, ref RECT lprc, IntPtr hbr);

        [DllImport("user32.dll")]
        public static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        [DllImport("user32.dll")]
        public static extern IntPtr SetCapture(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetCapture();

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [StructLayout(LayoutKind.Sequential)]
        public struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        public static uint GetLastInputAgeMs()
        {
            try
            {
                LASTINPUTINFO lii = new LASTINPUTINFO();
                lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (!GetLastInputInfo(ref lii)) return uint.MaxValue;
                uint nowTick = unchecked((uint)Environment.TickCount);
                return unchecked(nowTick - lii.dwTime);
            }
            catch
            {
                return uint.MaxValue;
            }
        }

        [DllImport("user32.dll")]
        public static extern bool IsWindowEnabled(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

        [DllImport("user32.dll")]
        public static extern bool PtInRect(ref RECT lprc, POINT pt);

        public static bool IsPrimaryMouseDown()
        {
            int vk = GetSystemMetrics(SM_SWAPBUTTON) != 0 ? VK_RBUTTON : VK_LBUTTON;
            return GetAsyncKeyState(vk) < 0;
        }

        public static bool GetClientScreenRect(IntPtr hwnd, out RectPx rect)
        {
            rect = new RectPx();
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            RECT cr;
            if (!GetClientRect(hwnd, out cr)) return false;
            POINT tl = new POINT { X = cr.Left, Y = cr.Top };
            POINT br = new POINT { X = cr.Right, Y = cr.Bottom };
            if (!ClientToScreen(hwnd, ref tl) || !ClientToScreen(hwnd, ref br)) return false;
            rect = new RectPx(tl.X, tl.Y, br.X, br.Y);
            return true;
        }

        public static FrameDelta GetNcInsets(IntPtr hwnd)
        {
            FrameDelta d = new FrameDelta();
            RectPx wr;
            RectPx cr;
            if (GetRawRect(hwnd, out wr) && GetClientScreenRect(hwnd, out cr))
            {
                int l = cr.Left - wr.Left;
                int t = cr.Top - wr.Top;
                int r = wr.Right - cr.Right;
                int b = wr.Bottom - cr.Bottom;
                d.Left = (l >= 0 && l <= 32) ? l : 0;
                d.Top = (t >= 0 && t <= 32) ? t : 0;
                d.Right = (r >= 0 && r <= 32) ? r : 0;
                d.Bottom = (b >= 0 && b <= 32) ? b : 0;
            }
            return d;
        }

        public static IntPtr PackLParam(int x, int y)
        {
            long lo = (uint)(x & 0xFFFF);
            long hi = (uint)(y & 0xFFFF);
            return new IntPtr((hi << 16) | lo);
        }

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(int dwProcessId);

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("imm32.dll")]
        public static extern IntPtr ImmGetContext(IntPtr hWnd);

        [DllImport("imm32.dll")]
        public static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);

        [DllImport("imm32.dll")]
        public static extern bool ImmAssociateContextEx(IntPtr hWnd, IntPtr hIMC, uint dwFlags);

        public const uint CFS_POINT = 0x0002;
        public const uint CFS_FORCE_POSITION = 0x0020;
        public const uint CFS_CANDIDATEPOS = 0x0040;

        [StructLayout(LayoutKind.Sequential)]
        public struct COMPOSITIONFORM
        {
            public uint dwStyle;
            public POINT ptCurrentPos;
            public RECT rcArea;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct CANDIDATEFORM
        {
            public uint dwIndex;
            public uint dwStyle;
            public POINT ptCurrentPos;
            public RECT rcArea;
        }

        [DllImport("imm32.dll")]
        public static extern bool ImmSetCompositionWindow(IntPtr hIMC, ref COMPOSITIONFORM lpCompForm);

        [DllImport("imm32.dll")]
        public static extern bool ImmGetCompositionWindow(IntPtr hIMC, out COMPOSITIONFORM lpCompForm);

        [DllImport("imm32.dll")]
        public static extern bool ImmSetCandidateWindow(IntPtr hIMC, ref CANDIDATEFORM lpCandidate);

        public const uint INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const ushort VK_CONTROL_USHORT = 0x11;
        public const ushort VK_RETURN_USHORT = 0x0D;
        public const ushort VK_V_USHORT = 0x56;

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
            [FieldOffset(0)]
            public KEYBDINPUT ki;
            [FieldOffset(0)]
            public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        private static INPUT MakeKeyInput(ushort vk, bool keyUp)
        {
            INPUT inp = new INPUT();
            inp.type = INPUT_KEYBOARD;
            inp.u.ki.wVk = vk;
            inp.u.ki.wScan = 0;
            inp.u.ki.dwFlags = keyUp ? KEYEVENTF_KEYUP : 0;
            inp.u.ki.time = 0;
            inp.u.ki.dwExtraInfo = IntPtr.Zero;
            return inp;
        }

        public static void SendCtrlV()
        {
            INPUT[] inputs = new INPUT[4];
            inputs[0] = MakeKeyInput(VK_CONTROL_USHORT, false);
            inputs[1] = MakeKeyInput(VK_V_USHORT, false);
            inputs[2] = MakeKeyInput(VK_V_USHORT, true);
            inputs[3] = MakeKeyInput(VK_CONTROL_USHORT, true);
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendEnterKey()
        {
            INPUT[] inputs = new INPUT[2];
            inputs[0] = MakeKeyInput(VK_RETURN_USHORT, false);
            inputs[1] = MakeKeyInput(VK_RETURN_USHORT, true);
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(
            uint eventMin,
            uint eventMax,
            IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc,
            uint idProcess,
            uint idThread,
            uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        public delegate IntPtr LowLevelHookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_POWER_THROTTLING_STATE
        {
            public uint Version;
            public uint ControlMask;
            public uint StateMask;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelHookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessInformation(IntPtr hProcess, int ProcessInformationClass, ref PROCESS_POWER_THROTTLING_STATE ProcessInformation, uint ProcessInformationSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetPriorityClass(IntPtr hProcess, uint dwPriorityClass);

        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("user32.dll")]
        public static extern bool InvalidateRgn(IntPtr hWnd, IntPtr hRgn, bool bErase);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromRect(ref RECT lprc, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

        public static int GetDpiAwareSystemMetrics(int nIndex, IntPtr hwnd)
        {
            try
            {
                if (hwnd != IntPtr.Zero)
                {
                    uint dpi = GetDpiForWindow(hwnd);
                    if (dpi >= 72 && dpi <= 480)
                        return GetSystemMetricsForDpi(nIndex, dpi);
                }
            }
            catch { }
            return GetSystemMetrics(nIndex);
        }

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        public const int DWMWA_FORCE_ICONIC_REPRESENTATION = 7;
        public const int DWMWA_HAS_ICONIC_BITMAP = 10;
        public const uint WM_DWMSENDICONICTHUMBNAIL = 0x0323;
        public const uint WM_DWMSENDICONICLIVEPREVIEWBITMAP = 0x0326;
        public const uint PW_RENDERFULLCONTENT = 2;
        public const uint WM_GETOBJECT = 0x003D;
        public const uint SPI_GETSCREENREADER = 0x0046;
        public const uint SPI_SETSCREENREADER = 0x0047;
        public const uint SPIF_SENDCHANGE = 0x0002;
        public const uint SMTO_ABORTIFHUNG = 0x0002;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref bool pvParam, uint fWinIni);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetIconicThumbnail(IntPtr hwnd, IntPtr hbmp, uint dwSITFlags);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetIconicLivePreviewBitmap(IntPtr hwnd, IntPtr hbmp, IntPtr pptClient, uint dwSITFlags);

        [DllImport("dwmapi.dll")]
        public static extern int DwmInvalidateIconicBitmaps(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT point);

        public static string GetProcessNameByWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return string.Empty;
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return string.Empty;
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return p != null && p.ProcessName != null ? p.ProcessName : string.Empty;
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential)]
        public struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        [DllImport("dwmapi.dll")]
        public static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

        public enum AccentState
        {
            ACCENT_DISABLED = 0,
            ACCENT_ENABLE_GRADIENT = 1,
            ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
            ACCENT_ENABLE_BLURBEHIND = 3,
            ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
            ACCENT_INVALID_STATE = 5
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public AccentState AccentState;
            public uint AccentFlags;
            public uint GradientColor;
            public uint AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, IntPtr lpszWindow);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, uint dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, uint dwSize, uint dwFreeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, IntPtr lpBuffer, uint nSize, out IntPtr lpNumberOfBytesRead);

        public const uint TB_HIDEBUTTON = 0x0404;
        public const uint TB_ISBUTTONHIDDEN = 0x040C;
        public const uint TB_GETBUTTON = 0x0417;
        public const uint TB_BUTTONCOUNT = 0x0418;

        public const uint NIM_ADD = 0x00000000;
        public const uint NIM_MODIFY = 0x00000001;
        public const uint NIM_DELETE = 0x00000002;
        public const uint NIM_SETVERSION = 0x00000004;

        public const uint NIF_MESSAGE = 0x00000001;
        public const uint NIF_ICON = 0x00000002;
        public const uint NIF_TIP = 0x00000004;
        public const uint NIF_STATE = 0x00000008;
        public const uint NIF_SHOWTIP = 0x00000080;

        public const uint NIS_HIDDEN = 0x00000001;
        public const uint NOTIFYICON_VERSION_4 = 4;

        public const uint NIN_SELECT = 0x0400;
        public const uint NIN_KEYSELECT = 0x0401;
        public const uint NIN_POPUPOPEN = 0x0406;
        public const uint NIN_POPUPCLOSE = 0x0407;
        public const uint WM_LBUTTONUP = 0x0202;
        public const uint WM_LBUTTONDBLCLK = 0x0203;
        public const uint WM_RBUTTONUP = 0x0205;
        public const uint WM_CONTEXTMENU = 0x007B;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct NOTIFYICONDATAW
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uID;
            public uint uFlags;
            public uint uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szTip;
            public uint dwState;
            public uint dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szInfo;
            public uint uVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct NOTIFYICONIDENTIFIER
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uID;
            public Guid guidItem;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

        [DllImport("shell32.dll")]
        public static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER identifier, out RECT iconLocation);

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        public static void ExtendGlassFrame(IntPtr hwnd)
        {
            try
            {
                MARGINS m = new MARGINS();
                m.cxLeftWidth = -1;
                m.cxRightWidth = -1;
                m.cyTopHeight = -1;
                m.cyBottomHeight = -1;
                DwmExtendFrameIntoClientArea(hwnd, ref m);
            }
            catch { }
        }

        public static void EnableAcrylicBackdrop(IntPtr hwnd, bool isDark, bool fastBlurOnly)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                AccentPolicy accent = new AccentPolicy();
                // Use ACCENT_ENABLE_BLURBEHIND permanently on Win10 host with SetParent GPU children:
                // never turns solid white when unfocused/windowed and stays 60fps during drag/resize.
                accent.AccentState = AccentState.ACCENT_ENABLE_BLURBEHIND;
                accent.GradientColor = 0;
                accent.AccentFlags = 0;

                int size = Marshal.SizeOf(typeof(AccentPolicy));
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                    data.Attribute = 19; // WCA_ACCENT_POLICY
                    data.SizeOfData = size;
                    data.Data = ptr;
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
            }
            catch { }
        }

        public static void ApplyDarkFrameAttributes(IntPtr hwnd, bool isDark, bool isMaximizedOrFullscreen)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int darkVal = isDark ? 1 : 0;
                try { DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int)); } catch { }
                try { DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref darkVal, sizeof(int)); } catch { }

                // On Win11+, suppress bright/default 1px border completely when maximized or fullscreen,
                // and tint it to match the active theme when windowed.
                int borderColor;
                if (isMaximizedOrFullscreen)
                {
                    borderColor = unchecked((int)DWMWA_COLOR_NONE);
                }
                else
                {
                    // COLORREF 0x00BBGGRR: #141518 (dark) / #F0F4FB (light)
                    borderColor = isDark ? 0x00181514 : 0x00FBF4F0;
                }
                try { DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int)); } catch { }
            }
            catch { }
        }

        public static void DisableBackdrop(IntPtr hwnd)
        {
            DisableBackdrop(hwnd, true, hwnd != IntPtr.Zero && IsZoomed(hwnd));
        }

        public static void DisableBackdrop(IntPtr hwnd, bool isDark, bool isMaximizedOrFullscreen)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                AccentPolicy accent = new AccentPolicy();
                accent.AccentState = AccentState.ACCENT_DISABLED;
                accent.GradientColor = 0;
                accent.AccentFlags = 0;
                int size = Marshal.SizeOf(typeof(AccentPolicy));
                IntPtr ptr = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, ptr, false);
                    WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                    data.Attribute = 19;
                    data.SizeOfData = size;
                    data.Data = ptr;
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally
                {
                    Marshal.FreeHGlobal(ptr);
                }
                // Keep full client glass frame margin (-1) so Win10 does not paint a 1px white NC border line;
                // WPF solid background + WM_ERASEBKGND solid fill handle full opaque coverage cleanly.
                ExtendGlassFrame(hwnd);
                int backdropNone = 1; // DWMSBT_NONE on Win11 22H2+
                try { DwmSetWindowAttribute(hwnd, 38, ref backdropNone, sizeof(int)); } catch { }
                ApplyDarkFrameAttributes(hwnd, isDark, isMaximizedOrFullscreen);
            }
            catch { }
        }

        public static System.Drawing.Bitmap CaptureScreenRectBitmap(RectPx screenRect)
        {
            if (screenRect.Width < 16 || screenRect.Height < 16) return null;
            System.Drawing.Bitmap bmp = null;
            try
            {
                bmp = new System.Drawing.Bitmap(screenRect.Width, screenRect.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(
                        screenRect.Left,
                        screenRect.Top,
                        0,
                        0,
                        new System.Drawing.Size(screenRect.Width, screenRect.Height),
                        System.Drawing.CopyPixelOperation.SourceCopy);
                }
                return bmp;
            }
            catch
            {
                if (bmp != null) bmp.Dispose();
                return null;
            }
        }

        public static bool SetProcessEcoQoS(uint pid, bool enableEco, bool trimWorkingSet)
        {
            if (pid == 0) return false;
            IntPtr hProc = IntPtr.Zero;
            try
            {
                uint access = PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION;
                if (trimWorkingSet) access |= PROCESS_SET_QUOTA;
                hProc = OpenProcess(access, false, pid);
                if (hProc == IntPtr.Zero) return false;

                PROCESS_POWER_THROTTLING_STATE state = new PROCESS_POWER_THROTTLING_STATE();
                state.Version = PROCESS_POWER_THROTTLING_CURRENT_VERSION;
                state.ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED;
                state.StateMask = enableEco ? PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0;
                try
                {
                    SetProcessInformation(hProc, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf(typeof(PROCESS_POWER_THROTTLING_STATE)));
                }
                catch { }

                try
                {
                    SetPriorityClass(hProc, enableEco ? BELOW_NORMAL_PRIORITY_CLASS : NORMAL_PRIORITY_CLASS);
                }
                catch { }

                if (enableEco && trimWorkingSet)
                {
                    try { EmptyWorkingSet(hProc); } catch { }
                }
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        public static string GetWindowTitleText(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return string.Empty;
            int len = GetWindowTextLength(hwnd);
            if (len <= 0) return string.Empty;
            StringBuilder sb = new StringBuilder(len + 2);
            GetWindowText(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        public static string GetWindowClassText(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return string.Empty;
            StringBuilder sb = new StringBuilder(256);
            GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        public static string GetProcessImagePath(uint pid)
        {
            if (pid == 0) return string.Empty;
            IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero) return string.Empty;
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (QueryFullProcessImageName(hProc, 0, sb, ref size))
                {
                    return sb.ToString();
                }
            }
            catch { }
            finally
            {
                CloseHandle(hProc);
            }
            return string.Empty;
        }

        public static string GetProcessNameByPid(uint pid)
        {
            string path = GetProcessImagePath(pid);
            if (!string.IsNullOrEmpty(path))
            {
                return Path.GetFileNameWithoutExtension(path);
            }
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return p.ProcessName;
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        public static bool GetRawRect(IntPtr hwnd, out RectPx rect)
        {
            RECT r;
            if (GetWindowRect(hwnd, out r))
            {
                rect = new RectPx(r.Left, r.Top, r.Right, r.Bottom);
                return true;
            }
            rect = new RectPx();
            return false;
        }

        public static bool GetVisibleRect(IntPtr hwnd, out RectPx rect)
        {
            RECT dr;
            int hr = DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out dr, Marshal.SizeOf(typeof(RECT)));
            if (hr == 0)
            {
                rect = new RectPx(dr.Left, dr.Top, dr.Right, dr.Bottom);
                return true;
            }
            return GetRawRect(hwnd, out rect);
        }

        public static FrameDelta GetFrameDelta(IntPtr hwnd)
        {
            FrameDelta d = new FrameDelta();
            RectPx raw;
            RectPx vis;
            if (GetRawRect(hwnd, out raw) && GetVisibleRect(hwnd, out vis))
            {
                d.Left = vis.Left - raw.Left;
                d.Top = vis.Top - raw.Top;
                d.Right = raw.Right - vis.Right;
                d.Bottom = raw.Bottom - vis.Bottom;
                // Guard against absurd values during animation or minimized state
                if (d.Left < 0 || d.Left > 30) d.Left = 0;
                if (d.Top < 0 || d.Top > 30) d.Top = 0;
                if (d.Right < 0 || d.Right > 30) d.Right = 0;
                if (d.Bottom < 0 || d.Bottom > 30) d.Bottom = 0;
            }
            return d;
        }

        public static bool SetVisibleRect(IntPtr hwnd, RectPx visTarget, bool activate)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            FrameDelta d = GetFrameDelta(hwnd);
            int x = visTarget.Left - d.Left;
            int y = visTarget.Top - d.Top;
            int cx = visTarget.Width + d.Left + d.Right;
            int cy = visTarget.Height + d.Top + d.Bottom;
            uint flags = SWP_NOZORDER;
            if (!activate) flags |= SWP_NOACTIVATE;
            return SetWindowPos(hwnd, IntPtr.Zero, x, y, cx, cy, flags);
        }

        public static RectPx GetMonitorWorkArea(IntPtr hwnd)
        {
            IntPtr mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (GetMonitorInfo(mon, ref mi))
            {
                return new RectPx(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
            }
            return new RectPx(0, 0, (int)SystemParameters.WorkArea.Width, (int)SystemParameters.WorkArea.Height);
        }

        public static RectPx GetMonitorWorkArea(RectPx rect)
        {
            RECT r = new RECT();
            r.Left = rect.Left;
            r.Top = rect.Top;
            r.Right = rect.Right;
            r.Bottom = rect.Bottom;
            IntPtr mon = MonitorFromRect(ref r, MONITOR_DEFAULTTONEAREST);
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (GetMonitorInfo(mon, ref mi))
            {
                return new RectPx(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom);
            }
            return new RectPx(0, 0, (int)SystemParameters.WorkArea.Width, (int)SystemParameters.WorkArea.Height);
        }

        public static void ForceForeground(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            IntPtr fg = GetForegroundWindow();
            if (fg == hwnd) return;

            uint dummy;
            uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out dummy) : 0;
            uint targetThread = GetWindowThreadProcessId(hwnd, out dummy);
            uint curThread = GetCurrentThreadId();

            bool attachedFg = false;
            bool attachedTarget = false;
            try
            {
                AllowSetForegroundWindow(-1);
                if (fgThread != 0 && fgThread != curThread)
                    attachedFg = AttachThreadInput(curThread, fgThread, true);
                if (targetThread != 0 && targetThread != curThread && targetThread != fgThread)
                    attachedTarget = AttachThreadInput(curThread, targetThread, true);

                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            catch { }
            finally
            {
                if (attachedTarget) AttachThreadInput(curThread, targetThread, false);
                if (attachedFg) AttachThreadInput(curThread, fgThread, false);
            }
        }

        public static bool IsCandidateTopLevelWindow(IntPtr hwnd, bool requireVisible)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            if (requireVisible && !IsWindowVisible(hwnd)) return false;

            long style = GetWindowLongPtrValue(hwnd, GWL_STYLE);
            if ((style & WS_CHILD) != 0) return false;

            long exStyle = GetWindowLongPtrValue(hwnd, GWL_EXSTYLE);
            if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;

            IntPtr owner = GetWindow(hwnd, GW_OWNER);
            if (owner != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0) return false;

            string cls = GetWindowClassText(hwnd);
            if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "Progman" || cls == "WorkerW" || cls == "Windows.UI.Core.CoreWindow")
                return false;

            string title = GetWindowTitleText(hwnd);
            if (string.IsNullOrEmpty(title)) return false;

            if (!IsIconic(hwnd))
            {
                RectPx r;
                if (!GetRawRect(hwnd, out r)) return false;
                if (r.Width < 200 || r.Height < 150) return false;
            }

            return true;
        }

        public static List<WindowInfo> EnumerateCandidateWindows(bool requireVisible, uint excludePid)
        {
            List<WindowInfo> result = new List<WindowInfo>();
            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                try
                {
                    if (!IsCandidateTopLevelWindow(hwnd, requireVisible)) return true;
                    uint pid;
                    GetWindowThreadProcessId(hwnd, out pid);
                    if (excludePid != 0 && pid == excludePid) return true;

                    WindowInfo info = new WindowInfo();
                    info.Hwnd = hwnd;
                    info.Pid = pid;
                    info.ExecutablePath = GetProcessImagePath(pid);
                    info.ProcessName = !string.IsNullOrEmpty(info.ExecutablePath)
                        ? Path.GetFileNameWithoutExtension(info.ExecutablePath)
                        : GetProcessNameByPid(pid);
                    info.Title = GetWindowTitleText(hwnd);
                    info.ClassName = GetWindowClassText(hwnd);
                    info.IsMinimized = IsIconic(hwnd);
                    info.IsVisible = IsWindowVisible(hwnd);
                    result.Add(info);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        public static List<WindowInfo> EnumerateProcessTopLevelWindows(HashSet<uint> targetPids, IntPtr excludeHostHwnd)
        {
            List<WindowInfo> result = new List<WindowInfo>();
            if (targetPids == null || targetPids.Count == 0) return result;
            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                try
                {
                    if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return true;
                    uint pid;
                    GetWindowThreadProcessId(hwnd, out pid);
                    if (!targetPids.Contains(pid)) return true;

                    long style = GetWindowLongPtrValue(hwnd, GWL_STYLE);
                    if ((style & WS_CHILD) != 0) return true;

                    if (excludeHostHwnd != IntPtr.Zero && GetAncestor(hwnd, GA_ROOT) == excludeHostHwnd)
                        return true;

                    string cls = GetWindowClassText(hwnd);
                    if (cls == "IME" || cls == "MSCTFIME UI" || cls == "GDI+ Hook Window Class" ||
                        cls == "tooltips_class32" || cls == "Auto-Suggest Dropdown" || cls == "Static" ||
                        cls == "WorkerW" || cls == "Progman" || cls == "Shell_TrayWnd" ||
                        cls == "Shell_SecondaryTrayWnd" || cls == "DDEMLEvent" ||
                        cls == "CicMarshalWndClass" || cls == "OleMainThreadWndClass" ||
                        cls == "Windows.UI.Core.CoreWindow")
                        return true;

                    string title = GetWindowTitleText(hwnd);
                    if (!IsIconic(hwnd))
                    {
                        RectPx r;
                        if (!GetRawRect(hwnd, out r)) return true;
                        if (string.IsNullOrEmpty(title) && (r.Width < 120 || r.Height < 80))
                            return true;
                        if (r.Width < 80 || r.Height < 60)
                            return true;
                    }

                    WindowInfo info = new WindowInfo();
                    info.Hwnd = hwnd;
                    info.Pid = pid;
                    info.ExecutablePath = GetProcessImagePath(pid);
                    info.ProcessName = !string.IsNullOrEmpty(info.ExecutablePath)
                        ? Path.GetFileNameWithoutExtension(info.ExecutablePath)
                        : GetProcessNameByPid(pid);
                    info.Title = title ?? string.Empty;
                    info.ClassName = cls ?? string.Empty;
                    info.IsMinimized = IsIconic(hwnd);
                    info.IsVisible = IsWindowVisible(hwnd);
                    result.Add(info);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        public static double GetDpiScaleForWindow(IntPtr hwnd)
        {
            try
            {
                if (hwnd != IntPtr.Zero)
                {
                    uint dpi = GetDpiForWindow(hwnd);
                    if (dpi >= 72 && dpi <= 480) return dpi / 96.0;
                }
            }
            catch { }
            return 1.0;
        }

        public static void TrySetRoundCorners(IntPtr hwnd)
        {
            try
            {
                int pref = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch { }
        }

        public static ImageSource ExtractAppIconSource(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
            try
            {
                IntPtr[] largeIcons = new IntPtr[1];
                uint count = ExtractIconEx(exePath, 0, largeIcons, null, 1);
                if (count > 0 && largeIcons[0] != IntPtr.Zero)
                {
                    try
                    {
                        ImageSource src = Imaging.CreateBitmapSourceFromHIcon(
                            largeIcons[0],
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromWidthAndHeight(64, 64));
                        src.Freeze();
                        return src;
                    }
                    finally
                    {
                        DestroyIcon(largeIcons[0]);
                    }
                }
            }
            catch { }

            try
            {
                using (Icon ic = Icon.ExtractAssociatedIcon(exePath))
                {
                    if (ic != null)
                    {
                        ImageSource src = Imaging.CreateBitmapSourceFromHIcon(
                            ic.Handle,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromWidthAndHeight(64, 64));
                        src.Freeze();
                        return src;
                    }
                }
            }
            catch { }
            return null;
        }

        public static string ResolveShortcutTarget(string lnkPath, out string arguments)
        {
            arguments = string.Empty;
            if (string.IsNullOrEmpty(lnkPath) || !File.Exists(lnkPath)) return string.Empty;
            if (!string.Equals(Path.GetExtension(lnkPath), ".lnk", StringComparison.OrdinalIgnoreCase))
                return lnkPath;
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return lnkPath;
                object shell = Activator.CreateInstance(t);
                object shortcut = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                if (shortcut != null)
                {
                    object target = shortcut.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcut, null);
                    object args = shortcut.GetType().InvokeMember("Arguments", System.Reflection.BindingFlags.GetProperty, null, shortcut, null);
                    if (args != null) arguments = args.ToString();
                    if (target != null && !string.IsNullOrEmpty(target.ToString()))
                        return target.ToString();
                }
            }
            catch { }
            return lnkPath;
        }

        public static string FindBestIconPath(string launchPath)
        {
            if (string.IsNullOrEmpty(launchPath)) return string.Empty;
            if (File.Exists(launchPath)) return launchPath;
            return string.Empty;
        }
    }

    [ComImport]
    [Guid("56FDF342-FD6D-11d0-958A-006097C9A090")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ITaskbarList
    {
        [PreserveSig]
        int HrInit();
        [PreserveSig]
        int AddTab(IntPtr hwnd);
        [PreserveSig]
        int DeleteTab(IntPtr hwnd);
        [PreserveSig]
        int ActivateTab(IntPtr hwnd);
        [PreserveSig]
        int SetActiveAlt(IntPtr hwnd);
    }

    [ComImport]
    [Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
    internal class TaskbarListCom
    {
    }

    public static class TaskbarHelper
    {
        private static ITaskbarList _instance;
        private static bool _initFailed;

        private static ITaskbarList GetInstance()
        {
            if (_initFailed) return null;
            if (_instance != null) return _instance;
            try
            {
                ITaskbarList list = (ITaskbarList)new TaskbarListCom();
                int hr = list.HrInit();
                if (hr >= 0)
                {
                    _instance = list;
                    return _instance;
                }
            }
            catch (Exception ex)
            {
                Logger.Error("ITaskbarList init failed", ex);
            }
            _initFailed = true;
            return null;
        }

        public static void HideFromTaskbar(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return;
            try
            {
                ITaskbarList list = GetInstance();
                if (list != null) list.DeleteTab(hwnd);
            }
            catch (Exception ex)
            {
                Logger.Error("HideFromTaskbar failed", ex);
            }
        }

        public static void RestoreToTaskbar(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return;
            try
            {
                ITaskbarList list = GetInstance();
                if (list != null) list.AddTab(hwnd);
            }
            catch (Exception ex)
            {
                Logger.Error("RestoreToTaskbar failed", ex);
            }
        }
    }

    public class ShellTrayIcon : IDisposable
    {
        public const uint TRAY_UID = 1;
        public const uint WM_TRAY_CALLBACK = 0x8000 + 21; // WM_APP + 21

        private IntPtr _hwnd;
        private IntPtr _hIcon;
        private bool _added;
        private bool _isV4;
        private string _lastTip = "引力核";

        public bool IsV4
        {
            get { return _isV4; }
        }

        public bool Add(IntPtr hwnd, string exePath, string tip)
        {
            _hwnd = hwnd;
            _lastTip = TruncateTip(tip);
            LoadIconHandle(exePath);
            return RegisterInternal();
        }

        private void LoadIconHandle(string exePath)
        {
            ReleaseIconHandle();
            try
            {
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    IntPtr[] smallIcons = new IntPtr[1];
                    uint cnt = NativeMethods.ExtractIconEx(exePath, 0, null, smallIcons, 1);
                    if (cnt > 0 && smallIcons[0] != IntPtr.Zero)
                    {
                        _hIcon = smallIcons[0];
                        return;
                    }
                }
            }
            catch { }
            try
            {
                _hIcon = SystemIcons.Application.Handle;
            }
            catch { }
        }

        private void ReleaseIconHandle()
        {
            if (_hIcon != IntPtr.Zero)
            {
                try
                {
                    if (_hIcon != SystemIcons.Application.Handle)
                        NativeMethods.DestroyIcon(_hIcon);
                }
                catch { }
                _hIcon = IntPtr.Zero;
            }
        }

        private bool RegisterInternal()
        {
            if (_hwnd == IntPtr.Zero) return false;
            NativeMethods.NOTIFYICONDATAW data = new NativeMethods.NOTIFYICONDATAW();
            data.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.NOTIFYICONDATAW));
            data.hWnd = _hwnd;
            data.uID = TRAY_UID;
            data.uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP | NativeMethods.NIF_SHOWTIP;
            data.uCallbackMessage = WM_TRAY_CALLBACK;
            data.hIcon = _hIcon;
            data.szTip = _lastTip;

            _added = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_ADD, ref data);
            if (!_added)
            {
                Logger.Error("Shell_NotifyIconW NIM_ADD failed (lastErr=" + Marshal.GetLastWin32Error() + ", hIcon=" + _hIcon + ")", null);
                return false;
            }

            NativeMethods.NOTIFYICONDATAW ver = new NativeMethods.NOTIFYICONDATAW();
            ver.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.NOTIFYICONDATAW));
            ver.hWnd = _hwnd;
            ver.uID = TRAY_UID;
            ver.uVersion = NativeMethods.NOTIFYICON_VERSION_4;
            _isV4 = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_SETVERSION, ref ver);
            Logger.Info("ShellTrayIcon added: hwnd=" + _hwnd + " isV4=" + _isV4 + " hIcon=" + _hIcon);

            if (_isV4)
            {
                UpdateTip(_lastTip, true);
            }
            return true;
        }

        public void Recreate()
        {
            if (_hwnd == IntPtr.Zero) return;
            _added = false;
            _isV4 = false;
            RegisterInternal();
        }

        public void UpdateTip(string tip, bool suppressNativeTip)
        {
            _lastTip = TruncateTip(tip);
            if (!_added || _hwnd == IntPtr.Zero) return;
            NativeMethods.NOTIFYICONDATAW data = new NativeMethods.NOTIFYICONDATAW();
            data.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.NOTIFYICONDATAW));
            data.hWnd = _hwnd;
            data.uID = TRAY_UID;
            data.uFlags = NativeMethods.NIF_TIP;
            if (!suppressNativeTip) data.uFlags |= NativeMethods.NIF_SHOWTIP;
            data.szTip = _lastTip;
            NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
        }

        public bool TryGetIconRect(out RectPx rect)
        {
            rect = new RectPx();
            if (!_added || _hwnd == IntPtr.Zero) return false;
            try
            {
                NativeMethods.NOTIFYICONIDENTIFIER id = new NativeMethods.NOTIFYICONIDENTIFIER();
                id.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.NOTIFYICONIDENTIFIER));
                id.hWnd = _hwnd;
                id.uID = TRAY_UID;
                NativeMethods.RECT r;
                int hr = NativeMethods.Shell_NotifyIconGetRect(ref id, out r);
                if (hr == 0 && r.Right > r.Left && r.Bottom > r.Top)
                {
                    rect = new RectPx(r.Left, r.Top, r.Right, r.Bottom);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static string TruncateTip(string s)
        {
            if (string.IsNullOrEmpty(s)) return "引力核";
            if (s.Length <= 120) return s;
            return s.Substring(0, 119) + "…";
        }

        public void Dispose()
        {
            if (_added && _hwnd != IntPtr.Zero)
            {
                try
                {
                    NativeMethods.NOTIFYICONDATAW data = new NativeMethods.NOTIFYICONDATAW();
                    data.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.NOTIFYICONDATAW));
                    data.hWnd = _hwnd;
                    data.uID = TRAY_UID;
                    NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_DELETE, ref data);
                }
                catch { }
                _added = false;
            }
            ReleaseIconHandle();
        }
    }

    public static class TrayConsolidator
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct TBBUTTON64
        {
            public int iBitmap;
            public int idCommand;
            public byte fsState;
            public byte fsStyle;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
            public byte[] bReserved;
            public IntPtr dwData;
            public IntPtr iString;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TRAYDATA
        {
            public IntPtr hwnd;
            public uint uID;
            public uint uCallbackMessage;
        }

        private static List<IntPtr> GetTrayToolbars()
        {
            List<IntPtr> bars = new List<IntPtr>();
            IntPtr ov = NativeMethods.FindWindow("NotifyIconOverflowWindow", null);
            if (ov != IntPtr.Zero)
            {
                IntPtr ovTb = NativeMethods.FindWindowEx(ov, IntPtr.Zero, "ToolbarWindow32", IntPtr.Zero);
                if (ovTb != IntPtr.Zero) bars.Add(ovTb);
            }

            IntPtr tray = NativeMethods.FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero)
            {
                IntPtr notify = NativeMethods.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", IntPtr.Zero);
                if (notify != IntPtr.Zero)
                {
                    IntPtr pager = NativeMethods.FindWindowEx(notify, IntPtr.Zero, "SysPager", IntPtr.Zero);
                    if (pager != IntPtr.Zero)
                    {
                        IntPtr mainTb = NativeMethods.FindWindowEx(pager, IntPtr.Zero, "ToolbarWindow32", IntPtr.Zero);
                        if (mainTb != IntPtr.Zero) bars.Add(mainTb);
                    }
                }
            }
            return bars;
        }

        private static bool MatchesApp(string ownerProcName, string ownerExePath, AppItemConfig app)
        {
            if (app == null || !app.Enabled || app.IsWebView) return false;
            string targetProc = app.ProcessName ?? string.Empty;
            if (!string.IsNullOrEmpty(targetProc))
            {
                if (string.Equals(ownerProcName, targetProc, StringComparison.OrdinalIgnoreCase))
                    return true;
                // Handle launcher helpers such as GeminiAppLauncher for Gemini
                if (!string.IsNullOrEmpty(ownerProcName) &&
                    ownerProcName.StartsWith(targetProc, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            if (!string.IsNullOrEmpty(ownerExePath) && !string.IsNullOrEmpty(app.LaunchPath))
            {
                try
                {
                    string appDir = Path.GetDirectoryName(Path.GetFullPath(app.LaunchPath));
                    if (!string.IsNullOrEmpty(appDir))
                    {
                        string ownerFull = Path.GetFullPath(ownerExePath);
                        if (!appDir.EndsWith("\\")) appDir += "\\";
                        if (ownerFull.StartsWith(appDir, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
                catch { }
            }
            return false;
        }

        public static void HideMatchingTrayIcons(List<AppItemConfig> apps, uint selfPid, IntPtr selfHwnd)
        {
            if (apps == null || apps.Count == 0) return;
            List<IntPtr> bars = GetTrayToolbars();
            for (int b = 0; b < bars.Count; b++)
            {
                ScanAndHideToolbar(bars[b], apps, selfPid, selfHwnd);
            }
        }

        private static int _win11ToolbarFailCount;
        private static bool _win11ToolbarDisabled;

        public static void ResetToolbarCircuitBreaker()
        {
            _win11ToolbarFailCount = 0;
            _win11ToolbarDisabled = false;
        }

        private static void ScanAndHideToolbar(IntPtr tb, List<AppItemConfig> apps, uint selfPid, IntPtr selfHwnd)
        {
            if (_win11ToolbarDisabled) return;
            if (tb == IntPtr.Zero || !NativeMethods.IsWindow(tb)) return;

            int count = 0;
            try
            {
                count = NativeMethods.SendMessage(tb, NativeMethods.TB_BUTTONCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            }
            catch
            {
                RecordToolbarFailure("TB_BUTTONCOUNT exception");
                return;
            }
            if (count <= 0) return;

            uint exPid = 0;
            NativeMethods.GetWindowThreadProcessId(tb, out exPid);
            if (exPid == 0) return;

            IntPtr hProc = NativeMethods.OpenProcess(0x0010 | 0x0008 | 0x0020, false, exPid);
            if (hProc == IntPtr.Zero)
            {
                RecordToolbarFailure("OpenProcess failed on explorer toolbar");
                return;
            }

            int szBtn = Marshal.SizeOf(typeof(TBBUTTON64));
            int szTd = Marshal.SizeOf(typeof(TRAYDATA));
            IntPtr remoteBuf = NativeMethods.VirtualAllocEx(hProc, IntPtr.Zero, (uint)szBtn, 0x1000 | 0x2000, 0x04);
            if (remoteBuf == IntPtr.Zero)
            {
                NativeMethods.CloseHandle(hProc);
                RecordToolbarFailure("VirtualAllocEx failed on explorer toolbar");
                return;
            }

            IntPtr localBtn = Marshal.AllocHGlobal(szBtn);
            IntPtr localTd = Marshal.AllocHGlobal(szTd);
            int readFailInPass = 0;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    NativeMethods.SendMessage(tb, NativeMethods.TB_GETBUTTON, new IntPtr(i), remoteBuf);
                    IntPtr bytesRead;
                    if (!NativeMethods.ReadProcessMemory(hProc, remoteBuf, localBtn, (uint)szBtn, out bytesRead))
                    {
                        readFailInPass++;
                        continue;
                    }

                    TBBUTTON64 btn = (TBBUTTON64)Marshal.PtrToStructure(localBtn, typeof(TBBUTTON64));
                    if (btn.dwData == IntPtr.Zero) continue;
                    if (!NativeMethods.ReadProcessMemory(hProc, btn.dwData, localTd, (uint)szTd, out bytesRead))
                    {
                        readFailInPass++;
                        continue;
                    }

                    TRAYDATA td = (TRAYDATA)Marshal.PtrToStructure(localTd, typeof(TRAYDATA));
                    if (td.hwnd == IntPtr.Zero || td.hwnd == selfHwnd) continue;

                    uint ownerPid;
                    NativeMethods.GetWindowThreadProcessId(td.hwnd, out ownerPid);
                    if (ownerPid == 0 || ownerPid == selfPid) continue;

                    string ownerPath = NativeMethods.GetProcessImagePath(ownerPid);
                    string ownerProc = !string.IsNullOrEmpty(ownerPath)
                        ? Path.GetFileNameWithoutExtension(ownerPath)
                        : NativeMethods.GetProcessNameByPid(ownerPid);

                    for (int a = 0; a < apps.Count; a++)
                    {
                        if (MatchesApp(ownerProc, ownerPath, apps[a]))
                        {
                            HideSingleTrayButton(tb, btn.idCommand, td.hwnd, td.uID, td.uCallbackMessage, ownerProc, apps[a].Id);
                            break;
                        }
                    }
                }
                if (count > 0 && readFailInPass >= count)
                {
                    RecordToolbarFailure("Win11 taskbar toolbar read returned 0 valid items");
                }
                else
                {
                    _win11ToolbarFailCount = 0;
                }
            }
            catch (Exception ex)
            {
                RecordToolbarFailure(ex.Message);
            }
            finally
            {
                Marshal.FreeHGlobal(localTd);
                Marshal.FreeHGlobal(localBtn);
                NativeMethods.VirtualFreeEx(hProc, remoteBuf, 0, 0x8000);
                NativeMethods.CloseHandle(hProc);
            }
        }

        private static void RecordToolbarFailure(string reason)
        {
            _win11ToolbarFailCount++;
            if (_win11ToolbarFailCount == 1)
            {
                Logger.Info("TrayConsolidator toolbar scan skipped (Win11/policy compatibility): " + reason);
            }
            if (_win11ToolbarFailCount >= 3)
            {
                _win11ToolbarDisabled = true;
                Logger.Info("TrayConsolidator circuit breaker tripped after " + _win11ToolbarFailCount + " failures; silencing further ToolbarWindow32 scans.");
            }
        }

        private static void HideSingleTrayButton(IntPtr tb, int idCmd, IntPtr ownerHwnd, uint uid, uint callbackMsg, string procName, string appId)
        {
            int alreadyHidden = NativeMethods.SendMessage(tb, NativeMethods.TB_ISBUTTONHIDDEN, new IntPtr(idCmd), IntPtr.Zero).ToInt32();
            if (alreadyHidden != 0) return;

            bool usedShell = false;
            try
            {
                NativeMethods.NOTIFYICONDATAW data = new NativeMethods.NOTIFYICONDATAW();
                data.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.NOTIFYICONDATAW));
                data.hWnd = ownerHwnd;
                data.uID = uid;
                data.uFlags = NativeMethods.NIF_STATE;
                data.dwState = NativeMethods.NIS_HIDDEN;
                data.dwStateMask = NativeMethods.NIS_HIDDEN;
                usedShell = NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
            }
            catch { }

            if (!usedShell)
            {
                NativeMethods.SendMessage(tb, NativeMethods.TB_HIDEBUTTON, new IntPtr(idCmd), new IntPtr(1));
            }
            else
            {
                // Double check toolbar state
                int nowHidden = NativeMethods.SendMessage(tb, NativeMethods.TB_ISBUTTONHIDDEN, new IntPtr(idCmd), IntPtr.Zero).ToInt32();
                if (nowHidden == 0)
                {
                    NativeMethods.SendMessage(tb, NativeMethods.TB_HIDEBUTTON, new IntPtr(idCmd), new IntPtr(1));
                    usedShell = false;
                }
            }

            HiddenStateStore.AddHiddenTray(tb, idCmd, ownerHwnd, uid, callbackMsg, usedShell, procName, appId);
            Logger.Info(string.Format("Consolidated tray icon: {0} hwnd={1} uID={2} cb=0x{3:X} shellApi={4}", procName, ownerHwnd, uid, callbackMsg, usedShell));
        }

        public static bool TryFindTrayTargetForApp(string appId, AppItemConfig appCfg, uint selfPid, IntPtr selfHwnd, out IntPtr ownerHwnd, out uint uid, out uint callbackMsg)
        {
            ownerHwnd = IntPtr.Zero;
            uid = 0;
            callbackMsg = 0;

            if (appCfg == null || appCfg.IsWebView) return false;

            // 1. Check consolidated hidden tray entries first
            List<HiddenTrayEntry> saved = HiddenStateStore.GetHiddenTraysByAppId(appId);
            for (int i = 0; i < saved.Count; i++)
            {
                HiddenTrayEntry e = saved[i];
                IntPtr h = new IntPtr(e.OwnerHwndValue);
                if (e.OwnerHwndValue != 0 && e.CallbackMessage != 0 && NativeMethods.IsWindow(h))
                {
                    ownerHwnd = h;
                    uid = e.Uid;
                    callbackMsg = e.CallbackMessage;
                    return true;
                }
            }

            // 2. Fallback read-only scan of live tray toolbars
            List<IntPtr> bars = GetTrayToolbars();
            for (int b = 0; b < bars.Count; b++)
            {
                IntPtr tb = bars[b];
                int count = NativeMethods.SendMessage(tb, NativeMethods.TB_BUTTONCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
                if (count <= 0) continue;

                uint exPid;
                NativeMethods.GetWindowThreadProcessId(tb, out exPid);
                if (exPid == 0) continue;

                IntPtr hProc = NativeMethods.OpenProcess(0x0010 | 0x0008 | 0x0020, false, exPid);
                if (hProc == IntPtr.Zero) continue;

                int szBtn = Marshal.SizeOf(typeof(TBBUTTON64));
                int szTd = Marshal.SizeOf(typeof(TRAYDATA));
                IntPtr remoteBuf = NativeMethods.VirtualAllocEx(hProc, IntPtr.Zero, (uint)szBtn, 0x1000 | 0x2000, 0x04);
                if (remoteBuf == IntPtr.Zero)
                {
                    NativeMethods.CloseHandle(hProc);
                    continue;
                }

                IntPtr localBtn = Marshal.AllocHGlobal(szBtn);
                IntPtr localTd = Marshal.AllocHGlobal(szTd);
                try
                {
                    for (int i = 0; i < count; i++)
                    {
                        NativeMethods.SendMessage(tb, NativeMethods.TB_GETBUTTON, new IntPtr(i), remoteBuf);
                        IntPtr bytesRead;
                        if (!NativeMethods.ReadProcessMemory(hProc, remoteBuf, localBtn, (uint)szBtn, out bytesRead))
                            continue;

                        TBBUTTON64 btn = (TBBUTTON64)Marshal.PtrToStructure(localBtn, typeof(TBBUTTON64));
                        if (btn.dwData == IntPtr.Zero) continue;
                        if (!NativeMethods.ReadProcessMemory(hProc, btn.dwData, localTd, (uint)szTd, out bytesRead))
                            continue;

                        TRAYDATA td = (TRAYDATA)Marshal.PtrToStructure(localTd, typeof(TRAYDATA));
                        if (td.hwnd == IntPtr.Zero || td.hwnd == selfHwnd || td.uCallbackMessage == 0) continue;
                        if (!NativeMethods.IsWindow(td.hwnd)) continue;

                        uint ownerPid;
                        NativeMethods.GetWindowThreadProcessId(td.hwnd, out ownerPid);
                        if (ownerPid == 0 || ownerPid == selfPid) continue;

                        string ownerPath = NativeMethods.GetProcessImagePath(ownerPid);
                        string ownerProc = !string.IsNullOrEmpty(ownerPath)
                            ? Path.GetFileNameWithoutExtension(ownerPath)
                            : NativeMethods.GetProcessNameByPid(ownerPid);

                        if (MatchesApp(ownerProc, ownerPath, appCfg))
                        {
                            ownerHwnd = td.hwnd;
                            uid = td.uID;
                            callbackMsg = td.uCallbackMessage;
                            return true;
                        }
                    }
                }
                catch { }
                finally
                {
                    Marshal.FreeHGlobal(localTd);
                    Marshal.FreeHGlobal(localBtn);
                    NativeMethods.VirtualFreeEx(hProc, remoteBuf, 0, 0x8000);
                    NativeMethods.CloseHandle(hProc);
                }
            }

            return false;
        }

        public static bool HasLiveTrayIconForApp(string appId, AppItemConfig appCfg, uint selfPid, IntPtr selfHwnd)
        {
            IntPtr h;
            uint u;
            uint cb;
            return TryFindTrayTargetForApp(appId, appCfg, selfPid, selfHwnd, out h, out u, out cb);
        }

        public static bool TriggerNativeTrayContextMenu(string appId, AppItemConfig appCfg, uint selfPid, IntPtr selfHwnd, NativeMethods.POINT screenPt)
        {
            IntPtr ownerHwnd;
            uint uid;
            uint callbackMsg;
            if (!TryFindTrayTargetForApp(appId, appCfg, selfPid, selfHwnd, out ownerHwnd, out uid, out callbackMsg))
                return false;
            if (ownerHwnd == IntPtr.Zero || !NativeMethods.IsWindow(ownerHwnd) || callbackMsg == 0)
                return false;

            uint ownerPid;
            uint ownerTid = NativeMethods.GetWindowThreadProcessId(ownerHwnd, out ownerPid);

            try
            {
                NativeMethods.AllowSetForegroundWindow(ownerPid != 0 ? (int)ownerPid : -1);
                NativeMethods.SetForegroundWindow(ownerHwnd);
            }
            catch { }

            // Standard NOTIFYICON v3 right-click sequence
            NativeMethods.PostMessage(ownerHwnd, callbackMsg, new IntPtr((int)uid), new IntPtr(NativeMethods.WM_RBUTTONDOWN));
            NativeMethods.PostMessage(ownerHwnd, callbackMsg, new IntPtr((int)uid), new IntPtr(NativeMethods.WM_RBUTTONUP));

            // Non-blocking fallback for NOTIFYICON_VERSION_4 targets if no menu opened
            IntPtr capOwner = ownerHwnd;
            uint capUid = uid;
            uint capCb = callbackMsg;
            uint capPid = ownerPid;
            uint capTid = ownerTid;
            NativeMethods.POINT capPt = screenPt;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    System.Threading.Thread.Sleep(90);
                    if (!NativeMethods.IsWindow(capOwner)) return;

                    NativeMethods.GUITHREADINFO gti = new NativeMethods.GUITHREADINFO();
                    gti.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.GUITHREADINFO));
                    bool menuOpen = capTid != 0 && NativeMethods.GetGUIThreadInfo(capTid, ref gti) && gti.hwndMenuOwner != IntPtr.Zero;
                    if (menuOpen) return;

                    IntPtr fg = NativeMethods.GetForegroundWindow();
                    if (fg != IntPtr.Zero && capPid != 0)
                    {
                        uint fgPid;
                        NativeMethods.GetWindowThreadProcessId(fg, out fgPid);
                        if (fgPid == capPid)
                        {
                            string cls = NativeMethods.GetWindowClassText(fg);
                            if (cls == "#32768" || fg != capOwner) return;
                        }
                    }

                    IntPtr wpV4 = NativeMethods.PackLParam(capPt.X, capPt.Y);
                    NativeMethods.PostMessage(capOwner, capCb, wpV4, NativeMethods.PackLParam((int)NativeMethods.WM_RBUTTONUP, (int)capUid));
                    NativeMethods.PostMessage(capOwner, capCb, wpV4, NativeMethods.PackLParam((int)NativeMethods.WM_CONTEXTMENU, (int)capUid));
                }
                catch { }
            });

            Logger.Info(string.Format("Forwarded native tray menu request: appId={0} hwnd={1} uID={2} cb=0x{3:X}", appId, ownerHwnd, uid, callbackMsg));
            return true;
        }

        public static bool TriggerNativeTrayActivate(string appId, AppItemConfig appCfg, uint selfPid, IntPtr selfHwnd)
        {
            IntPtr ownerHwnd;
            uint uid;
            uint callbackMsg;
            if (!TryFindTrayTargetForApp(appId, appCfg, selfPid, selfHwnd, out ownerHwnd, out uid, out callbackMsg))
                return false;
            if (ownerHwnd == IntPtr.Zero || !NativeMethods.IsWindow(ownerHwnd) || callbackMsg == 0)
                return false;

            uint ownerPid;
            NativeMethods.GetWindowThreadProcessId(ownerHwnd, out ownerPid);
            try
            {
                NativeMethods.AllowSetForegroundWindow(ownerPid != 0 ? (int)ownerPid : -1);
                NativeMethods.SetForegroundWindow(ownerHwnd);
            }
            catch { }

            NativeMethods.PostMessage(ownerHwnd, callbackMsg, new IntPtr((int)uid), new IntPtr(NativeMethods.WM_LBUTTONDOWN));
            NativeMethods.PostMessage(ownerHwnd, callbackMsg, new IntPtr((int)uid), new IntPtr(NativeMethods.WM_LBUTTONUP));
            NativeMethods.PostMessage(ownerHwnd, callbackMsg, new IntPtr((int)uid), new IntPtr(NativeMethods.WM_LBUTTONDBLCLK));
            NativeMethods.PostMessage(ownerHwnd, callbackMsg, new IntPtr((int)uid), new IntPtr((int)NativeMethods.NIN_SELECT));
            Logger.Info(string.Format("Sent native tray activate request: appId={0} hwnd={1} uID={2} cb=0x{3:X}", appId, ownerHwnd, uid, callbackMsg));
            return true;
        }

        public static void RestoreEntry(HiddenTrayEntry e)
        {
            if (e == null) return;
            try
            {
                IntPtr ownerHwnd = new IntPtr(e.OwnerHwndValue);
                if (e.UsedShellApi && ownerHwnd != IntPtr.Zero && NativeMethods.IsWindow(ownerHwnd))
                {
                    NativeMethods.NOTIFYICONDATAW data = new NativeMethods.NOTIFYICONDATAW();
                    data.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.NOTIFYICONDATAW));
                    data.hWnd = ownerHwnd;
                    data.uID = e.Uid;
                    data.uFlags = NativeMethods.NIF_STATE;
                    data.dwState = 0;
                    data.dwStateMask = NativeMethods.NIS_HIDDEN;
                    NativeMethods.Shell_NotifyIconW(NativeMethods.NIM_MODIFY, ref data);
                }

                IntPtr tb = new IntPtr(e.TbHwndValue);
                if (tb != IntPtr.Zero && NativeMethods.IsWindow(tb))
                {
                    NativeMethods.SendMessage(tb, NativeMethods.TB_HIDEBUTTON, new IntPtr(e.IdCommand), IntPtr.Zero);
                }
            }
            catch { }
        }

        public static void RestoreByAppId(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return;
            List<HiddenTrayEntry> removed = HiddenStateStore.PopHiddenTraysByAppId(appId);
            for (int i = 0; i < removed.Count; i++)
            {
                RestoreEntry(removed[i]);
            }
        }

        public static void RestoreAll()
        {
            List<HiddenTrayEntry> all = HiddenStateStore.PopAllHiddenTrays();
            for (int i = 0; i < all.Count; i++)
            {
                RestoreEntry(all[i]);
            }
        }
    }

    public static class TaskbarThumbnailHelper
    {
        public static void EnableCustomThumbnail(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int val = 1;
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_FORCE_ICONIC_REPRESENTATION, ref val, sizeof(int));
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_HAS_ICONIC_BITMAP, ref val, sizeof(int));
                Logger.Info("Enabled DWM custom iconic thumbnail for hwnd=" + hwnd);
            }
            catch (Exception ex)
            {
                Logger.Error("EnableCustomThumbnail failed", ex);
            }
        }

        public static void InvalidateThumbnail(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return;
            try
            {
                NativeMethods.DwmInvalidateIconicBitmaps(hwnd);
            }
            catch { }
        }

        public static Bitmap CaptureVisibleWindowBitmap(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return null;
            if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd)) return null;

            RectPx raw;
            if (!NativeMethods.GetRawRect(hwnd, out raw) || raw.Width < 120 || raw.Height < 120) return null;

            Bitmap fullBmp = null;
            try
            {
                fullBmp = new Bitmap(raw.Width, raw.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                bool ok;
                using (Graphics g = Graphics.FromImage(fullBmp))
                {
                    g.Clear(System.Drawing.Color.FromArgb(255, 24, 26, 32));
                    IntPtr hdc = g.GetHdc();
                    try
                    {
                        ok = NativeMethods.PrintWindow(hwnd, hdc, NativeMethods.PW_RENDERFULLCONTENT);
                    }
                    finally
                    {
                        g.ReleaseHdc(hdc);
                    }
                }
                if (!ok)
                {
                    fullBmp.Dispose();
                    return null;
                }

                FrameDelta d = NativeMethods.GetFrameDelta(hwnd);
                int cw = Math.Max(1, raw.Width - d.Left - d.Right);
                int ch = Math.Max(1, raw.Height - d.Top - d.Bottom);
                if (d.Left == 0 && d.Top == 0 && d.Right == 0 && d.Bottom == 0)
                {
                    return fullBmp;
                }

                Rectangle crop = new Rectangle(d.Left, d.Top, cw, ch);
                Bitmap cropped = new Bitmap(cw, ch, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(cropped))
                {
                    g.DrawImage(fullBmp, new Rectangle(0, 0, cw, ch), crop, GraphicsUnit.Pixel);
                }
                fullBmp.Dispose();
                return cropped;
            }
            catch
            {
                if (fullBmp != null) fullBmp.Dispose();
                return null;
            }
        }

        public static Bitmap ComposeSplitBitmap(Bitmap first, Bitmap second, bool vertical)
        {
            if (first == null && second == null) return null;
            if (first == null) return new Bitmap(second);
            if (second == null) return new Bitmap(first);

            int gap = 6;
            int w;
            int h;
            if (vertical)
            {
                w = Math.Max(first.Width, second.Width);
                h = first.Height + gap + second.Height;
            }
            else
            {
                w = first.Width + gap + second.Width;
                h = Math.Max(first.Height, second.Height);
            }

            Bitmap canvas = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(System.Drawing.Color.FromArgb(255, 20, 22, 26));
                if (vertical)
                {
                    g.DrawImage(first, 0, 0, w, first.Height);
                    g.DrawImage(second, 0, first.Height + gap, w, second.Height);
                }
                else
                {
                    g.DrawImage(first, 0, 0, first.Width, h);
                    g.DrawImage(second, first.Width + gap, 0, second.Width, h);
                }
            }
            return canvas;
        }

        public static IntPtr CreateOpaqueDib32(Bitmap src, int maxW, int maxH)
        {
            if (src == null || maxW <= 0 || maxH <= 0) return IntPtr.Zero;

            double scaleX = (double)maxW / src.Width;
            double scaleY = (double)maxH / src.Height;
            double scale = Math.Min(scaleX, scaleY);
            if (scale > 1.0) scale = 1.0;

            int dstW = Math.Max(1, (int)Math.Round(src.Width * scale));
            int dstH = Math.Max(1, (int)Math.Round(src.Height * scale));

            using (Bitmap scaled = new Bitmap(dstW, dstH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.Clear(System.Drawing.Color.FromArgb(255, 24, 26, 32));
                    g.DrawImage(src, 0, 0, dstW, dstH);
                }

                NativeMethods.BITMAPINFO bmi = new NativeMethods.BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = dstW;
                bmi.bmiHeader.biHeight = -dstH;
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0;

                IntPtr bits;
                IntPtr hDib = NativeMethods.CreateDIBSection(IntPtr.Zero, ref bmi, 0, out bits, IntPtr.Zero, 0);
                if (hDib == IntPtr.Zero || bits == IntPtr.Zero) return IntPtr.Zero;

                System.Drawing.Imaging.BitmapData bd = scaled.LockBits(
                    new Rectangle(0, 0, dstW, dstH),
                    System.Drawing.Imaging.ImageLockMode.ReadOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    int rowBytes = dstW * 4;
                    int totalBytes = rowBytes * dstH;
                    byte[] buffer = new byte[totalBytes];
                    for (int y = 0; y < dstH; y++)
                    {
                        IntPtr srcRow = new IntPtr(bd.Scan0.ToInt64() + y * bd.Stride);
                        Marshal.Copy(srcRow, buffer, y * rowBytes, rowBytes);
                    }
                    for (int i = 3; i < totalBytes; i += 4)
                    {
                        buffer[i] = 0xFF;
                    }
                    Marshal.Copy(buffer, 0, bits, totalBytes);
                }
                finally
                {
                    scaled.UnlockBits(bd);
                }
                return hDib;
            }
        }
    }

    internal static class ProcessCommandLineReader
    {
        public static string ReadCommandLine(uint pid)
        {
            if (pid == 0) return string.Empty;
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -Command \"(Get-CimInstance Win32_Process -Filter 'ProcessId=" + pid + "').CommandLine\"";
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.CreateNoWindow = true;
                psi.WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    if (p == null) return string.Empty;
                    string s = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(1500)) { try { p.Kill(); } catch { } }
                    return (s ?? string.Empty).Trim();
                }
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
