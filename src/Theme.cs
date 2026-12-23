using System;
using System.Windows;
using System.Windows.Media;

namespace NotchFlow
{
    public class NotchTheme
    {
        public string Name { get; set; }
        public bool IsGlass { get; set; }
        public bool UseLiveBackdrop { get; set; }
        public Brush Surface { get; set; }
        public Brush SurfaceCard { get; set; }
        public Brush SurfaceCardBorder { get; set; }
        public Brush SurfaceHover { get; set; }
        public Brush Border { get; set; }
        public Brush TopSheen { get; set; }
        public Brush BottomCaustic { get; set; }
        public Brush TextPrimary { get; set; }
        public Brush TextSecondary { get; set; }
        public Brush Accent { get; set; }
        public Brush AccentSoft { get; set; }
        public Brush Danger { get; set; }
        public Brush Success { get; set; }
        public Color GlowColor { get; set; }
        public Color SwatchColor { get; set; }

        public static readonly string[] Names = new string[]
        {
            "Liquid Glass",
            "Obsidian",
            "Graphite",
            "Acrylic",
            "Pastel Dusk"
        };

        private static SolidColorBrush B(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static LinearGradientBrush LG(Color c1, Color c2, double angleDeg)
        {
            double rad = angleDeg * Math.PI / 180.0;
            LinearGradientBrush br = new LinearGradientBrush(c1, c2, new Point(0, 0), new Point(Math.Cos(rad), Math.Sin(rad)));
            br.Freeze();
            return br;
        }

        private static LinearGradientBrush LG3(Color c1, Color c2, Color c3, Point start, Point end)
        {
            GradientStopCollection stops = new GradientStopCollection();
            stops.Add(new GradientStop(c1, 0.0));
            stops.Add(new GradientStop(c2, 0.5));
            stops.Add(new GradientStop(c3, 1.0));
            LinearGradientBrush br = new LinearGradientBrush(stops, start, end);
            br.Freeze();
            return br;
        }

        public static NotchTheme Get(string name)
        {
            if (name == "Obsidian")
            {
                return new NotchTheme
                {
                    Name = "Obsidian",
                    IsGlass = false,
                    UseLiveBackdrop = false,
                    Surface = B(252, 6, 6, 9),
                    SurfaceCard = B(22, 255, 255, 255),
                    SurfaceCardBorder = B(26, 255, 255, 255),
                    SurfaceHover = B(38, 255, 255, 255),
                    Border = B(46, 255, 255, 255),
                    TopSheen = LG(Color.FromArgb(36, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90),
                    BottomCaustic = B(0, 255, 255, 255),
                    TextPrimary = B(255, 248, 249, 252),
                    TextSecondary = B(168, 200, 205, 220),
                    Accent = B(255, 100, 180, 255),
                    AccentSoft = B(44, 100, 180, 255),
                    Danger = B(255, 255, 86, 102),
                    Success = B(255, 72, 220, 148),
                    GlowColor = Color.FromArgb(120, 0, 0, 0),
                    SwatchColor = Color.FromRgb(12, 12, 16)
                };
            }
            if (name == "Graphite")
            {
                return new NotchTheme
                {
                    Name = "Graphite",
                    IsGlass = false,
                    UseLiveBackdrop = false,
                    Surface = LG(Color.FromArgb(245, 36, 39, 48), Color.FromArgb(248, 22, 24, 30), 90),
                    SurfaceCard = B(24, 255, 255, 255),
                    SurfaceCardBorder = B(28, 255, 255, 255),
                    SurfaceHover = B(42, 255, 255, 255),
                    Border = B(64, 214, 220, 238),
                    TopSheen = LG(Color.FromArgb(48, 230, 236, 255), Color.FromArgb(0, 255, 255, 255), 90),
                    BottomCaustic = B(0, 255, 255, 255),
                    TextPrimary = B(255, 245, 247, 250),
                    TextSecondary = B(178, 195, 202, 218),
                    Accent = B(255, 245, 178, 86),
                    AccentSoft = B(44, 245, 178, 86),
                    Danger = B(255, 255, 96, 104),
                    Success = B(255, 92, 224, 162),
                    GlowColor = Color.FromArgb(110, 18, 20, 28),
                    SwatchColor = Color.FromRgb(56, 60, 72)
                };
            }
            if (name == "Acrylic")
            {
                return new NotchTheme
                {
                    Name = "Acrylic",
                    IsGlass = true,
                    UseLiveBackdrop = true,
                    Surface = LG(Color.FromArgb(115, 24, 42, 78), Color.FromArgb(135, 14, 24, 48), 110),
                    SurfaceCard = B(32, 210, 232, 255),
                    SurfaceCardBorder = B(58, 190, 224, 255),
                    SurfaceHover = B(54, 210, 232, 255),
                    Border = LG3(
                        Color.FromArgb(170, 225, 242, 255),
                        Color.FromArgb(65, 140, 200, 255),
                        Color.FromArgb(120, 160, 215, 255),
                        new Point(0, 0), new Point(1, 1)),
                    TopSheen = LG(Color.FromArgb(72, 220, 240, 255), Color.FromArgb(0, 180, 220, 255), 90),
                    BottomCaustic = LG(Color.FromArgb(0, 180, 220, 255), Color.FromArgb(46, 190, 225, 255), 90),
                    TextPrimary = B(255, 246, 250, 255),
                    TextSecondary = B(206, 200, 218, 244),
                    Accent = B(255, 96, 205, 255),
                    AccentSoft = B(58, 96, 205, 255),
                    Danger = B(255, 255, 98, 118),
                    Success = B(255, 86, 232, 176),
                    GlowColor = Color.FromArgb(100, 20, 44, 88),
                    SwatchColor = Color.FromRgb(42, 92, 168)
                };
            }
            if (name == "Pastel Dusk")
            {
                return new NotchTheme
                {
                    Name = "Pastel Dusk",
                    IsGlass = true,
                    UseLiveBackdrop = true,
                    Surface = LG(Color.FromArgb(108, 72, 40, 96), Color.FromArgb(124, 38, 24, 62), 115),
                    SurfaceCard = B(34, 255, 224, 248),
                    SurfaceCardBorder = B(64, 255, 218, 250),
                    SurfaceHover = B(54, 255, 224, 248),
                    Border = LG3(
                        Color.FromArgb(180, 255, 236, 252),
                        Color.FromArgb(62, 230, 180, 255),
                        Color.FromArgb(130, 190, 228, 255),
                        new Point(0, 0), new Point(1, 1)),
                    TopSheen = LG(Color.FromArgb(80, 255, 230, 248), Color.FromArgb(0, 255, 210, 240), 90),
                    BottomCaustic = LG(Color.FromArgb(0, 255, 210, 240), Color.FromArgb(44, 238, 200, 255), 90),
                    TextPrimary = B(255, 255, 248, 255),
                    TextSecondary = B(216, 232, 214, 242),
                    Accent = B(255, 248, 164, 218),
                    AccentSoft = B(60, 244, 152, 208),
                    Danger = B(255, 255, 112, 136),
                    Success = B(255, 148, 238, 198),
                    GlowColor = Color.FromArgb(105, 110, 50, 130),
                    SwatchColor = Color.FromRgb(164, 108, 192)
                };
            }
            // Default: Apple-style Clear Liquid Glass
            return new NotchTheme
            {
                Name = "Liquid Glass",
                IsGlass = true,
                UseLiveBackdrop = true,
                // Crystal-clear optical tint — dynamically modulated by GlassClarity + background luminance
                Surface = LG3(
                    Color.FromArgb(52, 255, 255, 255),
                    Color.FromArgb(20, 220, 235, 255),
                    Color.FromArgb(44, 12, 18, 32),
                    new Point(0, 0), new Point(0, 1)),
                SurfaceCard = LG3(
                    Color.FromArgb(44, 255, 255, 255),
                    Color.FromArgb(20, 240, 246, 255),
                    Color.FromArgb(28, 255, 255, 255),
                    new Point(0, 0), new Point(1, 1)),
                SurfaceCardBorder = LG3(
                    Color.FromArgb(128, 255, 255, 255),
                    Color.FromArgb(40, 255, 255, 255),
                    Color.FromArgb(88, 190, 232, 255),
                    new Point(0, 0), new Point(1, 1)),
                SurfaceHover = B(60, 255, 255, 255),
                // Prismatic specular rim (bright white top-left -> subtle clear -> soft cyan-violet refraction bottom-right)
                Border = LG3(
                    Color.FromArgb(228, 255, 255, 255),
                    Color.FromArgb(82, 235, 245, 255),
                    Color.FromArgb(172, 175, 228, 255),
                    new Point(0, 0), new Point(1, 1)),
                // Curved liquid specular reflection across top surface
                TopSheen = LG3(
                    Color.FromArgb(118, 255, 255, 255),
                    Color.FromArgb(26, 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255),
                    new Point(0.5, 0), new Point(0.5, 1)),
                // Bottom caustic bounce light (signature thick-glass 3D look)
                BottomCaustic = LG3(
                    Color.FromArgb(0, 255, 255, 255),
                    Color.FromArgb(30, 210, 236, 255),
                    Color.FromArgb(92, 255, 255, 255),
                    new Point(0.5, 0), new Point(0.5, 1)),
                TextPrimary = B(255, 255, 255, 255),
                TextSecondary = B(224, 232, 240, 255),
                Accent = B(255, 122, 208, 255),
                AccentSoft = B(64, 118, 206, 255),
                Danger = B(255, 255, 96, 114),
                Success = B(255, 86, 238, 172),
                GlowColor = Color.FromArgb(88, 0, 0, 0),
                SwatchColor = Color.FromRgb(165, 218, 255)
            };
        }
    }
}
