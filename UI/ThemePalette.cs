using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using VoltDock.Models;
using VoltDock.Native;

namespace VoltDock.UI
{
    public sealed class ThemePalette
    {
        public static int LowBatteryThreshold { get; set; } = 20;

        public static bool HasEmbeddedMiSans =>
#if HAS_EMBEDDED_MISANS
            true;
#else
            false;
#endif

        private static readonly Lazy<FontFamily> SharedUiFont = new(CreateUiFontFamily);

        private static FontFamily CreateUiFontFamily()
        {
#if HAS_EMBEDDED_MISANS
            // Accessing Application.ResourceAssembly triggers Application's static constructor, which registers
            // WPF's pack://application:,,, resource resolver even before new Application() runs (e.g. --self-test).
            _ = Application.ResourceAssembly;
            return new FontFamily(
                new Uri("pack://application:,,,/VoltDock;component/Assets/Fonts/"),
                "./#MiSans, MiSans, MiSans VF, Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI");
#else
            return new FontFamily("MiSans, MiSans VF, Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI");
#endif
        }

        public UiTheme Theme { get; }
        public string DisplayName { get; }
        public string BadgeText { get; }
        public string Tagline { get; }
        public bool IsDark { get; }

        public FontFamily UiFont { get; }
        public FontFamily MonoFont { get; }

        public Brush WindowBackground { get; }
        public Brush WindowBorder { get; }
        public Brush TopHighlight { get; }
        public Brush SidebarBackground { get; }
        public Brush SidebarBorder { get; }
        public Brush CardBackground { get; }
        public Brush CardHoverBackground { get; }
        public Brush CardBorder { get; }
        public Brush IconBadgeBackground { get; }
        public Brush DividerBrush { get; }

        public Brush StripBackground { get; }
        public Brush StripBorder { get; }
        public Brush StripChipBackground { get; }

        public Brush TextPrimary { get; }
        public Brush TextSecondary { get; }
        public Brush TextMuted { get; }
        public Brush IconStroke { get; }

        public Brush AccentPrimary { get; }
        public Brush AccentPrimaryText { get; }
        public Brush AccentSoftBackground { get; }
        public Brush AccentSoftText { get; }

        public Brush ButtonBackground { get; }
        public Brush ButtonHoverBackground { get; }
        public Brush ButtonBorder { get; }
        public Brush ButtonText { get; }

        public Brush PrimaryButtonBackground { get; }
        public Brush PrimaryButtonHoverBackground { get; }
        public Brush PrimaryButtonText { get; }

        public Brush TrackBackground { get; }
        public Brush ToggleOffBackground { get; }
        public Brush ToggleOnBackground { get; }
        public Brush ScrollThumbBrush { get; }

        public Color NormalColor { get; }
        public Color ChargingColor { get; }
        public Color LowColor { get; }
        public Color CriticalColor { get; }

        public double WindowRadius { get; }
        public double CardRadius { get; }
        public double ControlRadius { get; }
        public double StripRadius { get; }
        public Color ShadowColor { get; }
        public double ShadowOpacity { get; }

        private static readonly ThemePalette ObsidianInstance = BuildObsidian();
        private static readonly ThemePalette TelemetryInstance = BuildTelemetry();
        private static readonly ThemePalette StudioInstance = BuildStudio();

