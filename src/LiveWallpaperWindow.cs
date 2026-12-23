using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace NotchFlow
{
    public class LiveWallpaperWindow : Window, IDisposable
    {
        private readonly MediaElement _media;
        private readonly AppConfig _config;
        private bool _isAttached;
        private bool _isPausedByFullscreen;
        private bool _isPlaying;
        private bool _disposed;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        private const uint WM_SPAWN_WORKER = 0x052C;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const int WS_CHILD = 0x40000000;
        private const int WS_POPUP = unchecked((int)0x80000000);
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TRANSPARENT = 0x00000020;

        public LiveWallpaperWindow(AppConfig config)
        {
            _config = config;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = false;
            Background = Brushes.Black;
            Topmost = false;
            ShowActivated = false;

            _media = new MediaElement
            {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Manual,
                Stretch = Stretch.UniformToFill,
                IsMuted = _config.LiveWallpaperMuted,
                Volume = Math.Max(0.0, Math.Min(1.0, _config.LiveWallpaperVolume)),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            _media.MediaEnded += delegate
            {
                try
                {
                    _media.Position = TimeSpan.Zero;
                    _media.Play();
                }
                catch { }
            };

            _media.MediaFailed += delegate(object s, ExceptionRoutedEventArgs e)
            {
                try { Program.LogError("LiveWallpaper MediaFailed: " + (e.ErrorException != null ? e.ErrorException.Message : "unknown")); } catch { }
            };

            Content = _media;
            SourceInitialized += OnSourceInitialized;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            AttachToDesktop();
        }

        private void AttachToDesktop()
        {
            if (_isAttached) return;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;

                // Mark as non-activating, click-through tool window
                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);

                IntPtr workerW = FindDesktopWorkerW();
                if (workerW != IntPtr.Zero)
                {
                    int style = GetWindowLong(hwnd, GWL_STYLE);
                    style = (style & ~WS_POPUP) | WS_CHILD;
                    SetWindowLong(hwnd, GWL_STYLE, style);
                    SetParent(hwnd, workerW);
                    _isAttached = true;
                }

                PositionToPrimaryScreen(hwnd);
            }
            catch (Exception ex)
            {
                Program.LogError("LiveWallpaper AttachToDesktop: " + ex.Message);
            }
        }

        private void PositionToPrimaryScreen(IntPtr hwnd)
        {
            int w = GetSystemMetrics(0); // SM_CXSCREEN
            int h = GetSystemMetrics(1); // SM_CYSCREEN
            if (w <= 0) w = (int)SystemParameters.PrimaryScreenWidth;
            if (h <= 0) h = (int)SystemParameters.PrimaryScreenHeight;
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, w, h, SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        private static IntPtr FindDesktopWorkerW()
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return IntPtr.Zero;

            IntPtr result;
            SendMessageTimeout(progman, WM_SPAWN_WORKER, IntPtr.Zero, IntPtr.Zero, 0, 1000, out result);

            IntPtr workerW = IntPtr.Zero;
            EnumWindows(delegate(IntPtr topHandle, IntPtr lParam)
            {
                IntPtr shellView = FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (shellView != IntPtr.Zero)
                {
                    workerW = FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
                }
                return true;
            }, IntPtr.Zero);

            if (workerW == IntPtr.Zero)
            {
                // Fallback for newer Windows 11 builds where WorkerW is a child of Progman
                workerW = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            }

            return workerW;
        }

        public void ApplySettingsAndPlay()
        {
            if (_disposed) return;

            string path = _config.LiveWallpaperPath;
            if (!_config.LiveWallpaperEnabled || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                StopAndHide();
                return;
            }

            try
            {
                _media.IsMuted = _config.LiveWallpaperMuted;
                _media.Volume = Math.Max(0.0, Math.Min(1.0, _config.LiveWallpaperVolume));

                Uri targetUri = new Uri(path, UriKind.Absolute);
                if (_media.Source == null || !string.Equals(_media.Source.LocalPath, targetUri.LocalPath, StringComparison.OrdinalIgnoreCase))
                {
                    _media.Source = targetUri;
                }

                if (!IsVisible)
                {
                    Show();
                }

                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    if (!_isAttached) AttachToDesktop();
                    PositionToPrimaryScreen(hwnd);
                }

                if (!_isPausedByFullscreen)
                {
                    _media.Play();
                    _isPlaying = true;
                }
            }
            catch (Exception ex)
            {
                Program.LogError("LiveWallpaper ApplySettingsAndPlay: " + ex.Message);
            }
        }

        public void UpdateAudio()
        {
            if (_disposed) return;
            try
            {
                _media.IsMuted = _config.LiveWallpaperMuted;
                _media.Volume = Math.Max(0.0, Math.Min(1.0, _config.LiveWallpaperVolume));
            }
            catch { }
        }

        public void SetFullscreenPaused(bool fullscreen)
        {
            if (_disposed) return;
            bool shouldPause = fullscreen && _config.LiveWallpaperPauseFullscreen;
            if (shouldPause == _isPausedByFullscreen) return;
            _isPausedByFullscreen = shouldPause;

            if (!_config.LiveWallpaperEnabled || !IsVisible) return;
            try
            {
                if (_isPausedByFullscreen)
                {
                    _media.Pause();
                    _isPlaying = false;
                }
                else if (!_isPlaying)
                {
                    _media.Play();
                    _isPlaying = true;
                }
            }
            catch { }
        }

        public void StopAndHide()
        {
            try
            {
                _media.Stop();
                _isPlaying = false;
            }
            catch { }
            try
            {
                if (IsVisible) Hide();
            }
            catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                _media.Stop();
                _media.Close();
            }
            catch { }
            try
            {
                Close();
            }
            catch { }
        }
    }
}
