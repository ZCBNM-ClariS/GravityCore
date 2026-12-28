// GravityCore v1.2.5 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;

namespace WindowDockHub
{
    // Lightweight vertical stacker retained for GravityCore's internal collector result/auto-bind cards.
    // All embedded-app tray toast forwarding (AI, browser web/download, chat messages, app errors) was removed in v1.2.5.
    public static class TrayToastManager
    {
        private const int MaxVisibleToasts = 3;
        private const double StackGapDip = 10.0;
        private const double RightMarginDip = 16.0;
        private const double BottomMarginDip = 16.0;

        private static readonly object _lock = new object();
        private static readonly List<Window> _activeToasts = new List<Window>();

        public static void RegisterToastWindow(Window win)
        {
            if (win == null) return;
            Window evicted = null;
            lock (_lock)
            {
                if (!_activeToasts.Contains(win))
                    _activeToasts.Add(win);
                while (_activeToasts.Count > MaxVisibleToasts)
                {
                    evicted = _activeToasts[0];
                    _activeToasts.RemoveAt(0);
                    break;
                }
            }
            if (evicted != null)
            {
                try
                {
                    evicted.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        try { evicted.Close(); } catch { }
                    }));
                }
                catch { }
            }
            RepositionAll(win.Dispatcher);
        }

        public static void UnregisterToastWindow(Window win)
        {
            if (win == null) return;
            bool removed;
            lock (_lock)
            {
                removed = _activeToasts.Remove(win);
            }
            if (removed)
            {
                RepositionAll(win.Dispatcher);
            }
        }

        public static void RepositionAll(Dispatcher fallbackDispatcher)
        {
            List<Window> snapshot;
            lock (_lock)
            {
                for (int i = _activeToasts.Count - 1; i >= 0; i--)
                {
                    if (_activeToasts[i] == null || !_activeToasts[i].IsLoaded)
                        _activeToasts.RemoveAt(i);
                }
                snapshot = new List<Window>(_activeToasts);
            }
            if (snapshot.Count == 0) return;

            Dispatcher disp = fallbackDispatcher ?? snapshot[0].Dispatcher;
            if (disp == null) return;

            Action layout = delegate()
            {
                Rect wa = SystemParameters.WorkArea;
                double cursorBottom = wa.Bottom - BottomMarginDip;
                for (int i = snapshot.Count - 1; i >= 0; i--)
                {
                    Window w = snapshot[i];
                    if (w == null || !w.IsLoaded) continue;
                    double h = w.ActualHeight > 1 ? w.ActualHeight : (w.Height > 1 ? w.Height : 68.0);
                    double width = w.ActualWidth > 1 ? w.ActualWidth : (w.Width > 1 ? w.Width : 316.0);
                    w.Left = wa.Right - width - RightMarginDip;
                    w.Top = Math.Max(wa.Top + 12.0, cursorBottom - h);
                    cursorBottom = w.Top - StackGapDip;
                }
            };

            if (disp.CheckAccess()) layout();
            else disp.BeginInvoke(layout);
        }
    }
}