        private ThemePalette(
            UiTheme theme,
            string displayName,
            string badgeText,
            string tagline,
            bool isDark,
            FontFamily uiFont,
            FontFamily monoFont,
            Brush windowBackground,
            Brush windowBorder,
            Brush topHighlight,
            Brush sidebarBackground,
            Brush sidebarBorder,
            Brush cardBackground,
            Brush cardHoverBackground,
            Brush cardBorder,
            Brush iconBadgeBackground,
            Brush dividerBrush,
            Brush stripBackground,
            Brush stripBorder,
            Brush stripChipBackground,
            Brush textPrimary,
            Brush textSecondary,
            Brush textMuted,
            Brush iconStroke,
            Brush accentPrimary,
            Brush accentPrimaryText,
            Brush accentSoftBackground,
            Brush accentSoftText,
            Brush buttonBackground,
            Brush buttonHoverBackground,
            Brush buttonBorder,
            Brush buttonText,
            Brush primaryButtonBackground,
            Brush primaryButtonHoverBackground,
            Brush primaryButtonText,
            Brush trackBackground,
            Brush toggleOffBackground,
            Brush toggleOnBackground,
            Brush scrollThumbBrush,
            Color normalColor,
            Color chargingColor,
            Color lowColor,
            Color criticalColor,
            double windowRadius,
            double cardRadius,
            double controlRadius,
            double stripRadius,
            Color shadowColor,
            double shadowOpacity)
        {
            Theme = theme;
            DisplayName = displayName;
            BadgeText = badgeText;
            Tagline = tagline;
            IsDark = isDark;
            UiFont = uiFont;
            MonoFont = monoFont;
            WindowBackground = FreezeBrush(windowBackground);
            WindowBorder = FreezeBrush(windowBorder);
            TopHighlight = FreezeBrush(topHighlight);
            SidebarBackground = FreezeBrush(sidebarBackground);
            SidebarBorder = FreezeBrush(sidebarBorder);
            CardBackground = FreezeBrush(cardBackground);
            CardHoverBackground = FreezeBrush(cardHoverBackground);
            CardBorder = FreezeBrush(cardBorder);
            IconBadgeBackground = FreezeBrush(iconBadgeBackground);
            DividerBrush = FreezeBrush(dividerBrush);
            StripBackground = FreezeBrush(stripBackground);
            StripBorder = FreezeBrush(stripBorder);
            StripChipBackground = FreezeBrush(stripChipBackground);
            TextPrimary = FreezeBrush(textPrimary);
            TextSecondary = FreezeBrush(textSecondary);
            TextMuted = FreezeBrush(textMuted);
            IconStroke = FreezeBrush(iconStroke);
            AccentPrimary = FreezeBrush(accentPrimary);
            AccentPrimaryText = FreezeBrush(accentPrimaryText);
            AccentSoftBackground = FreezeBrush(accentSoftBackground);
            AccentSoftText = FreezeBrush(accentSoftText);
            ButtonBackground = FreezeBrush(buttonBackground);
            ButtonHoverBackground = FreezeBrush(buttonHoverBackground);
            ButtonBorder = FreezeBrush(buttonBorder);
            ButtonText = FreezeBrush(buttonText);
            PrimaryButtonBackground = FreezeBrush(primaryButtonBackground);
            PrimaryButtonHoverBackground = FreezeBrush(primaryButtonHoverBackground);
            PrimaryButtonText = FreezeBrush(primaryButtonText);
            TrackBackground = FreezeBrush(trackBackground);
            ToggleOffBackground = FreezeBrush(toggleOffBackground);
            ToggleOnBackground = FreezeBrush(toggleOnBackground);
            ScrollThumbBrush = FreezeBrush(scrollThumbBrush);
            NormalColor = normalColor;
            ChargingColor = chargingColor;
            LowColor = lowColor;
            CriticalColor = criticalColor;
            WindowRadius = windowRadius;
            CardRadius = cardRadius;
            ControlRadius = controlRadius;
            StripRadius = stripRadius;
            ShadowColor = shadowColor;
            ShadowOpacity = shadowOpacity;
        }

        public static ThemePalette Get(UiTheme theme)
        {
            return theme switch
            {
                UiTheme.Telemetry => TelemetryInstance,
                UiTheme.Studio => StudioInstance,
                _ => ObsidianInstance
            };
        }

        public Color GetBatteryColor(int? percent, bool isCharging)
        {
            if (isCharging)
            {
                return ChargingColor;
            }
            if (!percent.HasValue)
            {
                return IsDark ? Hex("#94A3B8") : Hex("#64748B");
            }
            if (percent.Value <= 10)
            {
                return CriticalColor;
            }
            if (percent.Value <= LowBatteryThreshold)
            {
                return LowColor;
            }
            return NormalColor;
        }

        public SolidColorBrush GetBatteryBrush(int? percent, bool isCharging)
        {
            var brush = new SolidColorBrush(GetBatteryColor(percent, isCharging));
            brush.Freeze();
            return brush;
        }

        public DropShadowEffect CreateWindowShadow()
        {
            var shadow = new DropShadowEffect
            {
                Color = ShadowColor,
                BlurRadius = 24,
                ShadowDepth = 6,
                Direction = 270,
                Opacity = ShadowOpacity
            };
            shadow.Freeze();
            return shadow;
        }

