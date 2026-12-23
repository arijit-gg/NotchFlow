using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace NotchFlow
{
    public static class Program
    {
        private static Mutex _mutex;

        [STAThread]
        public static void Main(string[] args)
        {
            if (args != null && args.Length >= 2 && args[0] == "--watchdog")
            {
                int parentPid;
                if (int.TryParse(args[1], out parentPid))
                    RunWatchdog(parentPid);
                return;
            }

            bool createdNew;
            _mutex = new Mutex(true, "Local\\NotchFlow_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                return;
            }

            StartWatchdog();

            try
            {
                NativeInterop.SetProcessDPIAware();
            }
            catch { }

            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                try { NativeInterop.EnsureTaskbarRestored(true); } catch { }
                LogError(Convert.ToString(e.ExceptionObject));
            };
            AppDomain.CurrentDomain.ProcessExit += delegate
            {
                try { NativeInterop.EnsureTaskbarRestored(true); } catch { }
            };

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                LogError(e.Exception.ToString());
                e.Handled = true;
            };

            AppConfig config = ConfigStore.Load();
            NotchWindow win = new NotchWindow(config);
            win.Show();
            app.Run();

            try { NativeInterop.EnsureTaskbarRestored(true); } catch { }
            try { _mutex.ReleaseMutex(); } catch { }
            _mutex.Dispose();
        }

        private static void StartWatchdog()
        {
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "--watchdog " + pid,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
                };
                System.Diagnostics.Process.Start(psi);
            }
            catch { }
        }

        private static void RunWatchdog(int parentPid)
        {
            try
            {
                var parent = System.Diagnostics.Process.GetProcessById(parentPid);
                parent.WaitForExit();
            }
            catch { }
            // Give Windows a brief moment, then ensure the taskbar is visible (restarting explorer.exe if needed).
            try
            {
                Thread.Sleep(250);
                NativeInterop.EnsureTaskbarRestored(true);
            }
            catch { }
        }

        public static void LogError(string text)
        {
            try
            {
                Directory.CreateDirectory(ConfigStore.DataDir);
                File.AppendAllText(
                    Path.Combine(ConfigStore.DataDir, "error.log"),
                    "[" + DateTime.Now.ToString("o") + "] " + text + Environment.NewLine);
            }
            catch { }
        }
    }
}
