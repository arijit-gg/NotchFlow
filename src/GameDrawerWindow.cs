using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Colors = System.Windows.Media.Colors;
using Point = System.Windows.Point;

namespace NotchFlow
{
    public class GameDrawerWindow : Window
    {
        private readonly AppConfig _config;
        private NotchTheme _theme;
        private bool _isOpen;
        private bool _settingsOpen;
        private bool _isDragging;
        private double _dragStartMouseAngle;
        private double _dragStartBarrelAngle;
        private double _lastDragAngle;
        private DateTime _lastDragTime;
        private double _dragVelocity;
        private int _lastClickIndex = -1;
        private string _activeFilter = "All"; // "All", "Favorites", "Recent"
        private Button _filterCycleBtn;
        private SoundPlayer _clickSound;
        private double _barrelAngle = 0;
        private int _selectedIndex = 0;
        private List<GameItem> _visibleGames = new List<GameItem>();

        private Grid _rootGrid;
        private Border _edgeHandle;
        private ScaleTransform _handleScale;
        private Border _handleGlowBar;

        private Grid _barrelPopup;
        private Ellipse _outerRing;
        private Border _centerHub;
        private Polygon _firingNotch;
        private TranslateTransform _popupSlide;
        private ScaleTransform _popupScale;
        private Canvas _barrelCanvas;
        private RotateTransform _barrelRotate;
        private readonly List<RotateTransform> _chamberCounterRotates = new List<RotateTransform>();
        private readonly List<Border> _chamberBorders = new List<Border>();

        private TextBlock _hubTitle;
        private TextBlock _hubMeta;
        private Button _hubLaunchBtn;
        private TextBlock _hubStatsText;
        private Border _statsArcBadge;
        private DispatcherTimer _outsideClickTimer;
        private bool _wasMouseDownOutside;
        private Border _settingsOverlay;
        private TranslateTransform _settingsSlide;
        private DispatcherTimer _statsTimer;
        private DispatcherTimer _hoverOpenTimer;
        private readonly Dictionary<string, ImageSource> _iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        private const double BarrelSize = 460.0;
        private const double BarrelCenter = BarrelSize / 2.0;
        private const double ChamberOrbitRadius = 152.0;
        private const double ChamberDiameter = 68.0;

        private static readonly string[] AccentPalette = new[] { "#6CC4FF", "#A78BFA", "#34D399", "#F472B6", "#FBBF24", "#FB7185", "#38BDF8" };

