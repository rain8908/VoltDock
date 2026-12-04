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
using VoltDock.Services;

namespace VoltDock.UI
{
    public sealed class QuickFlyoutWindow : Window
    {
        public const double ShadowGutter = 14.0;

        private readonly bool _demoMode;
        private readonly Func<BatteryReading[]> _readingsProvider;
        private readonly Action _onRefresh;
        private readonly Action _onOpenControlCenter;

        private readonly Border _cardShell;
        private readonly StackPanel _rootStack;

        private UiTheme _theme = UiTheme.Obsidian;
        private bool _refreshing;
        private DateTime? _lastRefresh;
        private int _intervalMinutes = 5;

        public event EventHandler? BoundsNeedReanchor;

        public IntPtr Handle => new WindowInteropHelper(this).Handle;

        public QuickFlyoutWindow(
            bool demoMode,
            Func<BatteryReading[]> readingsProvider,
            Action onRefresh,
            Action onOpenControlCenter)
        {
            _demoMode = demoMode;
            _readingsProvider = readingsProvider;
            _onRefresh = onRefresh;
            _onOpenControlCenter = onOpenControlCenter;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 640;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _rootStack = new StackPanel { Orientation = Orientation.Vertical };

            _cardShell = new Border
            {
                Margin = new Thickness(ShadowGutter),
                BorderThickness = new Thickness(1),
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
                else if (e.Key == Key.F5)
                {
                    _onRefresh();
                }
            };

            SizeChanged += (_, _) =>
            {
                if (IsVisible)
                {
                    BoundsNeedReanchor?.Invoke(this, EventArgs.Empty);
                }
            };

            ApplyTheme(_theme);
        }

        public void ApplyTheme(UiTheme theme)
        {
            _theme = theme;
            RebuildVisuals();
        }

        public void UpdateState(bool refreshing, DateTime? lastRefresh, int intervalMinutes)
        {
            _refreshing = refreshing;
            _lastRefresh = lastRefresh;
            _intervalMinutes = intervalMinutes;
            RebuildVisuals();
        }

        public void RebuildVisuals()
        {
            ThemePalette pal = ThemePalette.Get(_theme);
            BatteryReading[] items = _readingsProvider();

            double cardWidth = _theme switch
            {
                UiTheme.Telemetry => 396,
                UiTheme.Studio => 388,
                _ => 374
            };
            Width = cardWidth + ShadowGutter * 2;

            _cardShell.CornerRadius = new CornerRadius(pal.WindowRadius);
            _cardShell.Background = pal.WindowBackground;
            _cardShell.BorderBrush = pal.WindowBorder;
            _cardShell.Effect = pal.CreateWindowShadow();
            _cardShell.Padding = new Thickness(16);

            _rootStack.Children.Clear();

            if (_theme == UiTheme.Telemetry)
            {
                BuildTelemetryFlyout(pal, items);
            }
            else if (_theme == UiTheme.Studio)
            {
                BuildStudioFlyout(pal, items);
            }
            else
            {
                BuildObsidianFlyout(pal, items);
            }

            if (IsVisible)
            {
                UpdateLayout();
                BoundsNeedReanchor?.Invoke(this, EventArgs.Empty);
            }
        }

        private void BuildObsidianFlyout(ThemePalette pal, BatteryReading[] items)
        {
            // Header
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(rightBtns, Dock.Right);

            Button ctrlBtn = VectorVisuals.CreatePillButton("控制中心", pal, false, _onOpenControlCenter, 11.5, new Thickness(10, 4, 10, 4));
            ctrlBtn.Margin = new Thickness(0, 0, 6, 0);
            rightBtns.Children.Add(ctrlBtn);

            Button refBtn = VectorVisuals.CreatePillButton(_refreshing ? "…" : "↻", pal, false, _onRefresh, 12.5, new Thickness(8, 3, 8, 4));
            refBtn.IsEnabled = !_refreshing;
            refBtn.ToolTip = "立即刷新 (F5)";
            rightBtns.Children.Add(refBtn);
            header.Children.Add(rightBtns);

            var leftTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var dotGlow = new DropShadowEffect { Color = pal.NormalColor, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.8 };
            dotGlow.Freeze();
            leftTitle.Children.Add(new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = new SolidColorBrush(pal.NormalColor),
                Effect = dotGlow,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            leftTitle.Children.Add(new TextBlock
            {
                Text = _demoMode ? "外设电量 · 演示" : "外设电量",
                FontFamily = pal.UiFont,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });
            leftTitle.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = pal.ButtonBackground,
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = $"{items.Length} 台在线",
                    FontFamily = pal.UiFont,
                    FontSize = 11,
                    Foreground = pal.TextSecondary
                }
            });
            header.Children.Add(leftTitle);
            _rootStack.Children.Add(header);

