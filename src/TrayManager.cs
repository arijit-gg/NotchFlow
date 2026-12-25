using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NotchFlow
{
    public class TrayManager : IDisposable
    {
        private NotifyIcon _icon;
        private readonly Action _onToggleExpand;
        private readonly Action _onToggleGameStrip;
        private readonly Action _onToggleGameDrawer;
        private readonly Action _onToggleMicMute;
        private readonly Action _onToggleDock;
        private readonly Action<string> _onSelectTheme;
        private readonly Action _onOpenSettings;
        private readonly Action _onExit;

        public TrayManager(
            Action onToggleExpand,
            Action onToggleGameStrip,
            Action onToggleGameDrawer,
            Action onToggleMicMute,
            Action onToggleDock,
            Action<string> onSelectTheme,
            Action onOpenSettings,
            Action onExit)
        {
            _onToggleExpand = onToggleExpand;
            _onToggleGameStrip = onToggleGameStrip;
            _onToggleGameDrawer = onToggleGameDrawer;
            _onToggleMicMute = onToggleMicMute;
            _onToggleDock = onToggleDock;
            _onSelectTheme = onSelectTheme;
            _onOpenSettings = onOpenSettings;
            _onExit = onExit;

            _icon = new NotifyIcon();
            _icon.Text = "NotchFlow — Dynamic Island";
            _icon.Icon = LoadAppIcon();
            _icon.Visible = true;
            _icon.DoubleClick += delegate { if (_onToggleExpand != null) _onToggleExpand(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Open / Close Island (Ctrl+Alt+N)", null, delegate { if (_onToggleExpand != null) _onToggleExpand(); });
            menu.Items.Add("Toggle Game Strip (Ctrl+Alt+G)", null, delegate { if (_onToggleGameStrip != null) _onToggleGameStrip(); });
            menu.Items.Add("Toggle Game Drawer (Ctrl+Alt+L)", null, delegate { if (_onToggleGameDrawer != null) _onToggleGameDrawer(); });
            menu.Items.Add("Toggle Mic Mute (Ctrl+Alt+M)", null, delegate { if (_onToggleMicMute != null) _onToggleMicMute(); });
            menu.Items.Add("Toggle macOS Dock", null, delegate { if (_onToggleDock != null) _onToggleDock(); });
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem themes = new ToolStripMenuItem("Theme");
            foreach (string tName in NotchTheme.Names)
            {
                string captured = tName;
                themes.DropDownItems.Add(captured, null, delegate { if (_onSelectTheme != null) _onSelectTheme(captured); });
            }
            menu.Items.Add(themes);
            menu.Items.Add("Settings", null, delegate { if (_onOpenSettings != null) _onOpenSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit NotchFlow", null, delegate { if (_onExit != null) _onExit(); });

            _icon.ContextMenuStrip = menu;
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (exeIcon != null) return exeIcon;
            }
            catch { }
            return CreatePillIcon();
        }

        private static Icon CreatePillIcon()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                // Dark rounded pill background
                using (GraphicsPath path = RoundedRect(new Rectangle(1, 7, 30, 18), 9))
                using (LinearGradientBrush bg = new LinearGradientBrush(new Point(0, 7), new Point(0, 25),
                    Color.FromArgb(255, 22, 26, 38), Color.FromArgb(255, 8, 9, 14)))
                using (Pen border = new Pen(Color.FromArgb(190, 120, 196, 255), 1.6f))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(border, path);
                }

                // Glowing dot + mini equalizer bars inside pill
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(255, 108, 196, 255)))
                {
                    g.FillEllipse(dot, 7, 13, 6, 6);
                }
                using (SolidBrush bar = new SolidBrush(Color.FromArgb(255, 240, 248, 255)))
                {
                    g.FillRectangle(bar, 17, 14, 2, 4);
                    g.FillRectangle(bar, 20, 11, 2, 10);
                    g.FillRectangle(bar, 23, 13, 2, 6);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public void Dispose()
        {
            if (_icon != null)
            {
                _icon.Visible = false;
                _icon.Dispose();
                _icon = null;
            }
        }
    }
}
