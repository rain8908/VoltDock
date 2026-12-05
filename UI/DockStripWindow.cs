using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;
using WinForms = System.Windows.Forms;

namespace VoltDock.UI
{
    public sealed class DockStripWindow : Window
    {
        public const double LogicalHeight = 30.0;

        private readonly bool _demoMode;
        private readonly Func<BatteryReading[]> _readingsProvider;
        private readonly Border _shell;
        private readonly StackPanel _itemsPanel;

        private UiTheme _theme = UiTheme.Obsidian;
        private bool _compact;
        private bool _dockedInline;
        private bool _floatingDraggable;
        private bool _hooked;
        private bool _hovered;

        private bool _mouseDownForDrag;
        private bool _isDragging;
        private System.Drawing.Point _dragStartCursorPx;
        private double _dragStartLeftDip;
        private double _dragStartTopDip;

        public event EventHandler? HardwareChanged;
        public event EventHandler? PrimaryClicked;
        public event EventHandler? ContextMenuRequested;
        public event EventHandler? HoverEntered;
        public event EventHandler? HoverLeft;
        public event Action<double, double>? FloatingDragged;

        public IntPtr Handle => new WindowInteropHelper(this).Handle;
        public bool IsDragging => _isDragging;

        public DockStripWindow(bool demoMode, Func<BatteryReading[]> readingsProvider)
        {
            _demoMode = demoMode;
            _readingsProvider = readingsProvider;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            Cursor = Cursors.Hand;
            Height = LogicalHeight;
            Width = 100;

            _itemsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            _shell = new Border
            {
                BorderThickness = new Thickness(1),
                Child = _itemsPanel,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            Content = _shell;

            MouseEnter += (_, _) =>
            {
                _hovered = true;
                UpdateShellChrome();
                HoverEntered?.Invoke(this, EventArgs.Empty);
            };
            MouseLeave += (_, _) =>
            {
                _hovered = false;
                UpdateShellChrome();
                HoverLeft?.Invoke(this, EventArgs.Empty);
            };
            MouseLeftButtonDown += (_, e) =>
            {
                if (_floatingDraggable)
                {
                    _mouseDownForDrag = true;
                    _isDragging = false;
                    _dragStartCursorPx = WinForms.Cursor.Position;
                    _dragStartLeftDip = Left;
                    _dragStartTopDip = Top;
                    CaptureMouse();
                    e.Handled = true;
                }
            };
            MouseMove += (_, _) =>
            {
                if (!_mouseDownForDrag || !_floatingDraggable)
                {
                    return;
                }
                System.Drawing.Point cur = WinForms.Cursor.Position;
                int dxPx = cur.X - _dragStartCursorPx.X;
                int dyPx = cur.Y - _dragStartCursorPx.Y;
                if (!_isDragging && (Math.Abs(dxPx) >= 5 || Math.Abs(dyPx) >= 5))
                {
                    _isDragging = true;
                    Cursor = Cursors.SizeAll;
                }
                if (_isDragging)
                {
                    double scale = WindowNative.GetDpiScale(Handle);
                    Left = _dragStartLeftDip + dxPx / scale;
                    Top = _dragStartTopDip + dyPx / scale;
                }
            };
            MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (_mouseDownForDrag)
                {
                    _mouseDownForDrag = false;
                    if (IsMouseCaptured)
                    {
                        ReleaseMouseCapture();
                    }
                    Cursor = Cursors.Hand;
                    if (_isDragging)
                    {
                        _isDragging = false;
                        FloatingDragged?.Invoke(Left, Top);
                        return;
                    }
                }
                PrimaryClicked?.Invoke(this, EventArgs.Empty);
            };
            MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                ContextMenuRequested?.Invoke(this, EventArgs.Empty);
            };

            SourceInitialized += OnSourceInitialized;
            ApplyTheme(_theme);
        }

        public void EnsureNativeHandle()
        {
            new WindowInteropHelper(this).EnsureHandle();
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            IntPtr hwnd = Handle;
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            WindowNative.ApplyNoActivateToolWindow(hwnd);
            if (!_hooked)
            {
                HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
                _hooked = true;
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WindowNative.WmMouseActivate)
            {
                handled = true;
                return new IntPtr(WindowNative.MaNoActivate);
            }

            if (msg == WindowNative.WmDeviceChange && wParam.ToInt32() == WindowNative.DbtDevNodesChanged)
            {
                HardwareChanged?.Invoke(this, EventArgs.Empty);
            }

            return IntPtr.Zero;
        }

