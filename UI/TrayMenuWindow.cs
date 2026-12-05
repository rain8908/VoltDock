using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;
using DrawingRect = System.Drawing.Rectangle;

namespace VoltDock.UI
{
    public sealed class TrayMenuWindow : Window
    {
        public const double ShadowGutter = 12.0;
        private const double CardWidth = 248.0;

        private readonly Func<int> _onlineCountProvider;
        private readonly Action _onOpenFlyout;
        private readonly Action _onOpenControlCenter;
        private readonly Action<UiTheme> _onSelectTheme;
        private readonly Action _onRefresh;
        private readonly Action _onExportDiagnostics;
        private readonly Action _onExit;

        private readonly Border _cardShell;
        private readonly StackPanel _rootStack;

        private UiTheme _theme = UiTheme.Obsidian;
        private bool _refreshing;

        public IntPtr Handle => new WindowInteropHelper(this).Handle;

        public TrayMenuWindow(
            Func<int> onlineCountProvider,
            Action onOpenFlyout,
            Action onOpenControlCenter,
            Action<UiTheme> onSelectTheme,
            Action onRefresh,
            Action onExportDiagnostics,
            Action onExit)
        {
            _onlineCountProvider = onlineCountProvider;
            _onOpenFlyout = onOpenFlyout;
            _onOpenControlCenter = onOpenControlCenter;
            _onSelectTheme = onSelectTheme;
            _onRefresh = onRefresh;
            _onExportDiagnostics = onExportDiagnostics;
            _onExit = onExit;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.Height;
            Width = CardWidth + ShadowGutter * 2;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _rootStack = new StackPanel { Orientation = Orientation.Vertical };
            _cardShell = new Border
            {
                Margin = new Thickness(ShadowGutter),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8),
                Child = _rootStack
            };
            Content = _cardShell;

