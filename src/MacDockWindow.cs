using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NotchFlow
{
    public class MacDockWindow : Window
    {
        private const double PILL_PAD_X = 12.0;
        private const double DIVIDER_WIDTH = 15.0;

        // Live configurable dimensions derived from AppConfig
        private double _iconSize = 44.0;
        private double _iconGap = 6.0;
        private double _maxMagBonus = 0.56;
        private double _bottomMargin = 10.0;
        private double _pillHeight = 64.0;
        private double _pillRadius = 21.0;
        private double _windowHeight = 160.0;
        private double _magSigma = 70.0;
        private DateTime _lastAnimUtc = DateTime.UtcNow;

        private readonly AppConfig _config;
        private NotchTheme _theme;
        private IntPtr _hwnd = IntPtr.Zero;
        private IntPtr _notchHwnd = IntPtr.Zero;
        private bool _excludeCaptureOk;
        private readonly GlassBackdrop _backdrop = new GlassBackdrop();

        // Timers
        private readonly DispatcherTimer _glassTimer;
        private readonly DispatcherTimer _pollTimer;

        // Visual tree
        private readonly Grid _root;
        private readonly Grid _dockArea;
        private readonly TranslateTransform _slideTransform;
        private readonly Grid _pillHost;
        private readonly Grid _glassHost;
        private readonly Image _glassBackdropImg;
        private readonly BlurEffect _glassBlur;
        private readonly ScaleTransform _glassRefractScale;
        private readonly System.Windows.Shapes.Path _bgPath;
        private readonly System.Windows.Shapes.Path _glassTintPath;
        private readonly System.Windows.Shapes.Path _sheenPath;
        private readonly System.Windows.Shapes.Path _causticPath;
        private readonly System.Windows.Shapes.Path _innerRimPath;
        private readonly System.Windows.Shapes.Path _borderPath;
        private readonly DropShadowEffect _pillShadow;
        private readonly StackPanel _itemsPanel;
        private readonly Border _tooltipPill;
        private readonly TextBlock _tooltipText;
        private readonly TranslateTransform _tooltipPos;

        // Items
        private readonly List<DockItem> _pinnedItems = new List<DockItem>();
        private readonly List<DockItem> _runningOnlyItems = new List<DockItem>();
        private DockItem _launcherItem;
        private DockItem _trashItem;
        private readonly List<DockItem> _allItems = new List<DockItem>();
        private readonly Dictionary<string, ImageSource> _iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        // State & animation
        private bool _dockActive;
        private bool _isFullscreenHidden;
        private bool _isPointerOver;
        private double _pointerXInItems = -1;
        private double _currentSlideY = 96;
        private double _targetSlideY = 0;
        private double _currentPillW = 300;
        private bool _animHooked;
        private bool _lastTrashEmpty = true;
        private DateTime _lastTrashCheck = DateTime.MinValue;
        private string _lastRunningSig = "";
        private DockItem _hoveredItem;
        private double _tooltipOpacity;

        private class DockItem
        {
            public string Key;
            public string Name;
            public string ExePath;
            public string ShortcutPath;
            public string Arguments;
            public string WorkingDir;
            public ImageSource Icon;
            public bool IsLauncher;
            public bool IsTrash;
            public bool IsPinned;
            public bool IsRunning;
            public bool IsForeground;
            public List<IntPtr> Windows = new List<IntPtr>();

            // Visuals
            public Grid Slot;
            public FrameworkElement IconVisual;
            public ScaleTransform Scale;
            public TranslateTransform Translate;
            public Border Dot;

            // Animation
            public double RestCenterX;
            public double CurrentScale = 1.0;
            public double TargetScale = 1.0;
            public bool IsBouncing;
            public DateTime BounceStart;
        }

        public MacDockWindow(AppConfig config, NotchTheme theme)
        {
            _config = config;
            _theme = theme ?? NotchTheme.Get(_config.Theme);
            SyncDimensionsFromConfig();

            Title = "NotchFlow Dock";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = false;
            SnapsToDevicePixels = false;

            Width = SystemParameters.PrimaryScreenWidth;
            Height = _windowHeight;
            Left = 0;
            Top = SystemParameters.PrimaryScreenHeight - _windowHeight;

            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

            _root = new Grid { Background = null };
            _slideTransform = new TranslateTransform(0, _currentSlideY);

            _dockArea = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, _bottomMargin),
                Height = _windowHeight - _bottomMargin,
                Background = null,
                RenderTransform = _slideTransform
            };

            _pillShadow = new DropShadowEffect
            {
                Color = _theme.GlowColor,
                BlurRadius = 28,
                ShadowDepth = 8,
                Opacity = 0.52,
                Direction = 270
            };

            // Glass pill sits at the bottom of _dockArea
            _pillHost = new Grid
            {
                Width = _currentPillW,
                Height = _pillHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Effect = _pillShadow,
                Background = null,
                IsHitTestVisible = false
            };

            _glassBlur = new BlurEffect
            {
                Radius = _config.GlassBlur,
                KernelType = KernelType.Gaussian,
                RenderingBias = RenderingBias.Performance
            };
            _glassRefractScale = new ScaleTransform(
                _config.GlassRefraction ? 1.07 : 1.0,
                _config.GlassRefraction ? 1.09 : 1.0);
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

            _bgPath = new System.Windows.Shapes.Path { Fill = _theme.Surface, IsHitTestVisible = false };
            _glassTintPath = new System.Windows.Shapes.Path { IsHitTestVisible = false };
            _sheenPath = new System.Windows.Shapes.Path { Fill = _theme.TopSheen, IsHitTestVisible = false };
            _causticPath = new System.Windows.Shapes.Path { Fill = _theme.BottomCaustic, IsHitTestVisible = false };
            _innerRimPath = new System.Windows.Shapes.Path
            {
                Stroke = new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)),
                StrokeThickness = 2.0,
                IsHitTestVisible = false,
                Opacity = 0.78
            };
            _borderPath = new System.Windows.Shapes.Path
            {
                Stroke = _theme.Border,
                StrokeThickness = 1.35,
                IsHitTestVisible = false
            };

            _pillHost.Children.Add(_glassHost);
            _pillHost.Children.Add(_bgPath);
            _pillHost.Children.Add(_glassTintPath);
            _pillHost.Children.Add(_sheenPath);
            _pillHost.Children.Add(_causticPath);
            _pillHost.Children.Add(_innerRimPath);
            _pillHost.Children.Add(_borderPath);

            // Icons sit outside glass clip so magnification & bounce rise cleanly above the capsule;
            // keep _itemsPanel height strictly to the dock pill so space above stays click-through!
            _itemsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = _pillHeight - 2,
                Margin = new Thickness(PILL_PAD_X, 0, PILL_PAD_X, 4),
                Background = Brushes.Transparent
            };

            // Floating macOS-style hover tooltip bubble
            _tooltipPos = new TranslateTransform(0, 0);
            _tooltipText = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            _tooltipPill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 5, 11, 5),
                Background = new SolidColorBrush(Color.FromArgb(196, 18, 22, 34)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
                Opacity = 0,
                RenderTransform = _tooltipPos,
                Child = _tooltipText
            };

            _dockArea.Children.Add(_pillHost);
            _dockArea.Children.Add(_itemsPanel);
            _dockArea.Children.Add(_tooltipPill);

            _root.Children.Add(_dockArea);
            Content = _root;

            _itemsPanel.MouseEnter += OnDockMouseEnter;
            _itemsPanel.MouseMove += OnDockMouseMove;
            _itemsPanel.MouseLeave += OnDockMouseLeave;

            SourceInitialized += OnSourceInitialized;
            Closing += OnClosing;

            _glassTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
            _glassTimer.Tick += delegate { UpdateLiveBackdrop(); };

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            _pollTimer.Tick += OnPollTick;

            LoadStaticItems();
            RefreshRunningApps(true);
            UpdatePillGeometry(_currentPillW);
            ApplyTheme(_theme);
        }

        public void SetNotchHwnd(IntPtr notchHwnd)
        {
            _notchHwnd = notchHwnd;
        }

        public void ActivateDock()
        {
            _dockActive = true;
            NativeInterop.HideWindowsTaskbar();
            RefreshRunningApps(false);
            Show();
            _targetSlideY = 0;
            StartAnimLoop();
            _glassTimer.Start();
            _pollTimer.Start();
            UpdateLiveBackdrop();
        }

        public void DeactivateDock()
        {
            _dockActive = false;
            _glassTimer.Stop();
            _pollTimer.Stop();
            StopAnimLoop();
            Hide();
            NativeInterop.ShowWindowsTaskbar();
        }

        public void SetFullscreenHidden(bool hidden)
        {
            bool effective = hidden && _config.DockAutoHideFullscreen;
            if (_isFullscreenHidden == effective) return;
            _isFullscreenHidden = effective;
            _targetSlideY = effective ? (_pillHeight + _bottomMargin + 40) : 0;
            if (effective)
            {
                _isPointerOver = false;
                _hoveredItem = null;
                _pointerXInItems = -1;
            }
            StartAnimLoop();
        }

        private void SyncDimensionsFromConfig()
        {
            _iconSize = Math.Max(28.0, Math.Min(68.0, _config.DockIconSize));
            _iconGap = Math.Max(2.0, Math.Min(16.0, _config.DockIconGap));
            _maxMagBonus = Math.Max(0.0, Math.Min(0.90, _config.DockMagnification));
            _bottomMargin = Math.Max(0.0, Math.Min(32.0, _config.DockBottomMargin));
            _pillHeight = _iconSize + 20.0;
            _pillRadius = Math.Min(_pillHeight * 0.34, 28.0);
            _magSigma = Math.Max(52.0, _iconSize * 1.58);
            _windowHeight = _bottomMargin + _pillHeight + (_iconSize * _maxMagBonus) + 64.0;
        }

        public void ApplyDockSettings()
        {
            SyncDimensionsFromConfig();

            Width = SystemParameters.PrimaryScreenWidth;
            Height = _windowHeight;
            Top = SystemParameters.PrimaryScreenHeight - _windowHeight;

            _dockArea.Margin = new Thickness(0, 0, 0, _bottomMargin);
            _dockArea.Height = _windowHeight - _bottomMargin;
            _pillHost.Height = _pillHeight;
            _itemsPanel.Height = _pillHeight - 2;

            // Rebuild slot visuals cleanly with new icon size & spacing
            foreach (DockItem it in _allItems)
                it.Slot = null;
            RebuildDockUI();

            if (!_config.DockShowTooltips)
            {
                _tooltipOpacity = 0;
                _tooltipPill.Opacity = 0;
            }
            if (!_config.DockAutoHideFullscreen && _isFullscreenHidden)
                SetFullscreenHidden(false);

            UpdateLiveBackdrop();
        }

        public void ApplyTheme(NotchTheme theme)
        {
            _theme = theme;
            _bgPath.Fill = _theme.Surface;
            _borderPath.Stroke = _theme.Border;
            _sheenPath.Fill = _theme.TopSheen;
            _causticPath.Fill = _theme.BottomCaustic;
            _pillShadow.Color = _theme.GlowColor;
            _pillShadow.Opacity = _theme.IsGlass ? 0.44 : 0.68;
            _innerRimPath.Visibility = _theme.IsGlass ? Visibility.Visible : Visibility.Collapsed;
            _causticPath.Visibility = _theme.IsGlass ? Visibility.Visible : Visibility.Collapsed;

            _tooltipPill.Background = _theme.IsGlass
                ? new SolidColorBrush(Color.FromArgb(168, 16, 20, 32))
                : new SolidColorBrush(Color.FromArgb(232, 18, 20, 28));
            _tooltipPill.BorderBrush = _theme.SurfaceCardBorder;
            _tooltipText.Foreground = _theme.TextPrimary;

            foreach (DockItem item in _allItems)
                UpdateItemDot(item);

            ApplyGlassParameters();
            UpdateLiveBackdrop();
        }

        public void ApplyGlassParameters()
        {
            _glassBlur.Radius = _config.GlassBlur;
            _glassRefractScale.ScaleX = _config.GlassRefraction ? 1.07 : 1.0;
            _glassRefractScale.ScaleY = _config.GlassRefraction ? 1.09 : 1.0;
            _borderPath.StrokeThickness = _theme.IsGlass ? 1.35 : 1.0;
            _innerRimPath.Opacity = _config.GlassRefraction ? 0.78 : 0.0;
            _causticPath.Opacity = _config.GlassRefraction ? 0.95 : 0.35;

            bool useLive = _theme.UseLiveBackdrop && _excludeCaptureOk;
            _glassHost.Visibility = useLive ? Visibility.Visible : Visibility.Collapsed;
            UpdateGlassTint(_backdrop.AverageLuminance);
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            _hwnd = helper.Handle;
            NativeInterop.ApplyToolWindowStyle(_hwnd, true);
            _excludeCaptureOk = NativeInterop.EnableExcludeFromCapture(_hwnd);
            ApplyGlassParameters();
            UpdateLiveBackdrop();
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _glassTimer.Stop();
            _pollTimer.Stop();
            StopAnimLoop();
            _backdrop.Dispose();
            NativeInterop.ShowWindowsTaskbar();
        }

        // =====================================================================
        // GLASS GEOMETRY & BACKDROP
        // =====================================================================
        private void UpdatePillGeometry(double w)
        {
            double h = _pillHeight;
            if (w < 80) w = 80;
            double r = Math.Min(_pillRadius, Math.Min(w / 2.0, h / 2.0));
            _pillHost.Width = w;
            _pillHost.Height = h;

            StreamGeometry geom = new StreamGeometry();
            using (StreamGeometryContext ctx = geom.Open())
            {
                ctx.BeginFigure(new Point(r, 0), true, true);
                ctx.LineTo(new Point(w - r, 0), true, true);
                ctx.QuadraticBezierTo(new Point(w, 0), new Point(w, r), true, true);
                ctx.LineTo(new Point(w, h - r), true, true);
                ctx.QuadraticBezierTo(new Point(w, h), new Point(w - r, h), true, true);
                ctx.LineTo(new Point(r, h), true, true);
                ctx.QuadraticBezierTo(new Point(0, h), new Point(0, h - r), true, true);
                ctx.LineTo(new Point(0, r), true, true);
                ctx.QuadraticBezierTo(new Point(0, 0), new Point(r, 0), true, true);
            }
            geom.Freeze();

            _bgPath.Data = geom;
            _glassTintPath.Data = geom;
            _borderPath.Data = geom;
            _innerRimPath.Data = geom;
            _glassHost.Clip = geom;
            _innerRimPath.Clip = geom;

            // Curved upper liquid specular reflection
            StreamGeometry sheen = new StreamGeometry();
            using (StreamGeometryContext ctx = sheen.Open())
            {
                double shH = h * 0.44;
                ctx.BeginFigure(new Point(2, 0), true, true);
                ctx.LineTo(new Point(w - 2, 0), true, true);
                ctx.LineTo(new Point(w - 2, shH * 0.68), true, true);
                ctx.QuadraticBezierTo(new Point(w / 2.0, shH * 1.18), new Point(2, shH * 0.68), true, true);
            }
            sheen.Freeze();
            _sheenPath.Data = sheen;
            _sheenPath.Clip = geom;

            // Bottom caustic bounce light
            StreamGeometry caustic = new StreamGeometry();
            using (StreamGeometryContext ctx = caustic.Open())
            {
                double chH = h * 0.36;
                ctx.BeginFigure(new Point(2, h), true, true);
                ctx.LineTo(new Point(w - 2, h), true, true);
                ctx.LineTo(new Point(w - 2, h - chH * 0.52), true, true);
                ctx.QuadraticBezierTo(new Point(w / 2.0, h - chH * 1.06), new Point(2, h - chH * 0.52), true, true);
            }
            caustic.Freeze();
            _causticPath.Data = caustic;
            _causticPath.Clip = geom;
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
            double baseOpacity = 1.0 - clarity * 0.72;
            _bgPath.Opacity = baseOpacity;

            double lumBoost = Math.Max(0.0, bgLuminance - 0.35) * 0.55;
            byte veilAlpha = (byte)Math.Max(0, Math.Min(140, Math.Round((lumBoost + (1.0 - clarity) * 0.24) * 255.0)));
            if (_theme.Name == "Liquid Glass")
            {
                _glassTintPath.Fill = new SolidColorBrush(Color.FromArgb(veilAlpha, 12, 16, 28));
                _sheenPath.Opacity = 0.58 + clarity * 0.42;
            }
            else
            {
                _glassTintPath.Fill = new SolidColorBrush(Color.FromArgb((byte)(veilAlpha / 2), 14, 18, 30));
                _sheenPath.Opacity = 0.85;
            }
        }

        private void UpdateLiveBackdrop()
        {
            if (!_dockActive || _isFullscreenHidden || !_theme.UseLiveBackdrop || !_excludeCaptureOk || _hwnd == IntPtr.Zero)
            {
                if (_glassHost.Visibility != Visibility.Collapsed)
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

                double pw = _pillHost.Width > 0 ? _pillHost.Width : _currentPillW;
                double leftDip = Left + (Width - pw) / 2.0;
                double topDip = Top + Height - _bottomMargin - _pillHeight + _currentSlideY;

                int sx = (int)Math.Round(leftDip * dpiX);
                int sy = (int)Math.Round(topDip * dpiY);
                int sw = Math.Max(16, (int)Math.Round(pw * dpiX));
                int sh = Math.Max(16, (int)Math.Round(_pillHeight * dpiY));

                if (_backdrop.Capture(sx, sy, sw, sh))
                {
                    if (_glassBackdropImg.Source != _backdrop.Bitmap)
                        _glassBackdropImg.Source = _backdrop.Bitmap;
                    _glassHost.Visibility = Visibility.Visible;
                    UpdateGlassTint(_backdrop.AverageLuminance);
                }
            }
            catch { }
        }

        // =====================================================================
        // ITEMS, PINNED TASKBAR SHORTCUTS & RUNNING WINDOWS
        // =====================================================================
        private void LoadStaticItems()
        {
            _pinnedItems.Clear();

            // 1. macOS-style Launchpad / Start Menu button
            _launcherItem = new DockItem
            {
                Key = "__launcher__",
                Name = "Applications",
                IsLauncher = true
            };

            // 2. Real pinned taskbar apps from Windows
            string pinnedDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(pinnedDir))
            {
                try
                {
                    string[] files = Directory.GetFiles(pinnedDir, "*.lnk");
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    foreach (string lnk in files)
                    {
                        string target, args, workDir;
                        ResolveShortcut(lnk, out target, out args, out workDir);
                        string name = System.IO.Path.GetFileNameWithoutExtension(lnk);
                        string key = !string.IsNullOrEmpty(target)
                            ? NormalizePathKey(target)
                            : ("lnk:" + name.ToLowerInvariant());

                        if (seen.Contains(key)) continue;
                        // Skip self if user pinned NotchFlow
                        if (!string.IsNullOrEmpty(target) &&
                            target.EndsWith("NotchFlow.exe", StringComparison.OrdinalIgnoreCase))
                            continue;

                        seen.Add(key);
                        ImageSource icon = ExtractIconForPath(target, lnk);
                        if (icon == null) icon = MakeFallbackAppIcon(name);

                        _pinnedItems.Add(new DockItem
                        {
                            Key = key,
                            Name = name,
                            ExePath = target,
                            ShortcutPath = lnk,
                            Arguments = args,
                            WorkingDir = workDir,
                            Icon = icon,
                            IsPinned = true
                        });
                    }
                }
                catch { }
            }

            // Fallback defaults if no pinned shortcuts found
            if (_pinnedItems.Count == 0)
            {
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string explorer = System.IO.Path.Combine(winDir, "explorer.exe");
                _pinnedItems.Add(new DockItem
                {
                    Key = NormalizePathKey(explorer),
                    Name = "File Explorer",
                    ExePath = explorer,
                    Icon = ExtractIconForPath(explorer, null) ?? MakeFallbackAppIcon("E"),
                    IsPinned = true
                });
            }

            // 3. Trash / Recycle Bin
            _lastTrashEmpty = NativeInterop.IsRecycleBinEmpty();
            _trashItem = new DockItem
            {
                Key = "__trash__",
                Name = _lastTrashEmpty ? "Trash" : "Trash (Full)",
                IsTrash = true,
                Icon = GetRecycleBinIcon(_lastTrashEmpty)
            };
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (!_dockActive) return;

            // Keep dock on top and Windows taskbar hidden while enabled
            if (_hwnd != IntPtr.Zero && !_isFullscreenHidden)
                NativeInterop.ForceTopMost(_hwnd);

            if (NativeInterop.IsTaskbarVisible())
                NativeInterop.HideWindowsTaskbar();

            // Update Recycle Bin empty/full icon periodically
            if ((DateTime.UtcNow - _lastTrashCheck).TotalSeconds >= 3.0)
            {
                _lastTrashCheck = DateTime.UtcNow;
                bool empty = NativeInterop.IsRecycleBinEmpty();
                if (empty != _lastTrashEmpty)
                {
                    _lastTrashEmpty = empty;
                    _trashItem.Name = empty ? "Trash" : "Trash (Full)";
                    _trashItem.Icon = GetRecycleBinIcon(empty);
                    if (_trashItem.IconVisual is Image)
                        ((Image)_trashItem.IconVisual).Source = _trashItem.Icon;
                }
            }

            RefreshRunningApps(false);
        }

        private void RefreshRunningApps(bool forceRebuild)
        {
            IntPtr fg = NativeInterop.GetForegroundWindow();
            uint myPid = (uint)Process.GetCurrentProcess().Id;

            Dictionary<string, List<IntPtr>> runningByKey = new Dictionary<string, List<IntPtr>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> nameByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> exeByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, IntPtr> primaryHwndByKey = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);

            NativeInterop.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!NativeInterop.IsWindowVisible(hwnd)) return true;
                if (hwnd == _hwnd || hwnd == _notchHwnd) return true;
                if (NativeInterop.IsWindowCloaked(hwnd)) return true;

                int ex = NativeInterop.GetWindowLong(hwnd, NativeInterop.GWL_EXSTYLE);
                bool isTool = (ex & NativeInterop.WS_EX_TOOLWINDOW) != 0;
                bool isApp = (ex & NativeInterop.WS_EX_APPWINDOW) != 0;
                if (isTool && !isApp) return true;

                IntPtr owner = NativeInterop.GetWindow(hwnd, NativeInterop.GW_OWNER);
                if (owner != IntPtr.Zero && !isApp) return true;

                int len = NativeInterop.GetWindowTextLength(hwnd);
                if (len <= 0) return true;

                StringBuilder clsSb = new StringBuilder(64);
                NativeInterop.GetClassName(hwnd, clsSb, clsSb.Capacity);
                string cls = clsSb.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "Windows.UI.Core.CoreWindow")
                    return true;

                uint pid;
                NativeInterop.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == myPid) return true;

                StringBuilder titleSb = new StringBuilder(len + 1);
                NativeInterop.GetWindowText(hwnd, titleSb, titleSb.Capacity);
                string title = titleSb.ToString().Trim();
                if (string.IsNullOrEmpty(title)) return true;

                string exe = NativeInterop.GetProcessPath(pid);
                string key;
                string displayName;
                if (string.Equals(cls, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(exe) && exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)))
                {
                    // Group UWP apps distinctly by window title
                    key = "uwp:" + title.ToLowerInvariant();
                    displayName = title;
                }
                else if (!string.IsNullOrEmpty(exe))
                {
                    key = NormalizePathKey(exe);
                    displayName = CleanAppName(exe, title);
                }
                else
                {
                    key = "hwnd:" + hwnd.ToInt64();
                    displayName = title;
                }

                if (!runningByKey.ContainsKey(key))
                {
                    runningByKey[key] = new List<IntPtr>();
                    nameByKey[key] = displayName;
                    exeByKey[key] = exe;
                    primaryHwndByKey[key] = hwnd;
                }
                runningByKey[key].Add(hwnd);
                return true;
            }, IntPtr.Zero);

            // Reset running flags on pinned items
            HashSet<string> pinnedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DockItem p in _pinnedItems)
            {
                pinnedKeys.Add(p.Key);
                p.Windows.Clear();
                if (runningByKey.ContainsKey(p.Key))
                {
                    p.IsRunning = true;
                    p.Windows.AddRange(runningByKey[p.Key]);
                    p.IsForeground = p.Windows.Contains(fg);
                }
                else
                {
                    p.IsRunning = false;
                    p.IsForeground = false;
                }
                // Stop launch bounce once running!
                if (p.IsRunning && p.IsBouncing) p.IsBouncing = false;
            }

            // Build signature of unpinned running apps to avoid rebuilding DOM unnecessarily
            List<string> extraKeys = new List<string>();
            foreach (var kv in runningByKey)
            {
                if (!pinnedKeys.Contains(kv.Key))
                    extraKeys.Add(kv.Key);
            }
            extraKeys.Sort(StringComparer.OrdinalIgnoreCase);
            string sig = string.Join("|", extraKeys.ToArray());

            bool needsRebuild = forceRebuild || sig != _lastRunningSig;
            if (needsRebuild)
            {
                _lastRunningSig = sig;
                Dictionary<string, DockItem> existing = new Dictionary<string, DockItem>(StringComparer.OrdinalIgnoreCase);
                foreach (DockItem r in _runningOnlyItems) existing[r.Key] = r;

                _runningOnlyItems.Clear();
                foreach (string k in extraKeys)
                {
                    DockItem item;
                    if (existing.TryGetValue(k, out item))
                    {
                        item.Windows.Clear();
                        item.Windows.AddRange(runningByKey[k]);
                        item.IsRunning = true;
                        item.IsForeground = item.Windows.Contains(fg);
                    }
                    else
                    {
                        string exe = exeByKey[k];
                        IntPtr hw = primaryHwndByKey[k];
                        ImageSource icon = ExtractIconForWindow(hw, exe) ?? MakeFallbackAppIcon(nameByKey[k]);
                        item = new DockItem
                        {
                            Key = k,
                            Name = nameByKey[k],
                            ExePath = exe,
                            Icon = icon,
                            IsRunning = true,
                            IsForeground = runningByKey[k].Contains(fg)
                        };
                        item.Windows.AddRange(runningByKey[k]);
                    }
                    _runningOnlyItems.Add(item);
                }
                RebuildDockUI();
            }
            else
            {
                foreach (DockItem r in _runningOnlyItems)
                {
                    r.Windows.Clear();
                    if (runningByKey.ContainsKey(r.Key))
                    {
                        r.Windows.AddRange(runningByKey[r.Key]);
                        r.IsRunning = true;
                        r.IsForeground = r.Windows.Contains(fg);
                    }
                    else
                    {
                        r.IsRunning = false;
                        r.IsForeground = false;
                    }
                }
                foreach (DockItem item in _allItems)
                    UpdateItemDot(item);
            }
        }

        private void RebuildDockUI()
        {
            _itemsPanel.Children.Clear();
            _allItems.Clear();

            // Launcher + Pinned
            AddSlotToPanel(_launcherItem);
            foreach (DockItem p in _pinnedItems)
                AddSlotToPanel(p);

            // Divider + Unpinned running apps
            if (_runningOnlyItems.Count > 0)
            {
                _itemsPanel.Children.Add(MakeDivider());
                foreach (DockItem r in _runningOnlyItems)
                    AddSlotToPanel(r);
            }

            // Divider + Trash
            _itemsPanel.Children.Add(MakeDivider());
            AddSlotToPanel(_trashItem);

            RecomputeRestCenters();
            double baseW = ComputePillWidth();
            _currentPillW = baseW;
            UpdatePillGeometry(baseW);
        }

        private void AddSlotToPanel(DockItem item)
        {
            if (item.Slot == null)
                BuildItemSlot(item);
            UpdateItemDot(item);
            _allItems.Add(item);
            _itemsPanel.Children.Add(item.Slot);
        }

        private void BuildItemSlot(DockItem item)
        {
            Grid slot = new Grid
            {
                Width = _iconSize + _iconGap,
                Height = _pillHeight - 4,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            ScaleTransform sc = new ScaleTransform(1.0, 1.0);
            TranslateTransform tr = new TranslateTransform(0, 0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(sc);
            tg.Children.Add(tr);

            FrameworkElement iconVisual;
            if (item.IsLauncher)
            {
                iconVisual = BuildLaunchpadVectorIcon();
            }
            else
            {
                Image img = new Image
                {
                    Source = item.Icon,
                    Width = _iconSize,
                    Height = _iconSize,
                    Stretch = Stretch.Uniform,
                    RenderTransformOrigin = new Point(0.5, 1.0),
                    RenderTransform = tg
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconVisual = img;
            }
            iconVisual.HorizontalAlignment = HorizontalAlignment.Center;
            iconVisual.VerticalAlignment = VerticalAlignment.Bottom;
            iconVisual.Margin = new Thickness(0, 0, 0, 9);
            if (item.IsLauncher)
            {
                iconVisual.RenderTransformOrigin = new Point(0.5, 1.0);
                iconVisual.RenderTransform = tg;
            }

            Border dot = new Border
            {
                Width = 4,
                Height = 4,
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 1),
                Opacity = 0
            };

            slot.Children.Add(iconVisual);
            slot.Children.Add(dot);

            DockItem captured = item;
            slot.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                OnItemClick(captured);
            };
            slot.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                ShowItemContextMenu(captured, slot);
            };

            item.Slot = slot;
            item.IconVisual = iconVisual;
            item.Scale = sc;
            item.Translate = tr;
            item.Dot = dot;
        }

        private FrameworkElement BuildLaunchpadVectorIcon()
        {
            double sz = Math.Max(26.0, _iconSize - 2.0);
            double radius = sz * 0.28;

            // Outer dark obsidian glass squircle with aurora gradient border
            Border bg = new Border
            {
                Width = sz,
                Height = sz,
                CornerRadius = new CornerRadius(radius),
                Background = new LinearGradientBrush(
                    Color.FromArgb(245, 28, 33, 58),
                    Color.FromArgb(248, 10, 12, 24),
                    new Point(0, 0),
                    new Point(1, 1)),
                BorderBrush = new LinearGradientBrush(
                    Color.FromArgb(190, 125, 211, 252),
                    Color.FromArgb(140, 192, 132, 252),
                    new Point(0, 0),
                    new Point(1, 1)),
                BorderThickness = new Thickness(1.1),
                SnapsToDevicePixels = true
            };

            Grid layer = new Grid();

            // Subtle top glass sheen highlight
            Border sheen = new Border
            {
                CornerRadius = new CornerRadius(radius - 1, radius - 1, sz * 0.1, sz * 0.1),
                Height = sz * 0.46,
                VerticalAlignment = VerticalAlignment.Top,
                Background = new LinearGradientBrush(
                    Color.FromArgb(52, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255),
                    new Point(0.5, 0),
                    new Point(0.5, 1))
            };
            layer.Children.Add(sheen);

            // 3x3 grid of sleek rounded gradient tiles
            double pad = Math.Max(5.0, sz * 0.19);
            double tileMargin = Math.Max(1.2, sz * 0.042);
            double tileRadius = Math.Max(2.0, sz * 0.075);

            System.Windows.Controls.Primitives.UniformGrid grid = new System.Windows.Controls.Primitives.UniformGrid
            {
                Rows = 3,
                Columns = 3,
                Margin = new Thickness(pad)
            };

            Color[,] palette = new Color[,]
            {
                { Color.FromRgb(255, 122, 138), Color.FromRgb(236, 72, 153) },  // coral -> rose
                { Color.FromRgb(253, 224, 71),  Color.FromRgb(249, 115, 22) },  // sunlit -> amber
                { Color.FromRgb(110, 231, 183), Color.FromRgb(16, 185, 129) },  // mint -> emerald
                { Color.FromRgb(125, 211, 252), Color.FromRgb(59, 130, 246) },  // sky -> blue
                { Color.FromRgb(196, 181, 253), Color.FromRgb(139, 92, 246) },  // lavender -> violet
                { Color.FromRgb(249, 168, 212), Color.FromRgb(192, 132, 252) }, // pink -> orchid
                { Color.FromRgb(103, 232, 249), Color.FromRgb(20, 184, 166) },  // cyan -> teal
                { Color.FromRgb(147, 197, 253), Color.FromRgb(99, 102, 241) },  // ice -> indigo
                { Color.FromRgb(226, 232, 240), Color.FromRgb(148, 163, 184) }  // pearl -> slate
            };

            for (int i = 0; i < 9; i++)
            {
                grid.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(tileRadius),
                    Margin = new Thickness(tileMargin),
                    Background = new LinearGradientBrush(
                        palette[i, 0],
                        palette[i, 1],
                        new Point(0, 0),
                        new Point(1, 1)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
                    BorderThickness = new Thickness(0.5)
                });
            }

            layer.Children.Add(grid);
            bg.Child = layer;
            return bg;
        }

        private FrameworkElement MakeDivider()
        {
            return new Grid
            {
                Width = DIVIDER_WIDTH,
                Height = _pillHeight - 8,
                VerticalAlignment = VerticalAlignment.Bottom,
                Children =
                {
                    new Rectangle
                    {
                        Width = 1,
                        Height = Math.Max(20.0, _iconSize * 0.80),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 0, 6),
                        Fill = new SolidColorBrush(Color.FromArgb(72, 255, 255, 255))
                    }
                }
            };
        }

        private void UpdateItemDot(DockItem item)
        {
            if (item.Dot == null) return;
            if (!item.IsRunning)
            {
                item.Dot.Opacity = 0;
                return;
            }
            if (item.IsForeground)
            {
                item.Dot.Width = 12;
                item.Dot.Height = 4;
                item.Dot.CornerRadius = new CornerRadius(2);
                item.Dot.Background = _theme.Accent;
                item.Dot.Opacity = 1.0;
            }
            else
            {
                item.Dot.Width = 4.5;
                item.Dot.Height = 4.5;
                item.Dot.CornerRadius = new CornerRadius(2.25);
                item.Dot.Background = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255));
                item.Dot.Opacity = 0.85;
            }
        }

        private void OnItemClick(DockItem item)
        {
            if (item.IsLauncher)
            {
                TriggerBounce(item);
                NativeInterop.TriggerStartMenu();
                return;
            }
            if (item.IsTrash)
            {
                TriggerBounce(item);
                NativeInterop.OpenUri("shell:RecycleBinFolder");
                return;
            }

            if (item.IsRunning && item.Windows.Count > 0)
            {
                IntPtr target = item.Windows[0];
                if (!NativeInterop.IsWindow(target))
                {
                    LaunchItem(item);
                    return;
                }
                if (item.IsForeground && !NativeInterop.IsIconic(target))
                {
                    NativeInterop.ShowWindow(target, NativeInterop.SW_MINIMIZE);
                }
                else
                {
                    if (NativeInterop.IsIconic(target))
                        NativeInterop.ShowWindow(target, NativeInterop.SW_RESTORE);
                    NativeInterop.BringWindowToTop(target);
                    NativeInterop.SetForegroundWindow(target);
                }
                return;
            }

            LaunchItem(item);
        }

        private void LaunchItem(DockItem item)
        {
            TriggerBounce(item);
            try
            {
                if (!string.IsNullOrEmpty(item.ShortcutPath) && File.Exists(item.ShortcutPath))
                {
                    Process.Start(new ProcessStartInfo(item.ShortcutPath) { UseShellExecute = true });
                }
                else if (!string.IsNullOrEmpty(item.ExePath))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(item.ExePath)
                    {
                        UseShellExecute = true
                    };
                    if (!string.IsNullOrEmpty(item.Arguments)) psi.Arguments = item.Arguments;
                    if (!string.IsNullOrEmpty(item.WorkingDir)) psi.WorkingDirectory = item.WorkingDir;
                    Process.Start(psi);
                }
            }
            catch { }
        }

        private void ShowItemContextMenu(DockItem item, FrameworkElement target)
        {
            ContextMenu menu = new ContextMenu();
            if (item.IsLauncher)
            {
                MenuItem open = new MenuItem { Header = "Open Start Menu" };
                open.Click += delegate { NativeInterop.TriggerStartMenu(); };
                menu.Items.Add(open);
                MenuItem desk = new MenuItem { Header = "Show Desktop" };
                desk.Click += delegate { NativeInterop.TriggerShowDesktop(); };
                menu.Items.Add(desk);
            }
            else if (item.IsTrash)
            {
                MenuItem open = new MenuItem { Header = "Open Recycle Bin" };
                open.Click += delegate { NativeInterop.OpenUri("shell:RecycleBinFolder"); };
                menu.Items.Add(open);
            }
            else
            {
                MenuItem open = new MenuItem { Header = item.IsRunning ? "Focus Window" : "Open" };
                open.Click += delegate { OnItemClick(item); };
                menu.Items.Add(open);

                if (item.IsPinned || !string.IsNullOrEmpty(item.ExePath))
                {
                    MenuItem nw = new MenuItem { Header = "New Window" };
                    nw.Click += delegate { LaunchItem(item); };
                    menu.Items.Add(nw);
                }

                if (item.IsRunning && item.Windows.Count > 0)
                {
                    menu.Items.Add(new Separator());
                    MenuItem min = new MenuItem { Header = "Minimize" };
                    min.Click += delegate
                    {
                        foreach (IntPtr w in item.Windows) NativeInterop.ShowWindow(w, NativeInterop.SW_MINIMIZE);
                    };
                    menu.Items.Add(min);

                    MenuItem cls = new MenuItem { Header = "Quit " + item.Name };
                    cls.Click += delegate
                    {
                        foreach (IntPtr w in item.Windows) NativeInterop.PostMessage(w, NativeInterop.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    };
                    menu.Items.Add(cls);
                }
            }
            menu.PlacementTarget = target;
            menu.IsOpen = true;
        }

        // =====================================================================
        // macOS MAGNIFICATION WAVE, BOUNCE & SLIDE ANIMATIONS
        // =====================================================================
        private void RecomputeRestCenters()
        {
            double x = 0;
            foreach (UIElement el in _itemsPanel.Children)
            {
                DockItem found = null;
                foreach (DockItem it in _allItems)
                {
                    if (it.Slot == el) { found = it; break; }
                }
                if (found != null)
                {
                    double baseW = _iconSize + _iconGap;
                    found.RestCenterX = x + baseW / 2.0;
                    x += baseW;
                }
                else
                {
                    x += DIVIDER_WIDTH;
                }
            }
        }

        private double ComputePillWidth()
        {
            double sum = PILL_PAD_X * 2;
            foreach (UIElement el in _itemsPanel.Children)
            {
                DockItem found = null;
                foreach (DockItem it in _allItems)
                {
                    if (it.Slot == el) { found = it; break; }
                }
                if (found != null) sum += found.Slot.Width;
                else sum += DIVIDER_WIDTH;
            }
            return sum;
        }

        private void TriggerBounce(DockItem item)
        {
            if (!_config.DockLaunchBounce) return;
            item.IsBouncing = true;
            item.BounceStart = DateTime.UtcNow;
            StartAnimLoop();
        }

        private void OnDockMouseEnter(object sender, MouseEventArgs e)
        {
            if (_isFullscreenHidden) return;
            _isPointerOver = true;
            _pointerXInItems = e.GetPosition(_itemsPanel).X;
            UpdateMagnificationTargets();
            StartAnimLoop();
        }

        private void OnDockMouseMove(object sender, MouseEventArgs e)
        {
            if (_isFullscreenHidden) return;
            _isPointerOver = true;
            // Map pointer against resting layout width so magnification wave tracks cursor smoothly without feedback jitter
            Point p = e.GetPosition(_itemsPanel);
            double curW = _itemsPanel.ActualWidth;
            double restW = GetRestTotalWidth();
            double ratio = (curW > 1 && restW > 1) ? (restW / curW) : 1.0;
            _pointerXInItems = p.X * ratio;
            UpdateMagnificationTargets();
            StartAnimLoop();
        }

        private void OnDockMouseLeave(object sender, MouseEventArgs e)
        {
            _isPointerOver = false;
            _pointerXInItems = -1;
            _hoveredItem = null;
            foreach (DockItem it in _allItems)
                it.TargetScale = 1.0;
            StartAnimLoop();
        }

        private double GetRestTotalWidth()
        {
            double w = 0;
            foreach (UIElement el in _itemsPanel.Children)
            {
                bool isSlot = false;
                foreach (DockItem it in _allItems)
                {
                    if (it.Slot == el) { isSlot = true; break; }
                }
                w += isSlot ? (_iconSize + _iconGap) : DIVIDER_WIDTH;
            }
            return w;
        }

        private void UpdateMagnificationTargets()
        {
            if (!_isPointerOver || _pointerXInItems < 0)
            {
                _hoveredItem = null;
                foreach (DockItem it in _allItems) it.TargetScale = 1.0;
                return;
            }

            DockItem nearest = null;
            double nearestDist = double.MaxValue;
            foreach (DockItem it in _allItems)
            {
                double dist = Math.Abs(_pointerXInItems - it.RestCenterX);
                double factor = Math.Exp(-(dist * dist) / (2.0 * _magSigma * _magSigma));
                it.TargetScale = 1.0 + _maxMagBonus * factor;
                if (dist < nearestDist)
                {
                    nearestDist = dist;
                    nearest = it;
                }
            }
            _hoveredItem = nearestDist < Math.Max(34.0, _iconSize * 0.95) ? nearest : null;
        }

        private void StartAnimLoop()
        {
            if (!_animHooked)
            {
                _animHooked = true;
                _lastAnimUtc = DateTime.UtcNow;
                CompositionTarget.Rendering += OnAnimFrame;
            }
        }

        private void StopAnimLoop()
        {
            if (_animHooked)
            {
                _animHooked = false;
                CompositionTarget.Rendering -= OnAnimFrame;
            }
        }

        private void OnAnimFrame(object sender, EventArgs e)
        {
            bool anyActive = false;
            DateTime now = DateTime.UtcNow;
            double dt = (now - _lastAnimUtc).TotalSeconds;
            _lastAnimUtc = now;
            if (dt < 0.001) dt = 0.001;
            if (dt > 0.05) dt = 0.05;

            // Frame-rate-independent exponential smoothing (identical feel at 60/120/144/240 Hz)
            double kSlide = 1.0 - Math.Exp(-14.0 * dt);
            double kMag = 1.0 - Math.Exp(-18.0 * dt);
            double kPill = 1.0 - Math.Exp(-22.0 * dt);
            double kTip = 1.0 - Math.Exp(-20.0 * dt);

            // 1. Slide up / fullscreen hide
            double slideDiff = _targetSlideY - _currentSlideY;
            if (Math.Abs(slideDiff) > 0.35)
            {
                _currentSlideY += slideDiff * kSlide;
                anyActive = true;
            }
            else
            {
                _currentSlideY = _targetSlideY;
            }
            _slideTransform.Y = _currentSlideY;

            // 2. Per-icon magnification wave + launch bounce
            foreach (DockItem it in _allItems)
            {
                double diff = it.TargetScale - it.CurrentScale;
                if (Math.Abs(diff) > 0.004)
                {
                    it.CurrentScale += diff * kMag;
                    anyActive = true;
                }
                else
                {
                    it.CurrentScale = it.TargetScale;
                }

                double bounceY = 0;
                if (it.IsBouncing)
                {
                    double elapsed = (now - it.BounceStart).TotalSeconds;
                    if (elapsed < 1.35)
                    {
                        bounceY = Math.Abs(Math.Sin(elapsed * Math.PI * 3.0)) * Math.Exp(-elapsed * 1.3) * 24.0;
                        anyActive = true;
                    }
                    else
                    {
                        it.IsBouncing = false;
                    }
                }

                it.Scale.ScaleX = it.CurrentScale;
                it.Scale.ScaleY = it.CurrentScale;
                it.Translate.Y = -((it.CurrentScale - 1.0) * 10.0) - bounceY;
                it.Slot.Width = _iconSize * it.CurrentScale + _iconGap;
            }

            // 3. Smooth pill width tracking
            double targetPillW = ComputePillWidth();
            double pDiff = targetPillW - _currentPillW;
            if (Math.Abs(pDiff) > 0.4)
            {
                _currentPillW += pDiff * kPill;
                anyActive = true;
            }
            else
            {
                _currentPillW = targetPillW;
            }
            UpdatePillGeometry(_currentPillW);

            // 4. Tooltip bubble fade & follow hovered icon
            double targetTipOp = (_config.DockShowTooltips && _isPointerOver && _hoveredItem != null) ? 1.0 : 0.0;
            double opDiff = targetTipOp - _tooltipOpacity;
            if (Math.Abs(opDiff) > 0.02)
            {
                _tooltipOpacity += opDiff * kTip;
                anyActive = true;
            }
            else
            {
                _tooltipOpacity = targetTipOp;
            }
            _tooltipPill.Opacity = _tooltipOpacity;

            if (_config.DockShowTooltips && _hoveredItem != null && _hoveredItem.Slot != null)
            {
                if (_tooltipText.Text != _hoveredItem.Name)
                    _tooltipText.Text = _hoveredItem.Name;
                try
                {
                    Point p = _hoveredItem.Slot.TranslatePoint(new Point(_hoveredItem.Slot.ActualWidth / 2.0, 0), _dockArea);
                    double tipW = _tooltipPill.ActualWidth > 0 ? _tooltipPill.ActualWidth : 80;
                    double iconTopFromBottom = 9 + (_iconSize * _hoveredItem.CurrentScale) + ((_hoveredItem.CurrentScale - 1.0) * 10.0) + 14;
                    _tooltipPos.X = p.X - tipW / 2.0;
                    _tooltipPos.Y = -iconTopFromBottom;
                }
                catch { }
            }

            if (!anyActive && !_isPointerOver)
            {
                StopAnimLoop();
                UpdateLiveBackdrop();
            }
        }

        // =====================================================================
        // SHORTCUT & HIGH-RES ICON HELPERS
        // =====================================================================
        private static string NormalizePathKey(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try { return System.IO.Path.GetFullPath(path).TrimEnd('\\').ToLowerInvariant(); }
            catch { return path.Trim().ToLowerInvariant(); }
        }

        private static string CleanAppName(string exePath, string windowTitle)
        {
            try
            {
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrEmpty(fvi.FileDescription))
                {
                    string d = fvi.FileDescription.Trim();
                    if (d.Length > 0 && d.Length <= 28) return d;
                }
                if (!string.IsNullOrEmpty(fvi.ProductName))
                {
                    string pn = fvi.ProductName.Trim();
                    if (pn.Length > 0 && pn.Length <= 28) return pn;
                }
            }
            catch { }
            string fname = System.IO.Path.GetFileNameWithoutExtension(exePath);
            if (!string.IsNullOrEmpty(fname))
                return char.ToUpperInvariant(fname[0]) + (fname.Length > 1 ? fname.Substring(1) : "");
            return windowTitle;
        }

        private static void ResolveShortcut(string lnkPath, out string target, out string args, out string workDir)
        {
            target = null;
            args = null;
            workDir = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember("CreateShortcut",
                    System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                if (shortcut != null)
                {
                    Type scType = shortcut.GetType();
                    target = scType.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
                    args = scType.InvokeMember("Arguments", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
                    workDir = scType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
                    Marshal.ReleaseComObject(shortcut);
                }
                Marshal.ReleaseComObject(shell);
            }
            catch { }
        }

        // IImageList / SHGetImageList for crisp 48x48 / 256x256 macOS-grade icons
        private const int SHIL_EXTRALARGE = 2; // 48x48
        private const int ILD_TRANSPARENT = 0x00000001;
        private static readonly Guid IID_IImageList = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");

        [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IImageList
        {
            [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
            [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            [PreserveSig] int Draw(IntPtr pimldp);
            [PreserveSig] int Remove(int i);
            [PreserveSig] int GetIcon(int i, int flags, out IntPtr picon);
        }

        [DllImport("shell32.dll", EntryPoint = "#727")]
        private static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        private ImageSource ExtractIconForPath(string targetPath, string lnkPath)
        {
            string key = !string.IsNullOrEmpty(targetPath) ? targetPath : lnkPath;
            if (string.IsNullOrEmpty(key)) return null;

            ImageSource cached;
            if (_iconCache.TryGetValue(key, out cached)) return cached;

            ImageSource img = null;
            if (!string.IsNullOrEmpty(targetPath) && File.Exists(targetPath))
                img = GetShellExtraLargeIcon(targetPath);
            if (img == null && !string.IsNullOrEmpty(lnkPath) && File.Exists(lnkPath))
                img = GetShellExtraLargeIcon(lnkPath);

            if (img != null) _iconCache[key] = img;
            return img;
        }

        private ImageSource ExtractIconForWindow(IntPtr hwnd, string exePath)
        {
            if (!string.IsNullOrEmpty(exePath) &&
                !exePath.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                ImageSource fromExe = ExtractIconForPath(exePath, null);
                if (fromExe != null) return fromExe;
            }
            try
            {
                IntPtr hIcon = IntPtr.Zero;
                IntPtr res;
                NativeInterop.SendMessageTimeout(hwnd, NativeInterop.WM_GETICON, new IntPtr(NativeInterop.ICON_BIG),
                    IntPtr.Zero, NativeInterop.SMTO_ABORTIFHUNG, 120, out res);
                hIcon = res;
                if (hIcon == IntPtr.Zero)
                    hIcon = NativeInterop.GetClassLongSafe(hwnd, NativeInterop.GCLP_HICON);
                if (hIcon == IntPtr.Zero)
                {
                    NativeInterop.SendMessageTimeout(hwnd, NativeInterop.WM_GETICON, new IntPtr(NativeInterop.ICON_SMALL2),
                        IntPtr.Zero, NativeInterop.SMTO_ABORTIFHUNG, 120, out res);
                    hIcon = res;
                }
                if (hIcon != IntPtr.Zero)
                    return HIconToBitmapSource(hIcon, false);
            }
            catch { }
            return null;
        }

        private static ImageSource GetShellExtraLargeIcon(string path)
        {
            try
            {
                NativeInterop.SHFILEINFO shfi = new NativeInterop.SHFILEINFO();
                IntPtr ret = NativeInterop.SHGetFileInfo(
                    path, 0, ref shfi, (uint)Marshal.SizeOf(typeof(NativeInterop.SHFILEINFO)),
                    0x000004000 /* SHGFI_SYSICONINDEX */);
                if (ret != IntPtr.Zero)
                {
                    Guid iid = IID_IImageList;
                    IImageList iml;
                    if (SHGetImageList(SHIL_EXTRALARGE, ref iid, out iml) == 0 && iml != null)
                    {
                        IntPtr hIcon = IntPtr.Zero;
                        if (iml.GetIcon(shfi.iIcon, ILD_TRANSPARENT, out hIcon) == 0 && hIcon != IntPtr.Zero)
                            return HIconToBitmapSource(hIcon, true);
                    }
                }
            }
            catch { }

            try
            {
                NativeInterop.SHFILEINFO shfi = new NativeInterop.SHFILEINFO();
                IntPtr ret = NativeInterop.SHGetFileInfo(
                    path, 0, ref shfi, (uint)Marshal.SizeOf(typeof(NativeInterop.SHFILEINFO)),
                    NativeInterop.SHGFI_ICON | NativeInterop.SHGFI_LARGEICON);
                if (ret != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
                    return HIconToBitmapSource(shfi.hIcon, true);
            }
            catch { }
            return null;
        }

        private static ImageSource GetRecycleBinIcon(bool empty)
        {
            try
            {
                NativeInterop.SHSTOCKICONINFO sii = new NativeInterop.SHSTOCKICONINFO();
                sii.cbSize = (uint)Marshal.SizeOf(typeof(NativeInterop.SHSTOCKICONINFO));
                int hr = NativeInterop.SHGetStockIconInfo(
                    empty ? NativeInterop.SIID_RECYCLER : NativeInterop.SIID_RECYCLERFULL,
                    NativeInterop.SHGSI_ICON | NativeInterop.SHGSI_LARGEICON,
                    ref sii);
                if (hr == 0 && sii.hIcon != IntPtr.Zero)
                    return HIconToBitmapSource(sii.hIcon, true);
            }
            catch { }
            return MakeFallbackAppIcon("T");
        }

        private static ImageSource HIconToBitmapSource(IntPtr hIcon, bool destroy)
        {
            try
            {
                ImageSource src = Imaging.CreateBitmapSourceFromHIcon(
                    hIcon, Int32Rect.Empty,
                    System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            catch { return null; }
            finally
            {
                if (destroy && hIcon != IntPtr.Zero)
                    NativeInterop.DestroyIcon(hIcon);
            }
        }

        private static ImageSource MakeFallbackAppIcon(string label)
        {
            string letter = string.IsNullOrEmpty(label) ? "?" : label.Substring(0, 1).ToUpperInvariant();
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                LinearGradientBrush bg = new LinearGradientBrush(
                    Color.FromRgb(92, 148, 255), Color.FromRgb(138, 92, 246), 45);
                dc.DrawRoundedRectangle(bg, null, new Rect(2, 2, 40, 40), 10, 10);
                FormattedText ft = new FormattedText(
                    letter,
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    21, Brushes.White, 1.0);
                dc.DrawText(ft, new Point(22 - ft.Width / 2.0, 22 - ft.Height / 2.0));
            }
            System.Windows.Media.Imaging.RenderTargetBitmap rtb =
                new System.Windows.Media.Imaging.RenderTargetBitmap(44, 44, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }
    }
}