        public static double ComputeLogicalWidth(int itemCount, UiTheme theme, bool demoMode, bool compact = false)
        {
            if (itemCount <= 0)
            {
                return 0;
            }

            int count = Math.Clamp(itemCount, 1, 4);
            double width;
            if (compact)
            {
                width = theme switch
                {
                    UiTheme.Telemetry => 12 + count * 52 + Math.Max(0, count - 1) * 7,
                    UiTheme.Studio => 12 + count * 49 + Math.Max(0, count - 1) * 6,
                    _ => 10 + count * 54 + Math.Max(0, count - 1) * 3
                };
            }
            else
            {
                width = theme switch
                {
                    UiTheme.Telemetry => 16 + count * 74 + Math.Max(0, count - 1) * 11,
                    UiTheme.Studio => 16 + count * 70 + Math.Max(0, count - 1) * 9,
                    _ => 12 + count * 78 + Math.Max(0, count - 1) * 4
                };
            }

            if (demoMode)
            {
                width += compact ? 34 : 38;
            }
            return width;
        }

        public bool SyncWidth(int itemCount)
        {
            double target = ComputeLogicalWidth(itemCount, _theme, _demoMode, _compact);
            if (target <= 0)
            {
                return false;
            }

            if (Math.Abs(Width - target) > 0.5)
            {
                Width = target;
                return true;
            }
            return false;
        }

        public void SetCompact(bool compact)
        {
            if (_compact != compact)
            {
                _compact = compact;
                RebuildVisuals();
            }
        }

        public void SetTaskbarStyle(bool dockedInline, bool floatingDraggable = false)
        {
            _floatingDraggable = floatingDraggable;
            if (_dockedInline != dockedInline)
            {
                _dockedInline = dockedInline;
                UpdateShellChrome();
            }
        }

        public void ApplyTheme(UiTheme theme)
        {
            _theme = theme;
            RebuildVisuals();
        }

        public void RebuildVisuals()
        {
            ThemePalette pal = ThemePalette.Get(_theme);
            BatteryReading[] items = _readingsProvider();

            UpdateShellChrome();
            _itemsPanel.Children.Clear();

            if (_demoMode)
            {
                var badge = new Border
                {
                    CornerRadius = new CornerRadius(_theme == UiTheme.Telemetry ? 3 : 8),
                    Background = pal.AccentSoftBackground,
                    Padding = new Thickness(_compact ? 4 : 5, 1, _compact ? 4 : 5, 1),
                    Margin = new Thickness(0, 0, _compact ? 3 : 5, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = Localizer.T("app.demo"),
                        FontFamily = pal.UiFont,
                        FontSize = 9.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = pal.AccentSoftText
                    }
                };
                _itemsPanel.Children.Add(badge);
            }

            for (int i = 0; i < items.Length; i++)
            {
                BatteryReading reading = items[i];
                if (_theme == UiTheme.Obsidian)
                {
                    _itemsPanel.Children.Add(BuildObsidianChip(reading, pal, i > 0, _compact));
                }
                else if (_theme == UiTheme.Telemetry)
                {
                    if (i > 0)
                    {
                        _itemsPanel.Children.Add(MakeDivider(pal, 14, _compact ? 3 : 5));
                    }
                    _itemsPanel.Children.Add(BuildTelemetryChip(reading, pal, _compact));
                }
                else
                {
                    if (i > 0)
                    {
                        _itemsPanel.Children.Add(MakeDivider(pal, 14, _compact ? 2.5 : 4));
                    }
                    _itemsPanel.Children.Add(BuildStudioChip(reading, pal, _compact));
                }
            }

            SyncWidth(items.Length);
        }

        private void UpdateShellChrome()
        {
            ThemePalette pal = ThemePalette.Get(_theme);
            _shell.CornerRadius = new CornerRadius(pal.StripRadius);
            _shell.Padding = _theme == UiTheme.Obsidian
                ? new Thickness(_compact ? 3 : 4, 2, _compact ? 3 : 4, 2)
                : new Thickness(_compact ? 6 : 8, 2, _compact ? 6 : 8, 2);

            if (_hovered)
            {
                _shell.Background = _theme == UiTheme.Studio
                    ? ThemePalette.Solid("#FCFFFFFF")
                    : (_theme == UiTheme.Telemetry ? ThemePalette.Solid("#FA1E2025") : ThemePalette.Solid("#F2242B38"));
                _shell.BorderBrush = _theme == UiTheme.Studio
                    ? ThemePalette.Solid("#340F172A")
                    : (_theme == UiTheme.Telemetry ? pal.AccentPrimary : ThemePalette.Solid("#44FFFFFF"));
            }
            else
            {
                _shell.Background = pal.StripBackground;
                _shell.BorderBrush = _dockedInline ? pal.StripBorder : pal.WindowBorder;
            }
        }

