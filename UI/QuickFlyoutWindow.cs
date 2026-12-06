using System;
using System.Linq;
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
        private readonly Func<BatteryReading, double?> _remainingHoursProvider;
        private readonly Action _onRefresh;
        private readonly Action _onOpenControlCenter;

        private readonly Border _cardShell;
        private readonly StackPanel _rootStack;

        private UiTheme _theme = UiTheme.Obsidian;
        private bool _refreshing;
        private DateTime? _lastRefresh;
        private int _intervalSeconds = AppPreferences.DefaultRefreshIntervalSeconds;

        public event EventHandler? BoundsNeedReanchor;
        public event EventHandler? PointerEntered;
        public event EventHandler? PointerLeft;

        public IntPtr Handle => new WindowInteropHelper(this).Handle;

        public QuickFlyoutWindow(
            bool demoMode,
            Func<BatteryReading[]> readingsProvider,
            Func<BatteryReading, double?> remainingHoursProvider,
            Action onRefresh,
            Action onOpenControlCenter)
        {
            _demoMode = demoMode;
            _readingsProvider = readingsProvider;
            _remainingHoursProvider = remainingHoursProvider;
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

            MouseEnter += (_, _) => PointerEntered?.Invoke(this, EventArgs.Empty);
            MouseLeave += (_, _) => PointerLeft?.Invoke(this, EventArgs.Empty);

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

        public void UpdateState(bool refreshing, DateTime? lastRefresh, int intervalSeconds)
        {
            _refreshing = refreshing;
            _lastRefresh = lastRefresh;
            _intervalSeconds = AppPreferences.ClampRefreshIntervalSeconds(intervalSeconds);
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
            int onlineCount = items.Count(i => !i.IsOfflineCached);

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(rightBtns, Dock.Right);

            Button ctrlBtn = VectorVisuals.CreatePillButton(Localizer.T("app.control_center"), pal, false, _onOpenControlCenter, 11.5, new Thickness(10, 4, 10, 4));
            ctrlBtn.Margin = new Thickness(0, 0, 6, 0);
            rightBtns.Children.Add(ctrlBtn);

            Button refBtn = VectorVisuals.CreatePillButton(_refreshing ? "…" : "↻", pal, false, _onRefresh, 12.5, new Thickness(8, 3, 8, 4));
            refBtn.IsEnabled = !_refreshing;
            refBtn.ToolTip = Localizer.T("app.refresh_tooltip");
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
                Text = _demoMode ? $"{Localizer.T("flyout.studio_title")} · {Localizer.T("app.demo")}" : Localizer.T("flyout.studio_title"),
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
                    Text = Localizer.Tf("app.online_count_fmt", onlineCount),
                    FontFamily = pal.UiFont,
                    FontSize = 11,
                    Foreground = pal.TextSecondary
                }
            });
            header.Children.Add(leftTitle);
            _rootStack.Children.Add(header);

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
                Text = Localizer.Tf("nav.protocols_fmt", ProtocolRegistry.All.Length),
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted
            });
            _rootStack.Children.Add(footer);
        }

        private UIElement BuildObsidianDeviceRow(BatteryReading r, ThemePalette pal, bool hasBottomMargin)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            FrameworkElement icon = VectorVisuals.CreateDeviceIcon(r.Kind, 17, r.IsOfflineCached ? pal.TextMuted : pal.IconStroke);
            FrameworkElement ring = VectorVisuals.CreateBatteryRing(r.IsOfflineCached ? null : r.Percent, r.IsCharging, 44, 3.6, pal, icon);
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
                Foreground = r.IsOfflineCached ? pal.TextMuted : pal.GetBatteryBrush(r.Percent, r.IsCharging),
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

            double? estHours = _remainingHoursProvider(r);
            string sub = $"{r.Brand} · {r.LinkText}";
            if (estHours.HasValue)
            {
                sub += " · " + Localizer.Tf("dev.est_remaining_fmt", Localizer.FormatDurationHours(estHours.Value));
            }

            bottomLine.Children.Add(new TextBlock
            {
                Text = sub,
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
                Opacity = r.IsOfflineCached ? 0.65 : 1.0,
                Child = grid
            };
        }

        private void BuildTelemetryFlyout(ThemePalette pal, BatteryReading[] items)
        {
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(rightBtns, Dock.Right);

            Button consoleBtn = VectorVisuals.CreatePillButton(Localizer.T("app.control_center"), pal, false, _onOpenControlCenter, 10.5, new Thickness(9, 4, 9, 4), useMono: true);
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
                Text = _demoMode ? $"VOLTDOCK // {Localizer.T("app.demo")}" : Localizer.T("flyout.telemetry_title"),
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
                Text = FormatRefreshText(),
                FontFamily = pal.MonoFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted
            };
            DockPanel.SetDock(rightMeta, Dock.Right);
            footer.Children.Add(rightMeta);
            footer.Children.Add(new TextBlock
            {
                Text = $"ENGINES: {ProtocolRegistry.All.Length}",
                FontFamily = pal.MonoFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted
            });
            _rootStack.Children.Add(footer);
        }

        private UIElement BuildTelemetryCard(BatteryReading r, ThemePalette pal, bool hasBottomMargin)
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

            Brush metricBrush = r.IsOfflineCached ? pal.TextMuted : pal.GetBatteryBrush(r.Percent, r.IsCharging);
            var pctRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            pctRow.Children.Add(new TextBlock
            {
                Text = r.Percent.HasValue ? r.Percent.Value.ToString("00") : "--",
                FontFamily = pal.MonoFont,
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = metricBrush,
                LineHeight = 20
            });
            pctRow.Children.Add(new TextBlock
            {
                Text = "%",
                FontFamily = pal.MonoFont,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = metricBrush,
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
                Child = VectorVisuals.CreateDeviceIcon(r.Kind, 15, r.IsOfflineCached ? pal.TextMuted : pal.IconStroke)
            };
            Grid.SetColumn(iconBox, 0);
            leftInfo.Children.Add(iconBox);

            double? estHours = _remainingHoursProvider(r);
            string sub = $"{r.Brand.ToUpperInvariant()} · {r.LinkText}";
            if (estHours.HasValue)
            {
                sub += " · " + Localizer.Tf("dev.est_remaining_fmt", Localizer.FormatDurationHours(estHours.Value));
            }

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
                Text = sub,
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
            stack.Children.Add(VectorVisuals.CreateLedBar(r.IsOfflineCached ? 0 : r.Percent, r.IsCharging, 14, 8, pal));

            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 11),
                Margin = new Thickness(0, 0, 0, hasBottomMargin ? 9 : 0),
                Opacity = r.IsOfflineCached ? 0.62 : 1.0,
                Child = stack
            };
        }

        private void BuildStudioFlyout(ThemePalette pal, BatteryReading[] items)
        {
            int onlineCount = items.Count(i => !i.IsOfflineCached);

            var header = new DockPanel { Margin = new Thickness(2, 0, 2, 13) };

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rightBtns, Dock.Right);

            Button refBtn = VectorVisuals.CreatePillButton(_refreshing ? "…" : "↻", pal, false, _onRefresh, 12, new Thickness(8, 4, 8, 5), cornerRadius: 14);
            refBtn.IsEnabled = !_refreshing;
            refBtn.Margin = new Thickness(0, 0, 6, 0);
            rightBtns.Children.Add(refBtn);

            Button ctrlBtn = VectorVisuals.CreatePillButton(Localizer.T("app.control_center"), pal, true, _onOpenControlCenter, 11.5, new Thickness(12, 5, 12, 5), cornerRadius: 14);
            rightBtns.Children.Add(ctrlBtn);
            header.Children.Add(rightBtns);

            var titles = new StackPanel();
            titles.Children.Add(new TextBlock
            {
                Text = _demoMode ? $"{Localizer.T("flyout.studio_title")} · {Localizer.T("app.demo")}" : Localizer.T("flyout.studio_title"),
                FontFamily = pal.UiFont,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary
            });
            titles.Children.Add(new TextBlock
            {
                Text = Localizer.Tf("app.online_count_fmt", onlineCount),
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextMuted,
                Margin = new Thickness(0, 1, 0, 0)
            });
            header.Children.Add(titles);
            _rootStack.Children.Add(header);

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

                    FrameworkElement icon = VectorVisuals.CreateDeviceIcon(r.Kind, 20, r.IsOfflineCached ? pal.TextMuted : pal.IconStroke);
                    FrameworkElement ring = VectorVisuals.CreateBatteryRing(r.IsOfflineCached ? null : r.Percent, r.IsCharging, 64, 5.4, pal, icon);
                    ring.HorizontalAlignment = HorizontalAlignment.Center;
                    tileStack.Children.Add(ring);

                    tileStack.Children.Add(new TextBlock
                    {
                        Text = r.Percent.HasValue ? $"{r.Percent.Value}%{(r.IsCharging ? " ⚡" : "")}" : "—",
                        FontFamily = pal.UiFont,
                        FontSize = 17.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = r.IsOfflineCached ? pal.TextMuted : pal.GetBatteryBrush(r.Percent, r.IsCharging),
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

                    string subLine = r.IsOfflineCached
                        ? r.StatusText
                        : (_remainingHoursProvider(r) is double hrs
                            ? Localizer.Tf("dev.est_remaining_fmt", Localizer.FormatDurationHours(hrs))
                            : r.LinkText);

                    tileStack.Children.Add(new TextBlock
                    {
                        Text = subLine,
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
                        Opacity = r.IsOfflineCached ? 0.64 : 1.0,
                        Effect = tileShadow,
                        Child = tileStack
                    };
                    grid.Children.Add(tile);
                }

                grid.Margin = new Thickness(-4, 0, -4, 0);
                _rootStack.Children.Add(grid);
            }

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
                Text = Localizer.Tf("nav.protocols_fmt", ProtocolRegistry.All.Length),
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
                Text = Localizer.T("flyout.empty_title"),
                FontFamily = pal.UiFont,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = Localizer.T("flyout.empty_hint"),
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 6, 0, 12)
            });

            Button scanBtn = VectorVisuals.CreatePillButton(Localizer.T("app.refresh_now"), pal, true, _onRefresh, 11.5, new Thickness(14, 5, 14, 5));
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
            if (r.IsOfflineCached)
            {
                return telemetryTag
                    ? ("SLEEP", pal.TextMuted)
                    : (r.StatusText, pal.TextMuted);
            }
            if (r.IsCharging)
            {
                return telemetryTag
                    ? ("CHRG", new SolidColorBrush(pal.ChargingColor))
                    : ("⚡ " + Localizer.T("dev.charging"), new SolidColorBrush(pal.ChargingColor));
            }
            if (r.Percent.HasValue && r.Percent.Value <= ThemePalette.LowBatteryThreshold)
            {
                return telemetryTag
                    ? ("LOW!", new SolidColorBrush(pal.LowColor))
                    : (Localizer.T("alert.low_title"), new SolidColorBrush(pal.LowColor));
            }
            return telemetryTag
                ? ("OK", pal.TextMuted)
                : (string.Empty, pal.TextMuted);
        }

        private string FormatRefreshText()
        {
            if (_refreshing)
            {
                return Localizer.T("app.refreshing");
            }
            string time = _lastRefresh.HasValue ? _lastRefresh.Value.ToString("HH:mm") : Localizer.T("time.just_now");
            return Localizer.Tf("flyout.summary_hint_fmt", Localizer.FormatIntervalSeconds(_intervalSeconds), time);
        }
    }
}
