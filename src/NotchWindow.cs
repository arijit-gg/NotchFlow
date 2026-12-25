using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NotchFlow
{
    public class NotchWindow : Window
    {
        private const int HOTKEY_MIC_MUTE = 9001;
        private const int HOTKEY_TOGGLE_ISLAND = 9002;
        private const int HOTKEY_GAME_STRIP = 9003;
        private const int HOTKEY_GAME_DRAWER = 9004;

        private readonly AppConfig _config;
        private NotchTheme _theme;
        private readonly MediaService _media = new MediaService();
        private WeatherInfo _weather = new WeatherInfo { City = "Weather", Condition = "Loading...", Icon = "🌤" };
        private TrayManager _tray;
        private MacDockWindow _dock;
        private LiveWallpaperWindow _liveWallpaper;
        private GameDrawerWindow _gameDrawer;

        private IntPtr _hwnd = IntPtr.Zero;
        private HwndSource _hwndSource;

        // Timers
        private readonly DispatcherTimer _fastTimer;   // 80ms: equalizer, seek interpolation, hover
        private readonly DispatcherTimer _slowTimer;   // 1000ms: clock, media poll, stats, fullscreen
        private readonly DispatcherTimer _weatherTimer;
        private readonly DispatcherTimer _collapseDelay;
        private readonly DispatcherTimer _toastTimer;

        // State
        private bool _isExpanded;
        private bool _isPinnedOpen;
        private bool _isGameStripManual;
        private bool _isFullscreen;
        private NativeInterop.FullscreenMode _fullscreenMode = NativeInterop.FullscreenMode.None;
        private bool _isToastActive;
        private string _activeTab = "Home";
        private bool _showLyrics;
        private bool _micMuted;
        private DateTime _micMuteStart = DateTime.MinValue;
        private bool _draggingVolume;
        private bool _draggingSeek;

        // Core visual containers
        private readonly Grid _rootCanvas;
        private readonly Grid _shell;
        private readonly Grid _glassHost;
        private readonly Image _glassBackdropImg;
        private readonly BlurEffect _glassBlur;
        private readonly ScaleTransform _glassRefractScale;
        private readonly System.Windows.Shapes.Path _glassTintPath;
        private readonly System.Windows.Shapes.Path _bgPath;
        private readonly System.Windows.Shapes.Path _borderPath;
        private readonly System.Windows.Shapes.Path _innerRimPath;
        private readonly System.Windows.Shapes.Path _sheenPath;
        private readonly System.Windows.Shapes.Path _causticPath;
        private readonly DropShadowEffect _shellShadow;
        private readonly Grid _contentHost;
        private readonly GlassBackdrop _backdrop = new GlassBackdrop();
        private bool _excludeCaptureOk;
        private readonly List<Border> _glassCards = new List<Border>();

        private double _currentW = 220;
        private double _currentH = 34;

        // Views
        private Grid _collapsedView;
        private Grid _gameStripView;
        private Grid _toastView;
        private Grid _expandedView;

        // Collapsed controls
        private Border _colArtWrap;
        private Image _colArtImg;
        private TextBlock _colLeftGlyph;
        private Border _colMicBadge;
        private TextBlock _colMicText;
        private TextBlock _colRightText;
        private Rectangle[] _colEqBars = new Rectangle[4];
        private StackPanel _colEqPanel;

        // Game strip controls
        private TextBlock _gsFps, _gsPing, _gsCpu, _gsRam, _gsGpu, _gsBat, _gsMic, _gsClock, _gsMedia;
        private System.Windows.Documents.Run _gsFpsNum, _gsFpsLabel;
        private int _fpsValue;
        private readonly Stopwatch _fpsStopwatch = new Stopwatch();
        private readonly Queue<double> _fpsTimes = new Queue<double>(128);
        private TimeSpan _fpsLastRenderTime = TimeSpan.MinValue;
        private bool _fpsHooked;
        private FpsTracker _fpsTracker;
        private bool _fpsEtwAttempted;
        private volatile int _pingMs = -1;
        private int _pingInFlight;
        private DateTime _lastPingUtc = DateTime.MinValue;
        private TimeSpan _backdropLastRenderTime = TimeSpan.MinValue;
        private double _lastGlassLuminance = -1;
        private bool _backdropHooked;
        private long _lastNetRx = -1;
        private long _lastNetTx = -1;
        private DateTime _lastNetSample = DateTime.UtcNow;

        // Toast controls
        private TextBlock _toastIcon, _toastTitle, _toastSub;

        // Tab bar
        private readonly Dictionary<string, Border> _tabButtons = new Dictionary<string, Border>();
        private readonly Dictionary<string, FrameworkElement> _tabPages = new Dictionary<string, FrameworkElement>();
        private Grid _tabBarHost;
        private StackPanel _tabStrip;
        private Border _tabGlassBlob;
        private TranslateTransform _tabBlobX = new TranslateTransform(0, 0);
        private Border _pinBtn;

        // Home tab controls
        private Image _mediaArtImg;
        private Image _mediaArtGlow;
        private TextBlock _mediaTitle, _mediaArtist, _mediaSource, _mediaPosTxt, _mediaDurTxt;
        private Rectangle _seekFill;
        private Border _seekTrack;
        private TextBlock _playBtnGlyph;
        private Rectangle[] _homeEqBars = new Rectangle[5];
        private StackPanel _mediaMainPanel;
        private ScrollViewer _lyricsScroll;
        private StackPanel _lyricsPanel;
        private Border _lyricsToggleBtn;
        private Slider _homeVolSlider;
        private TextBlock _homeVolPct;
        private TextBlock _homeWeatherIcon, _homeWeatherTemp, _homeWeatherMeta, _homeClock, _homeDate;
        private double _lastVolSync = -1;

        // Apps tab controls
        private StackPanel _appsListPanel;
        private TextBlock _appsCountTxt;

        // System tab controls
        private Slider _sysVolSlider;
        private TextBlock _sysVolPct, _sysMicStatus, _sysMicTimer;
        private Border _sysMicBtn;
        private StackPanel _audioOutList, _audioInList;
        private TextBlock _statCpuVal, _statRamVal, _statGpuVal, _statBatVal;
        private Rectangle _statCpuBar, _statRamBar, _statGpuBar, _statBatBar;
        private StackPanel _statGpuRow, _statBatRow;
        private UniformGrid _shortcutsGrid;

        // Performance tab controls
        private TextBlock _perfCpuVal, _perfRamVal, _perfGpuVal, _perfGpuName, _perfBatVal;
        private Rectangle _perfCpuBar, _perfRamBar, _perfGpuBar, _perfBatBar;
        private StackPanel _perfBatRow;
        private TextBlock _perfNetDown, _perfNetUp;
        private Ellipse _perfEthDot, _perfWifiDot;
        private TextBlock _perfEthMeta, _perfWifiMeta;
        private readonly Dictionary<string, Border> _powerModeBtns = new Dictionary<string, Border>();
        private string _activePowerGuid = "";

        // Settings controls
        private readonly Dictionary<string, Border> _themeSwatches = new Dictionary<string, Border>();
        private readonly Dictionary<string, Border> _settingsSubBtns = new Dictionary<string, Border>();
        private readonly Dictionary<string, FrameworkElement> _settingsSubPages = new Dictionary<string, FrameworkElement>();
        private string _activeSettingsSub = "Dock";
        private Grid _settingsBody;
        private Border _modeNotchBtn, _modeIslandBtn;
        private TextBox _cityBox;
        private Ellipse _dockToggleKnob;
        private Border _dockToggleTrack;

        // Audio meter smoothing
        private readonly double[] _eqLevels = new double[5];
        private readonly Random _rng = new Random();

        public NotchWindow(AppConfig config)
        {
            _config = config;
            _theme = NotchTheme.Get(_config.Theme);
            _currentW = _config.CollapsedWidth;
            _currentH = _config.CollapsedHeight;

            Title = "NotchFlow";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Width = 760;
            Height = 400;
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2.0;
            Top = 0;

            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            _rootCanvas = new Grid
            {
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            _shellShadow = new DropShadowEffect
            {
                Color = _theme.GlowColor,
                BlurRadius = 26,
                ShadowDepth = 8,
                Opacity = 0.65,
                Direction = 270
            };

            _shell = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Width = _currentW + 32,
                Height = _currentH,
                Background = Brushes.Transparent,
                Cursor = Cursors.Arrow,
                Effect = _shellShadow
            };

            _glassBlur = new BlurEffect { Radius = _config.GlassBlur, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
            _glassRefractScale = new ScaleTransform(_config.GlassRefraction ? 1.07 : 1.0, _config.GlassRefraction ? 1.09 : 1.0);
            _glassBackdropImg = new Image
            {
                Stretch = Stretch.Fill,
                Effect = _glassBlur,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _glassRefractScale,
                IsHitTestVisible = false
            };
            _glassHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _glassHost.Children.Add(_glassBackdropImg);

            _glassTintPath = new System.Windows.Shapes.Path { IsHitTestVisible = false };
            _bgPath = new System.Windows.Shapes.Path { Fill = _theme.Surface };
            _sheenPath = new System.Windows.Shapes.Path { Fill = _theme.TopSheen, IsHitTestVisible = false };
            _causticPath = new System.Windows.Shapes.Path { Fill = _theme.BottomCaustic, IsHitTestVisible = false };
            _innerRimPath = new System.Windows.Shapes.Path
            {
                Stroke = new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)),
                StrokeThickness = 2.0,
                IsHitTestVisible = false,
                Opacity = 0.75
            };
            _borderPath = new System.Windows.Shapes.Path { Stroke = _theme.Border, StrokeThickness = 1.25, IsHitTestVisible = false };

            _contentHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(16, 0, 16, 0),
                Width = _currentW,
                Height = _currentH,
                ClipToBounds = true
            };

            _shell.Children.Add(_glassHost);
            _shell.Children.Add(_bgPath);
            _shell.Children.Add(_glassTintPath);
            _shell.Children.Add(_sheenPath);
            _shell.Children.Add(_causticPath);
            _shell.Children.Add(_innerRimPath);
            _shell.Children.Add(_contentHost);
            _shell.Children.Add(_borderPath);
            _rootCanvas.Children.Add(_shell);
            Content = _rootCanvas;

            BuildCollapsedView();
            BuildGameStripView();
            BuildToastView();
            BuildExpandedView();

            _contentHost.Children.Add(_collapsedView);
            _contentHost.Children.Add(_gameStripView);
            _contentHost.Children.Add(_toastView);
            _contentHost.Children.Add(_expandedView);

            UpdateGeometry(_currentW, _currentH);
            ApplyThemeToAll();
            RefreshShortcutsUI();

            // Interaction events
            _shell.MouseEnter += OnShellMouseEnter;
            _shell.MouseLeave += OnShellMouseLeave;
            _shell.MouseLeftButtonUp += OnShellClick;
            SourceInitialized += OnSourceInitialized;
            Closing += OnWindowClosing;

            // Timers
            _collapseDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(360) };
            _collapseDelay.Tick += delegate
            {
                _collapseDelay.Stop();
                if (!_isPinnedOpen && !_shell.IsMouseOver && !_draggingVolume && !_draggingSeek && !IsAnyTextBoxFocused())
                    Collapse();
            };

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                _isToastActive = false;
                UpdateVisualState();
            };

            _fastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
            _fastTimer.Tick += OnFastTick;
            _fastTimer.Start();

            if (!_backdropHooked)
            {
                _backdropHooked = true;
                CompositionTarget.Rendering += OnBackdropFrame;
            }

            _slowTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _slowTimer.Tick += OnSlowTick;
            _slowTimer.Start();

            _weatherTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(20) };
            _weatherTimer.Tick += delegate { RefreshWeather(); };
            _weatherTimer.Start();

            _tray = new TrayManager(
                delegate { Dispatcher.BeginInvoke(new Action(ToggleExpandPinned)); },
                delegate { Dispatcher.BeginInvoke(new Action(ToggleGameStripManual)); },
                delegate { Dispatcher.BeginInvoke(new Action(delegate { if (_gameDrawer != null) _gameDrawer.ToggleDrawer(); })); },
                delegate { Dispatcher.BeginInvoke(new Action(ToggleMicMuteAction)); },
                delegate { Dispatcher.BeginInvoke(new Action(ToggleMacDockAction)); },
                delegate(string t) { Dispatcher.BeginInvoke(new Action(delegate { SetTheme(t); })); },
                delegate { Dispatcher.BeginInvoke(new Action(delegate { OpenTab("Settings"); })); },
                delegate { Dispatcher.BeginInvoke(new Action(QuitApp)); }
            );

            _dock = new MacDockWindow(_config, _theme);
            if (_config.MacDockEnabled)
                _dock.ActivateDock();

            _gameDrawer = new GameDrawerWindow(_config, _theme);
            if (_config.GameDrawerEnabled)
                _gameDrawer.Show();

            _liveWallpaper = new LiveWallpaperWindow(_config);
            if (_config.LiveWallpaperEnabled && !string.IsNullOrWhiteSpace(_config.LiveWallpaperPath))
                _liveWallpaper.ApplySettingsAndPlay();

            _micMuted = CoreAudio.GetMicMute();
            RefreshWeather();
            OnSlowTick(null, EventArgs.Empty);
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            _hwnd = helper.Handle;
            NativeInterop.ApplyToolWindowStyle(_hwnd, true);
            NativeInterop.RegisterHotKey(_hwnd, HOTKEY_MIC_MUTE, NativeInterop.MOD_CONTROL | NativeInterop.MOD_ALT | NativeInterop.MOD_NOREPEAT, (uint)'M');
            NativeInterop.RegisterHotKey(_hwnd, HOTKEY_TOGGLE_ISLAND, NativeInterop.MOD_CONTROL | NativeInterop.MOD_ALT | NativeInterop.MOD_NOREPEAT, (uint)'N');
            NativeInterop.RegisterHotKey(_hwnd, HOTKEY_GAME_STRIP, NativeInterop.MOD_CONTROL | NativeInterop.MOD_ALT | NativeInterop.MOD_NOREPEAT, (uint)'G');
            NativeInterop.RegisterHotKey(_hwnd, HOTKEY_GAME_DRAWER, NativeInterop.MOD_CONTROL | NativeInterop.MOD_ALT | NativeInterop.MOD_NOREPEAT, (uint)'L');

            _hwndSource = HwndSource.FromHwnd(_hwnd);
            if (_hwndSource != null) _hwndSource.AddHook(WndProc);
            _excludeCaptureOk = NativeInterop.EnableExcludeFromCapture(_hwnd);
            if (_dock != null) _dock.SetNotchHwnd(_hwnd);
            UpdateLiveBackdrop();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeInterop.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HOTKEY_MIC_MUTE) { ToggleMicMuteAction(); handled = true; }
                else if (id == HOTKEY_TOGGLE_ISLAND) { ToggleExpandPinned(); handled = true; }
                else if (id == HOTKEY_GAME_STRIP) { ToggleGameStripManual(); handled = true; }
                else if (id == HOTKEY_GAME_DRAWER) { if (_gameDrawer != null) _gameDrawer.ToggleDrawer(); handled = true; }
            }
            return IntPtr.Zero;
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                if (_hwnd != IntPtr.Zero)
                {
                    NativeInterop.UnregisterHotKey(_hwnd, HOTKEY_MIC_MUTE);
                    NativeInterop.UnregisterHotKey(_hwnd, HOTKEY_TOGGLE_ISLAND);
                    NativeInterop.UnregisterHotKey(_hwnd, HOTKEY_GAME_STRIP);
                    NativeInterop.UnregisterHotKey(_hwnd, HOTKEY_GAME_DRAWER);
                }
                if (_gameDrawer != null) { _gameDrawer.Dispose(); _gameDrawer.Close(); _gameDrawer = null; }
                if (_dock != null) { _dock.DeactivateDock(); _dock.Close(); _dock = null; }
            if (_liveWallpaper != null) { _liveWallpaper.Dispose(); _liveWallpaper = null; }
                if (_liveWallpaper != null) { _liveWallpaper.Dispose(); _liveWallpaper = null; }
                NativeInterop.ShowWindowsTaskbar();
                if (_backdropHooked)
                {
                    _backdropHooked = false;
                    CompositionTarget.Rendering -= OnBackdropFrame;
                }
                if (_fpsHooked)
                {
                    _fpsHooked = false;
                    CompositionTarget.Rendering -= OnFpsFrame;
                }
                if (_fpsTracker != null)
                {
                    _fpsTracker.Dispose();
                    _fpsTracker = null;
                }
                _backdrop.Dispose();
                if (_tray != null) _tray.Dispose();
            }
            catch { }
        }

        private void QuitApp()
        {
            ConfigStore.Save(_config);
            if (_dock != null) { _dock.DeactivateDock(); _dock.Close(); _dock = null; }
            if (_liveWallpaper != null) { _liveWallpaper.Dispose(); _liveWallpaper = null; }
            NativeInterop.ShowWindowsTaskbar();
            if (_tray != null) _tray.Dispose();
            Application.Current.Shutdown();
        }

        // =====================================================================
        // GEOMETRY & ANIMATION
        // =====================================================================
        private void UpdateGeometry(double innerW, double h)
        {
            bool notch = _config.IslandMode != "Island";
            double topMargin = notch ? 0 : 10;
            double ear = notch ? 14 : 0;
            double totalW = innerW + ear * 2;
            double br = Math.Min(_isExpanded ? 24 : h / 2.0, Math.Min(innerW / 2.0, h / 2.0));

            _shell.Margin = new Thickness(0, topMargin, 0, 0);
            _shell.Width = totalW;
            _shell.Height = h;
            _contentHost.Margin = new Thickness(ear, 0, ear, 0);
            _contentHost.Width = innerW;
            _contentHost.Height = h;

            StreamGeometry geom = new StreamGeometry();
            using (StreamGeometryContext ctx = geom.Open())
            {
                if (notch)
                {
                    // Concave top-left shoulder -> rounded bottom-left -> rounded bottom-right -> concave top-right shoulder
                    ctx.BeginFigure(new Point(0, 0), true, true);
                    ctx.QuadraticBezierTo(new Point(ear, 0), new Point(ear, Math.Min(ear, h * 0.45)), true, true);
                    ctx.LineTo(new Point(ear, h - br), true, true);
                    ctx.QuadraticBezierTo(new Point(ear, h), new Point(ear + br, h), true, true);
                    ctx.LineTo(new Point(ear + innerW - br, h), true, true);
                    ctx.QuadraticBezierTo(new Point(ear + innerW, h), new Point(ear + innerW, h - br), true, true);
                    ctx.LineTo(new Point(ear + innerW, Math.Min(ear, h * 0.45)), true, true);
                    ctx.QuadraticBezierTo(new Point(ear + innerW, 0), new Point(totalW, 0), true, true);
                }
                else
                {
                    double r = br;
                    ctx.BeginFigure(new Point(r, 0), true, true);
                    ctx.LineTo(new Point(innerW - r, 0), true, true);
                    ctx.QuadraticBezierTo(new Point(innerW, 0), new Point(innerW, r), true, true);
                    ctx.LineTo(new Point(innerW, h - r), true, true);
                    ctx.QuadraticBezierTo(new Point(innerW, h), new Point(innerW - r, h), true, true);
                    ctx.LineTo(new Point(r, h), true, true);
                    ctx.QuadraticBezierTo(new Point(0, h), new Point(0, h - r), true, true);
                    ctx.LineTo(new Point(0, r), true, true);
                    ctx.QuadraticBezierTo(new Point(0, 0), new Point(r, 0), true, true);
                }
            }
            geom.Freeze();
            _bgPath.Data = geom;
            _glassTintPath.Data = geom;
            _borderPath.Data = geom;
            _innerRimPath.Data = geom;
            _glassHost.Clip = geom;
            _innerRimPath.Clip = geom;

            // Curved liquid-droplet specular sheen across upper arc
            bool isSmall = h < 80;
            StreamGeometry sheen = new StreamGeometry();
            using (StreamGeometryContext ctx = sheen.Open())
            {
                double shH = Math.Min(isSmall ? 18 : 68, h * 0.48);
                ctx.BeginFigure(new Point(ear + 2, 0), true, true);
                ctx.LineTo(new Point(ear + innerW - 2, 0), true, true);
                ctx.LineTo(new Point(ear + innerW - 2, shH * 0.72), true, true);
                ctx.QuadraticBezierTo(new Point(ear + innerW / 2.0, shH * 1.15), new Point(ear + 2, shH * 0.72), true, true);
            }
            sheen.Freeze();
            _sheenPath.Data = sheen;
            _sheenPath.Clip = geom;

            // Bottom caustic bounce light (signature thick curved glass feel)
            StreamGeometry caustic = new StreamGeometry();
            using (StreamGeometryContext ctx = caustic.Open())
            {
                double chH = Math.Min(26, h * 0.38);
                ctx.BeginFigure(new Point(ear + 2, h), true, true);
                ctx.LineTo(new Point(ear + innerW - 2, h), true, true);
                ctx.LineTo(new Point(ear + innerW - 2, h - chH * 0.55), true, true);
                ctx.QuadraticBezierTo(new Point(ear + innerW / 2.0, h - chH * 1.05), new Point(ear + 2, h - chH * 0.55), true, true);
            }
            caustic.Freeze();
            _causticPath.Data = caustic;
            _causticPath.Clip = geom;

            // Clip inner content slightly rounded
            _contentHost.Clip = new RectangleGeometry(new Rect(0, 0, innerW, h), Math.Max(10, br - 1), Math.Max(10, br - 1));
        }

        private double _animFromW, _animFromH, _animToW, _animToH;
        private DateTime _animStart;
        private double _animDurationMs = 230;
        private bool _isAnimating;

        private void AnimateToSize(double targetW, double targetH, double durationMs)
        {
            _animFromW = _currentW;
            _animFromH = _currentH;
            _animToW = targetW;
            _animToH = targetH;
            _animDurationMs = durationMs;
            _animStart = DateTime.UtcNow;
            if (!_isAnimating)
            {
                _isAnimating = true;
                CompositionTarget.Rendering += OnAnimationFrame;
            }
        }

        private void OnBackdropFrame(object sender, EventArgs e)
        {
            RenderingEventArgs rea = e as RenderingEventArgs;
            if (rea != null)
            {
                if (rea.RenderingTime == _backdropLastRenderTime) return;
                _backdropLastRenderTime = rea.RenderingTime;
            }
            UpdateLiveBackdrop();
        }

        private void OnFpsFrame(object sender, EventArgs e)
        {
            RenderingEventArgs rea = e as RenderingEventArgs;
            if (rea != null)
            {
                if (rea.RenderingTime == _fpsLastRenderTime) return;
                _fpsLastRenderTime = rea.RenderingTime;
            }

            if (_fpsTracker != null && _fpsTracker.IsEtwActive)
                return;

            double now = _fpsStopwatch.Elapsed.TotalSeconds;
            _fpsTimes.Enqueue(now);
            double cutoff = now - 1.0;
            while (_fpsTimes.Count > 0 && _fpsTimes.Peek() < cutoff)
                _fpsTimes.Dequeue();

            _fpsValue = _fpsTimes.Count;
            if (_gsFpsNum != null && _gameStripView.Visibility == Visibility.Visible)
                _gsFpsNum.Text = _fpsValue > 0 ? _fpsValue.ToString() : "--";
        }

        private void TriggerPingUpdate()
        {
            if ((DateTime.UtcNow - _lastPingUtc).TotalSeconds < 2.0) return;
            if (System.Threading.Interlocked.CompareExchange(ref _pingInFlight, 1, 0) != 0) return;
            _lastPingUtc = DateTime.UtcNow;

            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                int ms = -1;
                try
                {
                    using (Ping ping = new Ping())
                    {
                        PingReply reply = ping.Send("1.1.1.1", 1000);
                        if (reply != null && reply.Status == IPStatus.Success)
                            ms = (int)reply.RoundtripTime;
                        else
                        {
                            reply = ping.Send("8.8.8.8", 1000);
                            if (reply != null && reply.Status == IPStatus.Success)
                                ms = (int)reply.RoundtripTime;
                        }
                    }
                }
                catch { ms = -1; }
                _pingMs = ms;
                System.Threading.Interlocked.Exchange(ref _pingInFlight, 0);
            });
        }

        private string ReadNetSpeedText()
        {
            long rx = 0;
            long tx = 0;
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    IPv4InterfaceStatistics stats = ni.GetIPv4Statistics();
                    rx += stats.BytesReceived;
                    tx += stats.BytesSent;
                }
            }
            catch
            {
                return "↓-- ↑--";
            }

            DateTime now = DateTime.UtcNow;
            if (_lastNetRx < 0)
            {
                _lastNetRx = rx;
                _lastNetTx = tx;
                _lastNetSample = now;
                return "↓0K ↑0K";
            }

            double sec = (now - _lastNetSample).TotalSeconds;
            if (sec <= 0.1) return "↓-- ↑--";

            double downBps = Math.Max(0, (rx - _lastNetRx) / sec);
            double upBps = Math.Max(0, (tx - _lastNetTx) / sec);
            _lastNetRx = rx;
            _lastNetTx = tx;
            _lastNetSample = now;

            return "↓" + FormatNetSpeed(downBps) + " ↑" + FormatNetSpeed(upBps);
        }

        private static string FormatNetSpeed(double bytesPerSec)
        {
            double kb = bytesPerSec / 1024.0;
            if (kb >= 1024.0) return string.Format("{0:0.0}M", kb / 1024.0);
            return string.Format("{0:0}K", kb);
        }

        private void OnAnimationFrame(object sender, EventArgs e)
        {
            double t = (DateTime.UtcNow - _animStart).TotalMilliseconds / _animDurationMs;
            if (t >= 1.0)
            {
                _currentW = _animToW;
                _currentH = _animToH;
                UpdateGeometry(_currentW, _currentH);
                _isAnimating = false;
                CompositionTarget.Rendering -= OnAnimationFrame;
                return;
            }
            // Smooth quintic spring curve for free-flowing liquid motion
            double ease;
            if (_animToH > _animFromH)
            {
                double p = t - 1.0;
                double s = 0.85;
                ease = 1.0 + p * p * ((s + 1.0) * p + s);
            }
            else
            {
                ease = 1.0 - Math.Pow(1.0 - t, 4.0);
            }
            _currentW = _animFromW + (_animToW - _animFromW) * ease;
            _currentH = _animFromH + (_animToH - _animFromH) * ease;
            if (_currentW < 60) _currentW = 60;
            if (_currentH < 24) _currentH = 24;
            UpdateGeometry(_currentW, _currentH);
            if (_theme.UseLiveBackdrop) UpdateLiveBackdrop();
        }

        private void UpdateVisualState()
        {
            bool isGameFs = _isFullscreen && _fullscreenMode == NativeInterop.FullscreenMode.Game;
            bool isVideoFs = _isFullscreen && _fullscreenMode == NativeInterop.FullscreenMode.Video;
            bool showGameStrip = !_isExpanded && !_isToastActive &&
                (_isGameStripManual || (isGameFs && _config.GameStripFullscreen));
            bool hideAll = !_isExpanded && !_isToastActive && !showGameStrip && !isVideoFs &&
                (_isFullscreen && _config.AutoHideFullscreen);

            Opacity = hideAll ? 0.0 : 1.0;

            _collapsedView.Visibility = (!_isExpanded && !_isToastActive && !showGameStrip) ? Visibility.Visible : Visibility.Collapsed;
            _gameStripView.Visibility = showGameStrip ? Visibility.Visible : Visibility.Collapsed;
            _toastView.Visibility = (!_isExpanded && _isToastActive) ? Visibility.Visible : Visibility.Collapsed;
            _expandedView.Visibility = _isExpanded ? Visibility.Visible : Visibility.Collapsed;

            if (_isExpanded)
            {
                AnimateToSize(668, 318, 240);
            }
            else if (_isToastActive)
            {
                AnimateToSize(300, 44, 210);
            }
            else if (showGameStrip)
            {
                AnimateToSize(500, 30, 200);
            }
            else
            {
                AnimateToSize(_config.CollapsedWidth, _config.CollapsedHeight, 210);
            }
        }

        private void Expand()
        {
            _collapseDelay.Stop();
            if (!_isExpanded)
            {
                _isExpanded = true;
                _isToastActive = false;
                if (_activeTab == "System") RefreshAudioDevices();
                if (_activeTab == "Perf") RefreshPerfState();
                UpdateVisualState();
            }
        }

        private void Collapse()
        {
            _collapseDelay.Stop();
            if (_isExpanded)
            {
                _isExpanded = false;
                _isPinnedOpen = false;
                UpdatePinVisual();
                if (_hwnd != IntPtr.Zero) NativeInterop.ApplyToolWindowStyle(_hwnd, true);
                Keyboard.ClearFocus();
                UpdateVisualState();
            }
        }

        private void ToggleExpandPinned()
        {
            if (_isExpanded)
            {
                Collapse();
            }
            else
            {
                _isPinnedOpen = true;
                UpdatePinVisual();
                Expand();
            }
        }

        private void OpenTab(string tab)
        {
            SelectTab(tab);
            _isPinnedOpen = true;
            UpdatePinVisual();
            Expand();
        }

        private void ToggleGameStripManual()
        {
            _isGameStripManual = !_isGameStripManual;
            if (_isGameStripManual && _isExpanded) Collapse();
            UpdateVisualState();
            if (!_isGameStripManual) ShowToast("▦", "Game Strip Off", "Standard island restored");
        }

        private void ShowToast(string icon, string title, string sub)
        {
            _toastIcon.Text = icon;
            _toastTitle.Text = title;
            _toastSub.Text = sub;
            _isToastActive = true;
            if (!_isExpanded) UpdateVisualState();
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void OnShellMouseEnter(object sender, MouseEventArgs e)
        {
            _collapseDelay.Stop();
            if (!_isExpanded && !_isFullscreen)
            {
                Expand();
            }
        }

        private void OnShellMouseLeave(object sender, MouseEventArgs e)
        {
            if (_isExpanded && !_isPinnedOpen && !_draggingVolume && !_draggingSeek && !IsAnyTextBoxFocused())
            {
                _collapseDelay.Stop();
                _collapseDelay.Start();
            }
        }

        private void OnShellClick(object sender, MouseButtonEventArgs e)
        {
            if (!_isExpanded)
            {
                Expand();
            }
        }

        private bool IsAnyTextBoxFocused()
        {
            return _cityBox != null && _cityBox.IsFocused;
        }

        private void MakeTextBoxFocusable(TextBox tb)
        {
            tb.GotKeyboardFocus += delegate
            {
                if (_hwnd != IntPtr.Zero) NativeInterop.ApplyToolWindowStyle(_hwnd, false);
                _isPinnedOpen = true;
                UpdatePinVisual();
            };
            tb.PreviewMouseLeftButtonDown += delegate
            {
                if (_hwnd != IntPtr.Zero) NativeInterop.ApplyToolWindowStyle(_hwnd, false);
                Activate();
            };
            tb.LostKeyboardFocus += delegate
            {
                if (_hwnd != IntPtr.Zero) NativeInterop.ApplyToolWindowStyle(_hwnd, true);
            };
        }

        // =====================================================================
        // COLLAPSED, GAME STRIP, TOAST VIEWS
        // =====================================================================
        private void BuildCollapsedView()
        {
            _collapsedView = new Grid { Margin = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            _collapsedView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _collapsedView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _collapsedView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _colArtImg = new Image { Width = 20, Height = 20, Stretch = Stretch.UniformToFill };
            _colArtWrap = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(5),
                ClipToBounds = true, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 7, 0),
                Child = _colArtImg
            };
            _colLeftGlyph = new TextBlock { Text = "●", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            _colMicBadge = new Border
            {
                CornerRadius = new CornerRadius(99),
                Background = new SolidColorBrush(Color.FromArgb(65, 255, 70, 90)),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(0, 0, 6, 0),
                Visibility = Visibility.Collapsed
            };
            _colMicText = new TextBlock { Text = "MUTE", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(255, 110, 125)) };
            _colMicBadge.Child = _colMicText;

            left.Children.Add(_colArtWrap);
            left.Children.Add(_colLeftGlyph);
            left.Children.Add(_colMicBadge);
            Grid.SetColumn(left, 0);

            // Subtle camera-like pill center spacer
            Border centerDot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(centerDot, 1);

            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _colEqPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Height = 16, Visibility = Visibility.Collapsed };
            for (int i = 0; i < 4; i++)
            {
                Rectangle r = new Rectangle { Width = 2.6, Height = 4, RadiusX = 1.3, RadiusY = 1.3, Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Center };
                _colEqBars[i] = r;
                _colEqPanel.Children.Add(r);
            }
            _colRightText = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            right.Children.Add(_colEqPanel);
            right.Children.Add(_colRightText);
            Grid.SetColumn(right, 2);

            _collapsedView.Children.Add(left);
            _collapsedView.Children.Add(centerDot);
            _collapsedView.Children.Add(right);
        }

        private void BuildGameStripView()
        {
            _gameStripView = new Grid { Margin = new Thickness(14, 0, 14, 0), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _gsFps = MakeStripStat("");
            _gsFps.FontWeight = FontWeights.Bold;
            _gsFps.Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0xE5, 0xFF));
            _gsFpsNum = new System.Windows.Documents.Run("--");
            _gsFpsLabel = new System.Windows.Documents.Run(" fps") { FontSize = 8.5, FontWeight = FontWeights.Normal };
            _gsFps.Inlines.Add(_gsFpsNum);
            _gsFps.Inlines.Add(_gsFpsLabel);
            _gsPing = MakeStripStat("-- ms");
            _gsCpu = MakeStripStat("CPU --%");
            _gsRam = MakeStripStat("RAM --%");
            _gsGpu = MakeStripStat("GPU --");
            _gsBat = MakeStripStat("");
            _gsMic = MakeStripStat("MIC ON");
            _gsMedia = MakeStripStat("");
            _gsClock = MakeStripStat("00:00");
            _gsClock.FontWeight = FontWeights.Bold;
            sp.Children.Add(_gsFps);
            sp.Children.Add(MakeStripSep());
            sp.Children.Add(_gsPing);
            sp.Children.Add(MakeStripSep());
            sp.Children.Add(_gsCpu);
            sp.Children.Add(MakeStripSep());
            sp.Children.Add(_gsRam);
            sp.Children.Add(MakeStripSep());
            sp.Children.Add(_gsGpu);
            sp.Children.Add(_gsBat);
            sp.Children.Add(_gsMedia);
            sp.Children.Add(MakeStripSep());
            sp.Children.Add(_gsClock);
            _gameStripView.Children.Add(sp);
        }

        private TextBlock MakeStripStat(string text)
        {
            return new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
        }

        private Rectangle MakeStripSep()
        {
            return new Rectangle { Width = 1, Height = 12, Fill = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        }

        private void BuildToastView()
        {
            _toastView = new Grid { Margin = new Thickness(18, 0, 18, 0), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            _toastView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _toastView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _toastIcon = new TextBlock { Text = "🔔", FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            StackPanel mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _toastTitle = new TextBlock { Text = "Notification", FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _toastSub = new TextBlock { Text = "", FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis };
            mid.Children.Add(_toastTitle);
            mid.Children.Add(_toastSub);

            Grid.SetColumn(_toastIcon, 0);
            Grid.SetColumn(mid, 1);
            _toastView.Children.Add(_toastIcon);
            _toastView.Children.Add(mid);
        }

        // =====================================================================
        // EXPANDED VIEW & TABS
        // =====================================================================
        private void BuildExpandedView()
        {
            _expandedView = new Grid { Margin = new Thickness(16, 12, 16, 14), Visibility = Visibility.Collapsed };
            _expandedView.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _expandedView.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top bar: minimal centered vector icon tabs (like reference), pin + close on right
            Grid topBar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _tabBarHost = new Grid { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            _tabGlassBlob = new Border
            {
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Width = 4,
                Height = 4,
                Margin = new Thickness(0, 0, 0, 0),
                Background = Brushes.White,
                BorderThickness = new Thickness(0),
                RenderTransform = _tabBlobX,
                IsHitTestVisible = false,
                Opacity = 0.95,
                Effect = new DropShadowEffect { Color = Colors.White, BlurRadius = 6, ShadowDepth = 0, Opacity = 0.7 }
            };
            _tabBarHost.Children.Add(_tabGlassBlob);

            _tabStrip = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[] tabs = new string[] { "Home", "Apps", "Perf", "System", "Settings" };
            string[] tooltips = new string[] { "Media & Home", "Apps", "Performance & Network", "System Controls", "Settings" };
            for (int i = 0; i < tabs.Length; i++)
            {
                if (tabs[i] == "Settings")
                {
                    _tabStrip.Children.Add(new Border
                    {
                        Width = 1,
                        Height = 14,
                        Margin = new Thickness(6, 0, 8, 4),
                        Background = new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)),
                        VerticalAlignment = VerticalAlignment.Center,
                        IsHitTestVisible = false
                    });
                }

                string t = tabs[i];
                UIElement icon = BuildNavIcon(t, 17);
                ScaleTransform st = new ScaleTransform(1.0, 1.0);
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(9, 5, 9, 8),
                    Margin = new Thickness(2, 0, 2, 0),
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    ToolTip = tooltips[i],
                    Opacity = 0.54,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = st,
                    Child = icon
                };
                pill.MouseEnter += delegate
                {
                    double targetScale = (_activeTab == t) ? 1.14 : 1.16;
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                    pill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)));
                };
                pill.MouseLeave += delegate
                {
                    double targetScale = (_activeTab == t) ? 1.06 : 1.0;
                    double targetOp = (_activeTab == t) ? 1.0 : 0.54;
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                    pill.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetOp, TimeSpan.FromMilliseconds(180)));
                };
                pill.MouseLeftButtonDown += delegate
                {
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.88, TimeSpan.FromMilliseconds(75)));
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.88, TimeSpan.FromMilliseconds(75)));
                };
                pill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
                {
                    ev.Handled = true;
                    var popEase = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.55 };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.12, TimeSpan.FromMilliseconds(220)) { EasingFunction = popEase });
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.12, TimeSpan.FromMilliseconds(220)) { EasingFunction = popEase });
                    SelectTab(t);
                };
                _tabButtons[t] = pill;
                _tabStrip.Children.Add(pill);
            }
            _tabBarHost.Children.Add(_tabStrip);
            Grid.SetColumn(_tabBarHost, 0);

            StackPanel winActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ScaleTransform pinSt = new ScaleTransform(1.0, 1.0);
            _pinBtn = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 5, 7, 5),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Keep island open",
                Opacity = 0.72,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = pinSt,
                Child = BuildNavIcon("Pin", 13)
            };
            _pinBtn.MouseEnter += delegate
            {
                pinSt.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.14, TimeSpan.FromMilliseconds(140)));
                pinSt.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.14, TimeSpan.FromMilliseconds(140)));
                _pinBtn.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)));
            };
            _pinBtn.MouseLeave += delegate
            {
                pinSt.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));
                pinSt.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));
                _pinBtn.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(_isPinnedOpen ? 1.0 : 0.72, TimeSpan.FromMilliseconds(160)));
            };
            _pinBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                _isPinnedOpen = !_isPinnedOpen;
                UpdatePinVisual();
            };

            ScaleTransform closeSt = new ScaleTransform(1.0, 1.0);
            Border closeBtn = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 5, 7, 5),
                Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                Cursor = Cursors.Hand,
                ToolTip = "Collapse",
                Opacity = 0.78,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = closeSt,
                Child = BuildNavIcon("Close", 12)
            };
            closeBtn.MouseEnter += delegate
            {
                closeSt.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.14, TimeSpan.FromMilliseconds(140)));
                closeSt.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.14, TimeSpan.FromMilliseconds(140)));
                closeBtn.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)));
            };
            closeBtn.MouseLeave += delegate
            {
                closeSt.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));
                closeSt.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));
                closeBtn.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.78, TimeSpan.FromMilliseconds(160)));
            };
            closeBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; Collapse(); };

            winActions.Children.Add(_pinBtn);
            winActions.Children.Add(closeBtn);
            Grid.SetColumn(winActions, 1);

            topBar.Children.Add(_tabBarHost);
            topBar.Children.Add(winActions);
            Grid.SetRow(topBar, 0);
            _expandedView.Children.Add(topBar);

            Grid body = new Grid();
            Grid.SetRow(body, 1);

            _tabPages["Home"] = BuildHomeTab();
            _tabPages["Apps"] = BuildAppsTab();
            _tabPages["Perf"] = BuildPerfTab();
            _tabPages["System"] = BuildSystemTab();
            _tabPages["Settings"] = BuildSettingsTab();

            foreach (var kv in _tabPages) body.Children.Add(kv.Value);
            _expandedView.Children.Add(body);
            SelectTab("Home");
        }

        private void SelectTab(string name)
        {
            _activeTab = name;
            foreach (var kv in _tabPages)
            {
                bool active = (kv.Key == name);
                kv.Value.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                if (active)
                {
                    // Gentle free-flow fade + upward settle for incoming tab content
                    TranslateTransform tt = kv.Value.RenderTransform as TranslateTransform;
                    if (tt == null)
                    {
                        tt = new TranslateTransform(0, 0);
                        kv.Value.RenderTransform = tt;
                    }
                    var fade = new System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(240))
                    {
                        EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                    };
                    var slide = new System.Windows.Media.Animation.DoubleAnimation(8.0, 0.0, TimeSpan.FromMilliseconds(260))
                    {
                        EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                    };
                    kv.Value.BeginAnimation(UIElement.OpacityProperty, fade);
                    tt.BeginAnimation(TranslateTransform.YProperty, slide);
                }
            }
            UpdateTabBarVisuals();
            if (name == "Apps") RefreshAppsTab();
            if (name == "Perf") RefreshPerfState();
            if (name == "System") RefreshAudioDevices();
            if (_isExpanded) UpdateVisualState();
        }

        private void UpdateTabBarVisuals()
        {
            foreach (var kv in _tabButtons)
            {
                bool active = kv.Key == _activeTab;
                kv.Value.Background = Brushes.Transparent;
                kv.Value.BorderBrush = Brushes.Transparent;
                kv.Value.BorderThickness = new Thickness(0);

                double targetOp = active ? 1.0 : 0.54;
                double targetScale = active ? 1.06 : 1.0;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                kv.Value.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetOp, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });

                ScaleTransform st = kv.Value.RenderTransform as ScaleTransform;
                if (st != null)
                {
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                }

                // Update vector stroke color for theme contrast
                Viewbox vb = kv.Value.Child as Viewbox;
                if (vb != null && vb.Child is Canvas)
                {
                    Brush stroke = active ? _theme.TextPrimary : _theme.TextSecondary;
                    Canvas c = (Canvas)vb.Child;
                    foreach (UIElement el in c.Children)
                    {
                        Shape sh = el as Shape;
                        if (sh != null && sh.Stroke != null) sh.Stroke = stroke;
                    }
                }
            }
            if (_tabGlassBlob != null)
            {
                _tabGlassBlob.Background = _theme.TextPrimary;
                _tabGlassBlob.BorderThickness = new Thickness(0);
                AnimateTabBlob(_activeTab);
            }
            UpdatePinVisual();
        }

        private void AnimateTabBlob(string name)
        {
            if (_tabGlassBlob == null || _tabBarHost == null || !_tabButtons.ContainsKey(name)) return;
            Border target = _tabButtons[name];
            Action run = delegate
            {
                try
                {
                    if (target.ActualWidth <= 0 || _tabBarHost.ActualWidth <= 0) return;
                    Point pt = target.TranslatePoint(new Point(0, 0), _tabBarHost);
                    double dotW = 4.0;
                    double targetX = pt.X + (target.ActualWidth - dotW) / 2.0;

                    var easeMove = new System.Windows.Media.Animation.BackEase
                    {
                        EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut,
                        Amplitude = 0.35
                    };

                    var moveAnim = new System.Windows.Media.Animation.DoubleAnimation(targetX, TimeSpan.FromMilliseconds(320))
                    {
                        EasingFunction = easeMove
                    };

                    _tabBlobX.BeginAnimation(TranslateTransform.XProperty, moveAnim);
                }
                catch { }
            };

            if (target.ActualWidth > 0) run();
            else Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, run);
        }

        private UIElement BuildNavIcon(string name, double size)
        {
            Canvas c = new Canvas { Width = 24, Height = 24 };
            Brush stroke = _theme.TextPrimary;
            double sw = 1.75;

            Func<string, System.Windows.Shapes.Path> addPath = delegate(string data)
            {
                var p = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse(data),
                    Stroke = stroke,
                    StrokeThickness = sw,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                };
                c.Children.Add(p);
                return p;
            };

            if (name == "Home")
            {
                // Clean eighth/beamed music note outline
                addPath("M 9 18 V 6 L 19 4 V 16");
                addPath("M 9 18 C 9 19.66 7.66 21 6 21 C 4.34 21 3 19.66 3 18 C 3 16.34 4.34 15 6 15 C 7.66 15 9 16.34 9 18 Z");
                addPath("M 19 16 C 19 17.66 17.66 19 16 19 C 14.34 19 13 17.66 13 16 C 13 14.34 14.34 13 16 13 C 17.66 13 19 14.34 19 16 Z");
            }
            else if (name == "Apps")
            {
                // 2x2 rounded square grid
                addPath("M 4 5 A 1 1 0 0 1 5 4 H 9 A 1 1 0 0 1 10 5 V 9 A 1 1 0 0 1 9 10 H 5 A 1 1 0 0 1 4 9 Z");
                addPath("M 14 5 A 1 1 0 0 1 15 4 H 19 A 1 1 0 0 1 20 5 V 9 A 1 1 0 0 1 19 10 H 15 A 1 1 0 0 1 14 9 Z");
                addPath("M 4 15 A 1 1 0 0 1 5 14 H 9 A 1 1 0 0 1 10 15 V 19 A 1 1 0 0 1 9 20 H 5 A 1 1 0 0 1 4 19 Z");
                addPath("M 14 15 A 1 1 0 0 1 15 14 H 19 A 1 1 0 0 1 20 15 V 19 A 1 1 0 0 1 19 20 H 15 A 1 1 0 0 1 14 19 Z");
            }
            else if (name == "Perf")
            {
                // Minimal speedometer / gauge icon
                addPath("M 4.9 18 A 9 9 0 1 1 19.1 18");
                addPath("M 12 13 L 16.2 8.8");
                addPath("M 12 14.5 A 1.5 1.5 0 1 0 12 11.5 A 1.5 1.5 0 1 0 12 14.5 Z");
            }
            else if (name == "System")
            {
                // 3 horizontal sliders with vertical knobs (matches reference active icon)
                addPath("M 4 6 H 13");
                addPath("M 17 6 H 20");
                addPath("M 13 4 V 8");
                addPath("M 4 12 H 7");
                addPath("M 11 12 H 20");
                addPath("M 7 10 V 14");
                addPath("M 4 18 H 14");
                addPath("M 18 18 H 20");
                addPath("M 14 16 V 20");
            }
            else if (name == "Settings")
            {
                // Crisp minimal gear / cog outline
                addPath("M 12 15 A 3 3 0 1 0 12 9 A 3 3 0 1 0 12 15 Z");
                addPath("M 19.4 15 A 1.65 1.65 0 0 0 19.73 16.82 L 19.79 16.88 A 2 2 0 1 1 16.96 19.71 L 16.9 19.65 A 1.65 1.65 0 0 0 15.08 19.32 A 1.65 1.65 0 0 0 14 20.83 V 21 A 2 2 0 1 1 10 21 V 20.91 A 1.65 1.65 0 0 0 8.92 19.4 A 1.65 1.65 0 0 0 7.1 19.73 L 7.04 19.79 A 2 2 0 1 1 4.21 16.96 L 4.27 16.9 A 1.65 1.65 0 0 0 4.6 15.08 A 1.65 1.65 0 0 0 3.09 14 H 3 A 2 2 0 1 1 3 10 H 3.09 A 1.65 1.65 0 0 0 4.6 8.92 A 1.65 1.65 0 0 0 4.27 7.1 L 4.21 7.04 A 2 2 0 1 1 7.04 4.21 L 7.1 4.27 A 1.65 1.65 0 0 0 8.92 4.6 H 9 A 1.65 1.65 0 0 0 10 3.09 V 3 A 2 2 0 1 1 14 3 V 3.09 A 1.65 1.65 0 0 0 15.08 4.6 A 1.65 1.65 0 0 0 16.9 4.27 L 16.96 4.21 A 2 2 0 1 1 19.79 7.04 L 19.73 7.1 A 1.65 1.65 0 0 0 19.4 8.92 V 9 A 1.65 1.65 0 0 0 20.91 10 H 21 A 2 2 0 1 1 21 14 H 20.91 A 1.65 1.65 0 0 0 19.4 15 Z");
            }
            else if (name == "Pin")
            {
                addPath("M 12 17 V 22");
                addPath("M 5 17 H 19 V 15 L 17 13 V 7 L 18 5 H 6 L 7 7 V 13 L 5 15 Z");
            }
            else if (name == "Close")
            {
                addPath("M 6 6 L 18 18");
                addPath("M 18 6 L 6 18");
            }
            else if (name == "Volume")
            {
                // Crisp speaker outline with sound waves (matches reference)
                addPath("M 11 5 L 6 9 H 3 V 15 H 6 L 11 19 Z");
                addPath("M 15.5 8.5 A 5 5 0 0 1 15.5 15.5");
                addPath("M 18.5 5.5 A 9 9 0 0 1 18.5 18.5");
            }

            return new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = c
            };
        }

        private void UpdatePinVisual()
        {
            if (_pinBtn == null) return;
            _pinBtn.Background = _isPinnedOpen ? _theme.AccentSoft : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            _pinBtn.BorderBrush = _isPinnedOpen ? _theme.Accent : Brushes.Transparent;
            _pinBtn.BorderThickness = new Thickness(_isPinnedOpen ? 1 : 0);
        }

        // ---- HOME TAB: Media + Lyrics + Weather + Clock + Quick Vol ----
        private FrameworkElement BuildHomeTab()
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.65, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left: Now Playing Card
            Border mediaCard = MakeCard();
            Grid mg = new Grid { Margin = new Thickness(14) };
            mg.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            mg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Main Media view
            _mediaMainPanel = new StackPanel();
            Grid topRow = new Grid();
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Album art with ambient blur glow behind
            Grid artHost = new Grid { Width = 78, Height = 78, Margin = new Thickness(0, 0, 14, 0) };
            _mediaArtGlow = new Image
            {
                Width = 78, Height = 78, Stretch = Stretch.UniformToFill, Opacity = 0.55,
                Effect = new BlurEffect { Radius = 18 }
            };
            _mediaArtImg = new Image { Width = 78, Height = 78, Stretch = Stretch.UniformToFill };
            Border artClip = new Border
            {
                Width = 78, Height = 78, CornerRadius = new CornerRadius(14),
                ClipToBounds = true,
                Background = new LinearGradientBrush(Color.FromArgb(90, 80, 120, 220), Color.FromArgb(90, 140, 70, 200), 45),
                Child = _mediaArtImg
            };
            artHost.Children.Add(_mediaArtGlow);
            artHost.Children.Add(artClip);
            Grid.SetColumn(artHost, 0);

            StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _mediaSource = new TextBlock { Text = "MEDIA", FontSize = 9.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 3) };
            _mediaTitle = new TextBlock { Text = "Nothing Playing", FontSize = 15, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis };
            _mediaArtist = new TextBlock { Text = "Play music in Spotify, YouTube or VLC", FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 8) };

            StackPanel eqRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 16 };
            for (int i = 0; i < 5; i++)
            {
                Rectangle bar = new Rectangle { Width = 3.2, Height = 4, RadiusX = 1.6, RadiusY = 1.6, Margin = new Thickness(0, 0, 2.5, 0), VerticalAlignment = VerticalAlignment.Bottom };
                _homeEqBars[i] = bar;
                eqRow.Children.Add(bar);
            }
            meta.Children.Add(_mediaSource);
            meta.Children.Add(_mediaTitle);
            meta.Children.Add(_mediaArtist);
            meta.Children.Add(eqRow);
            Grid.SetColumn(meta, 1);

            _lyricsToggleBtn = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 5, 8, 5),
                VerticalAlignment = VerticalAlignment.Top,
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                Child = new TextBlock { Text = "Lyrics", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White }
            };
            _lyricsToggleBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                _showLyrics = !_showLyrics;
                _mediaMainPanel.Visibility = _showLyrics ? Visibility.Collapsed : Visibility.Visible;
                _lyricsScroll.Visibility = _showLyrics ? Visibility.Visible : Visibility.Collapsed;
                _lyricsToggleBtn.Background = _showLyrics ? _theme.AccentSoft : new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
                if (_showLyrics)
                {
                    _media.EnsureLyricsForCurrent();
                    RenderLyricsUI();
                }
            };
            Grid.SetColumn(_lyricsToggleBtn, 2);

            topRow.Children.Add(artHost);
            topRow.Children.Add(meta);
            topRow.Children.Add(_lyricsToggleBtn);
            _mediaMainPanel.Children.Add(topRow);

            // Scrub bar
            _seekTrack = new Border
            {
                Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 14, 0, 4),
                Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                Cursor = Cursors.Hand
            };
            _seekFill = new Rectangle { Height = 6, RadiusX = 3, RadiusY = 3, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _seekTrack.Child = _seekFill;
            _seekTrack.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                _draggingSeek = true;
                SeekByClick(ev.GetPosition(_seekTrack).X);
            };
            _seekTrack.MouseLeftButtonUp += delegate { _draggingSeek = false; };
            _mediaMainPanel.Children.Add(_seekTrack);

            Grid timeRow = new Grid();
            _mediaPosTxt = new TextBlock { Text = "0:00", FontSize = 10, HorizontalAlignment = HorizontalAlignment.Left };
            _mediaDurTxt = new TextBlock { Text = "0:00", FontSize = 10, HorizontalAlignment = HorizontalAlignment.Right };
            timeRow.Children.Add(_mediaPosTxt);
            timeRow.Children.Add(_mediaDurTxt);
            _mediaMainPanel.Children.Add(timeRow);

            // Lyrics Scroll Panel (toggled via Lyrics button)
            _lyricsPanel = new StackPanel();
            _lyricsScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                Height = 132,
                Visibility = Visibility.Collapsed,
                Content = _lyricsPanel
            };

            Grid topStack = new Grid();
            topStack.Children.Add(_mediaMainPanel);
            topStack.Children.Add(_lyricsScroll);
            Grid.SetRow(topStack, 0);

            // Playback controls row + mini lyrics toggle when inside lyrics mode
            Grid ctrlRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel transport = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border prevBtn = MakeIconCircle("⏮", 32, delegate { _media.PrevTrack(); });
            _playBtnGlyph = new TextBlock { Text = "▶", FontSize = 14, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Border playBtn = new Border
            {
                Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Margin = new Thickness(10, 0, 10, 0),
                Background = Brushes.White, Cursor = Cursors.Hand, Child = _playBtnGlyph
            };
            playBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; _media.TogglePlayPause(); };
            Border nextBtn = MakeIconCircle("⏭", 32, delegate { _media.NextTrack(); });
            transport.Children.Add(prevBtn);
            transport.Children.Add(playBtn);
            transport.Children.Add(nextBtn);
            Grid.SetColumn(transport, 0);

            // Mini Volume bar on right
            StackPanel volRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            volRow.Children.Add(new Border { Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Child = BuildNavIcon("Volume", 14) });
            _homeVolSlider = MakeModernSlider(90);
            _homeVolSlider.Value = CoreAudio.GetMasterVolume();
            _homeVolSlider.ValueChanged += delegate
            {
                if (_draggingVolume || _homeVolSlider.IsMouseOver)
                {
                    CoreAudio.SetMasterVolume(_homeVolSlider.Value);
                    _homeVolPct.Text = Math.Round(_homeVolSlider.Value * 100) + "%";
                }
            };
            _homeVolSlider.PreviewMouseLeftButtonDown += delegate { _draggingVolume = true; };
            _homeVolSlider.PreviewMouseLeftButtonUp += delegate { _draggingVolume = false; };
            _homeVolPct = new TextBlock { Text = Math.Round(_homeVolSlider.Value * 100) + "%", FontSize = 10.5, Width = 32, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            volRow.Children.Add(_homeVolSlider);
            volRow.Children.Add(_homeVolPct);
            Grid.SetColumn(volRow, 2);

            ctrlRow.Children.Add(transport);
            ctrlRow.Children.Add(volRow);
            Grid.SetRow(ctrlRow, 1);

            mg.Children.Add(topStack);
            mg.Children.Add(ctrlRow);
            mediaCard.Child = mg;
            Grid.SetColumn(mediaCard, 0);

            // Right column: Clock card + Weather card + quick Mic Mute pill
            Grid rightCol = new Grid();
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(rightCol, 2);

            Border clockCard = MakeCard();
            StackPanel cp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 10, 14, 10) };
            _homeClock = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontSize = 32, FontWeight = FontWeights.Bold };
            _homeDate = new TextBlock { Text = DateTime.Now.ToString("ddd, MMM d"), FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };
            cp.Children.Add(_homeClock);
            cp.Children.Add(_homeDate);
            clockCard.Child = cp;
            Grid.SetRow(clockCard, 0);

            Border weatherCard = MakeCard();
            Grid wg = new Grid { Margin = new Thickness(14, 10, 14, 10), VerticalAlignment = VerticalAlignment.Center };
            wg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            wg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _homeWeatherIcon = new TextBlock { Text = "🌤", FontSize = 28, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            StackPanel wp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _homeWeatherTemp = new TextBlock { Text = "--°", FontSize = 22, FontWeight = FontWeights.Bold };
            _homeWeatherMeta = new TextBlock { Text = _config.WeatherCity, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            wp.Children.Add(_homeWeatherTemp);
            wp.Children.Add(_homeWeatherMeta);
            Grid.SetColumn(_homeWeatherIcon, 0);
            Grid.SetColumn(wp, 1);
            wg.Children.Add(_homeWeatherIcon);
            wg.Children.Add(wp);
            weatherCard.Child = wg;
            weatherCard.Cursor = Cursors.Hand;
            weatherCard.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; RefreshWeather(); };
            Grid.SetRow(weatherCard, 2);

            rightCol.Children.Add(clockCard);
            rightCol.Children.Add(weatherCard);

            g.Children.Add(mediaCard);
            g.Children.Add(rightCol);
            return g;
        }

        private void SeekByClick(double x)
        {
            MediaSnapshot snap = _media.Current;
            if (!snap.HasSession || snap.Duration.TotalSeconds <= 1 || _seekTrack.ActualWidth <= 0) return;
            double ratio = Math.Max(0, Math.Min(1, x / _seekTrack.ActualWidth));
            TimeSpan target = TimeSpan.FromSeconds(snap.Duration.TotalSeconds * ratio);
            _media.SeekTo(target);
        }

        // ---- PERFORMANCE TAB: Live CPU/GPU/RAM, Power Modes, Ethernet & Wi-Fi ----
        private FrameworkElement BuildPerfTab()
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.12, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left: Live Hardware Usage Card
            Border hwCard = MakeCard();
            Grid hwGrid = new Grid { Margin = new Thickness(12, 10, 12, 10) };
            hwGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            hwGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel hwp = new StackPanel();
            hwp.Children.Add(new TextBlock { Text = "LIVE HARDWARE", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = _theme.TextSecondary, Margin = new Thickness(0, 0, 0, 8) });
            hwp.Children.Add(MakeStatBar("CPU", out _perfCpuVal, out _perfCpuBar, _theme.Accent));
            hwp.Children.Add(MakeStatBar("RAM", out _perfRamVal, out _perfRamBar, Color.FromRgb(168, 120, 255)));
            hwp.Children.Add(MakeStatBar("GPU", out _perfGpuVal, out _perfGpuBar, Color.FromRgb(80, 224, 156)));
            _perfGpuName = new TextBlock { Text = "Polling GPU...", FontSize = 8.5, Foreground = _theme.TextSecondary, Margin = new Thickness(0, -3, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
            hwp.Children.Add(_perfGpuName);
            _perfBatRow = MakeStatBar("BATTERY", out _perfBatVal, out _perfBatBar, Color.FromRgb(255, 198, 92));
            _perfBatRow.Visibility = Visibility.Collapsed;
            hwp.Children.Add(_perfBatRow);
            Grid.SetRow(hwp, 0);

            UniformGrid hwActions = new UniformGrid { Columns = 2, Margin = new Thickness(0, 6, 0, 0) };
            hwActions.Children.Add(MakeActionTile("▤ Task Mgr", delegate { try { Process.Start("taskmgr.exe"); } catch { } }));
            hwActions.Children.Add(MakeActionTile("✕ End Task", delegate { new EndTaskWindow(_theme).Show(); }));
            Grid.SetRow(hwActions, 1);

            hwGrid.Children.Add(hwp);
            hwGrid.Children.Add(hwActions);
            hwCard.Child = hwGrid;
            Grid.SetColumn(hwCard, 0);

            // Right: Performance Modes (top) + Network Card (bottom)
            Grid rightCol = new Grid();
            rightCol.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(rightCol, 2);

            Border modeCard = MakeCard();
            StackPanel mp = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };
            mp.Children.Add(new TextBlock { Text = "PERFORMANCE MODE", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = _theme.TextSecondary, Margin = new Thickness(0, 0, 0, 6) });
            UniformGrid modeGrid = new UniformGrid { Columns = 2 };
            modeGrid.Children.Add(MakePowerModeTile("🍃 Power Saver", NativeInterop.POWER_SAVER_GUID, "Power Saver"));
            modeGrid.Children.Add(MakePowerModeTile("⚖ Balanced", NativeInterop.POWER_BALANCED_GUID, "Balanced"));
            modeGrid.Children.Add(MakePowerModeTile("⚡ High Perf", NativeInterop.POWER_HIGH_PERF_GUID, "High Performance"));
            modeGrid.Children.Add(MakePowerModeTile("🚀 Ultimate", NativeInterop.POWER_ULTIMATE_GUID, "Ultimate Performance"));
            mp.Children.Add(modeGrid);
            modeCard.Child = mp;
            Grid.SetRow(modeCard, 0);

            Border netCard = MakeCard();
            StackPanel np = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };
            Grid netHdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            netHdr.Children.Add(new TextBlock { Text = "NETWORK", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = _theme.TextSecondary, VerticalAlignment = VerticalAlignment.Center });
            StackPanel netSpeeds = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            _perfNetDown = new TextBlock { Text = "↓ 0K/s", FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = _theme.Success, Margin = new Thickness(0, 0, 8, 0) };
            _perfNetUp = new TextBlock { Text = "↑ 0K/s", FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = _theme.Accent };
            netSpeeds.Children.Add(_perfNetDown);
            netSpeeds.Children.Add(_perfNetUp);
            netHdr.Children.Add(netSpeeds);
            np.Children.Add(netHdr);

            np.Children.Add(MakeNetRow("Ethernet", out _perfEthDot, out _perfEthMeta, delegate { NativeInterop.OpenUri("ms-settings:network-ethernet"); }));
            np.Children.Add(MakeNetRow("Wi-Fi", out _perfWifiDot, out _perfWifiMeta, delegate { NativeInterop.OpenUri("ms-settings:network-wifi"); }));

            UniformGrid netBtns = new UniformGrid { Columns = 3, Margin = new Thickness(0, 4, 0, 0) };
            netBtns.Children.Add(MakeActionTile("📶 Wi-Fi", delegate { NativeInterop.OpenUri("ms-settings:network-wifi"); }));
            netBtns.Children.Add(MakeActionTile("🔌 Ethernet", delegate { NativeInterop.OpenUri("ms-settings:network-ethernet"); }));
            netBtns.Children.Add(MakeActionTile("⚙ Adapters", delegate { try { Process.Start("ncpa.cpl"); } catch { } }));
            np.Children.Add(netBtns);

            netCard.Child = np;
            Grid.SetRow(netCard, 2);

            rightCol.Children.Add(modeCard);
            rightCol.Children.Add(netCard);

            g.Children.Add(hwCard);
            g.Children.Add(rightCol);
            return g;
        }

        private Border MakePowerModeTile(string label, string guid, string friendlyName)
        {
            string gLower = guid.ToLowerInvariant();
            Border b = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = _theme.SurfaceCard,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(2.5),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = label, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = _theme.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis }
            };
            b.MouseEnter += delegate { if (_activePowerGuid != gLower) b.Background = _theme.SurfaceHover; };
            b.MouseLeave += delegate { if (_activePowerGuid != gLower) b.Background = _theme.SurfaceCard; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                bool ok = NativeInterop.SetPowerPlan(gLower, friendlyName);
                if (ok)
                {
                    _activePowerGuid = gLower;
                    UpdatePowerModeVisuals();
                    ShowToast("⚡", friendlyName, "Power plan activated");
                }
                else
                {
                    ShowToast("⚠", "Plan unavailable", "Open Windows Power Options");
                }
            };
            _powerModeBtns[gLower] = b;
            return b;
        }

        private Border MakeNetRow(string title, out Ellipse dot, out TextBlock meta, Action onClick)
        {
            dot = new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(Color.FromRgb(120, 125, 138)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            TextBlock nameTxt = new TextBlock { Text = title, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = _theme.TextPrimary, VerticalAlignment = VerticalAlignment.Center };
            meta = new TextBlock { Text = "Disconnected", FontSize = 9.5, Foreground = _theme.TextSecondary, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid row = new Grid();
            StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(dot);
            left.Children.Add(nameTxt);
            row.Children.Add(left);
            row.Children.Add(meta);
            Border b = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = _theme.SurfaceCard,
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 0, 0, 5),
                Cursor = Cursors.Hand,
                Child = row
            };
            b.MouseEnter += delegate { b.Background = _theme.SurfaceHover; };
            b.MouseLeave += delegate { b.Background = _theme.SurfaceCard; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; onClick(); };
            return b;
        }

        private void RefreshPerfState()
        {
            _activePowerGuid = NativeInterop.GetActivePowerPlanGuid();
            UpdatePowerModeVisuals();
            UpdateNetworkUI();
        }

        private void UpdatePowerModeVisuals()
        {
            foreach (var kv in _powerModeBtns)
            {
                bool active = kv.Key == _activePowerGuid;
                kv.Value.Background = active ? _theme.AccentSoft : _theme.SurfaceCard;
                kv.Value.BorderBrush = active ? _theme.Accent : Brushes.Transparent;
            }
        }

        private void UpdateNetworkUI()
        {
            if (_perfEthMeta == null || _perfWifiMeta == null) return;
            NativeInterop.NetworkSummary net = NativeInterop.ReadNetworkSummary();
            Brush upBrush = _theme.Success;
            Brush downBrush = new SolidColorBrush(Color.FromRgb(120, 125, 138));

            _perfEthDot.Fill = net.Ethernet.Connected ? upBrush : downBrush;
            _perfEthMeta.Text = net.Ethernet.Connected
                ? (net.Ethernet.SpeedText + (string.IsNullOrEmpty(net.Ethernet.Ip) ? "" : "  •  " + net.Ethernet.Ip))
                : "Disconnected";

            _perfWifiDot.Fill = net.Wifi.Connected ? upBrush : downBrush;
            _perfWifiMeta.Text = net.Wifi.Connected
                ? (net.Wifi.SpeedText + (string.IsNullOrEmpty(net.Wifi.Ip) ? "" : "  •  " + net.Wifi.Ip))
                : "Disconnected";
        }

        // ---- SYSTEM TAB: Audio Switcher, Mic Mute, Live Stats, Quick Actions ----
        private FrameworkElement BuildSystemTab()
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left: Audio + Mic + Stats
            StackPanel leftStack = new StackPanel();

            Border audioCard = MakeCard();
            audioCard.Margin = new Thickness(0, 0, 0, 8);
            StackPanel ap = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };

            Grid vRow = new Grid();
            vRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            vRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            vRow.Children.Add(new Border { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Child = BuildNavIcon("Volume", 15) });
            _sysVolSlider = MakeModernSlider(0);
            _sysVolSlider.Value = CoreAudio.GetMasterVolume();
            _sysVolSlider.HorizontalAlignment = HorizontalAlignment.Stretch;
            _sysVolSlider.ValueChanged += delegate
            {
                if (_draggingVolume || _sysVolSlider.IsMouseOver)
                {
                    CoreAudio.SetMasterVolume(_sysVolSlider.Value);
                    _sysVolPct.Text = Math.Round(_sysVolSlider.Value * 100) + "%";
                }
            };
            _sysVolSlider.PreviewMouseLeftButtonDown += delegate { _draggingVolume = true; };
            _sysVolSlider.PreviewMouseLeftButtonUp += delegate { _draggingVolume = false; };
            Grid.SetColumn(_sysVolSlider, 1);
            _sysVolPct = new TextBlock { Text = Math.Round(_sysVolSlider.Value * 100) + "%", FontSize = 11, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_sysVolPct, 2);
            vRow.Children.Add(_sysVolSlider);
            vRow.Children.Add(_sysVolPct);
            ap.Children.Add(vRow);

            // Global Mic Mute button
            _sysMicBtn = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 8, 0, 6), Cursor = Cursors.Hand };
            Grid micG = new Grid();
            _sysMicStatus = new TextBlock { Text = "Mic Active  •  Ctrl+Alt+M", FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            _sysMicTimer = new TextBlock { Text = "", FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            micG.Children.Add(_sysMicStatus);
            micG.Children.Add(_sysMicTimer);
            _sysMicBtn.Child = micG;
            _sysMicBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; ToggleMicMuteAction(); };
            ap.Children.Add(_sysMicBtn);

            ap.Children.Add(new TextBlock { Text = "OUTPUT DEVICES", FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = _theme.TextSecondary, Margin = new Thickness(0, 4, 0, 3) });
            _audioOutList = new StackPanel();
            ap.Children.Add(new ScrollViewer { MaxHeight = 62, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _audioOutList });
            _audioInList = new StackPanel();
            audioCard.Child = ap;
            leftStack.Children.Add(audioCard);

            // Stats card
            Border statsCard = MakeCard();
            StackPanel stp = new StackPanel { Margin = new Thickness(12, 9, 12, 9) };
            stp.Children.Add(MakeStatBar("CPU", out _statCpuVal, out _statCpuBar, _theme.Accent));
            stp.Children.Add(MakeStatBar("RAM", out _statRamVal, out _statRamBar, Color.FromRgb(168, 120, 255)));
            _statGpuRow = MakeStatBar("GPU", out _statGpuVal, out _statGpuBar, Color.FromRgb(80, 224, 156));
            _statGpuRow.Visibility = Visibility.Collapsed;
            stp.Children.Add(_statGpuRow);
            _statBatRow = MakeStatBar("BAT", out _statBatVal, out _statBatBar, Color.FromRgb(255, 198, 92));
            _statBatRow.Visibility = Visibility.Collapsed;
            stp.Children.Add(_statBatRow);
            statsCard.Child = stp;
            leftStack.Children.Add(statsCard);
            Grid.SetColumn(leftStack, 0);

            // Right: Quick Actions + Pinned Shortcuts
            Border rightCard = MakeCard();
            StackPanel rp = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };
            rp.Children.Add(new TextBlock { Text = "QUICK ACTIONS", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = _theme.TextSecondary, Margin = new Thickness(0, 0, 0, 6) });
            UniformGrid actions = new UniformGrid { Columns = 2 };
            actions.Children.Add(MakeActionTile("✂ Screenshot", delegate { Collapse(); System.Threading.ThreadPool.QueueUserWorkItem(delegate { System.Threading.Thread.Sleep(220); NativeInterop.TriggerScreenshot(); }); }));
            actions.Children.Add(MakeActionTile("▦ Game Strip", delegate { ToggleGameStripManual(); }));
            actions.Children.Add(MakeActionTile("📶 Wi-Fi", delegate { NativeInterop.OpenUri("ms-settings:network-wifi"); }));
            actions.Children.Add(MakeActionTile("ᛒ Bluetooth", delegate { NativeInterop.OpenUri("ms-settings:bluetooth"); }));
            actions.Children.Add(MakeActionTile("☾ Night Light", delegate { NativeInterop.OpenUri("ms-settings:nightlight"); }));
            actions.Children.Add(MakeActionTile("▤ Task Mgr", delegate { try { Process.Start("taskmgr.exe"); } catch { } }));
            actions.Children.Add(MakeActionTile("♪ Sound", delegate { NativeInterop.OpenUri("ms-settings:sound"); }));
            actions.Children.Add(MakeActionTile("🔒 Lock PC", delegate { NativeInterop.LockWorkStation(); }));
            rp.Children.Add(actions);

            Border endTaskBtn = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(185, 220, 68, 68)),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(2.5, 5, 2.5, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = "✕ End Task...",
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            endTaskBtn.MouseEnter += delegate { endTaskBtn.Background = new SolidColorBrush(Color.FromRgb(235, 75, 75)); };
            endTaskBtn.MouseLeave += delegate { endTaskBtn.Background = new SolidColorBrush(Color.FromArgb(185, 220, 68, 68)); };
            endTaskBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                new EndTaskWindow(_theme).Show();
            };
            rp.Children.Add(endTaskBtn);

            rp.Children.Add(new TextBlock { Text = "PINNED LAUNCHER", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = _theme.TextSecondary, Margin = new Thickness(0, 8, 0, 5) });
            _shortcutsGrid = new UniformGrid { Columns = 2 };
            rp.Children.Add(_shortcutsGrid);
            rightCard.Child = rp;
            Grid.SetColumn(rightCard, 2);

            g.Children.Add(leftStack);
            g.Children.Add(rightCard);
            return g;
        }

        private StackPanel MakeStatBar(string label, out TextBlock valText, out Rectangle fillBar, object colorOrBrush)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            Grid row = new Grid();
            row.Children.Add(new TextBlock { Text = label, FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = _theme.TextSecondary });
            valText = new TextBlock { Text = "--%", FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = _theme.TextPrimary, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(valText);
            Border track = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)), Margin = new Thickness(0, 3, 0, 0) };
            Brush b = colorOrBrush is Brush ? (Brush)colorOrBrush : new SolidColorBrush((Color)colorOrBrush);
            fillBar = new Rectangle { Height = 5, RadiusX = 2.5, RadiusY = 2.5, HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Fill = b };
            track.Child = fillBar;
            sp.Children.Add(row);
            sp.Children.Add(track);
            return sp;
        }

        private Border MakeActionTile(string label, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = _theme.SurfaceCard,
                Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(2.5),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = label, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = _theme.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis }
            };
            b.MouseEnter += delegate { b.Background = _theme.SurfaceHover; };
            b.MouseLeave += delegate { b.Background = _theme.SurfaceCard; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; onClick(); };
            return b;
        }

        private void RefreshAudioDevices()
        {
            if (_audioOutList == null) return;
            _audioOutList.Children.Clear();
            List<AudioDeviceItem> outputs = CoreAudio.ListDevices(false);
            foreach (AudioDeviceItem dev in outputs)
            {
                AudioDeviceItem captured = dev;
                Border b = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = captured.IsDefault ? _theme.AccentSoft : new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 0, 3),
                    Cursor = Cursors.Hand
                };
                b.Child = new TextBlock
                {
                    Text = (captured.IsDefault ? "● " : "○ ") + captured.Name,
                    FontSize = 10,
                    FontWeight = captured.IsDefault ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = captured.IsDefault ? _theme.TextPrimary : _theme.TextSecondary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
                {
                    ev.Handled = true;
                    CoreAudio.SetDefaultDevice(captured.Id);
                    RefreshAudioDevices();
                };
                _audioOutList.Children.Add(b);
            }
        }

        private void RefreshShortcutsUI()
        {
            if (_shortcutsGrid == null) return;
            _shortcutsGrid.Children.Clear();
            foreach (PinnedShortcut sc in _config.Shortcuts)
            {
                PinnedShortcut captured = sc;
                _shortcutsGrid.Children.Add(MakeActionTile(captured.Glyph + " " + captured.Label, delegate { NativeInterop.OpenUri(captured.Target); }));
            }
        }

        private void ToggleMicMuteAction()
        {
            _micMuted = CoreAudio.ToggleMicMute();
            if (_micMuted)
            {
                _micMuteStart = DateTime.Now;
                ShowToast("🎙", "Microphone Muted", "All active microphones silenced");
            }
            else
            {
                _micMuteStart = DateTime.MinValue;
                ShowToast("🎙", "Microphone Live", "Audio input restored");
            }
            UpdateMicVisuals();
        }

        private void UpdateMicVisuals()
        {
            _colMicBadge.Visibility = _micMuted ? Visibility.Visible : Visibility.Collapsed;
            if (_sysMicBtn != null)
            {
                _sysMicBtn.Background = _micMuted
                    ? new SolidColorBrush(Color.FromArgb(65, 255, 72, 92))
                    : new SolidColorBrush(Color.FromArgb(36, 72, 224, 152));
                _sysMicStatus.Text = _micMuted ? "🔇 Mic Muted Globally  (Ctrl+Alt+M)" : "🎙 Mic Active  (Ctrl+Alt+M)";
                _sysMicStatus.Foreground = Brushes.White;
            }
        }

        // ---- SETTINGS TAB (Edit Everything: Dock, Notch, Glass, General) ----
        private FrameworkElement BuildSettingsTab()
        {
            Border card = MakeCard();
            Grid root = new Grid { Margin = new Thickness(14, 10, 14, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Sub-tab pill bar + quick Reset button on right
            Grid subBar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            subBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            subBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel pills = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[] subs = new string[] { "Dock", "Notch", "Glass", "Wallpaper", "General" };
            string[] subLabels = new string[] { "Dock / Taskbar", "Notch", "Liquid Glass", "Wallpaper", "General" };
            _settingsSubBtns.Clear();
            for (int i = 0; i < subs.Length; i++)
            {
                string key = subs[i];
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 5, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = subLabels[i], FontSize = 11, FontWeight = FontWeights.SemiBold }
                };
                pill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; SelectSettingsSubTab(key); };
                _settingsSubBtns[key] = pill;
                pills.Children.Add(pill);
            }
            Grid.SetColumn(pills, 0);

            Button resetBtn = MakeSmallPillButton("Reset Defaults", delegate { ResetSettingsDefaults(); });
            Grid.SetColumn(resetBtn, 1);

            subBar.Children.Add(pills);
            subBar.Children.Add(resetBtn);
            Grid.SetRow(subBar, 0);

            _settingsBody = new Grid();
            Grid.SetRow(_settingsBody, 1);

            RebuildSettingsSubPages();

            root.Children.Add(subBar);
            root.Children.Add(_settingsBody);
            card.Child = root;
            SelectSettingsSubTab(_activeSettingsSub);
            UpdateSettingsVisuals();
            return card;
        }

        private void RebuildSettingsSubPages()
        {
            _themeSwatches.Clear();
            _settingsSubPages.Clear();
            _settingsBody.Children.Clear();

            _settingsSubPages["Dock"] = BuildSettingsDockPage();
            _settingsSubPages["Notch"] = BuildSettingsNotchPage();
            _settingsSubPages["Glass"] = BuildSettingsGlassPage();
            _settingsSubPages["Wallpaper"] = BuildSettingsWallpaperPage();
            _settingsSubPages["General"] = BuildSettingsGeneralPage();

            foreach (var kv in _settingsSubPages)
                _settingsBody.Children.Add(kv.Value);
            SelectSettingsSubTab(_activeSettingsSub);
            UpdateSettingsVisuals();
        }

        private void SelectSettingsSubTab(string name)
        {
            _activeSettingsSub = name;
            foreach (var kv in _settingsSubPages)
                kv.Value.Visibility = (kv.Key == name) ? Visibility.Visible : Visibility.Collapsed;
            foreach (var kv in _settingsSubBtns)
            {
                bool active = kv.Key == name;
                kv.Value.Background = active ? _theme.AccentSoft : new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
                kv.Value.BorderBrush = active ? _theme.Accent : Brushes.Transparent;
                kv.Value.BorderThickness = new Thickness(active ? 1 : 0);
                TextBlock tb = kv.Value.Child as TextBlock;
                if (tb != null) tb.Foreground = active ? _theme.TextPrimary : _theme.TextSecondary;
            }
        }

        private Grid MakeTwoColSettingsGrid(out StackPanel left, out StackPanel right)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            left = new StackPanel();
            right = new StackPanel();
            Grid.SetColumn(left, 0);
            Grid.SetColumn(right, 2);
            g.Children.Add(left);
            g.Children.Add(right);
            return g;
        }

        private FrameworkElement BuildSettingsDockPage()
        {
            StackPanel left, right;
            Grid g = MakeTwoColSettingsGrid(out left, out right);

            left.Children.Add(MakeSectionLabel("DOCK SIZE & SPACING"));
            AddSliderSetting(left, "Icon size", 28, 68, _config.DockIconSize,
                delegate(double v) { return Math.Round(v) + " px"; },
                delegate(double v) { _config.DockIconSize = Math.Round(v); ConfigStore.Save(_config); if (_dock != null) _dock.ApplyDockSettings(); });

            AddSliderSetting(left, "Hover magnification", 0, 0.90, _config.DockMagnification,
                delegate(double v) { return v <= 0.01 ? "Off" : ("+" + Math.Round(v * 100) + "%"); },
                delegate(double v) { _config.DockMagnification = Math.Round(v, 2); ConfigStore.Save(_config); if (_dock != null) _dock.ApplyDockSettings(); });

            AddSliderSetting(left, "Icon spacing", 2, 16, _config.DockIconGap,
                delegate(double v) { return Math.Round(v) + " px"; },
                delegate(double v) { _config.DockIconGap = Math.Round(v); ConfigStore.Save(_config); if (_dock != null) _dock.ApplyDockSettings(); });

            AddSliderSetting(left, "Bottom offset", 0, 32, _config.DockBottomMargin,
                delegate(double v) { return Math.Round(v) + " px"; },
                delegate(double v) { _config.DockBottomMargin = Math.Round(v); ConfigStore.Save(_config); if (_dock != null) _dock.ApplyDockSettings(); });

            right.Children.Add(MakeSectionLabel("DOCK BEHAVIOR"));

            // Synced with Tray menu
            Grid dockRow = new Grid { Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand };
            dockRow.Children.Add(new TextBlock { Text = "macOS Liquid Glass Dock", FontSize = 11.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            _dockToggleKnob = new Ellipse { Width = 14, Height = 14, Fill = Brushes.White, HorizontalAlignment = _config.MacDockEnabled ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(2) };
            _dockToggleTrack = new Border { Width = 34, Height = 18, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Right, Background = _config.MacDockEnabled ? _theme.Accent : new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), Child = _dockToggleKnob };
            dockRow.Children.Add(_dockToggleTrack);
            dockRow.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; ToggleMacDockAction(); };
            right.Children.Add(dockRow);

            right.Children.Add(MakeToggleRow("Auto-hide in fullscreen", _config.DockAutoHideFullscreen, delegate(bool v)
            {
                _config.DockAutoHideFullscreen = v;
                ConfigStore.Save(_config);
                if (_dock != null) _dock.SetFullscreenHidden(_isFullscreen);
                if (_liveWallpaper != null) _liveWallpaper.SetFullscreenPaused(_isFullscreen);
            }));
            right.Children.Add(MakeToggleRow("Hover name tooltips", _config.DockShowTooltips, delegate(bool v)
            {
                _config.DockShowTooltips = v;
                ConfigStore.Save(_config);
                if (_dock != null) _dock.ApplyDockSettings();
            }));
            right.Children.Add(MakeToggleRow("Launch bounce animation", _config.DockLaunchBounce, delegate(bool v)
            {
                _config.DockLaunchBounce = v;
                ConfigStore.Save(_config);
            }));

            right.Children.Add(new TextBlock
            {
                Text = "All Dock changes apply live. Toggle off or quit NotchFlow anytime to restore the Windows taskbar.",
                FontSize = 9.5, LineHeight = 14, TextWrapping = TextWrapping.Wrap,
                Foreground = _theme.TextSecondary, Margin = new Thickness(0, 8, 0, 0)
            });

            return g;
        }

        private FrameworkElement BuildSettingsNotchPage()
        {
            StackPanel left, right;
            Grid g = MakeTwoColSettingsGrid(out left, out right);

            left.Children.Add(MakeSectionLabel("GEOMETRY"));
            StackPanel modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            _modeNotchBtn = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Child = new TextBlock { Text = "Screen Notch", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White } };
            _modeIslandBtn = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 6, 12, 6), Cursor = Cursors.Hand, Child = new TextBlock { Text = "Floating Island", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White } };
            _modeNotchBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; _config.IslandMode = "Notch"; ConfigStore.Save(_config); UpdateGeometry(_currentW, _currentH); UpdateSettingsVisuals(); };
            _modeIslandBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; _config.IslandMode = "Island"; ConfigStore.Save(_config); UpdateGeometry(_currentW, _currentH); UpdateSettingsVisuals(); };
            modes.Children.Add(_modeNotchBtn);
            modes.Children.Add(_modeIslandBtn);
            left.Children.Add(modes);

            left.Children.Add(MakeSectionLabel("COLLAPSED PILL SIZE"));
            AddSliderSetting(left, "Width", 160, 340, _config.CollapsedWidth,
                delegate(double v) { return Math.Round(v) + " px"; },
                delegate(double v) { _config.CollapsedWidth = (int)Math.Round(v); ConfigStore.Save(_config); if (!_isExpanded && !_isToastActive) UpdateGeometry(_config.CollapsedWidth, _config.CollapsedHeight); });

            AddSliderSetting(left, "Height", 28, 48, _config.CollapsedHeight,
                delegate(double v) { return Math.Round(v) + " px"; },
                delegate(double v) { _config.CollapsedHeight = (int)Math.Round(v); ConfigStore.Save(_config); if (!_isExpanded && !_isToastActive) UpdateGeometry(_config.CollapsedWidth, _config.CollapsedHeight); });

            right.Children.Add(MakeSectionLabel("NOTCH BEHAVIOR"));
            right.Children.Add(MakeToggleRow("Game Strip in fullscreen", _config.GameStripFullscreen, delegate(bool v) { _config.GameStripFullscreen = v; ConfigStore.Save(_config); }));
            right.Children.Add(MakeToggleRow("Auto-hide in fullscreen", _config.AutoHideFullscreen, delegate(bool v) { _config.AutoHideFullscreen = v; ConfigStore.Save(_config); }));
            right.Children.Add(MakeToggleRow("Show clock when idle", _config.ShowClockIdle, delegate(bool v) { _config.ShowClockIdle = v; ConfigStore.Save(_config); }));

            return g;
        }

        private FrameworkElement BuildSettingsGlassPage()
        {
            StackPanel left, right;
            Grid g = MakeTwoColSettingsGrid(out left, out right);

            left.Children.Add(MakeSectionLabel("THEME (NOTCH & DOCK)"));
            WrapPanel swatches = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            foreach (string tName in NotchTheme.Names)
            {
                string captured = tName;
                NotchTheme tObj = NotchTheme.Get(captured);
                StackPanel inner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                inner.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(tObj.SwatchColor), Stroke = Brushes.White, StrokeThickness = 0.8, Margin = new Thickness(0, 0, 7, 0) });
                inner.Children.Add(new TextBlock { Text = captured, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
                Border sw = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(11, 6, 11, 6),
                    Margin = new Thickness(0, 0, 6, 7),
                    Cursor = Cursors.Hand,
                    Child = inner
                };
                sw.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; SetTheme(captured); };
                _themeSwatches[captured] = sw;
                swatches.Children.Add(sw);
            }
            left.Children.Add(swatches);

            right.Children.Add(MakeSectionLabel("LIQUID GLASS OPTICS"));
            right.Children.Add(MakeToggleRow("Lens refraction rim", _config.GlassRefraction, delegate(bool v) { _config.GlassRefraction = v; ConfigStore.Save(_config); ApplyGlassParameters(); }));

            AddSliderSetting(right, "Glass clarity", 0.0, 1.0, _config.GlassClarity,
                delegate(double v) { return Math.Round(v * 100) + "%"; },
                delegate(double v) { _config.GlassClarity = v; ConfigStore.Save(_config); ApplyGlassParameters(); });

            AddSliderSetting(right, "Glass blur", 4.0, 34.0, _config.GlassBlur,
                delegate(double v) { return Math.Round(v) + " px"; },
                delegate(double v) { _config.GlassBlur = v; ConfigStore.Save(_config); ApplyGlassParameters(); });

            return g;
        }

        private FrameworkElement BuildSettingsWallpaperPage()
        {
            StackPanel left, right;
            Grid g = MakeTwoColSettingsGrid(out left, out right);

            left.Children.Add(MakeSectionLabel("LIVE WALLPAPER"));
            left.Children.Add(MakeToggleRow("Enable live wallpaper", _config.LiveWallpaperEnabled, delegate(bool v)
            {
                _config.LiveWallpaperEnabled = v;
                ConfigStore.Save(_config);
                if (_liveWallpaper != null) _liveWallpaper.ApplySettingsAndPlay();
                ShowToast(v ? "✦" : "○", v ? "Live Wallpaper On" : "Live Wallpaper Off",
                    string.IsNullOrWhiteSpace(_config.LiveWallpaperPath) ? "Pick a video file below" : System.IO.Path.GetFileName(_config.LiveWallpaperPath));
            }));

            TextBlock fileLabel = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(_config.LiveWallpaperPath) ? "No video selected" : System.IO.Path.GetFileName(_config.LiveWallpaperPath),
                FontSize = 11,
                Foreground = _theme.TextSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 8)
            };
            left.Children.Add(fileLabel);

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            Button browseBtn = MakeSmallPillButton("Choose Video…", delegate
            {
                Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Select Live Wallpaper Video",
                    Filter = "Video Files|*.mp4;*.wmv;*.mov;*.avi;*.mkv;*.webm|All Files|*.*"
                };
                if (dlg.ShowDialog() == true)
                {
                    _config.LiveWallpaperPath = dlg.FileName;
                    _config.LiveWallpaperEnabled = true;
                    ConfigStore.Save(_config);
                    fileLabel.Text = System.IO.Path.GetFileName(dlg.FileName);
                    if (_liveWallpaper != null) _liveWallpaper.ApplySettingsAndPlay();
                    ShowToast("✦", "Wallpaper Updated", System.IO.Path.GetFileName(dlg.FileName));
                }
            });
            browseBtn.Margin = new Thickness(0, 0, 6, 0);
            Button clearBtn = MakeSmallPillButton("Clear", delegate
            {
                _config.LiveWallpaperPath = "";
                _config.LiveWallpaperEnabled = false;
                ConfigStore.Save(_config);
                fileLabel.Text = "No video selected";
                if (_liveWallpaper != null) _liveWallpaper.StopAndHide();
                ShowToast("○", "Wallpaper Cleared", "Restored static desktop");
            });
            btnRow.Children.Add(browseBtn);
            btnRow.Children.Add(clearBtn);
            left.Children.Add(btnRow);

            left.Children.Add(new TextBlock
            {
                Text = "Supports looping MP4, WMV, MOV, AVI behind desktop icons.",
                FontSize = 10,
                Foreground = _theme.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });

            right.Children.Add(MakeSectionLabel("PLAYBACK & AUDIO"));
            right.Children.Add(MakeToggleRow("Mute video audio", _config.LiveWallpaperMuted, delegate(bool v)
            {
                _config.LiveWallpaperMuted = v;
                ConfigStore.Save(_config);
                if (_liveWallpaper != null) _liveWallpaper.UpdateAudio();
            }));
            right.Children.Add(MakeToggleRow("Pause in fullscreen apps", _config.LiveWallpaperPauseFullscreen, delegate(bool v)
            {
                _config.LiveWallpaperPauseFullscreen = v;
                ConfigStore.Save(_config);
                if (_liveWallpaper != null) _liveWallpaper.SetFullscreenPaused(_isFullscreen);
            }));

            AddSliderSetting(right, "Volume", 0.0, 1.0, _config.LiveWallpaperVolume,
                delegate(double v) { return Math.Round(v * 100) + "%"; },
                delegate(double v)
                {
                    _config.LiveWallpaperVolume = v;
                    ConfigStore.Save(_config);
                    if (_liveWallpaper != null) _liveWallpaper.UpdateAudio();
                });

            return g;
        }

        private FrameworkElement BuildSettingsGeneralPage()
        {
            StackPanel left, right;
            Grid g = MakeTwoColSettingsGrid(out left, out right);

            left.Children.Add(MakeSectionLabel("WEATHER CITY"));
            Grid cityRow = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            cityRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cityRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _cityBox = MakeDarkTextBox(_config.WeatherCity);
            _cityBox.Text = _config.WeatherCity;
            MakeTextBoxFocusable(_cityBox);
            Button setCityBtn = MakeSmallPillButton("Set", delegate
            {
                string q = (_cityBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(q)) return;
                WeatherService.GeocodeCityAsync(q, delegate(string name, double lat, double lon)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _config.WeatherCity = name;
                        _config.WeatherLat = lat;
                        _config.WeatherLon = lon;
                        ConfigStore.Save(_config);
                        RefreshWeather();
                        ShowToast("🌤", "Weather updated", name);
                    }));
                });
            });
            setCityBtn.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(setCityBtn, 1);
            cityRow.Children.Add(_cityBox);
            cityRow.Children.Add(setCityBtn);
            left.Children.Add(cityRow);

            left.Children.Add(MakeSectionLabel("STARTUP"));
            left.Children.Add(MakeToggleRow("Start with Windows", _config.StartWithWindows, delegate(bool v) { _config.StartWithWindows = v; ConfigStore.SetAutoStart(v); ConfigStore.Save(_config); }));

            right.Children.Add(MakeSectionLabel("GLOBAL HOTKEYS"));
            right.Children.Add(new TextBlock
            {
                Text = "Ctrl + Alt + N   Open / Close Island\nCtrl + Alt + M   Global Mic Mute\nCtrl + Alt + G   Toggle Game Strip",
                FontSize = 11, LineHeight = 19, Foreground = _theme.TextSecondary, Margin = new Thickness(0, 0, 0, 14)
            });

            Button quitBtn = MakeSmallPillButton("Quit NotchFlow", delegate { QuitApp(); });
            quitBtn.HorizontalAlignment = HorizontalAlignment.Left;
            right.Children.Add(quitBtn);

            return g;
        }

        private TextBlock MakeSectionLabel(string text)
        {
            return new TextBlock
            {
                Text = text, FontSize = 9.5, FontWeight = FontWeights.Bold,
                Foreground = _theme.TextSecondary, Margin = new Thickness(0, 0, 0, 7)
            };
        }

        private void AddSliderSetting(StackPanel parent, string label, double min, double max, double initial, Func<double, string> format, Action<double> onChanged)
        {
            Grid row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = _theme.TextSecondary });
            TextBlock valText = new TextBlock { Text = format(initial), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(valText);
            Slider slider = MakeModernSlider(0);
            slider.Minimum = min;
            slider.Maximum = max;
            slider.Value = Math.Max(min, Math.Min(max, initial));
            slider.Margin = new Thickness(0, 0, 0, 6);
            bool ready = true;
            slider.ValueChanged += delegate
            {
                if (!ready) return;
                valText.Text = format(slider.Value);
                onChanged(slider.Value);
            };
            parent.Children.Add(row);
            parent.Children.Add(slider);
        }

        // =====================================================================
        // APPS TAB (Running Apps Control)
        // =====================================================================
        private FrameworkElement BuildAppsTab()
        {
            Border card = MakeCard();
            card.Padding = new Thickness(14, 12, 14, 12);

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new TextBlock
            {
                Text = "RUNNING APPS", FontSize = 10, FontWeight = FontWeights.Bold,
                Foreground = _theme.TextSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0)
            });
            _appsCountTxt = new TextBlock
            {
                Text = "0 open", FontSize = 10, Foreground = _theme.Accent,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleRow.Children.Add(_appsCountTxt);
            Grid.SetColumn(titleRow, 0);

            Button refreshBtn = MakeSmallPillButton("Refresh", delegate { RefreshAppsTab(); });
            Grid.SetColumn(refreshBtn, 1);

            header.Children.Add(titleRow);
            header.Children.Add(refreshBtn);
            Grid.SetRow(header, 0);

            _appsListPanel = new StackPanel();
            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _appsListPanel
            };
            Grid.SetRow(sv, 1);

            root.Children.Add(header);
            root.Children.Add(sv);
            card.Child = root;
            return card;
        }

        private void RefreshAppsTab()
        {
            if (_appsListPanel == null) return;

            IntPtr fg = NativeInterop.GetForegroundWindow();
            uint myPid = (uint)Process.GetCurrentProcess().Id;
            List<Tuple<IntPtr, string, string, bool, bool>> apps = new List<Tuple<IntPtr, string, string, bool, bool>>();

            NativeInterop.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!NativeInterop.IsWindowVisible(hwnd)) return true;
                if (hwnd == _hwnd) return true;
                if (NativeInterop.IsWindowCloaked(hwnd)) return true;

                int ex = NativeInterop.GetWindowLong(hwnd, NativeInterop.GWL_EXSTYLE);
                bool isTool = (ex & NativeInterop.WS_EX_TOOLWINDOW) != 0;
                bool isApp = (ex & NativeInterop.WS_EX_APPWINDOW) != 0;
                if (isTool && !isApp) return true;

                IntPtr owner = NativeInterop.GetWindow(hwnd, NativeInterop.GW_OWNER);
                if (owner != IntPtr.Zero && !isApp) return true;

                int len = NativeInterop.GetWindowTextLength(hwnd);
                if (len <= 0) return true;

                System.Text.StringBuilder clsSb = new System.Text.StringBuilder(64);
                NativeInterop.GetClassName(hwnd, clsSb, clsSb.Capacity);
                string cls = clsSb.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "Windows.UI.Core.CoreWindow")
                    return true;

                uint pid;
                NativeInterop.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == myPid) return true;

                System.Text.StringBuilder titleSb = new System.Text.StringBuilder(len + 1);
                NativeInterop.GetWindowText(hwnd, titleSb, titleSb.Capacity);
                string title = titleSb.ToString().Trim();
                if (string.IsNullOrEmpty(title)) return true;

                string exe = NativeInterop.GetProcessPath(pid);
                string appName = !string.IsNullOrEmpty(exe)
                    ? System.IO.Path.GetFileNameWithoutExtension(exe)
                    : title;
                if (string.Equals(appName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                    appName = title;

                bool isMin = NativeInterop.IsIconic(hwnd);
                bool isFg = (hwnd == fg);
                apps.Add(Tuple.Create(hwnd, appName, title, isMin, isFg));
                return true;
            }, IntPtr.Zero);

            _appsListPanel.Children.Clear();
            if (_appsCountTxt != null) _appsCountTxt.Text = apps.Count + " open";

            if (apps.Count == 0)
            {
                _appsListPanel.Children.Add(new TextBlock
                {
                    Text = "No running desktop windows found.",
                    FontSize = 11.5, Foreground = _theme.TextSecondary,
                    Margin = new Thickness(4, 16, 4, 4), HorizontalAlignment = HorizontalAlignment.Center
                });
                return;
            }

            foreach (var item in apps)
            {
                IntPtr h = item.Item1;
                string appName = item.Item2;
                string title = item.Item3;
                bool isMin = item.Item4;
                bool isFg = item.Item5;

                Border rowBorder = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 7, 8, 7),
                    Margin = new Thickness(0, 0, 0, 5),
                    Background = isFg ? _theme.AccentSoft : new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                    BorderBrush = isFg ? _theme.Accent : Brushes.Transparent,
                    BorderThickness = new Thickness(isFg ? 1 : 0),
                    Cursor = Cursors.Hand
                };

                Grid rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Ellipse dot = new Ellipse
                {
                    Width = 7, Height = 7, Margin = new Thickness(0, 0, 9, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Fill = isFg ? _theme.Success : (isMin ? new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)) : _theme.Accent)
                };
                Grid.SetColumn(dot, 0);

                StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                textCol.Children.Add(new TextBlock
                {
                    Text = Trunc(appName, 26), FontSize = 11.5, FontWeight = FontWeights.SemiBold,
                    Foreground = isMin ? _theme.TextSecondary : Brushes.White
                });
                if (!string.Equals(appName, title, StringComparison.OrdinalIgnoreCase))
                {
                    textCol.Children.Add(new TextBlock
                    {
                        Text = Trunc(title, 48), FontSize = 9.5,
                        Foreground = _theme.TextSecondary
                    });
                }
                Grid.SetColumn(textCol, 1);

                StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Button minBtn = MakeSmallPillButton(isMin ? "Restore" : "Min", delegate
                {
                    if (NativeInterop.IsWindow(h))
                    {
                        NativeInterop.ShowWindow(h, isMin ? NativeInterop.SW_RESTORE : NativeInterop.SW_MINIMIZE);
                        if (isMin) NativeInterop.SetForegroundWindow(h);
                        RefreshAppsTab();
                    }
                });
                minBtn.Margin = new Thickness(0, 0, 4, 0);

                Button closeBtn = MakeSmallPillButton("✕", delegate
                {
                    if (NativeInterop.IsWindow(h))
                    {
                        NativeInterop.PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                        System.Threading.Tasks.Task.Delay(250).ContinueWith(delegate
                        {
                            Dispatcher.BeginInvoke(new Action(RefreshAppsTab));
                        });
                    }
                });
                closeBtn.ToolTip = "Close window";

                actions.Children.Add(minBtn);
                actions.Children.Add(closeBtn);
                Grid.SetColumn(actions, 2);

                rowGrid.Children.Add(dot);
                rowGrid.Children.Add(textCol);
                rowGrid.Children.Add(actions);
                rowBorder.Child = rowGrid;

                rowBorder.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
                {
                    ev.Handled = true;
                    if (NativeInterop.IsWindow(h))
                    {
                        if (NativeInterop.IsIconic(h)) NativeInterop.ShowWindow(h, NativeInterop.SW_RESTORE);
                        NativeInterop.SetForegroundWindow(h);
                        NativeInterop.BringWindowToTop(h);
                        RefreshAppsTab();
                    }
                };

                _appsListPanel.Children.Add(rowBorder);
            }
        }

        private void ResetSettingsDefaults()
        {
            AppConfig def = new AppConfig();
            _config.Theme = def.Theme;
            _config.IslandMode = def.IslandMode;
            _config.CollapsedWidth = def.CollapsedWidth;
            _config.CollapsedHeight = def.CollapsedHeight;
            _config.AutoHideFullscreen = def.AutoHideFullscreen;
            _config.GameStripFullscreen = def.GameStripFullscreen;
            _config.ShowClockIdle = def.ShowClockIdle;
            _config.GlassClarity = def.GlassClarity;
            _config.GlassBlur = def.GlassBlur;
            _config.GlassRefraction = def.GlassRefraction;
            _config.MacDockEnabled = def.MacDockEnabled;
            _config.DockIconSize = def.DockIconSize;
            _config.DockIconGap = def.DockIconGap;
            _config.DockMagnification = def.DockMagnification;
            _config.DockBottomMargin = def.DockBottomMargin;
            _config.DockAutoHideFullscreen = def.DockAutoHideFullscreen;
            _config.DockShowTooltips = def.DockShowTooltips;
            _config.DockLaunchBounce = def.DockLaunchBounce;
            _config.LiveWallpaperEnabled = def.LiveWallpaperEnabled;
            _config.LiveWallpaperPath = def.LiveWallpaperPath;
            _config.LiveWallpaperMuted = def.LiveWallpaperMuted;
            _config.LiveWallpaperVolume = def.LiveWallpaperVolume;
            _config.LiveWallpaperPauseFullscreen = def.LiveWallpaperPauseFullscreen;
            ConfigStore.Save(_config);

            _theme = NotchTheme.Get(_config.Theme);
            ApplyThemeToAll();
            UpdateGeometry(_currentW, _currentH);
            if (_dock != null)
            {
                _dock.ApplyDockSettings();
                if (_config.MacDockEnabled) _dock.ActivateDock();
                else _dock.DeactivateDock();
            }
            if (_liveWallpaper != null) _liveWallpaper.StopAndHide();
            RebuildSettingsSubPages();
            ShowToast("↺", "Defaults Restored", "All settings reset");
        }

        private Grid MakeToggleRow(string label, bool initial, Action<bool> onChanged)
        {
            Grid r = new Grid { Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand };
            r.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            bool state = initial;
            Ellipse knob = new Ellipse { Width = 14, Height = 14, Fill = Brushes.White, HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(2) };
            Border track = new Border { Width = 34, Height = 18, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Right, Background = state ? _theme.Accent : new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), Child = knob };
            r.Children.Add(track);
            r.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                state = !state;
                knob.HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                track.Background = state ? _theme.Accent : new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
                onChanged(state);
            };
            return r;
        }

        private void UpdateSettingsVisuals()
        {
            foreach (var kv in _themeSwatches)
            {
                bool active = kv.Key == _config.Theme;
                kv.Value.Background = active ? _theme.AccentSoft : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
                kv.Value.BorderBrush = active ? _theme.Accent : Brushes.Transparent;
                kv.Value.BorderThickness = new Thickness(active ? 1 : 0);
            }
            if (_modeNotchBtn != null && _modeIslandBtn != null)
            {
                bool isNotch = _config.IslandMode != "Island";
                _modeNotchBtn.Background = isNotch ? _theme.AccentSoft : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
                _modeIslandBtn.Background = !isNotch ? _theme.AccentSoft : new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            }
            if (_dockToggleKnob != null && _dockToggleTrack != null)
            {
                _dockToggleKnob.HorizontalAlignment = _config.MacDockEnabled ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                _dockToggleTrack.Background = _config.MacDockEnabled ? _theme.Accent : new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
            }
        }

        private void ToggleMacDockAction()
        {
            _config.MacDockEnabled = !_config.MacDockEnabled;
            ConfigStore.Save(_config);
            if (_dock != null)
            {
                if (_config.MacDockEnabled)
                {
                    _dock.ApplyTheme(_theme);
                    _dock.ActivateDock();
                    ShowToast("✦", "macOS Dock Enabled", "Windows taskbar hidden");
                }
                else
                {
                    _dock.DeactivateDock();
                    ShowToast("▤", "Windows Taskbar Restored", "macOS dock hidden");
                }
            }
            UpdateSettingsVisuals();
        }

        private void SetTheme(string name)
        {
            _config.Theme = name;
            _theme = NotchTheme.Get(name);
            ConfigStore.Save(_config);
            ApplyThemeToAll();
            UpdateSettingsVisuals();
            UpdateTabBarVisuals();
        }

        private void ApplyThemeToAll()
        {
            _bgPath.Fill = _theme.Surface;
            _borderPath.Stroke = _theme.Border;
            _sheenPath.Fill = _theme.TopSheen;
            _causticPath.Fill = _theme.BottomCaustic;
            _shellShadow.Color = _theme.GlowColor;
            _shellShadow.Opacity = _theme.IsGlass ? 0.42 : 0.68;

            _innerRimPath.Visibility = _theme.IsGlass ? Visibility.Visible : Visibility.Collapsed;
            _causticPath.Visibility = _theme.IsGlass ? Visibility.Visible : Visibility.Collapsed;

            // Crisp legibility shadow on text/icons over clear Liquid Glass
            if (_theme.IsGlass)
            {
                _contentHost.Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 6,
                    ShadowDepth = 0.8,
                    Opacity = 0.48
                };
            }
            else
            {
                _contentHost.Effect = null;
            }

            foreach (Border c in _glassCards)
            {
                c.Background = _theme.SurfaceCard;
                c.BorderBrush = _theme.SurfaceCardBorder;
            }

            ApplyGlassParameters();
            UpdateLiveBackdrop();
            if (_dock != null) _dock.ApplyTheme(_theme);
            if (_gameDrawer != null) _gameDrawer.ApplyTheme(_theme);

            _colLeftGlyph.Foreground = _theme.Accent;
            _colRightText.Foreground = _theme.TextPrimary;
            for (int i = 0; i < _colEqBars.Length; i++) _colEqBars[i].Fill = _theme.Accent;
            for (int i = 0; i < _homeEqBars.Length; i++) _homeEqBars[i].Fill = _theme.Accent;

            _mediaSource.Foreground = _theme.Accent;
            _mediaTitle.Foreground = _theme.TextPrimary;
            _mediaArtist.Foreground = _theme.TextSecondary;
            _mediaPosTxt.Foreground = _theme.TextSecondary;
            _mediaDurTxt.Foreground = _theme.TextSecondary;
            _seekFill.Fill = _theme.Accent;
            _homeClock.Foreground = _theme.TextPrimary;
            _homeDate.Foreground = _theme.TextSecondary;
            _homeWeatherTemp.Foreground = _theme.TextPrimary;
            _homeWeatherMeta.Foreground = _theme.TextSecondary;
            _homeVolPct.Foreground = _theme.TextSecondary;

            _gsCpu.Foreground = _theme.Accent;
            _gsRam.Foreground = _theme.TextPrimary;
            _gsGpu.Foreground = _theme.Success;
            _gsBat.Foreground = _theme.TextPrimary;
            _gsClock.Foreground = _theme.TextPrimary;
            _gsMedia.Foreground = _theme.TextSecondary;

            _toastTitle.Foreground = _theme.TextPrimary;
            _toastSub.Foreground = _theme.TextSecondary;

            UpdateTabBarVisuals();
            UpdateMicVisuals();
            RefreshShortcutsUI();
        }

        private void ApplyGlassParameters()
        {
            _glassBlur.Radius = _config.GlassBlur;
            _glassRefractScale.ScaleX = _config.GlassRefraction ? 1.07 : 1.0;
            _glassRefractScale.ScaleY = _config.GlassRefraction ? 1.09 : 1.0;
            _borderPath.StrokeThickness = _theme.IsGlass ? 1.35 : 1.0;
            _innerRimPath.Opacity = _config.GlassRefraction ? 0.72 : 0.0;
            _causticPath.Opacity = _config.GlassRefraction ? 0.95 : 0.35;

            bool useLive = _theme.UseLiveBackdrop && _excludeCaptureOk;
            _glassHost.Visibility = useLive ? Visibility.Visible : Visibility.Collapsed;
            UpdateGlassTint(_backdrop.AverageLuminance);
            if (_dock != null) _dock.ApplyGlassParameters();
        }

        private void UpdateGlassTint(double bgLuminance)
        {
            if (!_theme.IsGlass)
            {
                _glassTintPath.Fill = Brushes.Transparent;
                _bgPath.Opacity = 1.0;
                return;
            }

            double clarity = Math.Max(0.0, Math.Min(1.0, _config.GlassClarity));
            // Higher clarity -> much more see-through; over bright backgrounds add a gentle dark veil so white text stays razor sharp
            double baseOpacity = 1.0 - clarity * 0.72; // 0.28 at clarity=1.0, 1.0 at clarity=0.0
            _bgPath.Opacity = baseOpacity;

            double lumBoost = Math.Max(0.0, bgLuminance - 0.35) * 0.58; // kicks in smoothly on bright white Chrome tabs
            byte veilAlpha = (byte)Math.Max(0, Math.Min(145, Math.Round((lumBoost + (1.0 - clarity) * 0.26) * 255.0)));
            if (_theme.Name == "Liquid Glass")
            {
                // Subtle cool optical tint over bright pages, pure crystal droplet over dark wallpapers
                _glassTintPath.Fill = new SolidColorBrush(Color.FromArgb(veilAlpha, 12, 16, 26));
                _sheenPath.Opacity = 0.55 + clarity * 0.45;
            }
            else
            {
                _glassTintPath.Fill = new SolidColorBrush(Color.FromArgb((byte)(veilAlpha / 2), 14, 18, 30));
                _sheenPath.Opacity = 0.85;
            }
        }

        private void UpdateLiveBackdrop()
        {
            if (!_theme.UseLiveBackdrop || !_excludeCaptureOk || _hwnd == IntPtr.Zero || Opacity <= 0.01)
            {
                _glassHost.Visibility = Visibility.Collapsed;
                return;
            }

            try
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                double dpiX = 1.0, dpiY = 1.0;
                if (src != null && src.CompositionTarget != null)
                {
                    dpiX = src.CompositionTarget.TransformToDevice.M11;
                    dpiY = src.CompositionTarget.TransformToDevice.M22;
                }

                // Compute exact screen rectangle behind _shell
                double shellLeftDip = Left + (Width - _shell.Width) / 2.0;
                double shellTopDip = Top + _shell.Margin.Top;
                int sx = (int)Math.Round(shellLeftDip * dpiX);
                int sy = (int)Math.Round(shellTopDip * dpiY);
                int sw = Math.Max(16, (int)Math.Round(_shell.Width * dpiX));
                int sh = Math.Max(16, (int)Math.Round(_shell.Height * dpiY));

                if (_backdrop.Capture(sx, sy, sw, sh))
                {
                    if (_glassBackdropImg.Source != _backdrop.Bitmap)
                        _glassBackdropImg.Source = _backdrop.Bitmap;
                    _glassHost.Visibility = Visibility.Visible;
                    if (_lastGlassLuminance < 0 || Math.Abs(_backdrop.AverageLuminance - _lastGlassLuminance) > 0.015)
                    {
                        _lastGlassLuminance = _backdrop.AverageLuminance;
                        UpdateGlassTint(_lastGlassLuminance);
                    }
                }
            }
            catch { }
        }

        // =====================================================================
        // TIMERS & LIVE DATA UPDATES
        // =====================================================================
        private void OnFastTick(object sender, EventArgs e)
        {
            double peak = 0;
            bool playing = _media.Current.IsPlaying;
            if (playing) peak = CoreAudio.GetOutputPeakLevel();

            for (int i = 0; i < _eqLevels.Length; i++)
            {
                double target;
                if (playing)
                {
                    double energy = Math.Max(0.28, peak * 1.35);
                    target = 0.22 + energy * (0.45 + _rng.NextDouble() * 0.55);
                }
                else
                {
                    target = 0.14;
                }
                _eqLevels[i] += (target - _eqLevels[i]) * 0.45;
            }

            if (_collapsedView.Visibility == Visibility.Visible)
            {
                for (int i = 0; i < 4; i++)
                    _colEqBars[i].Height = Math.Max(3, Math.Min(15, _eqLevels[i] * 15));
            }
            if (_isExpanded && _activeTab == "Home")
            {
                for (int i = 0; i < 5; i++)
                    _homeEqBars[i].Height = Math.Max(3, Math.Min(16, _eqLevels[i] * 16));
            }
        }

        private void OnSlowTick(object sender, EventArgs e)
        {
            // Keep overlay on top
            if (_hwnd != IntPtr.Zero) NativeInterop.ForceTopMost(_hwnd);

            // Detect fullscreen apps/games vs videos
            NativeInterop.FullscreenMode fsMode = _hwnd != IntPtr.Zero
                ? NativeInterop.GetFullscreenMode(_hwnd)
                : NativeInterop.FullscreenMode.None;
            bool fs = fsMode != NativeInterop.FullscreenMode.None;
            if (fs != _isFullscreen || fsMode != _fullscreenMode)
            {
                _isFullscreen = fs;
                _fullscreenMode = fsMode;
                if (_isFullscreen && _isExpanded && !_isPinnedOpen) Collapse();
                if (_dock != null) _dock.SetFullscreenHidden(_isFullscreen);
                if (_liveWallpaper != null) _liveWallpaper.SetFullscreenPaused(_isFullscreen);
                UpdateVisualState();
            }

            // Clock
            DateTime now = DateTime.Now;
            string hhmm = now.ToString("h:mm tt");
            _homeClock.Text = hhmm;
            _homeDate.Text = now.ToString("ddd, MMM d");
            _gsClock.Text = hhmm;

            // Media poll
            MediaSnapshot snap = _media.Poll();
            UpdateMediaUI(snap);

            // Collapsed pill dynamic status
            if (snap.IsPlaying)
            {
                _colEqPanel.Visibility = Visibility.Visible;
                _colRightText.Visibility = Visibility.Collapsed;
            }
            else
            {
                _colEqPanel.Visibility = Visibility.Collapsed;
                _colRightText.Visibility = _config.ShowClockIdle ? Visibility.Visible : Visibility.Collapsed;
                _colRightText.Text = hhmm;
            }

            if (snap.HasSession && snap.Artwork != null)
            {
                _colArtImg.Source = snap.Artwork;
                _colArtWrap.Visibility = Visibility.Visible;
                _colLeftGlyph.Visibility = Visibility.Collapsed;
            }
            else
            {
                _colArtWrap.Visibility = Visibility.Collapsed;
                _colLeftGlyph.Visibility = Visibility.Visible;
                _colLeftGlyph.Text = _weather.Loaded ? _weather.Icon : "●";
            }

            // Mic mute timer
            bool micNow = CoreAudio.GetMicMute();
            if (micNow != _micMuted)
            {
                _micMuted = micNow;
                if (_micMuted && _micMuteStart == DateTime.MinValue) _micMuteStart = DateTime.Now;
                if (!_micMuted) _micMuteStart = DateTime.MinValue;
                UpdateMicVisuals();
            }
            if (_micMuted && _micMuteStart != DateTime.MinValue)
            {
                TimeSpan md = DateTime.Now - _micMuteStart;
                string mStr = string.Format("{0:00}:{1:00}", (int)md.TotalMinutes, md.Seconds);
                _colMicText.Text = "MUTE " + mStr;
                if (_sysMicTimer != null) _sysMicTimer.Text = mStr;
            }
            else if (_sysMicTimer != null)
            {
                _sysMicTimer.Text = "";
            }

            // Volume sync
            if (!_draggingVolume)
            {
                double vol = CoreAudio.GetMasterVolume();
                if (Math.Abs(vol - _lastVolSync) > 0.005)
                {
                    _lastVolSync = vol;
                    _homeVolSlider.Value = vol;
                    _homeVolPct.Text = Math.Round(vol * 100) + "%";
                    if (_sysVolSlider != null)
                    {
                        _sysVolSlider.Value = vol;
                        _sysVolPct.Text = Math.Round(vol * 100) + "%";
                    }
                }
            }

            // System telemetry (poll GPU only when Game Strip or System tab is visible)
            if (_isExpanded && _activeTab == "Apps") RefreshAppsTab();
            bool gsVisible = _gameStripView.Visibility == Visibility.Visible;
            if (gsVisible && !_fpsEtwAttempted)
            {
                _fpsEtwAttempted = true;
                _fpsTracker = new FpsTracker();
                _fpsTracker.Start();
            }
            if (gsVisible && !_fpsHooked)
            {
                _fpsTimes.Clear();
                _fpsLastRenderTime = TimeSpan.MinValue;
                _fpsStopwatch.Restart();
                _fpsHooked = true;
                CompositionTarget.Rendering += OnFpsFrame;
            }
            else if (!gsVisible && _fpsHooked)
            {
                _fpsHooked = false;
                CompositionTarget.Rendering -= OnFpsFrame;
            }

            bool needStats = gsVisible || (_isExpanded && (_activeTab == "System" || _activeTab == "Perf"));
            if (needStats)
            {
                SystemStats st = NativeInterop.ReadSystemStats(true);
                string netSpeed = ReadNetSpeedText();
                int displayFps = _fpsValue;
                if (_fpsTracker != null && _fpsTracker.IsEtwActive)
                {
                    IntPtr fg = NativeInterop.GetForegroundWindow();
                    uint fgPid = 0;
                    if (fg != IntPtr.Zero)
                        NativeInterop.GetWindowThreadProcessId(fg, out fgPid);
                    displayFps = _fpsTracker.GetFpsForPid(fgPid);
                }
                if (_gsFpsNum != null) _gsFpsNum.Text = displayFps > 0 ? displayFps.ToString() : "--";
                if (gsVisible) TriggerPingUpdate();
                if (_gsPing != null)
                {
                    int pm = _pingMs;
                    _gsPing.Text = pm >= 0 ? (pm + " ms") : "-- ms";
                    if (pm < 0) _gsPing.Foreground = _theme.TextSecondary;
                    else if (pm < 60) _gsPing.Foreground = _theme.Success;
                    else if (pm <= 120) _gsPing.Foreground = _theme.TextPrimary;
                    else _gsPing.Foreground = _theme.Danger;
                }
                _gsCpu.Text = "CPU " + Math.Round(st.CpuPercent) + "%";
                _gsRam.Text = "RAM " + Math.Round(st.RamPercent) + "%";
                _gsGpu.Text = st.HasGpuStats
                    ? (st.GpuTempC > 0 ? ("GPU " + st.GpuPercent + "% " + st.GpuTempC + "°C") : ("GPU " + st.GpuPercent + "%"))
                    : "GPU --";
                _gsBat.Text = "  •  " + netSpeed;
                _gsMedia.Text = snap.IsPlaying ? ("  •  ♪ " + Trunc(snap.Title, 18)) : "";

                if (_perfCpuVal != null && _activeTab == "Perf")
                {
                    _perfCpuVal.Text = Math.Round(st.CpuPercent) + "%";
                    _perfCpuBar.Width = Math.Max(4, st.CpuPercent * 2.55);
                    _perfRamVal.Text = string.Format("{0:0}%  ({1:0.0}/{2:0.0} GB)", st.RamPercent, st.RamUsedGb, st.RamTotalGb);
                    _perfRamBar.Width = Math.Max(4, st.RamPercent * 2.55);
                    if (st.HasGpuStats)
                    {
                        _perfGpuVal.Text = st.GpuTempC > 0 ? (st.GpuPercent + "%  •  " + st.GpuTempC + "°C") : (st.GpuPercent + "%");
                        _perfGpuBar.Width = Math.Max(4, st.GpuPercent * 2.55);
                        _perfGpuName.Text = string.IsNullOrEmpty(st.GpuName) ? "GPU" : st.GpuName;
                    }
                    else
                    {
                        _perfGpuVal.Text = "N/A";
                        _perfGpuBar.Width = 0;
                        _perfGpuName.Text = "No NVIDIA GPU telemetry detected";
                    }
                    _perfBatRow.Visibility = st.HasBattery ? Visibility.Visible : Visibility.Collapsed;
                    if (st.HasBattery)
                    {
                        _perfBatVal.Text = st.BatteryPercent + "%" + (st.IsCharging ? " Charging" : "");
                        _perfBatBar.Width = Math.Max(4, st.BatteryPercent * 2.55);
                    }
                    string[] spParts = netSpeed.Split(' ');
                    if (spParts.Length >= 2)
                    {
                        _perfNetDown.Text = spParts[0] + "/s";
                        _perfNetUp.Text = spParts[1] + "/s";
                    }
                    UpdateNetworkUI();
                }

                if (_statCpuVal != null)
                {
                    _statCpuVal.Text = Math.Round(st.CpuPercent) + "%";
                    _statCpuBar.Width = Math.Max(4, st.CpuPercent * 2.55);
                    _statRamVal.Text = string.Format("{0:0}%  ({1:0.0}/{2:0.0} GB)", st.RamPercent, st.RamUsedGb, st.RamTotalGb);
                    _statRamBar.Width = Math.Max(4, st.RamPercent * 2.55);
                    _statGpuRow.Visibility = st.HasGpuStats ? Visibility.Visible : Visibility.Collapsed;
                    if (st.HasGpuStats)
                    {
                        _statGpuVal.Text = st.GpuTempC > 0 ? (st.GpuPercent + "%  •  " + st.GpuTempC + "°C") : (st.GpuPercent + "%");
                        _statGpuBar.Width = Math.Max(4, st.GpuPercent * 2.55);
                    }
                    _statBatRow.Visibility = st.HasBattery ? Visibility.Visible : Visibility.Collapsed;
                    if (st.HasBattery)
                    {
                        _statBatVal.Text = st.BatteryPercent + "%" + (st.IsCharging ? " Charging" : "");
                        _statBatBar.Width = Math.Max(4, st.BatteryPercent * 2.55);
                    }
                }
            }
        }

        private string _lastLyricsRenderedKey = "";
        private void UpdateMediaUI(MediaSnapshot snap)
        {
            _mediaTitle.Text = snap.Title ?? "Nothing Playing";
            _mediaArtist.Text = snap.Artist ?? "";
            _mediaSource.Text = string.IsNullOrEmpty(snap.SourceApp) ? "NOW PLAYING" : snap.SourceApp.ToUpperInvariant();
            _playBtnGlyph.Text = snap.IsPlaying ? "⏸" : "▶";
            _mediaArtImg.Source = snap.Artwork;
            _mediaArtGlow.Source = snap.Artwork;

            if (snap.Duration.TotalSeconds > 0 && _seekTrack.ActualWidth > 0)
            {
                double ratio = Math.Max(0, Math.Min(1, snap.Position.TotalSeconds / snap.Duration.TotalSeconds));
                _seekFill.Width = _seekTrack.ActualWidth * ratio;
                _mediaPosTxt.Text = FormatTime(snap.Position);
                _mediaDurTxt.Text = FormatTime(snap.Duration);
            }
            else
            {
                _seekFill.Width = 0;
                _mediaPosTxt.Text = "0:00";
                _mediaDurTxt.Text = "0:00";
            }

            if (_showLyrics && _isExpanded && _activeTab == "Home")
            {
                _media.EnsureLyricsForCurrent();
                RenderLyricsUI();
            }
        }

        private void RenderLyricsUI()
        {
            if (_lyricsPanel == null) return;
            if (_media.LyricsLoading)
            {
                _lyricsPanel.Children.Clear();
                _lyricsPanel.Children.Add(new TextBlock { Text = "Fetching synced lyrics…", FontSize = 12, Foreground = _theme.TextSecondary, Margin = new Thickness(0, 42, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
                return;
            }
            List<LyricLine> lines = _media.Lyrics;
            if (lines.Count == 0)
            {
                _lyricsPanel.Children.Clear();
                _lyricsPanel.Children.Add(new TextBlock { Text = "No synced lyrics found for this track.", FontSize = 11.5, Foreground = _theme.TextSecondary, Margin = new Thickness(0, 42, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
                return;
            }
            TimeSpan pos = _media.Current.Position;
            int activeIdx = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Time <= pos) activeIdx = i;
                else break;
            }
            string renderKey = _media.Current.TrackKey + ":" + activeIdx;
            if (renderKey == _lastLyricsRenderedKey) return;
            _lastLyricsRenderedKey = renderKey;

            _lyricsPanel.Children.Clear();
            int start = Math.Max(0, activeIdx - 2);
            int end = Math.Min(lines.Count - 1, activeIdx + 4);
            for (int i = start; i <= end; i++)
            {
                bool cur = (i == activeIdx);
                _lyricsPanel.Children.Add(new TextBlock
                {
                    Text = lines[i].Text,
                    FontSize = cur ? 13.5 : 11.5,
                    FontWeight = cur ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = cur ? _theme.TextPrimary : new SolidColorBrush(Color.FromArgb(115, 220, 225, 240)),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 5)
                });
            }
        }

        private void RefreshWeather()
        {
            WeatherService.FetchAsync(_config.WeatherCity, _config.WeatherLat, _config.WeatherLon, delegate(WeatherInfo wi)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _weather = wi;
                    if (wi.Loaded)
                    {
                        _homeWeatherIcon.Text = wi.Icon;
                        _homeWeatherTemp.Text = Math.Round(wi.TempC) + "°C";
                        _homeWeatherMeta.Text = wi.City + " • " + wi.Condition;
                    }
                    else
                    {
                        _homeWeatherIcon.Text = "☁";
                        _homeWeatherTemp.Text = "--°";
                        _homeWeatherMeta.Text = _config.WeatherCity + " • Offline";
                    }
                }));
            });
        }

        // =====================================================================
        // UI HELPERS
        // =====================================================================
        private Border MakeCard()
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(15),
                Background = _theme.SurfaceCard,
                BorderBrush = _theme.SurfaceCardBorder,
                BorderThickness = new Thickness(1)
            };
            _glassCards.Add(b);
            return b;
        }

        private Border MakeIconCircle(string glyph, double size, Action onClick)
        {
            Border b = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size / 2.0),
                Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = glyph, FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; onClick(); };
            return b;
        }

        private Button MakeSmallPillButton(string text, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 3.5, 8, 3.5),
                Cursor = Cursors.Hand
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            tpl.VisualTree = border;
            btn.Template = tpl;
            btn.Click += delegate(object s, RoutedEventArgs ev) { ev.Handled = true; onClick(); };
            return btn;
        }

        private TextBox MakeDarkTextBox(string placeholder)
        {
            return new TextBox
            {
                Height = 25,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(7, 0, 7, 0),
                FontSize = 11,
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                ToolTip = placeholder
            };
        }

        private Slider MakeModernSlider(double width)
        {
            Slider s = new Slider
            {
                Minimum = 0,
                Maximum = 1,
                SmallChange = 0.02,
                LargeChange = 0.1,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            if (width > 0) s.Width = width;
            return s;
        }

        private static string FormatTime(TimeSpan t)
        {
            if (t.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
            return string.Format("{0}:{1:00}", (int)t.TotalMinutes, t.Seconds);
        }

        private static string Trunc(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }
    }
}