            Deactivated += (_, _) =>
            {
                if (IsVisible)
                {
                    Hide();
                }
            };

            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Hide();
                }
                else if (e.Key == Key.F5 && !_refreshing)
                {
                    Hide();
                    _onRefresh();
                }
            };

            RebuildVisuals();
        }

        public void ApplyTheme(UiTheme theme)
        {
            _theme = theme;
            RebuildVisuals();
        }

        public void SetRefreshing(bool refreshing)
        {
            _refreshing = refreshing;
            if (IsVisible)
            {
                RebuildVisuals();
            }
        }

        public void ShowAtScreenPoint(int cursorPxX, int cursorPxY, DrawingRect screenBoundsPx)
        {
            RebuildVisuals();
            new WindowInteropHelper(this).EnsureHandle();

            double scale = WindowNative.GetDpiScale(Handle);
            Measure(new Size(Width, 560));
            double menuW = Width;
            double menuH = DesiredSize.Height > 1 ? DesiredSize.Height : 300;
            double visibleW = menuW - ShadowGutter * 2;
            double visibleH = menuH - ShadowGutter * 2;

            double curX = cursorPxX / scale;
            double curY = cursorPxY / scale;
            double scrL = screenBoundsPx.Left / scale;
            double scrT = screenBoundsPx.Top / scale;
            double scrR = screenBoundsPx.Right / scale;
            double scrB = screenBoundsPx.Bottom / scale;

            // Open above cursor when near bottom (taskbar / tray), otherwise below
            double cardLeft = (curX + visibleW + 10 <= scrR) ? curX - 8 : curX - visibleW + 8;
            double cardTop = (curY > scrT + (scrB - scrT) * 0.45) ? curY - visibleH - 10 : curY + 8;

            cardLeft = Math.Clamp(cardLeft, scrL + 8, scrR - visibleW - 8);
            cardTop = Math.Clamp(cardTop, scrT + 8, scrB - visibleH - 8);

            Left = cardLeft - ShadowGutter;
            Top = cardTop - ShadowGutter;

            Show();
            WindowNative.BringToForeground(Handle);
            Activate();
        }

        public void RebuildVisuals()
        {
            ThemePalette pal = ThemePalette.Get(_theme);
            int onlineCount = _onlineCountProvider();

            double menuRadius = _theme == UiTheme.Telemetry ? 10 : (_theme == UiTheme.Studio ? 16 : 14);
            _cardShell.CornerRadius = new CornerRadius(menuRadius);
            _cardShell.Background = pal.WindowBackground;
            _cardShell.BorderBrush = pal.WindowBorder;
            _cardShell.Effect = pal.CreateWindowShadow();

            _rootStack.Children.Clear();

            // 1. Compact Header
            var header = new DockPanel { Margin = new Thickness(6, 4, 6, 7) };
            var countPill = new Border
            {
                CornerRadius = new CornerRadius(_theme == UiTheme.Telemetry ? 4 : 9),
                Background = pal.IconBadgeBackground,
                Padding = new Thickness(7, 2, 7, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = Localizer.Tf("app.online_count_fmt", onlineCount),
                    FontFamily = _theme == UiTheme.Telemetry ? pal.MonoFont : pal.UiFont,
                    FontSize = 10.5,
                    Foreground = pal.TextSecondary
                }
            };
            DockPanel.SetDock(countPill, Dock.Right);
            header.Children.Add(countPill);

            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (_theme == UiTheme.Telemetry)
            {
                brand.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(3),
                    Background = pal.AccentPrimary,
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(0, 0, 7, 0),
                    Child = new TextBlock
                    {
                        Text = "VD",
                        FontFamily = pal.MonoFont,
                        FontSize = 10,
                        FontWeight = FontWeights.Bold,
                        Foreground = pal.AccentPrimaryText
                    }
                });
            }
            else
            {
                var dotGlow = new DropShadowEffect { Color = pal.NormalColor, BlurRadius = 6, ShadowDepth = 0, Opacity = 0.7 };
                dotGlow.Freeze();
                brand.Children.Add(new Ellipse
                {
                    Width = 8,
                    Height = 8,
                    Fill = new SolidColorBrush(pal.NormalColor),
                    Effect = dotGlow,
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            brand.Children.Add(new TextBlock
            {
                Text = _theme == UiTheme.Telemetry ? "VOLTDOCK" : "VoltDock",
                FontFamily = _theme == UiTheme.Telemetry ? pal.MonoFont : pal.UiFont,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Children.Add(brand);
            _rootStack.Children.Add(header);

            _rootStack.Children.Add(MakeDivider(pal));

            // 2. Primary Window Actions
            _rootStack.Children.Add(BuildMenuRow(
                icon: MakeGlyph("M 10,2.5 L 5,11 H 9.5 L 8.2,17.5 L 15,9 H 10.5 Z", pal.IconStroke),
                label: Localizer.T("app.open_flyout"),
                hint: Localizer.T("app.click"),
                pal: pal,
                enabled: true,
                danger: false,
                onClick: () => { Hide(); _onOpenFlyout(); }));

            _rootStack.Children.Add(BuildMenuRow(
                icon: MakeGlyph("M 3,5 H 17 M 3,10 H 17 M 3,15 H 17 M 7,3.3 V 6.7 M 13,8.3 V 11.7 M 9,13.3 V 16.7", pal.IconStroke),
                label: Localizer.Tf("app.open_control_center_fmt", ProtocolRegistry.All.Length),
                hint: Localizer.T("app.double_click"),
                pal: pal,
                enabled: true,
                danger: false,
                onClick: () => { Hide(); _onOpenControlCenter(); }));

            _rootStack.Children.Add(MakeDivider(pal));

            // 3. Inline 3-Theme Instant Switcher
            var skinSection = new StackPanel { Margin = new Thickness(6, 3, 6, 4) };
            skinSection.Children.Add(new TextBlock
            {
                Text = Localizer.T("app.skin"),
                FontFamily = pal.UiFont,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextMuted,
                Margin = new Thickness(2, 0, 0, 5)
            });

            var segGrid = new UniformGrid { Columns = 3 };
            segGrid.Children.Add(BuildSkinPill(UiTheme.Obsidian, Localizer.T("app.skin_obsidian"), ThemePalette.Hex("#34D399"), pal));
            segGrid.Children.Add(BuildSkinPill(UiTheme.Telemetry, Localizer.T("app.skin_telemetry"), ThemePalette.Hex("#FF4F2B"), pal));
            segGrid.Children.Add(BuildSkinPill(UiTheme.Studio, Localizer.T("app.skin_studio"), ThemePalette.Hex("#0284C7"), pal));

            var segWrap = new Border
            {
                CornerRadius = new CornerRadius(pal.ControlRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(3),
                Child = segGrid
            };
            skinSection.Children.Add(segWrap);
            _rootStack.Children.Add(skinSection);

            _rootStack.Children.Add(MakeDivider(pal));

            // 4. Refresh & Diagnostics
            _rootStack.Children.Add(BuildMenuRow(
                icon: MakeGlyph("M 16,10 A 6,6 0 1 1 14.2,5.7 M 14.5,2.8 V 6.2 H 11.1", pal.IconStroke),
                label: _refreshing ? Localizer.T("app.scanning_menu") : Localizer.T("app.refresh_now_menu"),
                hint: "F5",
                pal: pal,
                enabled: !_refreshing,
                danger: false,
                onClick: () => { Hide(); _onRefresh(); }));

            _rootStack.Children.Add(BuildMenuRow(
                icon: MakeGlyph("M 5,2.5 H 12 L 15.5,6 V 17.5 H 5 Z M 12,2.5 V 6 H 15.5 M 7.5,10.5 H 13 M 7.5,13.5 H 11.5", pal.IconStroke),
                label: Localizer.T("app.export_diag"),
                hint: null,
                pal: pal,
                enabled: true,
                danger: false,
                onClick: () => { Hide(); _onExportDiagnostics(); }));

            _rootStack.Children.Add(MakeDivider(pal));

            // 5. Exit Action (Semantic Danger Hover)
            Brush dangerText = pal.IsDark ? ThemePalette.Solid("#FCA5A5") : ThemePalette.Solid("#DC2626");
            _rootStack.Children.Add(BuildMenuRow(
                icon: MakeGlyph("M 10,3 V 10 M 6.2,5.3 A 6,6 0 1 0 13.8,5.3", dangerText),
                label: Localizer.T("app.exit"),
                hint: null,
                pal: pal,
                enabled: true,
                danger: true,
                onClick: () => { Hide(); _onExit(); }));
        }

        private UIElement BuildSkinPill(UiTheme target, string label, Color dotColor, ThemePalette pal)
        {
            bool active = _theme == target;
            Brush bg = active
                ? (_theme == UiTheme.Studio ? Brushes.White : pal.PrimaryButtonBackground)
                : Brushes.Transparent;
            Brush fg = active
                ? (_theme == UiTheme.Studio ? pal.TextPrimary : pal.PrimaryButtonText)
                : pal.TextSecondary;

            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Brush dotFill = (active && _theme == UiTheme.Telemetry)
                ? Brushes.White
                : (active && _theme == UiTheme.Obsidian ? pal.PrimaryButtonText : new SolidColorBrush(dotColor));

            content.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = dotFill,
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            content.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = pal.UiFont,
                FontSize = 11,
                FontWeight = active ? FontWeights.Bold : FontWeights.Medium,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            });

            var pill = new Border
            {
                CornerRadius = new CornerRadius(Math.Max(4, pal.ControlRadius - 2)),
                Background = bg,
                BorderBrush = (active && _theme == UiTheme.Studio) ? pal.CardBorder : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4, 5, 4, 5),
                Cursor = Cursors.Hand,
                Child = content
            };

            pill.MouseEnter += (_, _) =>
            {
                if (!active)
                {
                    pill.Background = pal.ButtonBackground;
                }
            };
            pill.MouseLeave += (_, _) =>
            {
                if (!active)
                {
                    pill.Background = Brushes.Transparent;
                }
            };
            pill.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (_theme != target)
                {
                    _onSelectTheme(target);
                }
            };

            return pill;
        }

        private static UIElement BuildMenuRow(
            UIElement icon,
            string label,
            string? hint,
            ThemePalette pal,
            bool enabled,
            bool danger,
            Action onClick)
        {
            var dock = new DockPanel { LastChildFill = true };

            if (!string.IsNullOrEmpty(hint))
            {
                var hintBlock = new TextBlock
                {
                    Text = hint,
                    FontFamily = pal.MonoFont,
                    FontSize = 10.5,
                    Foreground = pal.TextMuted,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                DockPanel.SetDock(hintBlock, Dock.Right);
                dock.Children.Add(hintBlock);
            }

            var left = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var iconWrap = new Border
            {
                Width = 18,
                Height = 18,
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = icon
            };
            left.Children.Add(iconWrap);

            Brush fg = danger
                ? (pal.IsDark ? ThemePalette.Solid("#FCA5A5") : ThemePalette.Solid("#DC2626"))
                : pal.TextPrimary;

            left.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = pal.UiFont,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            });
            dock.Children.Add(left);

            Brush hoverBg = danger
                ? (pal.IsDark ? ThemePalette.Solid("#2EEF4444") : ThemePalette.Solid("#1ADC2626"))
                : pal.ButtonBackground;

            var row = new Border
            {
                CornerRadius = new CornerRadius(pal.ControlRadius),
                Background = Brushes.Transparent,
                Padding = new Thickness(9, 7.5, 9, 7.5),
                Margin = new Thickness(0, 1, 0, 1),
                Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
                Opacity = enabled ? 1.0 : 0.48,
                IsHitTestVisible = enabled,
                Child = dock
            };

            row.MouseEnter += (_, _) => row.Background = hoverBg;
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                onClick();
            };

            return row;
        }

        private static UIElement MakeGlyph(string pathData, Brush stroke)
        {
            var canvas = new Canvas { Width = 20, Height = 20 };
            canvas.Children.Add(new Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = stroke,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            });
            return new Viewbox
            {
                Width = 14,
                Height = 14,
                Stretch = Stretch.Uniform,
                Child = canvas
            };
        }

        private static Border MakeDivider(ThemePalette pal)
        {
            return new Border
            {
                Height = 1,
                Background = pal.DividerBrush,
                Margin = new Thickness(6, 5, 6, 5)
            };
        }
    }
}