        private static UIElement BuildObsidianChip(BatteryReading reading, ThemePalette pal, bool hasLeftMargin, bool compact)
        {
            var inner = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (compact)
            {
                FrameworkElement icon = VectorVisuals.CreateDeviceIcon(reading.Kind, 12, reading.IsOfflineCached ? pal.TextMuted : pal.TextSecondary);
                icon.Margin = new Thickness(0, 0, 3.5, 0);
                inner.Children.Add(icon);
            }
            else
            {
                FrameworkElement icon = VectorVisuals.CreateDeviceIcon(reading.Kind, 10, reading.IsOfflineCached ? pal.TextMuted : pal.TextSecondary);
                FrameworkElement ring = VectorVisuals.CreateBatteryRing(
                    reading.IsOfflineCached ? null : reading.Percent,
                    reading.IsCharging,
                    20,
                    2.2,
                    pal,
                    icon);
                ring.Margin = new Thickness(0, 0, 5, 0);
                inner.Children.Add(ring);
            }

            string text = reading.Percent.HasValue
                ? $"{reading.Percent.Value}%{(reading.IsCharging ? "⚡" : "")}"
                : "—";

            inner.Children.Add(new TextBlock
            {
                Text = text,
                FontFamily = pal.UiFont,
                FontSize = compact ? 11 : 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = reading.IsOfflineCached ? pal.TextMuted : pal.GetBatteryBrush(reading.Percent, reading.IsCharging),
                VerticalAlignment = VerticalAlignment.Center
            });

            return new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = pal.StripChipBackground,
                Padding = new Thickness(compact ? 4.5 : 6, 1, compact ? 5 : 7, 1),
                Height = 22,
                Margin = new Thickness(hasLeftMargin ? (compact ? 2.5 : 4) : 0, 0, 0, 0),
                Opacity = reading.IsOfflineCached ? 0.56 : 1.0,
                Child = inner
            };
        }

        private static UIElement BuildTelemetryChip(BatteryReading reading, ThemePalette pal, bool compact)
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = reading.IsOfflineCached ? 0.52 : 1.0
            };

            if (!compact)
            {
                Color accent = reading.IsOfflineCached ? ThemePalette.Hex("#64748B") : pal.GetBatteryColor(reading.Percent, reading.IsCharging);
                var dotGlow = new DropShadowEffect
                {
                    Color = accent,
                    BlurRadius = 6,
                    ShadowDepth = 0,
                    Opacity = reading.IsOfflineCached ? 0.25 : 0.85
                };
                dotGlow.Freeze();

                panel.Children.Add(new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = reading.IsOfflineCached ? pal.TextMuted : pal.GetBatteryBrush(reading.Percent, reading.IsCharging),
                    Effect = dotGlow,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0)
                });
            }

            FrameworkElement icon = VectorVisuals.CreateDeviceIcon(reading.Kind, compact ? 11.5 : 13, pal.TextMuted);
            icon.Margin = new Thickness(0, 0, compact ? 3.5 : 5, 0);
            panel.Children.Add(icon);

            string pct = reading.Percent.HasValue
                ? $"{reading.Percent.Value:00}%{(reading.IsCharging ? "⚡" : "")}"
                : "--%";

            panel.Children.Add(new TextBlock
            {
                Text = pct,
                FontFamily = pal.MonoFont,
                FontSize = compact ? 10.8 : 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = reading.IsOfflineCached ? pal.TextMuted : pal.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            return panel;
        }

        private static UIElement BuildStudioChip(BatteryReading reading, ThemePalette pal, bool compact)
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(compact ? 1 : 2, 0, compact ? 1 : 2, 0),
                Opacity = reading.IsOfflineCached ? 0.52 : 1.0
            };

            FrameworkElement icon = VectorVisuals.CreateDeviceIcon(reading.Kind, compact ? 11.5 : 13, reading.IsOfflineCached ? pal.TextMuted : pal.TextSecondary);
            icon.Margin = new Thickness(0, 0, compact ? 3.5 : 5, 0);
            panel.Children.Add(icon);

            string pct = reading.Percent.HasValue
                ? $"{reading.Percent.Value}%{(reading.IsCharging ? "⚡" : "")}"
                : "—";

            panel.Children.Add(new TextBlock
            {
                Text = pct,
                FontFamily = pal.UiFont,
                FontSize = compact ? 11 : 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = reading.IsOfflineCached ? pal.TextMuted : pal.GetBatteryBrush(reading.Percent, reading.IsCharging),
                VerticalAlignment = VerticalAlignment.Center
            });

            return panel;
        }

        private static Border MakeDivider(ThemePalette pal, double height, double marginX)
        {
            return new Border
            {
                Width = 1,
                Height = height,
                Background = pal.DividerBrush,
                Margin = new Thickness(marginX, 0, marginX, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
        }
    }
}