        private static Brush FreezeBrush(Brush brush)
        {
            if (brush.CanFreeze)
            {
                brush.Freeze();
            }
            return brush;
        }

        public static Color Hex(string hex)
        {
            string s = hex.TrimStart('#');
            if (s.Length == 6)
            {
                return Color.FromRgb(
                    Convert.ToByte(s.Substring(0, 2), 16),
                    Convert.ToByte(s.Substring(2, 2), 16),
                    Convert.ToByte(s.Substring(4, 2), 16));
            }
            if (s.Length == 8)
            {
                return Color.FromArgb(
                    Convert.ToByte(s.Substring(0, 2), 16),
                    Convert.ToByte(s.Substring(2, 2), 16),
                    Convert.ToByte(s.Substring(4, 2), 16),
                    Convert.ToByte(s.Substring(6, 2), 16));
            }
            return Colors.White;
        }

        public static SolidColorBrush Solid(string hex)
        {
            var b = new SolidColorBrush(Hex(hex));
            b.Freeze();
            return b;
        }

        private static ThemePalette BuildObsidian()
        {
            FontFamily uiFont = SharedUiFont.Value;
            var monoFont = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI");

            var winBg = new LinearGradientBrush(
                Hex("#F2181C24"),
                Hex("#F7101319"),
                new Point(0, 0),
                new Point(0, 1));

            return new ThemePalette(
                theme: UiTheme.Obsidian,
                displayName: "Obsidian Fluent",
                badgeText: "Win11 暗夜玻璃",
                tagline: "深空磨砂质感 + 环形电量微表盘",
                isDark: true,
                uiFont: uiFont,
                monoFont: monoFont,
                windowBackground: winBg,
                windowBorder: Solid("#1EFFFFFF"),
                topHighlight: Solid("#1AFFFFFF"),
                sidebarBackground: Solid("#0BFFFFFF"),
                sidebarBorder: Solid("#16FFFFFF"),
                cardBackground: Solid("#0CFFFFFF"),
                cardHoverBackground: Solid("#14FFFFFF"),
                cardBorder: Solid("#15FFFFFF"),
                iconBadgeBackground: Solid("#14FFFFFF"),
                dividerBrush: Solid("#18FFFFFF"),
                stripBackground: Solid("#E61A1F29"),
                stripBorder: Solid("#26FFFFFF"),
                stripChipBackground: Solid("#0EFFFFFF"),
                textPrimary: Solid("#F8FAFC"),
                textSecondary: Solid("#CBD5E1"),
                textMuted: Solid("#94A3B8"),
                iconStroke: Solid("#E2E8F0"),
                accentPrimary: Solid("#10B981"),
                accentPrimaryText: Solid("#042F2E"),
                accentSoftBackground: Solid("#2834D399"),
                accentSoftText: Solid("#6EE7B7"),
                buttonBackground: Solid("#16FFFFFF"),
                buttonHoverBackground: Solid("#24FFFFFF"),
                buttonBorder: Solid("#1AFFFFFF"),
                buttonText: Solid("#E2E8F0"),
                primaryButtonBackground: Solid("#10B981"),
                primaryButtonHoverBackground: Solid("#34D399"),
                primaryButtonText: Solid("#042F2E"),
                trackBackground: Solid("#1EFFFFFF"),
                toggleOffBackground: Solid("#2CFFFFFF"),
                toggleOnBackground: Solid("#10B981"),
                scrollThumbBrush: Solid("#36FFFFFF"),
                normalColor: Hex("#34D399"),
                chargingColor: Hex("#38BDF8"),
                lowColor: Hex("#FBBF24"),
                criticalColor: Hex("#F87171"),
                windowRadius: 16,
                cardRadius: 12,
                controlRadius: 8,
                stripRadius: 15,
                shadowColor: Colors.Black,
                shadowOpacity: 0.52);
        }

        private static ThemePalette BuildTelemetry()
        {
            FontFamily uiFont = SharedUiFont.Value;
            var monoFont = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI");

            var tileGroup = new DrawingGroup();
            tileGroup.Children.Add(new GeometryDrawing(
                Solid("#F717181B"),
                null,
                new RectangleGeometry(new Rect(0, 0, 16, 16))));
            tileGroup.Children.Add(new GeometryDrawing(
                Solid("#14FFFFFF"),
                null,
                new EllipseGeometry(new Point(2, 2), 0.9, 0.9)));
            var dotGrid = new DrawingBrush(tileGroup)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 16, 16),
                ViewportUnits = BrushMappingMode.Absolute
            };

