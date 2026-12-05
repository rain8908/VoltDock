using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using VoltDock.Models;
using VoltDock.Services;

namespace VoltDock.UI
{
    public sealed class ControlCenterWindow : Window
    {
        public const double ShadowGutter = 14.0;
        private const double CardWidth = 812.0;
        private const double CardHeight = 598.0;

        private enum NavTab
        {
            Devices,
            Protocols,
            Settings
        }

        private readonly bool _demoMode;
        private readonly AppPreferences _prefs;
        private readonly Func<BatteryReading[]> _readingsProvider;
        private readonly Action _onRefresh;
        private readonly Action _onExportDiagnostics;
        private readonly Action _onSwitchToFlyout;
        private readonly Action<UiTheme> _onSelectTheme;
        private readonly Action<int, int, DockMode, int, bool, bool> _onApplyDisplay;
        private readonly Action<string> _onTogglePin;

        private readonly Border _windowCard;
        private readonly Grid _layoutGrid;
        private readonly Border _sidebarHost;
        private readonly Grid _mainHost;

        private NavTab _activeTab = NavTab.Devices;
        private UiTheme _theme;
        private bool _refreshing;
        private DateTime? _lastRefresh;
        private string _dockStatus = "任务栏同排嵌入";
        private bool _userDragged;

        public IntPtr Handle => new WindowInteropHelper(this).Handle;
        public bool WasManuallyMoved => _userDragged;

        public ControlCenterWindow(
            bool demoMode,
            AppPreferences prefs,
            Func<BatteryReading[]> readingsProvider,
            Action onRefresh,
            Action onExportDiagnostics,
            Action onSwitchToFlyout,
            Action<UiTheme> onSelectTheme,
            Action<int, int, DockMode, int, bool, bool> onApplyDisplay,
            Action<string> onTogglePin)
        {
            _demoMode = demoMode;
            _prefs = prefs;
            _theme = prefs.Theme;
            _readingsProvider = readingsProvider;
            _onRefresh = onRefresh;
            _onExportDiagnostics = onExportDiagnostics;
            _onSwitchToFlyout = onSwitchToFlyout;
            _onSelectTheme = onSelectTheme;
            _onApplyDisplay = onApplyDisplay;
            _onTogglePin = onTogglePin;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = CardWidth + ShadowGutter * 2;
            Height = CardHeight + ShadowGutter * 2;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            _layoutGrid = new Grid();
            _layoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(178) });
            _layoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _sidebarHost = new Border
            {
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(14, 16, 14, 14)
            };
            Grid.SetColumn(_sidebarHost, 0);
            _layoutGrid.Children.Add(_sidebarHost);

            _mainHost = new Grid
            {
                Margin = new Thickness(20, 16, 16, 16)
            };
            Grid.SetColumn(_mainHost, 1);
            _layoutGrid.Children.Add(_mainHost);

            _windowCard = new Border
            {
                Margin = new Thickness(ShadowGutter),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Child = _layoutGrid
            };

            Content = _windowCard;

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

            IsVisibleChanged += (_, _) =>
            {
                if (!IsVisible)
                {
                    _userDragged = false;
                }
            };

