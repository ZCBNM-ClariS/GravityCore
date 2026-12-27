// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Threading;
using System.Windows;

namespace WindowDockHub
{
    public static class Program
    {
        private const string MutexName = "Global\\WindowDockHub_SingleInstance_Mutex_v1";
        private static SidebarWindow _mainWindow;

        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            }
            catch { }
            try
            {
                NativeMethods.SetThreadDpiHostingBehavior(NativeMethods.DPI_HOSTING_BEHAVIOR_MIXED);
            }
            catch { }

            bool startMinimized = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(args[i], "/minimized", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(args[i], "-tray", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                        break;
                    }
                }
            }

            uint wakeMsg = NativeMethods.RegisterWindowMessage("WM_WINDOWDOCKHUB_WAKE_V1");
            uint exitMsg = NativeMethods.RegisterWindowMessage("WM_WINDOWDOCKHUB_GRACEFUL_EXIT_V1");
            bool createdNew;
            Mutex mutex = new Mutex(true, MutexName, out createdNew);

            if (!createdNew)
            {
                if (wakeMsg != 0)
                {
                    NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, wakeMsg, IntPtr.Zero, IntPtr.Zero);
                }
                return;
            }

            try
            {
                HiddenStateStore.RecoverOrphanedHiddenWindows();

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    Logger.Error("Unhandled domain exception", e.ExceptionObject as Exception);
                    if (_mainWindow != null) _mainWindow.ForceReleaseOnCrash();
                    HiddenStateStore.RecoverOrphanedHiddenWindows();
                };

                app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                {
                    Logger.Error("Unhandled dispatcher exception", e.Exception);
                    e.Handled = true;
                };

                app.SessionEnding += delegate(object s, SessionEndingCancelEventArgs e)
                {
                    if (_mainWindow != null) _mainWindow.ForceReleaseOnCrash();
                    HiddenStateStore.RecoverOrphanedHiddenWindows();
                };

                _mainWindow = new SidebarWindow(wakeMsg, exitMsg, startMinimized);
                if (startMinimized)
                {
                    _mainWindow.StartSilentInTray();
                    app.Run();
                }
                else
                {
                    app.Run(_mainWindow);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Fatal startup exception", ex);
                HiddenStateStore.RecoverOrphanedHiddenWindows();
                MessageBox.Show("启动引力核失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                try { mutex.ReleaseMutex(); } catch { }
                mutex.Dispose();
            }
        }
    }
}