            return new ThemePalette(
                theme: UiTheme.Telemetry,
                displayName: "Machined Telemetry",
                badgeText: "工业仪表 · 极客",
                tagline: "阳极氧化石墨灰 + LED 分段电池柱",
                isDark: true,
                uiFont: uiFont,
                monoFont: monoFont,
                windowBackground: dotGrid,
                windowBorder: Solid("#FF2F333B"),
                topHighlight: Solid("#14FFFFFF"),
                sidebarBackground: Solid("#FA121316"),
                sidebarBorder: Solid("#FF2B2E36"),
                cardBackground: Solid("#FF1F2126"),
                cardHoverBackground: Solid("#FF25282F"),
                cardBorder: Solid("#FF30343D"),
                iconBadgeBackground: Solid("#FF141519"),
                dividerBrush: Solid("#FF2B2F37"),
                stripBackground: Solid("#F217181B"),
                stripBorder: Solid("#FF363A43"),
                stripChipBackground: Solid("#00000000"),
                textPrimary: Solid("#F4F4F5"),
                textSecondary: Solid("#D4D4D8"),
                textMuted: Solid("#A1A1AA"),
                iconStroke: Solid("#D4D4D8"),
                accentPrimary: Solid("#FF4F2B"),
                accentPrimaryText: Solid("#FFFFFF"),
                accentSoftBackground: Solid("#2EFF4F2B"),
                accentSoftText: Solid("#FF7457"),
                buttonBackground: Solid("#FF262930"),
                buttonHoverBackground: Solid("#FF31353E"),
                buttonBorder: Solid("#FF3D424D"),
                buttonText: Solid("#F4F4F5"),
                primaryButtonBackground: Solid("#FF4F2B"),
                primaryButtonHoverBackground: Solid("#FF6847"),
                primaryButtonText: Solid("#FFFFFF"),
                trackBackground: Solid("#16FFFFFF"),
                toggleOffBackground: Solid("#FF323640"),
                toggleOnBackground: Solid("#FF4F2B"),
                scrollThumbBrush: Solid("#42FFFFFF"),
                normalColor: Hex("#2CE59B"),
                chargingColor: Hex("#38BDF8"),
                lowColor: Hex("#FF4F2B"),
                criticalColor: Hex("#FF3B30"),
                windowRadius: 12,
                cardRadius: 8,
                controlRadius: 6,
                stripRadius: 6,
                shadowColor: Colors.Black,
                shadowOpacity: 0.62);
        }

        private static ThemePalette BuildStudio()
        {
            FontFamily uiFont = SharedUiFont.Value;
            var monoFont = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI");

            return new ThemePalette(
                theme: UiTheme.Studio,
                displayName: "Studio Glass",
                badgeText: "极简白瓷 · 环形件",
                tagline: "清透白瓷卡片 + 2×2 环形小组件",
                isDark: false,
                uiFont: uiFont,
                monoFont: monoFont,
                windowBackground: Solid("#F6F8F9FB"),
                windowBorder: Solid("#1C0F172A"),
                topHighlight: Solid("#FAFFFFFF"),
                sidebarBackground: Solid("#C8EEF2F7"),
                sidebarBorder: Solid("#160F172A"),
                cardBackground: Solid("#FFFFFFFF"),
                cardHoverBackground: Solid("#FFF8FAFC"),
                cardBorder: Solid("#180F172A"),
                iconBadgeBackground: Solid("#FFF1F5F9"),
                dividerBrush: Solid("#160F172A"),
                stripBackground: Solid("#F0FFFFFF"),
                stripBorder: Solid("#1E0F172A"),
                stripChipBackground: Solid("#00000000"),
                textPrimary: Solid("#0F172A"),
                textSecondary: Solid("#334155"),
                textMuted: Solid("#64748B"),
                iconStroke: Solid("#334155"),
                accentPrimary: Solid("#0F172A"),
                accentPrimaryText: Solid("#FFFFFF"),
                accentSoftBackground: Solid("#1E10B981"),
                accentSoftText: Solid("#059669"),
                buttonBackground: Solid("#FFE2E8F0"),
                buttonHoverBackground: Solid("#FFCBD5E1"),
                buttonBorder: Solid("#140F172A"),
                buttonText: Solid("#1E293B"),
                primaryButtonBackground: Solid("#0F172A"),
                primaryButtonHoverBackground: Solid("#1E293B"),
                primaryButtonText: Solid("#FFFFFF"),
                trackBackground: Solid("#180F172A"),
                toggleOffBackground: Solid("#FFCBD5E1"),
                toggleOnBackground: Solid("#10B981"),
                scrollThumbBrush: Solid("#330F172A"),
                normalColor: Hex("#10B981"),
                chargingColor: Hex("#0284C7"),
                lowColor: Hex("#D97706"),
                criticalColor: Hex("#DC2626"),
                windowRadius: 22,
                cardRadius: 16,
                controlRadius: 10,
                stripRadius: 15,
                shadowColor: Hex("#0F172A"),
                shadowOpacity: 0.20);
        }

        public static System.Drawing.Icon CreateProgrammaticTrayIcon(UiTheme theme, int? lowestPercent, bool anyCharging)
        {
            ThemePalette pal = Get(theme);
            Color accent = pal.GetBatteryColor(lowestPercent, anyCharging);
            var fillCol = System.Drawing.Color.FromArgb(accent.A, accent.R, accent.G, accent.B);
            var bgCol = theme switch
            {
                UiTheme.Studio => System.Drawing.Color.FromArgb(250, 248, 250, 252),
                UiTheme.Telemetry => System.Drawing.Color.FromArgb(255, 23, 24, 27),
                _ => System.Drawing.Color.FromArgb(255, 18, 22, 30)
            };
            var borderCol = theme switch
            {
                UiTheme.Studio => System.Drawing.Color.FromArgb(215, 51, 65, 85),
                UiTheme.Telemetry => System.Drawing.Color.FromArgb(230, 82, 88, 99),
                _ => System.Drawing.Color.FromArgb(210, 148, 163, 184)
            };

            using var bmp = new System.Drawing.Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);

                // Circular or machined badge backdrop
                using (var bgBrush = new System.Drawing.SolidBrush(bgCol))
                using (var ringPen = new System.Drawing.Pen(borderCol, 2f))
                {
                    if (theme == UiTheme.Telemetry)
                    {
                        using var path = RoundedRectGdi(new System.Drawing.RectangleF(2, 2, 28, 28), 6);
                        g.FillPath(bgBrush, path);
                        g.DrawPath(ringPen, path);
                    }
                    else
                    {
                        g.FillEllipse(bgBrush, 2, 2, 28, 28);
                        g.DrawEllipse(ringPen, 2, 2, 28, 28);
                    }
                }

                // Arc ring representing battery level
                float pct = lowestPercent.HasValue ? Math.Clamp(lowestPercent.Value, 5, 100) / 100f : 1f;
                using (var arcPen = new System.Drawing.Pen(fillCol, 3.2f))
                {
                    arcPen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                    arcPen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    g.DrawArc(arcPen, 4.5f, 4.5f, 23f, 23f, -90f, 360f * pct);
                }

                // Inner lightning bolt or battery dot
                if (anyCharging)
                {
                    using var boltBrush = new System.Drawing.SolidBrush(fillCol);
                    var bolt = new[]
                    {
                        new System.Drawing.PointF(17.5f, 9f),
                        new System.Drawing.PointF(11.5f, 17f),
                        new System.Drawing.PointF(16f, 17f),
                        new System.Drawing.PointF(14.5f, 23f),
                        new System.Drawing.PointF(20.5f, 15f),
                        new System.Drawing.PointF(16f, 15f)
                    };
                    g.FillPolygon(boltBrush, bolt);
                }
                else
                {
                    using var coreBrush = new System.Drawing.SolidBrush(fillCol);
                    g.FillEllipse(coreBrush, 12.5f, 12.5f, 7f, 7f);
                }
            }

            IntPtr hIcon = bmp.GetHicon();
            try
            {
                using var temp = System.Drawing.Icon.FromHandle(hIcon);
                return (System.Drawing.Icon)temp.Clone();
            }
            finally
            {
                WindowNative.DestroyIcon(hIcon);
            }
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedRectGdi(System.Drawing.RectangleF rect, float radius)
        {
            float d = radius * 2f;
            var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
