using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;
using DrawingRect = System.Drawing.Rectangle;

namespace VoltDock.UI
{
    public enum AlertToastKind
    {
        LowBattery,
        FullBattery,
        UpdateAvailable
    }

    public sealed class AlertToastWindow : Window
    {
        public const double ShadowGutter = 14.0;
        private const double CardWidth = 340.0;

        private readonly Border _shell;
        private readonly StackPanel _content;
        private readonly DispatcherTimer _autoHideTimer = new();

        private UiTheme _theme = UiTheme.Obsidian;
        private Action? _primaryAction;

        public IntPtr Handle => new WindowInteropHelper(this).Handle;

        public AlertToastWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.Height;
            Width = CardWidth + ShadowGutter * 2;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _content = new StackPanel { Orientation = Orientation.Vertical };
            _shell = new Border
            {
                Margin = new Thickness(ShadowGutter),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 12, 14, 12),
                Cursor = Cursors.Hand,
                Child = _content
            };
            Content = _shell;

            _autoHideTimer.Interval = TimeSpan.FromSeconds(6);
            _autoHideTimer.Tick += (_, _) =>
            {
                _autoHideTimer.Stop();
                Hide();
            };

            MouseEnter += (_, _) => _autoHideTimer.Stop();
            MouseLeave += (_, _) =>
            {
                if (IsVisible)
                {
                    _autoHideTimer.Interval = TimeSpan.FromSeconds(3.5);
                    _autoHideTimer.Start();
                }
            };
            _shell.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                Action? act = _primaryAction;
                Dismiss();
                act?.Invoke();
            };

            SourceInitialized += (_, _) =>
            {
                IntPtr hwnd = Handle;
                if (hwnd != IntPtr.Zero)
                {
                    WindowNative.ApplyNoActivateToolWindow(hwnd);
                    HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
                }
            };
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WindowNative.WmMouseActivate)
            {
                handled = true;
                return new IntPtr(WindowNative.MaNoActivate);
            }
            return IntPtr.Zero;
        }

        public void ApplyTheme(UiTheme theme)
        {
            _theme = theme;
        }

        public void Dismiss()
        {
            _autoHideTimer.Stop();
            if (IsVisible)
            {
                Hide();
            }
        }

        public void ShowAlert(
            AlertToastKind kind,
            string title,
            string body,
            string? actionText,
            Action? onPrimaryAction,
            DrawingRect workAreaPx,
            double durationSeconds = 6.0)
        {
            _primaryAction = onPrimaryAction;
            ThemePalette pal = ThemePalette.Get(_theme);

            Color accentColor = kind switch
            {
                AlertToastKind.LowBattery => pal.LowColor,
                AlertToastKind.FullBattery => pal.NormalColor,
                _ => pal.ChargingColor
            };
            var accentBrush = new SolidColorBrush(accentColor);
            accentBrush.Freeze();

            _shell.CornerRadius = new CornerRadius(pal.CardRadius + 2);
            _shell.Background = pal.WindowBackground;
            _shell.BorderBrush = new SolidColorBrush(Color.FromArgb(140, accentColor.R, accentColor.G, accentColor.B));
            _shell.Effect = pal.CreateWindowShadow();

            _content.Children.Clear();

            // Header row: glowing indicator + title + close button
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button closeBtn = VectorVisuals.CreatePillButton(
                "✕",
                pal,
                activeOrPrimary: false,
                onClick: Dismiss,
                fontSize: 10,
                padding: new Thickness(6, 2, 6, 2),
                cornerRadius: 6);
            closeBtn.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(closeBtn, Dock.Right);
            header.Children.Add(closeBtn);

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var dotGlow = new DropShadowEffect { Color = accentColor, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.85 };
            dotGlow.Freeze();
            titleRow.Children.Add(new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = accentBrush,
                Effect = dotGlow,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = pal.UiFont,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Children.Add(titleRow);
            _content.Children.Add(header);

            // Message body
            _content.Children.Add(new TextBlock
            {
                Text = body,
                FontFamily = pal.UiFont,
                FontSize = 12,
                Foreground = pal.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            });

            // Optional action footer
            if (!string.IsNullOrWhiteSpace(actionText))
            {
                var actionRow = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 10, 0, 0)
                };
                Button actBtn = VectorVisuals.CreatePillButton(
                    actionText,
                    pal,
                    activeOrPrimary: true,
                    onClick: () =>
                    {
                        Action? act = _primaryAction;
                        Dismiss();
                        act?.Invoke();
                    },
                    fontSize: 11,
                    padding: new Thickness(10, 4, 10, 4));
                actionRow.Children.Add(actBtn);
                _content.Children.Add(actionRow);
            }

            new WindowInteropHelper(this).EnsureHandle();
            double scale = WindowNative.GetDpiScale(Handle);
            Measure(new Size(Width, 320));
            double totalH = DesiredSize.Height > 1 ? DesiredSize.Height : 112;

            double workRight = workAreaPx.Right / scale;
            double workBottom = workAreaPx.Bottom / scale;
            Left = workRight - (Width - ShadowGutter) - 14;
            Top = workBottom - (totalH - ShadowGutter) - 48;

            Show();
            WindowNative.RaiseTopMostNoActivate(Handle);

            _autoHideTimer.Stop();
            _autoHideTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(durationSeconds, 3.0, 15.0));
            _autoHideTimer.Start();
        }
    }
}
