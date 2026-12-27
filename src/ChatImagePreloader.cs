// GravityCore v1.1.7 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Threading;

namespace WindowDockHub
{
    public class ChatImagePreloader
    {
        private readonly Dispatcher _dispatcher;
        private readonly Func<string, ManagedAppState> _getState;
        private readonly Func<string> _getActiveAppId;
        private readonly Action<string, bool> _switchToApp;
        private readonly Action _layoutPanes;

        public ChatImagePreloader(
            Dispatcher dispatcher,
            Func<string, ManagedAppState> getState,
            Func<string> getActiveAppId,
            Action<string, bool> switchToApp,
            Action layoutPanes)
        {
            _dispatcher = dispatcher;
            _getState = getState;
            _getActiveAppId = getActiveAppId;
            _switchToApp = switchToApp;
            _layoutPanes = layoutPanes;
        }

        public async Task RunPreloadAsync(string appId, bool allowScrollPreload)
        {
            if (string.IsNullOrEmpty(appId)) return;

            IntPtr targetHwnd = IntPtr.Zero;
            IntPtr prevFg = IntPtr.Zero;
            string prevActiveAppId = null;
            bool switched = false;

            try
            {
                await _dispatcher.InvokeAsync(delegate()
                {
                    ManagedAppState st = _getState != null ? _getState(appId) : null;
                    if (st == null || st.Pane == null || !st.Pane.IsValid) return;

                    targetHwnd = st.Pane.ChildHwnd;
                    prevFg = NativeMethods.GetForegroundWindow();
                    prevActiveAppId = _getActiveAppId != null ? _getActiveAppId() : null;

                    if (!string.Equals(prevActiveAppId, appId, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_switchToApp != null) _switchToApp(appId, true);
                        switched = true;
                    }
                    else
                    {
                        st.Pane.FocusChild(false);
                    }
                });

                if (targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd)) return;

                await Task.Delay(600);

                if (allowScrollPreload)
                {
                    await Task.Run(delegate()
                    {
                        TryGentleUiaScroll(targetHwnd);
                    });
                }

                // Wait for chat client lazy download + ChatFileWatcher debounce flush
                await Task.Delay(2200);
            }
            catch (Exception ex)
            {
                Logger.Info("ChatImagePreloader skipped cleanly: " + ex.Message);
            }

            await _dispatcher.InvokeAsync(delegate()
            {
                try
                {
                    if (switched && !string.IsNullOrEmpty(prevActiveAppId) && _switchToApp != null)
                    {
                        _switchToApp(prevActiveAppId, true);
                    }
                    else if (_layoutPanes != null)
                    {
                        _layoutPanes();
                    }

                    if (prevFg != IntPtr.Zero && NativeMethods.IsWindow(prevFg))
                    {
                        NativeMethods.SetForegroundWindow(prevFg);
                    }
                }
                catch { }
            });
        }

        private static void TryGentleUiaScroll(IntPtr hwnd)
        {
            try
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                if (root == null) return;

                TreeWalker walker = TreeWalker.ControlViewWalker;
                Stack<KeyValuePair<AutomationElement, int>> stack = new Stack<KeyValuePair<AutomationElement, int>>();
                stack.Push(new KeyValuePair<AutomationElement, int>(root, 0));

                int visited = 0;
                while (stack.Count > 0 && visited < 220)
                {
                    KeyValuePair<AutomationElement, int> item = stack.Pop();
                    AutomationElement el = item.Key;
                    int depth = item.Value;
                    if (el == null) continue;
                    visited++;

                    try
                    {
                        object patObj;
                        if (el.TryGetCurrentPattern(ScrollPattern.Pattern, out patObj))
                        {
                            ScrollPattern sp = patObj as ScrollPattern;
                            if (sp != null && sp.Current.VerticallyScrollable)
                            {
                                // Gently scroll up slightly then back toward latest messages to trigger lazy media fetch
                                sp.ScrollVertical(ScrollAmount.SmallDecrement);
                                Thread.Sleep(350);
                                sp.ScrollVertical(ScrollAmount.LargeIncrement);
                                return;
                            }
                        }

                        if (depth < 8)
                        {
                            AutomationElement child = walker.GetFirstChild(el);
                            List<AutomationElement> children = new List<AutomationElement>();
                            while (child != null && children.Count < 40)
                            {
                                children.Add(child);
                                child = walker.GetNextSibling(child);
                            }
                            for (int i = children.Count - 1; i >= 0; i--)
                            {
                                stack.Push(new KeyValuePair<AutomationElement, int>(children[i], depth + 1));
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
