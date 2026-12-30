// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace WindowDockHub
{
    public class HotkeyManager : IDisposable
    {
        public const int ID_BASE = 9200;

        public const string ActToggleWindow = "ToggleWindow";
        public const string ActPrevApp = "PrevApp";
        public const string ActNextApp = "NextApp";
        public const string ActPrevAppAlt = "PrevAppAlt";
        public const string ActNextAppAlt = "NextAppAlt";
        public const string ActToggleSidebar = "ToggleSidebar";
        public const string ActOpenSettings = "OpenSettings";
        public const string ActJumpUnread = "JumpUnread";
        public const string ActToggleFloatingIme = "ToggleFloatingIme";

        private readonly Dictionary<int, string> _idToAction = new Dictionary<int, string>();
        private readonly List<string> _failedBindings = new List<string>();
        private IntPtr _hwnd;

        private IntPtr _mouseHook;
        private IntPtr _keyHook;
        private NativeMethods.LowLevelHookProc _mouseProc;
        private NativeMethods.LowLevelHookProc _keyProc;
        private Func<DockConfig> _getConfig;
        private Func<IntPtr> _getHostHwnd;
        private Func<bool> _shouldAllowLocalRadial;
        private Action<int, int, bool> _onRadialTrigger; // screenX, screenY, isRelease
        private Action _onAltReleased;
        private Action<uint> _onTypingKeyObserved;

        public void SetTypingKeyObserver(Action<uint> observer)
        {
            _onTypingKeyObserved = observer;
        }

        private bool _radialActive;
        private bool _altDown;
        private bool _disposed;

        public List<string> FailedBindings
        {
            get { return new List<string>(_failedBindings); }
        }

        public void RegisterAll(IntPtr hwnd, List<HotkeyBindingConfig> bindings)
        {
            UnregisterAll();
            _hwnd = hwnd;
            _failedBindings.Clear();
            if (hwnd == IntPtr.Zero || bindings == null) return;

            for (int i = 0; i < bindings.Count; i++)
            {
                HotkeyBindingConfig b = bindings[i];
                if (b == null || string.IsNullOrEmpty(b.ActionId) || string.IsNullOrEmpty(b.KeyName)) continue;
                uint mods = ParseModifiers(b.Modifiers);
                uint vk = ParseVirtualKey(b.KeyName);
                if (vk == 0) continue;

                int id = ID_BASE + i;
                bool ok = NativeMethods.RegisterHotKey(hwnd, id, mods, vk);
                if (ok)
                {
                    _idToAction[id] = b.ActionId;
                }
                else
                {
                    _failedBindings.Add(b.DisplayText + " (" + GetActionLabel(b.ActionId) + ")");
                    Logger.Info("RegisterHotKey failed: " + b.ActionId + " -> " + b.DisplayText);
                }
            }
        }

        public void UnregisterAll()
        {
            if (_hwnd != IntPtr.Zero)
            {
                foreach (KeyValuePair<int, string> kv in _idToAction)
                {
                    try { NativeMethods.UnregisterHotKey(_hwnd, kv.Key); } catch { }
                }
            }
            _idToAction.Clear();
        }

        public string ResolveAction(int hotkeyId)
        {
            string act;
            if (_idToAction.TryGetValue(hotkeyId, out act)) return act;
            return null;
        }

        public void InstallHooks(
            Func<DockConfig> getConfig,
            Func<IntPtr> getHostHwnd,
            Func<bool> shouldAllowLocalRadial,
            Action<int, int, bool> onRadialTrigger,
            Action onAltReleased)
        {
            _getConfig = getConfig;
            _getHostHwnd = getHostHwnd;
            _shouldAllowLocalRadial = shouldAllowLocalRadial;
            _onRadialTrigger = onRadialTrigger;
            _onAltReleased = onAltReleased;

            if (_mouseHook == IntPtr.Zero)
            {
                _mouseProc = new NativeMethods.LowLevelHookProc(MouseHookCallback);
                using (Process cur = Process.GetCurrentProcess())
                using (ProcessModule mod = cur.MainModule)
                {
                    IntPtr hMod = NativeMethods.GetModuleHandleW(mod.ModuleName);
                    _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, hMod, 0);
                }
            }
            if (_keyHook == IntPtr.Zero)
            {
                _keyProc = new NativeMethods.LowLevelHookProc(KeyHookCallback);
                using (Process cur = Process.GetCurrentProcess())
                using (ProcessModule mod = cur.MainModule)
                {
                    IntPtr hMod = NativeMethods.GetModuleHandleW(mod.ModuleName);
                    _keyHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _keyProc, hMod, 0);
                }
            }
        }

        public void NotifyRadialClosed()
        {
            _radialActive = false;
        }

        private bool IsAltPressed()
        {
            bool physicalDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0;
            if (!physicalDown)
            {
                // Auto-heal stale _altDown flag if WM_KEYUP was dropped (e.g. UAC / lock screen / focus switch)
                _altDown = false;
                return false;
            }
            return true;
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && !_disposed)
            {
                uint msg = (uint)wParam.ToInt64();
                if (msg == NativeMethods.WM_RBUTTONDOWN)
                {
                    DockConfig cfg = _getConfig != null ? _getConfig() : null;
                    if (cfg != null && cfg.RadialMenuEnabled && IsAltPressed())
                    {
                        NativeMethods.MSLLHOOKSTRUCT ms = (NativeMethods.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.MSLLHOOKSTRUCT));
                        bool allow = cfg.RadialMenuGlobalTrigger;
                        if (!allow && _shouldAllowLocalRadial != null)
                            allow = _shouldAllowLocalRadial();
                        if (!allow && _getHostHwnd != null)
                        {
                            IntPtr host = _getHostHwnd();
                            RectPx hr;
                            if (host != IntPtr.Zero && NativeMethods.IsWindowVisible(host) && !NativeMethods.IsIconic(host) &&
                                NativeMethods.GetRawRect(host, out hr))
                            {
                                if (ms.pt.X >= hr.Left && ms.pt.X <= hr.Right && ms.pt.Y >= hr.Top && ms.pt.Y <= hr.Bottom)
                                    allow = true;
                            }
                        }

                        if (allow && _onRadialTrigger != null)
                        {
                            _radialActive = true;
                            int x = ms.pt.X;
                            int y = ms.pt.Y;
                            _onRadialTrigger(x, y, false);
                            return new IntPtr(1); // Swallow native context menu
                        }
                    }
                }
                else if (msg == NativeMethods.WM_RBUTTONUP && _radialActive)
                {
                    NativeMethods.MSLLHOOKSTRUCT ms = (NativeMethods.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.MSLLHOOKSTRUCT));
                    int x = ms.pt.X;
                    int y = ms.pt.Y;
                    if (_onRadialTrigger != null) _onRadialTrigger(x, y, true);
                    return new IntPtr(1);
                }
            }
            return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private IntPtr KeyHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && !_disposed)
            {
                uint msg = (uint)wParam.ToInt64();
                NativeMethods.KBDLLHOOKSTRUCT kb = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));
                // Never intercept or interfere with Shift / IME composition keys
                if (kb.vkCode == NativeMethods.VK_SHIFT ||
                    kb.vkCode == NativeMethods.VK_LSHIFT ||
                    kb.vkCode == NativeMethods.VK_RSHIFT)
                {
                    return NativeMethods.CallNextHookEx(_keyHook, nCode, wParam, lParam);
                }
                if (kb.vkCode == NativeMethods.VK_PROCESSKEY)
                {
                    if (msg == NativeMethods.WM_KEYDOWN && _onTypingKeyObserved != null)
                    {
                        _onTypingKeyObserved(kb.vkCode);
                    }
                    return NativeMethods.CallNextHookEx(_keyHook, nCode, wParam, lParam);
                }
                if (msg == NativeMethods.WM_KEYDOWN && _onTypingKeyObserved != null && kb.vkCode >= 0x41 && kb.vkCode <= 0x5A)
                {
                    bool ctrlDown = (NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0;
                    bool altDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0;
                    bool winDown = ((NativeMethods.GetAsyncKeyState(0x5B) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0x5C) & 0x8000) != 0);
                    if (!ctrlDown && !altDown && !winDown)
                    {
                        _onTypingKeyObserved(kb.vkCode);
                    }
                }
                bool isAltKey = (kb.vkCode == NativeMethods.VK_LMENU || kb.vkCode == NativeMethods.VK_RMENU || kb.vkCode == NativeMethods.VK_MENU);
                if (isAltKey)
                {
                    if (msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN)
                    {
                        _altDown = true;
                    }
                    else if (msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP)
                    {
                        _altDown = false;
                        Action rel = _onAltReleased;
                        if (rel != null) rel();
                    }
                }
            }
            return NativeMethods.CallNextHookEx(_keyHook, nCode, wParam, lParam);
        }

        public static string GetActionLabel(string actionId)
        {
            if (actionId == ActToggleWindow) return L.T("hk.toggle_window");
            if (actionId == ActPrevApp) return L.T("hk.prev_app");
            if (actionId == ActNextApp) return L.T("hk.next_app");
            if (actionId == ActPrevAppAlt) return L.T("hk.prev_app_alt");
            if (actionId == ActNextAppAlt) return L.T("hk.next_app_alt");
            if (actionId == ActToggleSidebar) return L.T("hk.toggle_sidebar");
            if (actionId == ActOpenSettings) return L.T("hk.open_settings");
            if (actionId == ActJumpUnread) return L.T("hk.jump_unread");
            if (actionId == ActToggleFloatingIme) return L.T("hk.toggle_floating_ime");
            return actionId;
        }

        public static uint ParseModifiers(string modStr)
        {
            uint m = 0x4000; // MOD_NOREPEAT
            if (string.IsNullOrEmpty(modStr)) return m;
            string s = modStr.ToLowerInvariant();
            if (s.IndexOf("alt") >= 0) m |= 0x0001;
            if (s.IndexOf("ctrl") >= 0 || s.IndexOf("control") >= 0) m |= 0x0002;
            if (s.IndexOf("shift") >= 0) m |= 0x0004;
            if (s.IndexOf("win") >= 0) m |= 0x0008;
            return m;
        }

        public static uint ParseVirtualKey(string keyName)
        {
            if (string.IsNullOrEmpty(keyName)) return 0;
            try
            {
                Key k = (Key)Enum.Parse(typeof(Key), keyName, true);
                return (uint)KeyInterop.VirtualKeyFromKey(k);
            }
            catch
            {
                if (keyName.Length == 1)
                {
                    char c = char.ToUpperInvariant(keyName[0]);
                    if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                        return (uint)c;
                }
                return 0;
            }
        }

        public static string FormatModifiers(ModifierKeys mods)
        {
            List<string> parts = new List<string>();
            if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
            if ((mods & ModifierKeys.Windows) != 0) parts.Add("Win");
            return string.Join("+", parts.ToArray());
        }

        public static string FormatKeyDisplay(string keyName)
        {
            if (keyName == "OemComma") return ",";
            if (keyName == "OemPeriod") return ".";
            if (keyName == "Up") return "↑";
            if (keyName == "Down") return "↓";
            if (keyName == "Left") return "←";
            if (keyName == "Right") return "→";
            return keyName;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UnregisterAll();
            if (_mouseHook != IntPtr.Zero)
            {
                try { NativeMethods.UnhookWindowsHookEx(_mouseHook); } catch { }
                _mouseHook = IntPtr.Zero;
            }
            if (_keyHook != IntPtr.Zero)
            {
                try { NativeMethods.UnhookWindowsHookEx(_keyHook); } catch { }
                _keyHook = IntPtr.Zero;
            }
        }
    }
}