            RebuildVisuals();
        }

        public void OpenSettingsTab()
        {
            _activeTab = NavTab.Settings;
            RebuildVisuals();
        }

        public void ApplyTheme(UiTheme theme)
        {
            _theme = theme;
            RebuildVisuals();
        }

        public void SetDockStatus(string status)
        {
            if (!string.Equals(_dockStatus, status, StringComparison.Ordinal))
            {
                _dockStatus = status;
                if (IsVisible)
                {
                    RebuildSidebar(ThemePalette.Get(_theme));
                }
            }
        }

        public void SetRefreshState(bool refreshing, DateTime? lastRefresh)
        {
            _refreshing = refreshing;
            _lastRefresh = lastRefresh;
            if (IsVisible)
            {
                RebuildVisuals();
            }
        }

        public void SyncUiState()
        {
            _theme = _prefs.Theme;
            RebuildVisuals();
        }

        public void RebuildVisuals()
        {
            ThemePalette pal = ThemePalette.Get(_theme);

            _windowCard.CornerRadius = new CornerRadius(pal.WindowRadius);
            _windowCard.Background = pal.WindowBackground;
            _windowCard.BorderBrush = pal.WindowBorder;
            _windowCard.Effect = pal.CreateWindowShadow();

            _sidebarHost.Background = pal.SidebarBackground;
            _sidebarHost.BorderBrush = pal.SidebarBorder;
            _sidebarHost.CornerRadius = new CornerRadius(pal.WindowRadius - 1, 0, 0, pal.WindowRadius - 1);

            RebuildSidebar(pal);
            RebuildMainContent(pal);
        }

        private void RebuildSidebar(ThemePalette pal)
        {
            var dock = new DockPanel { LastChildFill = true };

            // Bottom status + switch back to flyout
            var bottom = new StackPanel { Orientation = Orientation.Vertical };
            DockPanel.SetDock(bottom, Dock.Bottom);

            bottom.Children.Add(new Border
            {
                Height = 1,
                Background = pal.DividerBrush,
                Margin = new Thickness(2, 0, 2, 10)
            });

            bottom.Children.Add(new TextBlock
            {
                Text = $"停靠：{_dockStatus}",
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted,
                Margin = new Thickness(4, 0, 4, 4),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            bottom.Children.Add(new TextBlock
            {
                Text = _refreshing
                    ? "状态：正在扫描..."
                    : $"刷新：{(_lastRefresh.HasValue ? _lastRefresh.Value.ToString("HH:mm:ss") : "就绪")}",
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted,
                Margin = new Thickness(4, 0, 4, 10)
            });

            Button flyoutBtn = VectorVisuals.CreatePillButton(
                "切回快捷弹窗",
                pal,
                activeOrPrimary: false,
                onClick: _onSwitchToFlyout,
                fontSize: 11.5,
                padding: new Thickness(10, 6, 10, 6));
            flyoutBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            bottom.Children.Add(flyoutBtn);
            dock.Children.Add(bottom);

            // Top Brand (draggable grip) + Nav Rail
            var top = new StackPanel { Orientation = Orientation.Vertical };

            var brandHeader = new Border
            {
                Background = Brushes.Transparent,
                Padding = new Thickness(4, 2, 4, 16),
                Cursor = Cursors.SizeAll
            };
            brandHeader.MouseLeftButtonDown += OnDragSurfaceMouseDown;

            var brandStack = new StackPanel { Orientation = Orientation.Vertical };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (_theme == UiTheme.Telemetry)
            {
                titleRow.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Background = pal.AccentPrimary,
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(0, 0, 7, 0),
                    Child = new TextBlock
                    {
                        Text = "VD",
                        FontFamily = pal.MonoFont,
                        FontSize = 10.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = pal.AccentPrimaryText
                    }
                });
            }
            else
            {
                titleRow.Children.Add(new Ellipse
                {
                    Width = 9,
                    Height = 9,
                    Fill = new SolidColorBrush(pal.NormalColor),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            titleRow.Children.Add(new TextBlock
            {
                Text = _theme == UiTheme.Telemetry ? "VOLTDOCK" : "VoltDock",
                FontFamily = _theme == UiTheme.Telemetry ? pal.MonoFont : pal.UiFont,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary
            });
            brandStack.Children.Add(titleRow);

            brandStack.Children.Add(new TextBlock
            {
                Text = _demoMode ? "外设电量坞 v2.2.1 · 演示" : "外设电量坞 v2.2.1",
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted,
                Margin = new Thickness(0, 3, 0, 0)
            });
            brandHeader.Child = brandStack;
            top.Children.Add(brandHeader);

            top.Children.Add(CreateNavButton(NavTab.Devices, "⚡  设备总览", pal));
            top.Children.Add(CreateNavButton(NavTab.Protocols, $"🔌  {ProtocolRegistry.All.Length} 套协议", pal));
            top.Children.Add(CreateNavButton(NavTab.Settings, "🎨  外观与设置", pal));

            dock.Children.Add(top);
            _sidebarHost.Child = dock;
        }

        private Button CreateNavButton(NavTab tab, string label, ThemePalette pal)
        {
            bool active = _activeTab == tab;
            Brush bg;
            Brush hoverBg;
            Brush fg;

            if (_theme == UiTheme.Telemetry)
            {
                bg = active ? pal.AccentPrimary : Brushes.Transparent;
                hoverBg = active ? pal.PrimaryButtonHoverBackground : pal.CardBackground;
                fg = active ? pal.AccentPrimaryText : pal.TextMuted;
            }
            else if (_theme == UiTheme.Studio)
            {
                bg = active ? Brushes.White : Brushes.Transparent;
                hoverBg = active ? Brushes.White : ThemePalette.Solid("#120F172A");
                fg = active ? pal.TextPrimary : pal.TextMuted;
            }
            else
            {
                bg = active ? pal.AccentSoftBackground : Brushes.Transparent;
                hoverBg = active ? pal.AccentSoftBackground : pal.CardBackground;
                fg = active ? pal.AccentSoftText : pal.TextMuted;
            }

            Button btn = VectorVisuals.CreatePillButton(
                label,
                pal,
                activeOrPrimary: active,
                onClick: () =>
                {
                    if (_activeTab != tab)
                    {
                        _activeTab = tab;
                        RebuildVisuals();
                    }
                },
                fontSize: 12.5,
                padding: new Thickness(11, 8, 11, 8),
                customBg: bg,
                customHoverBg: hoverBg,
                customFg: fg,
                customBorder: (active && _theme == UiTheme.Studio) ? pal.CardBorder : Brushes.Transparent);

            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.HorizontalContentAlignment = HorizontalAlignment.Left;
            btn.Margin = new Thickness(0, 0, 0, 5);
            return btn;
        }

        private void RebuildMainContent(ThemePalette pal)
        {
            _mainHost.Children.Clear();
            _mainHost.RowDefinitions.Clear();
            _mainHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _mainHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            UIElement header = BuildTopBar(pal);
            Grid.SetRow(header, 0);
            _mainHost.Children.Add(header);

            UIElement bodyContent = _activeTab switch
            {
                NavTab.Protocols => BuildProtocolsTab(pal),
                NavTab.Settings => BuildSettingsTab(pal),
                _ => BuildDevicesTab(pal)
            };

            ScrollViewer scroller = VectorVisuals.CreateThinScrollViewer(bodyContent, pal);
            scroller.Margin = new Thickness(0, 12, 0, 0);
            Grid.SetRow(scroller, 1);
            _mainHost.Children.Add(scroller);
        }

        private UIElement BuildTopBar(ThemePalette pal)
        {
            var bar = new DockPanel { LastChildFill = true };

            var rightControls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Top
            };
            DockPanel.SetDock(rightControls, Dock.Right);

            if (_activeTab == NavTab.Devices)
            {
                Button diagBtn = VectorVisuals.CreatePillButton("导出诊断", pal, false, _onExportDiagnostics, 11.5, new Thickness(10, 5, 10, 5));
                diagBtn.Margin = new Thickness(0, 0, 6, 0);
                rightControls.Children.Add(diagBtn);

                Button scanBtn = VectorVisuals.CreatePillButton(_refreshing ? "扫描中..." : "↻ 立即扫描", pal, true, _onRefresh, 11.5, new Thickness(11, 5, 11, 5));
                scanBtn.IsEnabled = !_refreshing;
                scanBtn.Margin = new Thickness(0, 0, 8, 0);
                rightControls.Children.Add(scanBtn);
            }
            else if (_activeTab == NavTab.Settings)
            {
                Button diagBtn = VectorVisuals.CreatePillButton("导出诊断报告", pal, false, _onExportDiagnostics, 11.5, new Thickness(10, 5, 10, 5));
                diagBtn.Margin = new Thickness(0, 0, 8, 0);
                rightControls.Children.Add(diagBtn);
            }

            Button closeBtn = VectorVisuals.CreatePillButton(
                "✕",
                pal,
                false,
                Hide,
                11.5,
                new Thickness(8, 4, 8, 5),
                cornerRadius: pal.ControlRadius);
            closeBtn.ToolTip = "关闭控制中心 (Esc)";
            rightControls.Children.Add(closeBtn);
            bar.Children.Add(rightControls);

            BatteryReading[] all = _readingsProvider();
            (string title, string subtitle) = _activeTab switch
            {
                NavTab.Protocols => (
                    $"内置 {ProtocolRegistry.All.Length} 套硬件电量协议引擎",
                    "全部采用只读静默 HID / PnP / 串口 / XInput 通道，不干扰官方驱动灯效"),
                NavTab.Settings => (
                    "外观皮肤与监测设置",
                    "内置 3 套精致桌面主题，点击即可实时切换任务栏浮条、快捷弹窗与托盘图标"),
                _ => (
                    $"已连接设备 ({all.Length})",
                    "点亮星标即可优先固定到任务栏浮条 · 拖动标题栏可移动窗口")
            };

            var titleWrap = new Border
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeAll,
                Padding = new Thickness(0, 0, 12, 0)
            };
            titleWrap.MouseLeftButtonDown += OnDragSurfaceMouseDown;

            var titles = new StackPanel { Orientation = Orientation.Vertical };
            titles.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = pal.UiFont,
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary
            });
            titles.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextMuted,
                Margin = new Thickness(0, 3, 0, 0)
            });
            titleWrap.Child = titles;
            bar.Children.Add(titleWrap);

            return bar;
        }

        private UIElement BuildDevicesTab(ThemePalette pal)
        {
            BatteryReading[] devices = _readingsProvider();
            if (devices.Length == 0)
            {
                var emptyStack = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(16, 48, 16, 48)
                };
                emptyStack.Children.Add(new TextBlock
                {
                    Text = "当前未检测到支持电量读取的无线外设",
                    FontFamily = pal.UiFont,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = pal.TextPrimary,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                emptyStack.Children.Add(new TextBlock
                {
                    Text = "请确认 2.4G 接收器已插入且设备未深度休眠，或在「外观与设置」中开启本机电池监控。",
                    FontFamily = pal.UiFont,
                    FontSize = 12,
                    Foreground = pal.TextMuted,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 8, 0, 16)
                });
                var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                Button scan = VectorVisuals.CreatePillButton("↻ 重新扫描", pal, true, _onRefresh, 12, new Thickness(14, 6, 14, 6));
                scan.Margin = new Thickness(0, 0, 8, 0);
                actions.Children.Add(scan);
                actions.Children.Add(VectorVisuals.CreatePillButton("导出诊断日志", pal, false, _onExportDiagnostics, 12, new Thickness(14, 6, 14, 6)));
                emptyStack.Children.Add(actions);

                return new Border
                {
                    CornerRadius = new CornerRadius(pal.CardRadius),
                    Background = pal.CardBackground,
                    BorderBrush = pal.CardBorder,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 4, 8, 4),
                    Child = emptyStack
                };
            }

            var grid = new UniformGrid
            {
                Columns = 2,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(-5, 0, 3, 8)
            };

            foreach (BatteryReading dev in devices)
            {
                grid.Children.Add(BuildDeviceCard(dev, pal));
            }
            return grid;
        }

        private UIElement BuildDeviceCard(BatteryReading d, ThemePalette pal)
        {
            bool pinned = _prefs.IsPinned(d.Id);

            var stack = new StackPanel { Orientation = Orientation.Vertical };

            // Top row: Icon + Name/Protocol + Pin pill
            var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

            Button pinBtn = VectorVisuals.CreatePillButton(
                pinned ? "★ 已置顶" : "☆ 置顶",
                pal,
                activeOrPrimary: false,
                onClick: () => _onTogglePin(d.Id),
                fontSize: 11,
                padding: new Thickness(8, 3, 8, 3),
                cornerRadius: pal.ControlRadius,
                customBg: pinned ? pal.AccentSoftBackground : pal.ButtonBackground,
                customHoverBg: pinned ? pal.AccentSoftBackground : pal.ButtonHoverBackground,
                customFg: pinned ? pal.AccentSoftText : pal.TextMuted,
                customBorder: Brushes.Transparent);
            pinBtn.VerticalAlignment = VerticalAlignment.Top;
            pinBtn.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(pinBtn, Dock.Right);
            topRow.Children.Add(pinBtn);

            var idGrid = new Grid();
            idGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            idGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconBox = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(_theme == UiTheme.Telemetry ? 6 : 10),
                Background = pal.IconBadgeBackground,
                BorderBrush = _theme == UiTheme.Telemetry ? pal.CardBorder : Brushes.Transparent,
                BorderThickness = new Thickness(_theme == UiTheme.Telemetry ? 1 : 0),
                Margin = new Thickness(0, 0, 10, 0),
                Child = VectorVisuals.CreateDeviceIcon(d.Kind, 18, pal.IconStroke)
            };
            Grid.SetColumn(iconBox, 0);
            idGrid.Children.Add(iconBox);

            var textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textCol.Children.Add(new TextBlock
            {
                Text = d.Name,
                FontFamily = pal.UiFont,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            textCol.Children.Add(new TextBlock
            {
                Text = $"{d.Brand} · {d.ProtocolName}",
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(textCol, 1);
            idGrid.Children.Add(textCol);
            topRow.Children.Add(idGrid);
            stack.Children.Add(topRow);

            // Middle row: Large Percent + Link/Charging status
            var metricRow = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
            var linkText = new TextBlock
            {
                Text = (d.IsCharging ? "⚡ 充电中 · " : "") + d.LinkText,
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = d.IsCharging ? new SolidColorBrush(pal.ChargingColor) : pal.TextMuted,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(8, 0, 0, 3)
            };
            DockPanel.SetDock(linkText, Dock.Right);
            metricRow.Children.Add(linkText);

            metricRow.Children.Add(new TextBlock
            {
                Text = d.DisplayPercent,
                FontFamily = _theme == UiTheme.Telemetry ? pal.MonoFont : pal.UiFont,
                FontSize = 24,
                FontWeight = FontWeights.Bold,
                Foreground = pal.GetBatteryBrush(d.Percent, d.IsCharging),
                LineHeight = 26
            });
            stack.Children.Add(metricRow);

            // Progress Bar: LED segments for Telemetry, smooth pill bar for Obsidian/Studio
            stack.Children.Add(_theme == UiTheme.Telemetry
                ? VectorVisuals.CreateLedBar(d.Percent, d.IsCharging, 16, 8, pal)
                : VectorVisuals.CreateSmoothBar(d.Percent, d.IsCharging, 7, pal));

            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(13, 12, 13, 13),
                Margin = new Thickness(5),
                Child = stack
            };
        }

        private UIElement BuildProtocolsTab(ThemePalette pal)
        {
            var grid = new UniformGrid
            {
                Columns = 2,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(-4, 0, 4, 8)
            };

            foreach (IBatteryProtocol proto in ProtocolRegistry.All)
            {
                var stack = new StackPanel { Orientation = Orientation.Vertical };

                var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var catPill = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = pal.IconBadgeBackground,
                    Padding = new Thickness(6, 2, 6, 2),
                    Margin = new Thickness(6, 0, 0, 0),
                    Child = new TextBlock
                    {
                        Text = proto.Category,
                        FontFamily = pal.UiFont,
                        FontSize = 10,
                        Foreground = pal.TextSecondary
                    }
                };
                DockPanel.SetDock(catPill, Dock.Right);
                head.Children.Add(catPill);

                head.Children.Add(new TextBlock
                {
                    Text = proto.DisplayName,
                    FontFamily = pal.UiFont,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = pal.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                });
                stack.Children.Add(head);

                stack.Children.Add(new TextBlock
                {
                    Text = proto.CoverageSummary,
                    FontFamily = pal.UiFont,
                    FontSize = 11,
                    Foreground = pal.TextMuted,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 16
                });

                grid.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(pal.CardRadius),
                    Background = pal.CardBackground,
                    BorderBrush = pal.CardBorder,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(11, 9, 11, 10),
                    Margin = new Thickness(4),
                    Child = stack
                });
            }

            return grid;
        }

        private UIElement BuildSettingsTab(ThemePalette pal)
        {
            var root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(0, 0, 8, 12)
            };

            // 1. Live 3-Theme Skin Picker
            root.Children.Add(SectionLabel("界面主题皮肤（点击实时生效）", pal));

            var themeGrid = new UniformGrid
            {
                Columns = 3,
                Margin = new Thickness(-4, 0, -4, 16)
            };
            themeGrid.Children.Add(BuildThemePreviewCard(UiTheme.Obsidian, pal));
            themeGrid.Children.Add(BuildThemePreviewCard(UiTheme.Telemetry, pal));
            themeGrid.Children.Add(BuildThemePreviewCard(UiTheme.Studio, pal));
            root.Children.Add(themeGrid);

            // 2. Dock Mode
            root.Children.Add(SectionLabel("任务栏停靠位置", pal));
            var dockRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            dockRow.Children.Add(MakeOptionPill("任务栏同排嵌入", _prefs.DockMode == DockMode.TaskbarInline, pal, () => ApplyDisplay(dockMode: DockMode.TaskbarInline)));
            dockRow.Children.Add(MakeOptionPill("任务栏上方悬浮", _prefs.DockMode == DockMode.AboveTaskbar, pal, () => ApplyDisplay(dockMode: DockMode.AboveTaskbar)));
            dockRow.Children.Add(MakeOptionPill("仅系统托盘", _prefs.DockMode == DockMode.TrayOnly, pal, () => ApplyDisplay(dockMode: DockMode.TrayOnly)));
            root.Children.Add(dockRow);

            // 3. Max Strip Items & Low Threshold (2-column row)
            var twoCol = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var maxPanel = new StackPanel();
            maxPanel.Children.Add(SectionLabel("浮条最多显示设备数", pal));
            var maxBtns = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (int n in AppPreferences.AllowedMaxStripItems)
            {
                int captured = n;
                maxBtns.Children.Add(MakeOptionPill($"{n} 台", _prefs.MaxStripItems == n, pal, () => ApplyDisplay(maxItems: captured)));
            }
            maxPanel.Children.Add(maxBtns);
            Grid.SetColumn(maxPanel, 0);
            twoCol.Children.Add(maxPanel);

            var lowPanel = new StackPanel();
            lowPanel.Children.Add(SectionLabel("低电量预警阈值", pal));
            var lowBtns = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (int t in AppPreferences.AllowedLowThresholds)
            {
                int captured = t;
                lowBtns.Children.Add(MakeOptionPill($"{t}%", _prefs.LowBatteryThreshold == t, pal, () => ApplyDisplay(lowThreshold: captured)));
            }
            lowPanel.Children.Add(lowBtns);
            Grid.SetColumn(lowPanel, 1);
            twoCol.Children.Add(lowPanel);
            root.Children.Add(twoCol);

            // 4. Refresh Interval
            root.Children.Add(SectionLabel("后台自动轮询周期", pal));
            var intRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
            foreach (int m in AppPreferences.AllowedIntervals)
            {
                int captured = m;
                intRow.Children.Add(MakeOptionPill($"{m} 分钟", _prefs.RefreshIntervalMinutes == m, pal, () => ApplyDisplay(intervalMinutes: captured)));
            }
            root.Children.Add(intRow);

            // 5. Modern Toggle Switches Card
            var togglesStack = new StackPanel { Orientation = Orientation.Vertical };
            togglesStack.Children.Add(BuildToggleRow(
                "低电量系统通知",
                "外设电量低于阈值时弹出一次系统托盘气泡",
                _prefs.LowBatteryNotifications,
                pal,
                hasDivider: true,
                onChanged: v => ApplyDisplay(lowNotify: v)));

            togglesStack.Children.Add(BuildToggleRow(
                "同时显示本机笔记本电池",
                "将笔记本主电池纳入任务栏与控制中心统一监控",
                _prefs.ShowSystemBattery,
                pal,
                hasDivider: true,
                onChanged: v => ApplyDisplay(showSystemBattery: v)));

            togglesStack.Children.Add(BuildToggleRow(
                "登录 Windows 自动启动",
                "静默驻留任务栏，开机即用",
                _prefs.LaunchAtLogin,
                pal,
                hasDivider: false,
                onChanged: v => _prefs.SetLaunchAtLogin(v)));

            root.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 4, 14, 4),
                Child = togglesStack
            });

            return root;
        }

        private UIElement BuildThemePreviewCard(UiTheme targetTheme, ThemePalette currentPal)
        {
            ThemePalette sample = ThemePalette.Get(targetTheme);
            bool selected = _theme == targetTheme;

            var inner = new StackPanel { Orientation = Orientation.Vertical };

            // Miniature visual preview window bar
            var previewSurface = new Border
            {
                Height = 46,
                CornerRadius = new CornerRadius(7),
                Background = sample.WindowBackground,
                BorderBrush = sample.WindowBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var previewGrid = new Grid();
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            if (targetTheme == UiTheme.Telemetry)
            {
                var ledStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var topLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
                topLine.Children.Add(new Border
                {
                    Width = 14,
                    Height = 8,
                    CornerRadius = new CornerRadius(2),
                    Background = sample.AccentPrimary,
                    Margin = new Thickness(0, 0, 6, 0)
                });
                topLine.Children.Add(new TextBlock
                {
                    Text = "97%",
                    FontFamily = sample.MonoFont,
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(sample.NormalColor)
                });
                ledStack.Children.Add(topLine);
                ledStack.Children.Add(VectorVisuals.CreateLedBar(78, false, 8, 5, sample));
                Grid.SetColumnSpan(ledStack, 2);
                previewGrid.Children.Add(ledStack);
            }
            else
            {
                FrameworkElement miniRing = VectorVisuals.CreateBatteryRing(84, false, 28, 3.0, sample);
                miniRing.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(miniRing, 0);
                previewGrid.Children.Add(miniRing);

                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                lines.Children.Add(new Border
                {
                    Height = 6,
                    Width = 54,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    CornerRadius = new CornerRadius(3),
                    Background = sample.TextPrimary,
                    Opacity = 0.85,
                    Margin = new Thickness(0, 0, 0, 5)
                });
                lines.Children.Add(new Border
                {
                    Height = 5,
                    Width = 36,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    CornerRadius = new CornerRadius(2.5),
                    Background = new SolidColorBrush(sample.NormalColor)
                });
                Grid.SetColumn(lines, 1);
                previewGrid.Children.Add(lines);
            }

            previewSurface.Child = previewGrid;
            inner.Children.Add(previewSurface);

            // Theme name + Active check
            var head = new DockPanel();
            if (selected)
            {
                var activeBadge = new TextBlock
                {
                    Text = "✓ 使用中",
                    FontFamily = currentPal.UiFont,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = currentPal.AccentSoftText,
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(activeBadge, Dock.Right);
                head.Children.Add(activeBadge);
            }
            head.Children.Add(new TextBlock
            {
                Text = sample.DisplayName,
                FontFamily = currentPal.UiFont,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = currentPal.TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            inner.Children.Add(head);

            inner.Children.Add(new TextBlock
            {
                Text = sample.Tagline,
                FontFamily = currentPal.UiFont,
                FontSize = 10.5,
                Foreground = currentPal.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });

            var card = new Border
            {
                CornerRadius = new CornerRadius(currentPal.CardRadius),
                Background = selected ? currentPal.CardHoverBackground : currentPal.CardBackground,
                BorderBrush = selected ? currentPal.AccentPrimary : currentPal.CardBorder,
                BorderThickness = new Thickness(selected ? 1.8 : 1),
                Padding = new Thickness(10, 10, 10, 10),
                Margin = new Thickness(4),
                Cursor = Cursors.Hand,
                Child = inner
            };

            card.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (_theme != targetTheme)
                {
                    _onSelectTheme(targetTheme);
                }
            };

            return card;
        }

        private UIElement BuildToggleRow(string title, string desc, bool isChecked, ThemePalette pal, bool hasDivider, Action<bool> onChanged)
        {
            var container = new StackPanel();
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };

            Border toggle = VectorVisuals.CreateToggleSwitch(isChecked, pal, onChanged);
            toggle.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(toggle, Dock.Right);
            row.Children.Add(toggle);

            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            labels.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = pal.UiFont,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary
            });
            labels.Children.Add(new TextBlock
            {
                Text = desc,
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted,
                Margin = new Thickness(0, 2, 0, 0)
            });
            row.Children.Add(labels);
            container.Children.Add(row);

            if (hasDivider)
            {
                container.Children.Add(new Border
                {
                    Height = 1,
                    Background = pal.DividerBrush
                });
            }

            return container;
        }

        private static TextBlock SectionLabel(string text, ThemePalette pal)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextSecondary,
                Margin = new Thickness(2, 0, 0, 7)
            };
        }

        private static Button MakeOptionPill(string label, bool selected, ThemePalette pal, Action onClick)
        {
            Button btn = VectorVisuals.CreatePillButton(
                label,
                pal,
                activeOrPrimary: selected,
                onClick: onClick,
                fontSize: 11.5,
                padding: new Thickness(12, 6, 12, 6));
            btn.Margin = new Thickness(0, 0, 6, 0);
            return btn;
        }

        private void ApplyDisplay(
            int? intervalMinutes = null,
            int? lowThreshold = null,
            DockMode? dockMode = null,
            int? maxItems = null,
            bool? showSystemBattery = null,
            bool? lowNotify = null)
        {
            _onApplyDisplay(
                intervalMinutes ?? _prefs.RefreshIntervalMinutes,
                lowThreshold ?? _prefs.LowBatteryThreshold,
                dockMode ?? _prefs.DockMode,
                maxItems ?? _prefs.MaxStripItems,
                showSystemBattery ?? _prefs.ShowSystemBattery,
                lowNotify ?? _prefs.LowBatteryNotifications);
        }

        private void OnDragSurfaceMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                _userDragged = true;
                try
                {
                    DragMove();
                }
                catch
                {
                    // Ignore transient drag exceptions
                }
            }
        }
    }
}