        public GameDrawerWindow(AppConfig config, NotchTheme theme)
        {
            _config = config;
            _theme = theme ?? NotchTheme.Get(config.Theme);

            Title = "NotchFlow Game Barrel";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            ShowActivated = true;

            BuildUi();
            InitClickSound();
            PositionWindow();
            ApplyTheme(_theme);
            RebuildBarrelChambers();

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                NativeInterop.ApplyToolWindowStyle(hwnd, true);
            };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    if (_settingsOpen) ToggleSettings(false);
                    else if (_isOpen) CloseDrawer();
                }
                else if (_isOpen && !_settingsOpen)
                {
                    if (e.Key == Key.Right || e.Key == Key.Down) SpinBy(1);
                    else if (e.Key == Key.Left || e.Key == Key.Up) SpinBy(-1);
                    else if (e.Key == Key.Enter && _visibleGames.Count > 0)
                        LaunchGame(_visibleGames[_selectedIndex % _visibleGames.Count]);
                }
            };

            MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (!_isOpen || _settingsOpen || _visibleGames.Count <= 1) return;
                SpinBy(e.Delta < 0 ? 1 : -1);
                e.Handled = true;
            };

            _hoverOpenTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
            _hoverOpenTimer.Tick += delegate
            {
                _hoverOpenTimer.Stop();
                if (_config.GameDrawerEnabled && _config.GameDrawerHoverOpen && !_isOpen)
                    OpenDrawer();
            };

            _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _statsTimer.Tick += delegate { UpdateStats(); };
            _statsTimer.Start();

            _outsideClickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
            _outsideClickTimer.Tick += CheckOutsideClick;

            Deactivated += delegate
            {
                if (_isOpen && !_settingsOpen)
                    CloseDrawer();
            };

            SystemEvents.DisplaySettingsChanged += delegate
            {
                Dispatcher.BeginInvoke(new Action(PositionWindow));
            };

            UpdateEdgeHandleVisibility();
        }

        public bool IsDrawerOpen { get { return _isOpen; } }

        public void PositionWindow()
        {
            double sw = SystemParameters.PrimaryScreenWidth;
            double sh = SystemParameters.PrimaryScreenHeight;
            bool isLeft = IsLeftSide();

            // Dock the full barrel flush against the configured screen edge so it slides out from the side
            // with zero clipping and zero overlap between the hub and chambers
            double w = _isOpen ? (BarrelSize + 28) : 30;
            double h = _isOpen ? (BarrelSize + 72) : 130;
            Width = w;
            Height = h;
            Top = (sh - h) / 2.0;
            Left = isLeft ? 0 : (sw - w);

            if (_barrelPopup != null)
            {
                _barrelPopup.HorizontalAlignment = isLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                _barrelPopup.VerticalAlignment = VerticalAlignment.Top;
                _barrelPopup.Margin = isLeft ? new Thickness(-155, 12, 0, 0) : new Thickness(0, 12, -155, 0);
            }

            if (_statsArcBadge != null)
            {
                _statsArcBadge.HorizontalAlignment = isLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                _statsArcBadge.Margin = isLeft ? new Thickness(0, 0, 12, 16) : new Thickness(12, 0, 0, 16);
            }

            if (_edgeHandle != null)
            {
                _edgeHandle.HorizontalAlignment = isLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                _edgeHandle.Margin = isLeft ? new Thickness(2, 0, 0, 0) : new Thickness(0, 0, 2, 0);
            }
        }

        private bool IsLeftSide()
        {
            return string.Equals(_config.GameDrawerSide, "Left", StringComparison.OrdinalIgnoreCase);
        }

        private void BuildUi()
        {
            _rootGrid = new Grid { Background = Brushes.Transparent };
            Content = _rootGrid;

            // Click outside barrel to dismiss
            _rootGrid.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.Source == _rootGrid && _isOpen)
                {
                    if (_settingsOpen) ToggleSettings(false);
                    else CloseDrawer();
                }
            };

            // Subtle floating edge trigger handle
            _handleScale = new ScaleTransform(1.0, 1.0);
            _handleGlowBar = new Border
            {
                Width = 4,
                Height = 56,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Color.FromArgb(215, 108, 196, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _edgeHandle = new Border
            {
                Width = 14,
                Height = 96,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Color.FromArgb(95, 18, 22, 34)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = "Game Barrel (Ctrl+Alt+L)",
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _handleScale,
                Child = _handleGlowBar
            };
            _edgeHandle.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ToggleDrawer();
            };
            _edgeHandle.MouseEnter += delegate
            {
                AnimateHandleHover(true);
                if (_config.GameDrawerHoverOpen && !_isOpen)
                {
                    _hoverOpenTimer.Stop();
                    _hoverOpenTimer.Start();
                }
            };
            _edgeHandle.MouseLeave += delegate
            {
                _hoverOpenTimer.Stop();
                AnimateHandleHover(false);
            };
            _rootGrid.Children.Add(_edgeHandle);

            // Side-peeking Revolver / Gun Barrel Popup
            _popupSlide = new TranslateTransform(IsLeftSide() ? -(BarrelSize + 24) : (BarrelSize + 24), 0);
            _popupScale = new ScaleTransform(0.88, 0.88);
            TransformGroup popupTransform = new TransformGroup();
            popupTransform.Children.Add(_popupScale);
            popupTransform.Children.Add(_popupSlide);
            _barrelPopup = new Grid
            {
                Width = BarrelSize,
                Height = BarrelSize,
                HorizontalAlignment = IsLeftSide() ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0,
                Visibility = Visibility.Collapsed,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = popupTransform
            };
            _rootGrid.Children.Add(_barrelPopup);

            // Outer metallic/glass barrel body (theme-synced)
            _outerRing = new Ellipse
            {
                Width = BarrelSize - 10,
                Height = BarrelSize - 10,
                Fill = _theme.Surface,
                Stroke = _theme.Border,
                StrokeThickness = 1.8,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 36,
                    ShadowDepth = 0,
                    Opacity = 0.65
                }
            };
            _barrelPopup.Children.Add(_outerRing);

            // Inner etched cylinder track ring
            Ellipse trackRing = new Ellipse
            {
                Width = ChamberOrbitRadius * 2 + ChamberDiameter + 18,
                Height = ChamberOrbitRadius * 2 + ChamberDiameter + 18,
                Stroke = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 6, 4 },
                IsHitTestVisible = false
            };
            _barrelPopup.Children.Add(trackRing);

            // Rotating chamber cylinder canvas
            _barrelRotate = new RotateTransform(0, BarrelCenter, BarrelCenter);
            _barrelCanvas = new Canvas
            {
                Width = BarrelSize,
                Height = BarrelSize,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                RenderTransform = _barrelRotate
            };
            _barrelCanvas.MouseLeftButtonDown += OnBarrelMouseDown;
            _barrelCanvas.MouseMove += OnBarrelMouseMove;
            _barrelCanvas.MouseLeftButtonUp += OnBarrelMouseUp;
            _barrelPopup.Children.Add(_barrelCanvas);

            // Top 12-o'clock active firing notch indicator
            _firingNotch = new Polygon
            {
                Points = new PointCollection { new Point(0, 0), new Point(16, 0), new Point(8, 14) },
                Fill = _theme.Accent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 14, 0, 0),
                IsHitTestVisible = false,
                Effect = new DropShadowEffect
                {
                    Color = _theme.GlowColor,
                    BlurRadius = 12,
                    ShadowDepth = 0,
                    Opacity = 0.85
                }
            };
            _barrelPopup.Children.Add(_firingNotch);

            // Center Hub (selected game details + Launch + quick controls)
            _centerHub = new Border
            {
                Width = 178,
                Height = 178,
                CornerRadius = new CornerRadius(89),
                Background = _theme.SurfaceCard,
                BorderBrush = _theme.Border,
                BorderThickness = new Thickness(1.6),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 22,
                    ShadowDepth = 0,
                    Opacity = 0.55
                }
            };

            StackPanel hubStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(12, 8, 12, 8)
            };

            _hubTitle = new TextBlock
            {
                Text = "Game Barrel",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 146
            };
            _hubMeta = new TextBlock
            {
                Text = "Scroll to spin",
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromArgb(175, 200, 218, 255)),
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 2, 0, 8)
            };

            _hubLaunchBtn = MakeActionButton("\u25B6  PLAY",
                new SolidColorBrush(Color.FromArgb(195, 56, 152, 236)),
                delegate
                {
                    if (_visibleGames.Count > 0)
                        LaunchGame(_visibleGames[_selectedIndex % _visibleGames.Count]);
                    else
                        ScanAndAddGames(true);
                });
            _hubLaunchBtn.HorizontalAlignment = HorizontalAlignment.Center;
            _hubLaunchBtn.Padding = new Thickness(16, 6, 16, 6);
            _hubLaunchBtn.FontSize = 12;

            StackPanel miniBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 4)
            };
            miniBtns.Children.Add(MakeHubIconBtn("+", "Add Game", delegate { AddGameViaDialog(); }));
            miniBtns.Children.Add(MakeHubIconBtn("\u21BB", "Scan Games (Steam/Epic/GOG/Ubisoft)", delegate { ScanAndAddGames(true); }));
            _filterCycleBtn = MakeHubIconBtn("\u25C9", "Filter: All (click to cycle)", delegate
            {
                if (_activeFilter == "All") { _activeFilter = "Favorites"; _filterCycleBtn.Content = "\u2605"; _filterCycleBtn.ToolTip = "Filter: Favorites"; }
                else if (_activeFilter == "Favorites") { _activeFilter = "Recent"; _filterCycleBtn.Content = "\u25F7"; _filterCycleBtn.ToolTip = "Filter: Recent"; }
                else { _activeFilter = "All"; _filterCycleBtn.Content = "\u25C9"; _filterCycleBtn.ToolTip = "Filter: All"; }
                _selectedIndex = 0;
                RebuildBarrelChambers();
            });
            miniBtns.Children.Add(_filterCycleBtn);
            miniBtns.Children.Add(MakeHubIconBtn("\u2699", "Settings", delegate { ToggleSettings(!_settingsOpen); }));
            miniBtns.Children.Add(MakeHubIconBtn("\u2715", "Close", delegate { CloseDrawer(); }));

            _hubStatsText = new TextBlock
            {
                Text = "CPU --  RAM --",
                FontSize = 9.5,
                Foreground = new SolidColorBrush(Color.FromArgb(145, 195, 212, 245)),
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };

            hubStack.Children.Add(_hubTitle);
            hubStack.Children.Add(_hubMeta);
            hubStack.Children.Add(_hubLaunchBtn);
            hubStack.Children.Add(miniBtns);
            _centerHub.Child = hubStack;
            _barrelPopup.Children.Add(_centerHub);

            // Always-visible stats badge tucked beside the barrel center's exposed edge
            _hubStatsText = new TextBlock
            {
                Text = "CPU --  \u2022  RAM --",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(230, 210, 232, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _statsArcBadge = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 10, 4),
                Background = new SolidColorBrush(Color.FromArgb(220, 14, 19, 32)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(110, 108, 196, 255)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 16),
                Visibility = _config.GameDrawerShowStats ? Visibility.Visible : Visibility.Collapsed,
                Child = _hubStatsText,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 0, Opacity = 0.5 }
            };
            _rootGrid.Children.Add(_statsArcBadge);

            // Built-in slide-over Settings Panel (mounted on _rootGrid so it stays fully on-screen)
            _settingsSlide = new TranslateTransform(0, 40);
            _settingsOverlay = BuildSettingsOverlay();
            _settingsOverlay.RenderTransform = _settingsSlide;
            _settingsOverlay.HorizontalAlignment = HorizontalAlignment.Center;
            _settingsOverlay.VerticalAlignment = VerticalAlignment.Center;
            _settingsOverlay.Visibility = Visibility.Collapsed;
            _rootGrid.Children.Add(_settingsOverlay);
        }

        private void RebuildBarrelChambers()
        {
            _barrelCanvas.Children.Clear();
            _chamberCounterRotates.Clear();
            _chamberBorders.Clear();

            IEnumerable<GameItem> q = _config.Games ?? new List<GameItem>();
            if (_activeFilter == "Favorites")
                q = q.Where(g => g.Favorite);
            else if (_activeFilter == "Recent")
                q = q.Where(g => !string.IsNullOrEmpty(g.LastPlayedIso)).OrderByDescending(g => g.LastPlayedIso);
            else
                q = q.OrderByDescending(g => g.Favorite).ThenByDescending(g => g.PlayCount).ThenBy(g => g.Name);

            _visibleGames = q.Take(12).ToList();

            int count = _visibleGames.Count;
            if (count == 0)
            {
                // Draw 6 empty revolver chambers
                for (int i = 0; i < 6; i++)
                {
                    double rad = (-90.0 + i * 60.0) * Math.PI / 180.0;
                    double cx = BarrelCenter + Math.Cos(rad) * ChamberOrbitRadius - ChamberDiameter / 2.0;
                    double cy = BarrelCenter + Math.Sin(rad) * ChamberOrbitRadius - ChamberDiameter / 2.0;
                    Border empty = new Border
                    {
                        Width = ChamberDiameter,
                        Height = ChamberDiameter,
                        CornerRadius = new CornerRadius(ChamberDiameter / 2.0),
                        Background = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)),
                        BorderThickness = new Thickness(1.5),
                        Cursor = Cursors.Hand,
                        ToolTip = "Click to add a game",
                        Child = new TextBlock
                        {
                            Text = "+",
                            FontSize = 20,
                            Foreground = new SolidColorBrush(Color.FromArgb(140, 220, 232, 255)),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    empty.MouseLeftButtonUp += delegate { AddGameViaDialog(); };
                    Canvas.SetLeft(empty, cx);
                    Canvas.SetTop(empty, cy);
                    _barrelCanvas.Children.Add(empty);
                }
                _hubTitle.Text = "No Games";
                _hubMeta.Text = "Click + or \u21BB to load";
                _hubLaunchBtn.Content = "\u21BB  SCAN";
                return;
            }

            if (_selectedIndex >= count) _selectedIndex = 0;
            double stepDeg = 360.0 / count;

            for (int i = 0; i < count; i++)
            {
                int idx = i;
                GameItem game = _visibleGames[i];
                Color accent = ParseHexColor(game.AccentHex, Color.FromRgb(108, 196, 255));
                double angleDeg = -90.0 + i * stepDeg;
                double rad = angleDeg * Math.PI / 180.0;
                double x = BarrelCenter + Math.Cos(rad) * ChamberOrbitRadius - ChamberDiameter / 2.0;
                double y = BarrelCenter + Math.Sin(rad) * ChamberOrbitRadius - ChamberDiameter / 2.0;

                RotateTransform counter = new RotateTransform(-_barrelAngle);
                _chamberCounterRotates.Add(counter);

                Grid inner = new Grid();
                ImageSource icon = TryGetGameIcon(game);
                if (icon != null)
                {
                    System.Windows.Controls.Image img = new System.Windows.Controls.Image
                    {
                        Source = icon,
                        Width = ChamberDiameter - 8,
                        Height = ChamberDiameter - 8,
                        Stretch = Stretch.UniformToFill,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    img.Clip = new EllipseGeometry(
                        new Point((ChamberDiameter - 8) / 2.0, (ChamberDiameter - 8) / 2.0),
                        (ChamberDiameter - 8) / 2.0,
                        (ChamberDiameter - 8) / 2.0);
                    inner.Children.Add(img);
                }
                else
                {
                    string initials = "G";
                    if (!string.IsNullOrWhiteSpace(game.Name))
                    {
                        string[] parts = game.Name.Trim().Split(new[] { ' ', '-', ':', '_' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2)
                            initials = (parts[0].Substring(0, 1) + parts[1].Substring(0, 1)).ToUpperInvariant();
                        else
                            initials = parts[0].Substring(0, Math.Min(2, parts[0].Length)).ToUpperInvariant();
                    }
                    inner.Children.Add(new TextBlock
                    {
                        Text = initials,
                        FontSize = 19,
                        FontWeight = FontWeights.Bold,
                        Foreground = _theme.TextPrimary,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }

                if (game.Favorite)
                {
                    inner.Children.Add(new TextBlock
                    {
                        Text = "\u2605",
                        FontSize = 10,
                        Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36)),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, 4, 6, 0)
                    });
                }

                Border chamber = new Border
                {
                    Width = ChamberDiameter,
                    Height = ChamberDiameter,
                    CornerRadius = new CornerRadius(ChamberDiameter / 2.0),
                    Background = new SolidColorBrush(Color.FromArgb(80, accent.R, accent.G, accent.B)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(120, accent.R, accent.G, accent.B)),
                    BorderThickness = new Thickness(2),
                    Cursor = Cursors.Hand,
                    ToolTip = game.Name,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = counter,
                    Child = inner
                };

                chamber.MouseEnter += delegate
                {
                    if (idx != _selectedIndex)
                    {
                        chamber.BorderBrush = Brushes.White;
                    }
                };
                chamber.MouseLeave += delegate
                {
                    HighlightSelectedChamber();
                };
                chamber.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    if (idx == _selectedIndex)
                        LaunchGame(game);
                    else
                        SpinToIndex(idx);
                };

                ContextMenu cm = new ContextMenu();
                MenuItem miLaunch = new MenuItem { Header = "Launch " + game.Name };
                miLaunch.Click += delegate { LaunchGame(game); };
                MenuItem miFav = new MenuItem { Header = game.Favorite ? "Remove Favorite" : "Add to Favorites" };
                miFav.Click += delegate { game.Favorite = !game.Favorite; SaveConfig(); RebuildBarrelChambers(); };
                MenuItem miRem = new MenuItem { Header = "Remove from Barrel" };
                miRem.Click += delegate { _config.Games.Remove(game); SaveConfig(); RebuildBarrelChambers(); };
                cm.Items.Add(miLaunch);
                cm.Items.Add(miFav);
                cm.Items.Add(new Separator());
                cm.Items.Add(miRem);
                chamber.ContextMenu = cm;

                Canvas.SetLeft(chamber, x);
                Canvas.SetTop(chamber, y);
                _barrelCanvas.Children.Add(chamber);
                _chamberBorders.Add(chamber);
            }

            _hubLaunchBtn.Content = "\u25B6  PLAY";
            HighlightSelectedChamber();
            UpdateHubDetails();
        }

        private void SpinBy(int delta)
        {
            if (_visibleGames.Count <= 1) return;
            int next = (_selectedIndex + delta) % _visibleGames.Count;
            if (next < 0) next += _visibleGames.Count;
            SpinToIndex(next);
        }

        private double GetPointerAngle(MouseEventArgs e)
        {
            Point p = e.GetPosition(_barrelPopup);
            return Math.Atan2(p.Y - BarrelCenter, p.X - BarrelCenter) * (180.0 / Math.PI);
        }

        private void OnBarrelMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_visibleGames.Count <= 1 || _settingsOpen) return;
            _isDragging = true;
            _dragStartMouseAngle = GetPointerAngle(e);
            _dragStartBarrelAngle = _barrelAngle;
            _lastDragAngle = _dragStartMouseAngle;
            _lastDragTime = DateTime.Now;
            _dragVelocity = 0;
            _barrelRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            foreach (var cr in _chamberCounterRotates)
                cr.BeginAnimation(RotateTransform.AngleProperty, null);
            _barrelCanvas.CaptureMouse();
        }

        private void OnBarrelMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;
            double current = GetPointerAngle(e);
            double delta = current - _dragStartMouseAngle;
            DateTime now = DateTime.Now;
            double dt = Math.Max(0.008, (now - _lastDragTime).TotalSeconds);
            double step = current - _lastDragAngle;
            if (step > 180.0) step -= 360.0;
            if (step < -180.0) step += 360.0;
            _dragVelocity = step / dt;
            _lastDragAngle = current;
            _lastDragTime = now;

            _barrelAngle = _dragStartBarrelAngle + delta;
            _barrelRotate.Angle = _barrelAngle;
            foreach (var cr in _chamberCounterRotates)
                cr.Angle = -_barrelAngle;

            // Play tactile click sound as each chamber passes 12 o'clock
            int count = _visibleGames.Count;
            if (count > 0)
            {
                double stepDeg = 360.0 / count;
                int curIdx = ((int)Math.Round(-_barrelAngle / stepDeg) % count + count) % count;
                if (curIdx != _lastClickIndex)
                {
                    _lastClickIndex = curIdx;
                    PlayClickSound();
                }
            }
        }

        private void OnBarrelMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            _barrelCanvas.ReleaseMouseCapture();
            int count = _visibleGames.Count;
            if (count > 0)
            {
                // Apply subtle flick momentum / inertia before snapping
                double momentumAngle = _barrelAngle + Math.Max(-220.0, Math.Min(220.0, _dragVelocity * 0.16));
                double stepDeg = 360.0 / count;
                int snapped = (int)Math.Round(-momentumAngle / stepDeg);
                snapped = ((snapped % count) + count) % count;
                SpinToIndex(snapped);
            }
        }

        private void SpinToIndex(int index)
        {
            int count = _visibleGames.Count;
            if (count == 0) return;
            _selectedIndex = ((index % count) + count) % count;
            double stepDeg = 360.0 / count;
            double targetAngle = -_selectedIndex * stepDeg;

            // Choose shortest rotation path
            double diff = (targetAngle - _barrelAngle) % 360.0;
            if (diff > 180.0) diff -= 360.0;
            if (diff < -180.0) diff += 360.0;
            _barrelAngle += diff;

            if (_config.GameDrawerAnimations)
            {
                var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                _barrelRotate.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(_barrelAngle, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
                foreach (var cr in _chamberCounterRotates)
                {
                    cr.BeginAnimation(RotateTransform.AngleProperty,
                        new DoubleAnimation(-_barrelAngle, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
                }
            }
            else
            {
                _barrelRotate.Angle = _barrelAngle;
                foreach (var cr in _chamberCounterRotates)
                    cr.Angle = -_barrelAngle;
            }

            PlayClickSound();
            HighlightSelectedChamber();
            UpdateHubDetails();
        }

        private void HighlightSelectedChamber()
        {
            for (int i = 0; i < _chamberBorders.Count; i++)
            {
                GameItem g = _visibleGames[i];
                Color accent = ParseHexColor(g.AccentHex, Color.FromRgb(108, 196, 255));
                bool sel = (i == _selectedIndex);
                _chamberBorders[i].BorderBrush = new SolidColorBrush(sel ? Colors.White : Color.FromArgb(120, accent.R, accent.G, accent.B));
                _chamberBorders[i].BorderThickness = new Thickness(sel ? 3 : 2);
                if (sel)
                {
                    DropShadowEffect glow = new DropShadowEffect
                    {
                        Color = accent,
                        BlurRadius = 18,
                        ShadowDepth = 0,
                        Opacity = 0.85
                    };
                    if (_config.GameDrawerAnimations)
                    {
                        glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty,
                            new DoubleAnimation(14, 24, TimeSpan.FromMilliseconds(950))
                            {
                                AutoReverse = true,
                                RepeatBehavior = RepeatBehavior.Forever,
                                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                            });
                    }
                    _chamberBorders[i].Effect = glow;
                }
                else
                {
                    _chamberBorders[i].Effect = null;
                }
            }
        }

        private void UpdateHubDetails()
        {
            if (_visibleGames.Count == 0) return;
            GameItem g = _visibleGames[_selectedIndex % _visibleGames.Count];
            _hubTitle.Text = g.Name;
            string meta = string.IsNullOrEmpty(g.Category) ? "Game" : g.Category;
            string rel = FormatRelativeTime(g.LastPlayedIso);
            if (!string.IsNullOrEmpty(rel)) meta += "  \u2022  " + rel;
            else if (g.PlayCount > 0) meta += "  \u2022  " + g.PlayCount + "\u00D7";
            _hubMeta.Text = meta;
        }

        private static string FormatRelativeTime(string iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return "";
            DateTime dt;
            if (!DateTime.TryParse(iso, out dt)) return "";
            TimeSpan diff = DateTime.Now - dt;
            if (diff.TotalMinutes < 2) return "Just now";
            if (diff.TotalMinutes < 60) return ((int)diff.TotalMinutes) + "m ago";
            if (diff.TotalHours < 24) return ((int)diff.TotalHours) + "h ago";
            if (diff.TotalDays < 7) return ((int)diff.TotalDays) + "d ago";
            return dt.ToString("MMM d");
        }

        private void InitClickSound()
        {
            try
            {
                // Tiny synthesized crisp mechanical revolver click (16-bit PCM WAV in memory)
                int sampleRate = 22050;
                int samples = (int)(sampleRate * 0.022);
                byte[] wav = new byte[44 + samples * 2];
                using (MemoryStream ms = new MemoryStream(wav))
                using (BinaryWriter bw = new BinaryWriter(ms))
                {
                    bw.Write(new char[] { 'R', 'I', 'F', 'F' });
                    bw.Write(36 + samples * 2);
                    bw.Write(new char[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                    bw.Write(16);
                    bw.Write((short)1);
                    bw.Write((short)1);
                    bw.Write(sampleRate);
                    bw.Write(sampleRate * 2);
                    bw.Write((short)2);
                    bw.Write((short)16);
                    bw.Write(new char[] { 'd', 'a', 't', 'a' });
                    bw.Write(samples * 2);
                    for (int i = 0; i < samples; i++)
                    {
                        double t = (double)i / samples;
                        double env = Math.Exp(-t * 12.0);
                        double tone = Math.Sin(2.0 * Math.PI * 1650.0 * i / sampleRate) * 0.65
                                    + Math.Sin(2.0 * Math.PI * 820.0 * i / sampleRate) * 0.35;
                        short s = (short)(Math.Max(-1.0, Math.Min(1.0, tone * env * 0.45)) * 32767);
                        bw.Write(s);
                    }
                }
                MemoryStream playMs = new MemoryStream(wav);
                _clickSound = new SoundPlayer(playMs);
                _clickSound.Load();
            }
            catch { }
        }

        private void PlayClickSound()
        {
            try { if (_clickSound != null && _isOpen) _clickSound.Play(); } catch { }
        }

        private Border BuildSettingsOverlay()
        {
            Border overlay = new Border
            {
                Width = 300,
                MaxHeight = 360,
                CornerRadius = new CornerRadius(22),
                Background = new SolidColorBrush(Color.FromArgb(245, 16, 20, 32)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(95, 108, 196, 255)),
                BorderThickness = new Thickness(1.5),
                Padding = new Thickness(16, 14, 16, 14),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 24, ShadowDepth = 0, Opacity = 0.65 }
            };

            StackPanel sp = new StackPanel();
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.Children.Add(new TextBlock { Text = "Barrel Settings", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            Button closeBtn = MakeHubIconBtn("\u2715", "Back", delegate { ToggleSettings(false); });
            Grid.SetColumn(closeBtn, 1);
            hdr.Children.Add(closeBtn);
            sp.Children.Add(hdr);

            sp.Children.Add(MakeSideSelector());
            sp.Children.Add(MakeToggleRow("Edge Handle Tab", _config.GameDrawerEdgeTrigger, delegate(bool v)
            {
                _config.GameDrawerEdgeTrigger = v; SaveConfig(); UpdateEdgeHandleVisibility();
            }));
            sp.Children.Add(MakeToggleRow("Hover Edge to Open", _config.GameDrawerHoverOpen, delegate(bool v)
            {
                _config.GameDrawerHoverOpen = v; SaveConfig();
            }));
            sp.Children.Add(MakeToggleRow("Spring Spin Animations", _config.GameDrawerAnimations, delegate(bool v)
            {
                _config.GameDrawerAnimations = v; SaveConfig();
            }));
            sp.Children.Add(MakeToggleRow("Auto-Hide on Launch", _config.GameDrawerAutoHideOnLaunch, delegate(bool v)
            {
                _config.GameDrawerAutoHideOnLaunch = v; SaveConfig();
            }));
            sp.Children.Add(MakeToggleRow("Show Live Stats", _config.GameDrawerShowStats, delegate(bool v)
            {
                _config.GameDrawerShowStats = v;
                _hubStatsText.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
                SaveConfig();
            }));

            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            Button scan = MakeActionButton("Auto-Scan", new SolidColorBrush(Color.FromArgb(115, 108, 196, 255)), delegate { ScanAndAddGames(true); ToggleSettings(false); });
            scan.Margin = new Thickness(0, 0, 8, 0);
            Button clear = MakeActionButton("Clear All", new SolidColorBrush(Color.FromArgb(95, 248, 113, 113)), delegate
            {
                if (MessageBox.Show("Remove all games from the barrel?", "NotchFlow", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _config.Games.Clear();
                    SaveConfig();
                    RebuildBarrelChambers();
                }
            });
            actions.Children.Add(scan);
            actions.Children.Add(clear);
            sp.Children.Add(actions);

            overlay.Child = sp;
            return overlay;
        }

        private UIElement MakeSideSelector()
        {
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 8) };
            string[] sides = new[] { "Left", "Right" };
            Button[] btns = new Button[2];
            for (int i = 0; i < 2; i++)
            {
                string side = sides[i];
                bool active = string.Equals(_config.GameDrawerSide, side, StringComparison.OrdinalIgnoreCase);
                Button b = MakeActionButton(side + " Edge",
                    new SolidColorBrush(active ? Color.FromArgb(120, 108, 196, 255) : Color.FromArgb(35, 255, 255, 255)), null);
                b.Margin = new Thickness(0, 0, 8, 0);
                btns[i] = b;
                b.Click += delegate
                {
                    _config.GameDrawerSide = side;
                    SaveConfig();
                    for (int j = 0; j < 2; j++)
                        btns[j].Background = new SolidColorBrush(string.Equals(_config.GameDrawerSide, sides[j], StringComparison.OrdinalIgnoreCase)
                            ? Color.FromArgb(120, 108, 196, 255) : Color.FromArgb(35, 255, 255, 255));
                    PositionWindow();
                };
                row.Children.Add(b);
            }
            return row;
        }

        private UIElement MakeToggleRow(string label, bool initial, Action<bool> onChanged)
        {
            Grid row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });

            bool state = initial;
            Border track = new Border
            {
                Width = 38,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(state ? Color.FromArgb(225, 108, 196, 255) : Color.FromArgb(55, 255, 255, 255))
            };
            Ellipse knob = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(3, 0, 0, 0),
                RenderTransform = new TranslateTransform(state ? 18 : 0, 0)
            };
            track.Child = knob;
            track.MouseLeftButtonDown += delegate
            {
                state = !state;
                track.Background = new SolidColorBrush(state ? Color.FromArgb(225, 108, 196, 255) : Color.FromArgb(55, 255, 255, 255));
                TranslateTransform tt = (TranslateTransform)knob.RenderTransform;
                if (_config.GameDrawerAnimations)
                    tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(state ? 18 : 0, TimeSpan.FromMilliseconds(150)));
                else
                    tt.X = state ? 18 : 0;
                if (onChanged != null) onChanged(state);
            };
            Grid.SetColumn(track, 1);
            row.Children.Add(track);
            return row;
        }

        private Button MakeHubIconBtn(string glyph, string tooltip, Action onClick)
        {
            Button btn = new Button
            {
                Content = glyph,
                Width = 26,
                Height = 26,
                Margin = new Thickness(3, 0, 3, 0),
                FontSize = 12,
                Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Template = CreateRoundedButtonTemplate(13)
            };
            btn.Click += delegate { if (onClick != null) onClick(); };
            return btn;
        }

        private Button MakeActionButton(string text, Brush bg, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Padding = new Thickness(12, 6, 12, 6),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Background = bg,
                BorderBrush = new SolidColorBrush(Color.FromArgb(75, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Template = CreateRoundedButtonTemplate(12)
            };
            if (onClick != null) btn.Click += delegate { onClick(); };
            return btn;
        }

        private static ControlTemplate CreateRoundedButtonTemplate(double radius)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            tpl.VisualTree = border;
            return tpl;
        }

        public void ApplyTheme(NotchTheme theme)
        {
            _theme = theme ?? _theme;
            if (_outerRing != null)
            {
                _outerRing.Fill = _theme.Surface;
                _outerRing.Stroke = _theme.Border;
            }
            if (_centerHub != null)
            {
                _centerHub.Background = _theme.SurfaceCard;
                _centerHub.BorderBrush = _theme.Border;
            }
            if (_firingNotch != null)
            {
                _firingNotch.Fill = _theme.Accent;
            }
            if (_handleGlowBar != null)
            {
                _handleGlowBar.Background = _theme.Accent;
            }
            if (_hubTitle != null)
            {
                _hubTitle.Foreground = _theme.TextPrimary;
            }
            if (_hubMeta != null)
            {
                _hubMeta.Foreground = _theme.TextSecondary;
            }
            if (_hubLaunchBtn != null)
            {
                _hubLaunchBtn.Background = _theme.Accent;
            }
            if (_statsArcBadge != null)
            {
                _statsArcBadge.Background = _theme.SurfaceCard;
                _statsArcBadge.BorderBrush = _theme.Border;
            }
            if (_settingsOverlay != null)
            {
                _settingsOverlay.Background = _theme.Surface;
                _settingsOverlay.BorderBrush = _theme.Border;
            }
            if (_hubStatsText != null)
            {
                _hubStatsText.Foreground = _theme.TextPrimary;
                _hubStatsText.Visibility = _config.GameDrawerShowStats ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdateEdgeHandleVisibility();
        }

        public void UpdateEdgeHandleVisibility()
        {
            if (_edgeHandle == null) return;
            bool showHandle = _config.GameDrawerEnabled && _config.GameDrawerEdgeTrigger && !_isOpen;
            _edgeHandle.Visibility = showHandle ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ToggleDrawer()
        {
            if (!_config.GameDrawerEnabled) return;
            if (_isOpen) CloseDrawer();
            else OpenDrawer();
        }

        public void OpenDrawer()
        {
            if (!_config.GameDrawerEnabled) return;
            _isOpen = true;
            _wasMouseDownOutside = false;
            PositionWindow();
            UpdateEdgeHandleVisibility();
            _barrelPopup.Visibility = Visibility.Visible;
            if (_centerHub != null) _centerHub.Visibility = Visibility.Visible;
            if (_statsArcBadge != null)
                _statsArcBadge.Visibility = _config.GameDrawerShowStats ? Visibility.Visible : Visibility.Collapsed;
            RebuildBarrelChambers();
            UpdateStats();
            Activate();
            if (_outsideClickTimer != null) _outsideClickTimer.Start();

            if (_config.GameDrawerAnimations)
            {
                double closedX = IsLeftSide() ? -(BarrelSize + 28) : (BarrelSize + 28);
                var slideEase = new QuinticEase { EasingMode = EasingMode.EaseOut };
                _popupSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(closedX, 0, TimeSpan.FromMilliseconds(420)) { EasingFunction = slideEase });
                _popupScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(380)) { EasingFunction = slideEase });
                _popupScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(380)) { EasingFunction = slideEase });
                _barrelPopup.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });

                // Silky opening cylinder spin as it peeks out!
                double startSpin = _barrelAngle - (IsLeftSide() ? -90.0 : 90.0);
                var spinEase = new QuinticEase { EasingMode = EasingMode.EaseOut };
                _barrelRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(startSpin, _barrelAngle, TimeSpan.FromMilliseconds(520)) { EasingFunction = spinEase });
                foreach (var cr in _chamberCounterRotates)
                    cr.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-startSpin, -_barrelAngle, TimeSpan.FromMilliseconds(520)) { EasingFunction = spinEase });
            }
            else
            {
                _popupSlide.X = 0;
                _popupScale.ScaleX = 1.0;
                _popupScale.ScaleY = 1.0;
                _barrelPopup.Opacity = 1.0;
            }
        }

        public void CloseDrawer()
        {
            if (!_isOpen) return;
            _isOpen = false;
            _settingsOpen = false;
            if (_outsideClickTimer != null) _outsideClickTimer.Stop();
            if (_centerHub != null) _centerHub.Visibility = Visibility.Collapsed;
            if (_statsArcBadge != null) _statsArcBadge.Visibility = Visibility.Collapsed;
            _settingsOverlay.Visibility = Visibility.Collapsed;

            if (_config.GameDrawerAnimations)
            {
                double closedX = IsLeftSide() ? -(BarrelSize + 28) : (BarrelSize + 28);
                var ease = new QuarticEase { EasingMode = EasingMode.EaseInOut };
                DoubleAnimation slideOut = new DoubleAnimation(closedX, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease };
                slideOut.Completed += delegate
                {
                    if (!_isOpen)
                    {
                        _barrelPopup.Visibility = Visibility.Collapsed;
                        PositionWindow();
                        UpdateEdgeHandleVisibility();
                    }
                };
                _popupSlide.BeginAnimation(TranslateTransform.XProperty, slideOut);
                _popupScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
                _popupScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
                _barrelPopup.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(240)));
            }
            else
            {
                _barrelPopup.Visibility = Visibility.Collapsed;
                PositionWindow();
                UpdateEdgeHandleVisibility();
            }
        }

        public void OpenSettings()
        {
            if (!_isOpen) OpenDrawer();
            ToggleSettings(true);
        }

        private void ToggleSettings(bool show)
        {
            _settingsOpen = show;
            PositionWindow();
            if (show)
            {
                _settingsOverlay.Visibility = Visibility.Visible;
                if (_config.GameDrawerAnimations)
                {
                    _settingsSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(30, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                    _settingsOverlay.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)));
                }
                else
                {
                    _settingsSlide.Y = 0;
                    _settingsOverlay.Opacity = 1.0;
                }
            }
            else
            {
                _settingsOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void AnimateHandleHover(bool hovered)
        {
            double ty = hovered ? 1.16 : 1.0;
            double tx = hovered ? 1.25 : 1.0;
            if (_config.GameDrawerAnimations)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                _handleScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(ty, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
                _handleScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(tx, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            }
            else
            {
                _handleScale.ScaleY = ty;
                _handleScale.ScaleX = tx;
            }
            _handleGlowBar.Background = new SolidColorBrush(hovered ? Color.FromArgb(255, 130, 210, 255) : Color.FromArgb(215, 108, 196, 255));
        }

        private void LaunchGame(GameItem game)
        {
            if (game == null || string.IsNullOrWhiteSpace(game.Target)) return;
            try
            {
                Process.Start(new ProcessStartInfo { FileName = game.Target, UseShellExecute = true });
                game.PlayCount++;
                game.LastPlayedIso = DateTime.Now.ToString("o");
                SaveConfig();
                if (_config.GameDrawerAutoHideOnLaunch)
                    CloseDrawer();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not launch " + game.Name + ":\n" + ex.Message,
                    "NotchFlow Game Barrel", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void AddGameViaDialog()
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "Add Game to NotchFlow Game Barrel",
                Filter = "Games & Shortcuts (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url|All Files (*.*)|*.*",
                Multiselect = true
            };
            if (dlg.ShowDialog() != true) return;
            foreach (string path in dlg.FileNames)
            {
                if (_config.Games.Any(g => string.Equals(g.Target, path, StringComparison.OrdinalIgnoreCase))) continue;
                _config.Games.Add(new GameItem
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = System.IO.Path.GetFileNameWithoutExtension(path),
                    Target = path,
                    IconPath = path,
                    Category = "Custom",
                    Favorite = false,
                    PlayCount = 0,
                    AccentHex = AccentPalette[_config.Games.Count % AccentPalette.Length]
                });
            }
            SaveConfig();
            RebuildBarrelChambers();
        }

        private void ScanAndAddGames(bool showSummary)
        {
            int added = 0;
            try
            {
                string steamPath = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                if (!string.IsNullOrEmpty(steamPath))
                {
                    steamPath = steamPath.Replace('/', '\\');
                    List<string> libs = new List<string> { System.IO.Path.Combine(steamPath, "steamapps") };
                    string vdf = System.IO.Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdf))
                    {
                        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        {
                            string p = System.IO.Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), "steamapps");
                            if (!libs.Contains(p, StringComparer.OrdinalIgnoreCase)) libs.Add(p);
                        }
                    }
                    foreach (string lib in libs)
                    {
                        if (!Directory.Exists(lib)) continue;
                        foreach (string acf in Directory.GetFiles(lib, "appmanifest_*.acf"))
                        {
                            try
                            {
                                string raw = File.ReadAllText(acf);
                                Match idM = Regex.Match(raw, "\"appid\"\\s+\"(\\d+)\"");
                                Match nameM = Regex.Match(raw, "\"name\"\\s+\"([^\"]+)\"");
                                if (!idM.Success || !nameM.Success) continue;
                                string name = nameM.Groups[1].Value;
                                if (name.IndexOf("Steamworks", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.IndexOf("Redistributable", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.IndexOf("Proton", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                string uri = "steam://rungameid/" + idM.Groups[1].Value;
                                if (_config.Games.Any(g => string.Equals(g.Target, uri, StringComparison.OrdinalIgnoreCase))) continue;
                                string iconArt = FindSteamLocalArt(steamPath, idM.Groups[1].Value);
                                _config.Games.Add(new GameItem
                                {
                                    Id = Guid.NewGuid().ToString("N"),
                                    Name = name,
                                    Target = uri,
                                    IconPath = iconArt,
                                    Category = "Steam",
                                    Favorite = false,
                                    PlayCount = 0,
                                    AccentHex = AccentPalette[_config.Games.Count % AccentPalette.Length]
                                });
                                added++;
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            try
            {
                string epicDir = @"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests";
                if (Directory.Exists(epicDir))
                {
                    foreach (string item in Directory.GetFiles(epicDir, "*.item"))
                    {
                        try
                        {
                            string raw = File.ReadAllText(item);
                            Match nameM = Regex.Match(raw, "\"DisplayName\"\\s*:\\s*\"([^\"]+)\"");
                            Match appM = Regex.Match(raw, "\"AppName\"\\s*:\\s*\"([^\"]+)\"");
                            if (!nameM.Success || !appM.Success) continue;
                            string uri = "com.epicgames.launcher://apps/" + appM.Groups[1].Value + "?action=launch&silent=true";
                            if (_config.Games.Any(g => string.Equals(g.Target, uri, StringComparison.OrdinalIgnoreCase))) continue;
                            _config.Games.Add(new GameItem
                            {
                                Id = Guid.NewGuid().ToString("N"),
                                Name = nameM.Groups[1].Value,
                                Target = uri,
                                Category = "Epic",
                                Favorite = false,
                                PlayCount = 0,
                                AccentHex = AccentPalette[_config.Games.Count % AccentPalette.Length]
                            });
                            added++;
                        }
                        catch { }
                    }
                }
            }
            catch { }

            // 3. Scan GOG Galaxy games
            try
            {
                using (RegistryKey gogKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games"))
                {
                    if (gogKey != null)
                    {
                        foreach (string sub in gogKey.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey gk = gogKey.OpenSubKey(sub))
                                {
                                    string name = gk != null ? gk.GetValue("gameName") as string : null;
                                    string exe = gk != null ? gk.GetValue("exe") as string : null;
                                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) continue;
                                    if (_config.Games.Any(g => string.Equals(g.Target, exe, StringComparison.OrdinalIgnoreCase))) continue;
                                    _config.Games.Add(new GameItem
                                    {
                                        Id = Guid.NewGuid().ToString("N"),
                                        Name = name,
                                        Target = exe,
                                        IconPath = exe,
                                        Category = "GOG",
                                        Favorite = false,
                                        PlayCount = 0,
                                        AccentHex = AccentPalette[_config.Games.Count % AccentPalette.Length]
                                    });
                                    added++;
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            SaveConfig();
            RebuildBarrelChambers();
            if (showSummary && _hubMeta != null)
                _hubMeta.Text = added > 0 ? ("Added " + added + " games") : (_config.Games.Count + " games loaded");
        }

        private static string FindSteamLocalArt(string steamPath, string appId)
        {
            try
            {
                string cache = System.IO.Path.Combine(steamPath, "appcache", "librarycache");
                string[] candidates = new[]
                {
                    System.IO.Path.Combine(cache, appId + "_icon.png"),
                    System.IO.Path.Combine(cache, appId + "_icon.jpg"),
                    System.IO.Path.Combine(cache, appId + "_library_600x900.jpg"),
                    System.IO.Path.Combine(cache, appId + "_header.jpg")
                };
                foreach (string c in candidates)
                    if (File.Exists(c)) return c;

                // Newer Steam versions place artwork inside appcache\librarycache\<appId>\
                string subDir = System.IO.Path.Combine(cache, appId);
                if (Directory.Exists(subDir))
                {
                    string[] imgs = Directory.GetFiles(subDir, "*.jpg")
                        .Concat(Directory.GetFiles(subDir, "*.png"))
                        .ToArray();
                    string preferred = imgs.FirstOrDefault(f => f.IndexOf("icon", StringComparison.OrdinalIgnoreCase) >= 0)
                                    ?? imgs.FirstOrDefault(f => f.IndexOf("library", StringComparison.OrdinalIgnoreCase) >= 0)
                                    ?? imgs.FirstOrDefault();
                    if (!string.IsNullOrEmpty(preferred)) return preferred;
                }
            }
            catch { }
            return null;
        }

        private ImageSource TryGetGameIcon(GameItem game)
        {
            string key = !string.IsNullOrWhiteSpace(game.IconPath) ? game.IconPath : (game.Target ?? "");
            if (string.IsNullOrWhiteSpace(key) || key.Contains("://")) return null;
            if (_iconCache.ContainsKey(key)) return _iconCache[key];
            if (!File.Exists(key)) return null;
            try
            {
                string ext = System.IO.Path.GetExtension(key).ToLowerInvariant();
                if (ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".bmp")
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(key, UriKind.Absolute);
                    bmp.DecodePixelWidth = 64;
                    bmp.EndInit();
                    bmp.Freeze();
                    _iconCache[key] = bmp;
                    return bmp;
                }
                using (Icon ico = System.Drawing.Icon.ExtractAssociatedIcon(key))
                {
                    if (ico == null) return null;
                    ImageSource src = Imaging.CreateBitmapSourceFromHIcon(
                        ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    _iconCache[key] = src;
                    return src;
                }
            }
            catch { return null; }
        }

        private void UpdateStats()
        {
            if (!_config.GameDrawerShowStats || _hubStatsText == null) return;
            try
            {
                var stats = NativeInterop.ReadSystemStats(false);
                _hubStatsText.Text = "CPU " + Math.Round(stats.CpuPercent) + "%  \u2022  RAM " + Math.Round(stats.RamPercent) + "%";
            }
            catch { }
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(hex))
                    return (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            }
            catch { }
            return fallback;
        }

        private void SaveConfig()
        {
            ConfigStore.Save(_config);
        }

        private void CheckOutsideClick(object sender, EventArgs e)
        {
            if (!_isOpen || _settingsOpen || _isDragging) return;
            bool leftDown = (System.Windows.Forms.Control.MouseButtons & System.Windows.Forms.MouseButtons.Left) != 0;
            if (leftDown && !_wasMouseDownOutside)
            {
                System.Drawing.Point cur = System.Windows.Forms.Cursor.Position;
                bool inside = cur.X >= Left && cur.X <= Left + Width && cur.Y >= Top && cur.Y <= Top + Height;
                if (!inside)
                {
                    _wasMouseDownOutside = true;
                    CloseDrawer();
                    return;
                }
            }
            if (!leftDown) _wasMouseDownOutside = false;
        }

        public void Dispose()
        {
            try { if (_statsTimer != null) _statsTimer.Stop(); } catch { }
            try { if (_hoverOpenTimer != null) _hoverOpenTimer.Stop(); } catch { }
            try { if (_outsideClickTimer != null) _outsideClickTimer.Stop(); } catch { }
        }
    }
}