            // Body
            if (items.Length == 0)
            {
                _rootStack.Children.Add(BuildEmptyState(pal));
            }
            else
            {
                var list = new StackPanel { Orientation = Orientation.Vertical };
                for (int i = 0; i < items.Length; i++)
                {
                    list.Children.Add(BuildObsidianDeviceRow(items[i], pal, i < items.Length - 1));
                }
                _rootStack.Children.Add(list);
            }

            // Footer
            _rootStack.Children.Add(new Border
            {
                Height = 1,
                Background = pal.DividerBrush,
                Margin = new Thickness(0, 12, 0, 9)
            });

            var footer = new DockPanel();
            var rightMeta = new TextBlock
            {
                Text = FormatRefreshText(),
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted
            };
            DockPanel.SetDock(rightMeta, Dock.Right);
            footer.Children.Add(rightMeta);
            footer.Children.Add(new TextBlock
            {
                Text = $"已内置 {ProtocolRegistry.All.Length} 套无线协议",
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted
            });
            _rootStack.Children.Add(footer);
        }

        private static UIElement BuildObsidianDeviceRow(BatteryReading r, ThemePalette pal, bool hasBottomMargin)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            FrameworkElement icon = VectorVisuals.CreateDeviceIcon(r.Kind, 17, pal.IconStroke);
            FrameworkElement ring = VectorVisuals.CreateBatteryRing(r.Percent, r.IsCharging, 44, 3.6, pal, icon);
            ring.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(ring, 0);
            grid.Children.Add(ring);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var topLine = new DockPanel();
            var pctBlock = new TextBlock
            {
                Text = r.DisplayPercent,
                FontFamily = pal.UiFont,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = pal.GetBatteryBrush(r.Percent, r.IsCharging),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(pctBlock, Dock.Right);
            topLine.Children.Add(pctBlock);
            topLine.Children.Add(new TextBlock
            {
                Text = r.Name,
                FontFamily = pal.UiFont,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });
            info.Children.Add(topLine);

            var bottomLine = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
            (string statusLabel, Brush statusBrush) = DescribeStatus(r, pal, telemetryTag: false);
            var statusBlock = new TextBlock
            {
                Text = statusLabel,
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = statusBrush,
                Margin = new Thickness(8, 0, 0, 0)
            };
            DockPanel.SetDock(statusBlock, Dock.Right);
            bottomLine.Children.Add(statusBlock);
            bottomLine.Children.Add(new TextBlock
            {
                Text = $"{r.Brand} · {r.LinkText}",
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            info.Children.Add(bottomLine);

            Grid.SetColumn(info, 1);
            grid.Children.Add(info);

            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, hasBottomMargin ? 8 : 0),
                Child = grid
            };
        }

        private void BuildTelemetryFlyout(ThemePalette pal, BatteryReading[] items)
        {
            // Industrial Header
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(rightBtns, Dock.Right);

            Button consoleBtn = VectorVisuals.CreatePillButton("CONSOLE", pal, false, _onOpenControlCenter, 10.5, new Thickness(9, 4, 9, 4), useMono: true);
            consoleBtn.Margin = new Thickness(0, 0, 6, 0);
            rightBtns.Children.Add(consoleBtn);

            Button refBtn = VectorVisuals.CreatePillButton(_refreshing ? ".." : "↻", pal, false, _onRefresh, 11.5, new Thickness(8, 3, 8, 3), useMono: true);
            refBtn.IsEnabled = !_refreshing;
            rightBtns.Children.Add(refBtn);
            header.Children.Add(rightBtns);

            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = pal.AccentPrimary,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 8, 0),
                Child = new TextBlock
                {
                    Text = "VD",
                    FontFamily = pal.MonoFont,
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Foreground = pal.AccentPrimaryText
                }
            });
            brand.Children.Add(new TextBlock
            {
                Text = _demoMode ? "VOLTDOCK // DEMO" : "VOLTDOCK // TELEMETRY",
                FontFamily = pal.MonoFont,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Children.Add(brand);
            _rootStack.Children.Add(header);

            _rootStack.Children.Add(new Border
            {
                Height = 1,
                Background = pal.DividerBrush,
                Margin = new Thickness(0, 0, 0, 12)
            });

            if (items.Length == 0)
            {
                _rootStack.Children.Add(BuildEmptyState(pal));
            }
            else
            {
                for (int i = 0; i < items.Length; i++)
                {
                    _rootStack.Children.Add(BuildTelemetryCard(items[i], pal, i < items.Length - 1));
                }
            }

            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var rightMeta = new TextBlock
            {
                Text = _refreshing ? "SCANNING..." : $"POLL: {_intervalMinutes}M · {(_lastRefresh.HasValue ? _lastRefresh.Value.ToString("HH:mm") : "SYNCED")}",
                FontFamily = pal.MonoFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted
            };
            DockPanel.SetDock(rightMeta, Dock.Right);
            footer.Children.Add(rightMeta);
            footer.Children.Add(new TextBlock
            {
                Text = $"ENGINES: {ProtocolRegistry.All.Length} ACTIVE",
                FontFamily = pal.MonoFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted
            });
            _rootStack.Children.Add(footer);
        }

        private static UIElement BuildTelemetryCard(BatteryReading r, ThemePalette pal, bool hasBottomMargin)
        {
            var stack = new StackPanel { Orientation = Orientation.Vertical };

            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };

            var rightMetric = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(10, 0, 0, 0)
            };
            DockPanel.SetDock(rightMetric, Dock.Right);

            var pctRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            pctRow.Children.Add(new TextBlock
            {
                Text = r.Percent.HasValue ? r.Percent.Value.ToString("00") : "--",
                FontFamily = pal.MonoFont,
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = pal.GetBatteryBrush(r.Percent, r.IsCharging),
                LineHeight = 20
            });
            pctRow.Children.Add(new TextBlock
            {
                Text = "%",
                FontFamily = pal.MonoFont,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.GetBatteryBrush(r.Percent, r.IsCharging),
                Opacity = 0.8,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(2, 0, 0, 2)
            });
            rightMetric.Children.Add(pctRow);

            (string tagText, Brush tagBrush) = DescribeStatus(r, pal, telemetryTag: true);
            rightMetric.Children.Add(new TextBlock
            {
                Text = tagText,
                FontFamily = pal.MonoFont,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = tagBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 2, 0, 0)
            });
            top.Children.Add(rightMetric);

            var leftInfo = new Grid();
            leftInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            leftInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconBox = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(6),
                Background = pal.IconBadgeBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0),
                Child = VectorVisuals.CreateDeviceIcon(r.Kind, 15, pal.IconStroke)
            };
            Grid.SetColumn(iconBox, 0);
            leftInfo.Children.Add(iconBox);

            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock
            {
                Text = r.Name,
                FontFamily = pal.UiFont,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            titles.Children.Add(new TextBlock
            {
                Text = $"{r.Brand.ToUpperInvariant()} · {r.LinkText}",
                FontFamily = pal.MonoFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(titles, 1);
            leftInfo.Children.Add(titles);
            top.Children.Add(leftInfo);

            stack.Children.Add(top);
            stack.Children.Add(VectorVisuals.CreateLedBar(r.Percent, r.IsCharging, 14, 8, pal));

            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 11),
                Margin = new Thickness(0, 0, 0, hasBottomMargin ? 9 : 0),
                Child = stack
            };
        }

        private void BuildStudioFlyout(ThemePalette pal, BatteryReading[] items)
        {
            // Clean Studio Header
            var header = new DockPanel { Margin = new Thickness(2, 0, 2, 13) };

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rightBtns, Dock.Right);

            Button refBtn = VectorVisuals.CreatePillButton(_refreshing ? "…" : "↻", pal, false, _onRefresh, 12, new Thickness(8, 4, 8, 5), cornerRadius: 14);
            refBtn.IsEnabled = !_refreshing;
            refBtn.Margin = new Thickness(0, 0, 6, 0);
            rightBtns.Children.Add(refBtn);

            Button ctrlBtn = VectorVisuals.CreatePillButton("控制中心", pal, true, _onOpenControlCenter, 11.5, new Thickness(12, 5, 12, 5), cornerRadius: 14);
            rightBtns.Children.Add(ctrlBtn);
            header.Children.Add(rightBtns);

            var titles = new StackPanel();
            titles.Children.Add(new TextBlock
            {
                Text = _demoMode ? "电池电量 · 演示" : "电池电量",
                FontFamily = pal.UiFont,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary
            });
            titles.Children.Add(new TextBlock
            {
                Text = $"已连接 {items.Length} 台设备",
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextMuted,
                Margin = new Thickness(0, 1, 0, 0)
            });
            header.Children.Add(titles);
            _rootStack.Children.Add(header);

            // 2x2 Apple-style Circular Widget Grid
            if (items.Length == 0)
            {
                _rootStack.Children.Add(BuildEmptyState(pal));
            }
            else
            {
                var grid = new UniformGrid
                {
                    Columns = items.Length == 1 ? 1 : 2
                };

                for (int i = 0; i < items.Length; i++)
                {
                    BatteryReading r = items[i];
                    var tileStack = new StackPanel
                    {
                        Orientation = Orientation.Vertical,
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };

                    FrameworkElement icon = VectorVisuals.CreateDeviceIcon(r.Kind, 20, pal.IconStroke);
                    FrameworkElement ring = VectorVisuals.CreateBatteryRing(r.Percent, r.IsCharging, 64, 5.4, pal, icon);
                    ring.HorizontalAlignment = HorizontalAlignment.Center;
                    tileStack.Children.Add(ring);

                    tileStack.Children.Add(new TextBlock
                    {
                        Text = r.Percent.HasValue ? $"{r.Percent.Value}%{(r.IsCharging ? " ⚡" : "")}" : "—",
                        FontFamily = pal.UiFont,
                        FontSize = 17.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = pal.GetBatteryBrush(r.Percent, r.IsCharging),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 8, 0, 0)
                    });

                    tileStack.Children.Add(new TextBlock
                    {
                        Text = r.Name,
                        FontFamily = pal.UiFont,
                        FontSize = 12,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = pal.TextPrimary,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 2, 0, 0)
                    });

                    tileStack.Children.Add(new TextBlock
                    {
                        Text = r.LinkText,
                        FontFamily = pal.UiFont,
                        FontSize = 11,
                        Foreground = pal.TextMuted,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 1, 0, 0)
                    });

                    var tileShadow = new DropShadowEffect
                    {
                        Color = ThemePalette.Hex("#0F172A"),
                        BlurRadius = 10,
                        ShadowDepth = 2,
                        Direction = 270,
                        Opacity = 0.06
                    };
                    tileShadow.Freeze();

                    var tile = new Border
                    {
                        CornerRadius = new CornerRadius(pal.CardRadius),
                        Background = pal.CardBackground,
                        BorderBrush = pal.CardBorder,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(12, 13, 12, 12),
                        Margin = new Thickness(4),
                        Effect = tileShadow,
                        Child = tileStack
                    };
                    grid.Children.Add(tile);
                }

                grid.Margin = new Thickness(-4, 0, -4, 0);
                _rootStack.Children.Add(grid);
            }

            // Footer
            var footer = new DockPanel { Margin = new Thickness(2, 11, 2, 0) };
            var rightMeta = new TextBlock
            {
                Text = FormatRefreshText(),
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted
            };
            DockPanel.SetDock(rightMeta, Dock.Right);
            footer.Children.Add(rightMeta);
            footer.Children.Add(new TextBlock
            {
                Text = $"{ProtocolRegistry.All.Length} 类协议就绪",
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted
            });
            _rootStack.Children.Add(footer);
        }

        private UIElement BuildEmptyState(ThemePalette pal)
        {
            var stack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(8, 16, 8, 16)
            };

            stack.Children.Add(new TextBlock
            {
                Text = "暂未检测到无线外设",
                FontFamily = pal.UiFont,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = "确认 2.4G 接收器已连接、外设已唤醒，或在控制中心开启本机电池",
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 6, 0, 12)
            });

            Button scanBtn = VectorVisuals.CreatePillButton("立即扫描", pal, true, _onRefresh, 11.5, new Thickness(14, 5, 14, 5));
            scanBtn.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(scanBtn);

            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 8, 14, 8),
                Child = stack
            };
        }

        private static (string Text, Brush Color) DescribeStatus(BatteryReading r, ThemePalette pal, bool telemetryTag)
        {
            if (r.IsCharging)
            {
                return telemetryTag
                    ? ("CHRG", new SolidColorBrush(pal.ChargingColor))
                    : ("⚡ 充电中", new SolidColorBrush(pal.ChargingColor));
            }
            if (r.Percent.HasValue && r.Percent.Value <= ThemePalette.LowBatteryThreshold)
            {
                return telemetryTag
                    ? ("LOW!", new SolidColorBrush(pal.LowColor))
                    : ("低电量", new SolidColorBrush(pal.LowColor));
            }
            return telemetryTag
                ? ("OK", pal.TextMuted)
                : ("正常", pal.TextMuted);
        }

        private string FormatRefreshText()
        {
            if (_refreshing)
            {
                return "正在刷新外设...";
            }
            string time = _lastRefresh.HasValue ? _lastRefresh.Value.ToString("HH:mm") : "刚刚";
            return $"每 {_intervalMinutes} 分钟 · {time}";
        }
    }
}
