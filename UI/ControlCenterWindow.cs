using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using VoltDock.Models;
using VoltDock.Services;
using WinForms = System.Windows.Forms;

namespace VoltDock.UI
{
    public sealed class ControlCenterCallbacks
    {
        public required Func<BatteryReading[]> VisibleReadingsProvider { get; init; }
        public required Func<BatteryReading[]> HiddenReadingsProvider { get; init; }
        public required BatteryHistoryStore HistoryStore { get; init; }
        public required Action OnRefresh { get; init; }
        public required Action OnExportDiagnostics { get; init; }
        public required Action OnSwitchToFlyout { get; init; }
        public required Action<UiTheme> OnSelectTheme { get; init; }
        public required Action<AppLanguage> OnSelectLanguage { get; init; }
        public required Action<bool> OnPreferencesChanged { get; init; }
        public required Action OnResetFloatingPosition { get; init; }
        public required Action<string> OnTogglePin { get; init; }
        public required Action<string, string?> OnRenameDevice { get; init; }
        public required Action<string, DeviceKind?> OnSetDeviceKind { get; init; }
        public required Action<string, bool> OnSetDeviceHidden { get; init; }
        public required Action<string, int> OnMoveDeviceOrder { get; init; }
        public required Action<string> OnForgetOfflineDevice { get; init; }
        public required Action<string> OnClearDeviceHistory { get; init; }
        public required Action OnCheckUpdates { get; init; }
        public required Action<string> OnOpenUrl { get; init; }
        public required Action OnTestAlert { get; init; }
    }

    public sealed class ControlCenterWindow : Window
    {
        public const double ShadowGutter = 16.0;
        private const double CardWidth = 784.0;
        private const double CardHeight = 556.0;

        private enum NavTab
        {
            Devices,
            Trends,
            Protocols,
            Settings,
            Help
        }

        private static readonly DeviceKind[] CyclableKinds =
        {
            DeviceKind.Mouse,
            DeviceKind.Keyboard,
            DeviceKind.Headset,
            DeviceKind.Gamepad,
            DeviceKind.Generic
        };

        private readonly bool _demoMode;
        private readonly AppPreferences _prefs;
        private readonly ControlCenterCallbacks _cb;

        private readonly Border _windowCard;
        private readonly Grid _layoutGrid;
        private readonly Border _sidebarHost;
        private readonly Grid _mainHost;
        private readonly ContentControl _headerHost;
        private readonly ScrollViewer _bodyScroller;

        private UiTheme _theme;
        private NavTab _activeTab = NavTab.Devices;
        private NavTab? _lastRenderedTab;
        private double _pendingScrollOffset;
        private bool _hasPendingScrollRestore;
        private int _scrollRestoreGeneration;
        private bool _refreshing;
        private DateTime? _lastRefresh;
        private string? _lastScanError;
        private string _dockStatus = string.Empty;
        private bool _userDragged;

        private string? _editingRenameDeviceId;
        private bool _customIntervalOpen;
        private bool _customIntervalUseMinutes;
        private string? _customIntervalDraft;
        private bool _customIntervalHasFocus;
        private bool _customIntervalFocusPending;
        private bool _hiddenSectionExpanded;
        private string? _selectedTrendDeviceId;
        private bool _trendRange7Days;
        private bool _checkingUpdate;
        private UpdateCheckResult? _lastUpdateResult;

        public IntPtr Handle => new WindowInteropHelper(this).Handle;
        public bool WasManuallyMoved => _userDragged;
        internal ScrollViewer BodyScrollerForTest => _bodyScroller;

        public ControlCenterWindow(bool demoMode, AppPreferences prefs, ControlCenterCallbacks callbacks)
        {
            _demoMode = demoMode;
            _prefs = prefs;
            _cb = callbacks;
            _theme = prefs.Theme;
            _dockStatus = Localizer.T("dock.inline");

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
            _layoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(182) });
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
            _mainHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _mainHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _headerHost = new ContentControl
            {
                Focusable = false
            };
            Grid.SetRow(_headerHost, 0);
            _mainHost.Children.Add(_headerHost);

            _bodyScroller = VectorVisuals.CreateThinScrollViewer(null, ThemePalette.Get(_theme));
            _bodyScroller.Margin = new Thickness(0, 12, 0, 0);
            Grid.SetRow(_bodyScroller, 1);
            _mainHost.Children.Add(_bodyScroller);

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
                    if (_editingRenameDeviceId != null)
                    {
                        _editingRenameDeviceId = null;
                        RebuildVisuals();
                    }
                    else if (_customIntervalHasFocus)
                    {
                        _customIntervalHasFocus = false;
                        if (_prefs.IsPresetInterval)
                        {
                            _customIntervalOpen = false;
                            _customIntervalDraft = null;
                        }
                        Keyboard.ClearFocus();
                        RebuildVisuals();
                    }
                    else
                    {
                        Hide();
                    }
                }
                else if (e.Key == Key.F5 && _editingRenameDeviceId == null && !_customIntervalHasFocus)
                {
                    _cb.OnRefresh();
                }
            };

            IsVisibleChanged += (_, _) =>
            {
                if (!IsVisible)
                {
                    _userDragged = false;
                    _editingRenameDeviceId = null;
                    _customIntervalHasFocus = false;
                    _customIntervalFocusPending = false;
                }
            };

            RebuildVisuals();
        }

        public void OpenSettingsTab()
        {
            _activeTab = NavTab.Settings;
            RebuildVisuals();
        }

        public void OpenTrendsTab(string? deviceId = null)
        {
            _activeTab = NavTab.Trends;
            if (!string.IsNullOrWhiteSpace(deviceId))
            {
                _selectedTrendDeviceId = deviceId;
            }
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

        public void SetRefreshState(bool refreshing, DateTime? lastRefresh, string? scanError = null)
        {
            _refreshing = refreshing;
            _lastRefresh = lastRefresh;
            _lastScanError = scanError;
            if (IsVisible)
            {
                if (_activeTab == NavTab.Devices || _activeTab == NavTab.Trends)
                {
                    RebuildVisuals();
                }
                else
                {
                    RebuildSidebar(ThemePalette.Get(_theme));
                }
            }
        }

        public void SetUpdateState(bool checking, UpdateCheckResult? result)
        {
            _checkingUpdate = checking;
            if (result != null)
            {
                _lastUpdateResult = result;
            }
            if (IsVisible)
            {
                RebuildVisuals();
            }
        }

        public void SyncUiState(bool fromBackgroundPoll = false)
        {
            _theme = _prefs.Theme;
            if (fromBackgroundPoll && IsVisible && _activeTab == NavTab.Settings && _customIntervalHasFocus)
            {
                RebuildSidebar(ThemePalette.Get(_theme));
                return;
            }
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
                Text = _dockStatus,
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted,
                Margin = new Thickness(4, 0, 4, 4),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            bottom.Children.Add(new TextBlock
            {
                Text = _refreshing
                    ? Localizer.T("app.refreshing")
                    : (_lastRefresh.HasValue ? _lastRefresh.Value.ToString("HH:mm:ss") : Localizer.T("time.just_now")),
                FontFamily = pal.MonoFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted,
                Margin = new Thickness(4, 0, 4, 10)
            });

            Button flyoutBtn = VectorVisuals.CreatePillButton(
                Localizer.T("app.quick_flyout"),
                pal,
                activeOrPrimary: false,
                onClick: _cb.OnSwitchToFlyout,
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

            string ver = UpdateChecker.GetCurrentVersionString();
            brandStack.Children.Add(new TextBlock
            {
                Text = _demoMode ? $"v{ver} · {Localizer.T("app.demo")}" : $"v{ver} · {Localizer.T("app.subtitle")}",
                FontFamily = pal.UiFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            });
            brandHeader.Child = brandStack;
            top.Children.Add(brandHeader);

            top.Children.Add(CreateNavButton(NavTab.Devices, "⚡  " + Localizer.T("nav.devices"), pal));
            top.Children.Add(CreateNavButton(NavTab.Trends, "📈  " + Localizer.T("nav.trends"), pal));
            top.Children.Add(CreateNavButton(NavTab.Protocols, "🔌  " + Localizer.Tf("nav.protocols_fmt", ProtocolRegistry.All.Length), pal));
            top.Children.Add(CreateNavButton(NavTab.Settings, "🎨  " + Localizer.T("nav.settings"), pal));
            top.Children.Add(CreateNavButton(NavTab.Help, "❓  " + Localizer.T("nav.help"), pal));

            if (_lastUpdateResult?.Status == UpdateCheckStatus.UpdateAvailable && !string.IsNullOrWhiteSpace(_lastUpdateResult.LatestTag))
            {
                var badgeBtn = VectorVisuals.CreatePillButton(
                    "⬆ " + _lastUpdateResult.LatestTag,
                    pal,
                    activeOrPrimary: true,
                    onClick: () =>
                    {
                        _activeTab = NavTab.Settings;
                        RebuildVisuals();
                    },
                    fontSize: 11,
                    padding: new Thickness(10, 5, 10, 5));
                badgeBtn.Margin = new Thickness(0, 8, 0, 0);
                badgeBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
                top.Children.Add(badgeBtn);
            }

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
                        _editingRenameDeviceId = null;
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
            bool sameTab = _lastRenderedTab.HasValue && _lastRenderedTab.Value == _activeTab;
            double targetOffset = sameTab
                ? (_hasPendingScrollRestore ? _pendingScrollOffset : _bodyScroller.VerticalOffset)
                : 0.0;
            _lastRenderedTab = _activeTab;

            _headerHost.Content = BuildTopBar(pal);
            VectorVisuals.UpdateThinScrollViewerTheme(_bodyScroller, pal);

            UIElement bodyContent = _activeTab switch
            {
                NavTab.Trends => BuildTrendsTab(pal),
                NavTab.Protocols => BuildProtocolsTab(pal),
                NavTab.Settings => BuildSettingsTab(pal),
                NavTab.Help => BuildHelpTab(pal),
                _ => BuildDevicesTab(pal)
            };

            _pendingScrollOffset = targetOffset;
            _hasPendingScrollRestore = true;
            _bodyScroller.Content = bodyContent;
            _bodyScroller.ScrollToVerticalOffset(targetOffset);

            int generation = ++_scrollRestoreGeneration;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                if (generation != _scrollRestoreGeneration)
                {
                    return;
                }

                if (IsVisible && _hasPendingScrollRestore)
                {
                    double clamped = Math.Clamp(_pendingScrollOffset, 0.0, _bodyScroller.ScrollableHeight);
                    if (Math.Abs(_bodyScroller.VerticalOffset - clamped) > 0.5)
                    {
                        _bodyScroller.ScrollToVerticalOffset(clamped);
                    }
                }

                _hasPendingScrollRestore = false;
            });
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

            if (_activeTab == NavTab.Devices || _activeTab == NavTab.Trends)
            {
                Button diagBtn = VectorVisuals.CreatePillButton(Localizer.T("app.export_diag_short"), pal, false, _cb.OnExportDiagnostics, 11.5, new Thickness(10, 5, 10, 5));
                diagBtn.Margin = new Thickness(0, 0, 6, 0);
                rightControls.Children.Add(diagBtn);

                Button scanBtn = VectorVisuals.CreatePillButton(_refreshing ? Localizer.T("app.refreshing") : "↻ " + Localizer.T("app.refresh"), pal, true, _cb.OnRefresh, 11.5, new Thickness(11, 5, 11, 5));
                scanBtn.IsEnabled = !_refreshing;
                scanBtn.Margin = new Thickness(0, 0, 8, 0);
                rightControls.Children.Add(scanBtn);
            }
            else if (_activeTab == NavTab.Settings)
            {
                Button diagBtn = VectorVisuals.CreatePillButton(Localizer.T("app.export_diag_short"), pal, false, _cb.OnExportDiagnostics, 11.5, new Thickness(10, 5, 10, 5));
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
            rightControls.Children.Add(closeBtn);
            bar.Children.Add(rightControls);

            BatteryReading[] visible = _cb.VisibleReadingsProvider();
            int onlineCount = visible.Count(d => !d.IsOfflineCached);
            int cachedCount = visible.Count(d => d.IsOfflineCached);

            (string title, string subtitle) = _activeTab switch
            {
                NavTab.Trends => (Localizer.T("hdr.trends_title"), Localizer.T("hdr.trends_sub")),
                NavTab.Protocols => (Localizer.Tf("hdr.protocols_title_fmt", ProtocolRegistry.All.Length), Localizer.T("hdr.protocols_sub")),
                NavTab.Settings => (Localizer.T("hdr.settings_title"), Localizer.T("hdr.settings_sub")),
                NavTab.Help => (Localizer.T("hdr.help_title"), Localizer.T("hdr.help_sub")),
                _ => (Localizer.T("hdr.devices_title"), Localizer.Tf("hdr.devices_sub_fmt", onlineCount, cachedCount))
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
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            });
            titleWrap.Child = titles;
            bar.Children.Add(titleWrap);

            return bar;
        }

        // ==================== TAB 1: DEVICES ====================

        private UIElement BuildDevicesTab(ThemePalette pal)
        {
            BatteryReading[] devices = _cb.VisibleReadingsProvider();
            BatteryReading[] hidden = _cb.HiddenReadingsProvider();

            var root = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 4, 10) };

            if (!string.IsNullOrWhiteSpace(_lastScanError) && devices.Length > 0)
            {
                var errBanner = new DockPanel { LastChildFill = true };
                Button retryBtn = VectorVisuals.CreatePillButton("↻ " + Localizer.T("app.refresh_now"), pal, false, _cb.OnRefresh, 11, new Thickness(10, 4, 10, 4));
                DockPanel.SetDock(retryBtn, Dock.Right);
                errBanner.Children.Add(retryBtn);
                errBanner.Children.Add(new TextBlock
                {
                    Text = $"{Localizer.T("dev.scan_error_title")}: {_lastScanError}",
                    FontFamily = pal.UiFont,
                    FontSize = 11.5,
                    Foreground = ThemePalette.Solid("#F59E0B"),
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                });
                root.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = pal.CardBackground,
                    BorderBrush = ThemePalette.Solid("#55F59E0B"),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 2, 4, 10),
                    Child = errBanner
                });
            }

            if (devices.Length == 0)
            {
                bool hasScanErr = !string.IsNullOrWhiteSpace(_lastScanError);
                var emptyStack = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(16, 44, 16, 44)
                };
                emptyStack.Children.Add(new TextBlock
                {
                    Text = hasScanErr ? Localizer.T("dev.scan_error_title") : Localizer.T("dev.empty_title"),
                    FontFamily = pal.UiFont,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = hasScanErr ? ThemePalette.Solid("#F59E0B") : pal.TextPrimary,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                emptyStack.Children.Add(new TextBlock
                {
                    Text = hasScanErr ? _lastScanError! : Localizer.T("dev.empty_desc"),
                    FontFamily = pal.UiFont,
                    FontSize = 12,
                    Foreground = pal.TextMuted,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 8, 0, 16)
                });
                var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                Button scan = VectorVisuals.CreatePillButton("↻ " + Localizer.T("app.refresh_now"), pal, true, _cb.OnRefresh, 12, new Thickness(14, 6, 14, 6));
                scan.Margin = new Thickness(0, 0, 8, 0);
                actions.Children.Add(scan);
                actions.Children.Add(VectorVisuals.CreatePillButton(Localizer.T("app.export_diag_short"), pal, false, _cb.OnExportDiagnostics, 12, new Thickness(14, 6, 14, 6)));
                emptyStack.Children.Add(actions);

                root.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(pal.CardRadius),
                    Background = pal.CardBackground,
                    BorderBrush = pal.CardBorder,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 4, 4, 10),
                    Child = emptyStack
                });
            }
            else
            {
                var grid = new UniformGrid
                {
                    Columns = 2,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(-5, 0, -1, 8)
                };

                for (int i = 0; i < devices.Length; i++)
                {
                    grid.Children.Add(BuildDeviceCard(devices[i], i, devices.Length, pal));
                }
                root.Children.Add(grid);
            }

            // Collapsible Hidden Devices section
            if (hidden.Length > 0)
            {
                var hiddenWrap = new StackPanel { Margin = new Thickness(0, 6, 4, 4) };
                Button toggleHidden = VectorVisuals.CreatePillButton(
                    Localizer.Tf("dev.hidden_section_fmt", hidden.Length) + (_hiddenSectionExpanded ? "  ▴" : "  ▾"),
                    pal,
                    activeOrPrimary: false,
                    onClick: () =>
                    {
                        _hiddenSectionExpanded = !_hiddenSectionExpanded;
                        RebuildVisuals();
                    },
                    fontSize: 11,
                    padding: new Thickness(10, 4, 10, 4));
                toggleHidden.HorizontalAlignment = HorizontalAlignment.Left;
                hiddenWrap.Children.Add(toggleHidden);

                if (_hiddenSectionExpanded)
                {
                    var hiddenList = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
                    foreach (BatteryReading h in hidden)
                    {
                        string capturedId = h.Id;
                        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                        Button restoreBtn = VectorVisuals.CreatePillButton(
                            Localizer.T("dev.restore"),
                            pal,
                            activeOrPrimary: false,
                            onClick: () => _cb.OnSetDeviceHidden(capturedId, false),
                            fontSize: 10.5,
                            padding: new Thickness(9, 3, 9, 3));
                        DockPanel.SetDock(restoreBtn, Dock.Right);
                        row.Children.Add(restoreBtn);

                        var lbl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                        FrameworkElement ic = VectorVisuals.CreateDeviceIcon(h.Kind, 14, pal.TextMuted);
                        ic.Margin = new Thickness(0, 0, 8, 0);
                        lbl.Children.Add(ic);
                        lbl.Children.Add(new TextBlock
                        {
                            Text = $"{h.Name} ({h.DisplayPercent}) · {h.Brand}",
                            FontFamily = pal.UiFont,
                            FontSize = 11.5,
                            Foreground = pal.TextSecondary,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                        row.Children.Add(lbl);

                        hiddenList.Children.Add(new Border
                        {
                            CornerRadius = new CornerRadius(pal.ControlRadius),
                            Background = pal.CardBackground,
                            BorderBrush = pal.CardBorder,
                            BorderThickness = new Thickness(1),
                            Padding = new Thickness(10, 6, 10, 6),
                            Margin = new Thickness(0, 0, 0, 5),
                            Child = row
                        });
                    }
                    hiddenWrap.Children.Add(hiddenList);
                }

                root.Children.Add(hiddenWrap);
            }

            return root;
        }

        private UIElement BuildDeviceCard(BatteryReading d, int index, int totalCount, ThemePalette pal)
        {
            bool pinned = _prefs.IsPinned(d.Id);
            bool editingThis = string.Equals(_editingRenameDeviceId, d.Id, StringComparison.OrdinalIgnoreCase);
            string capturedId = d.Id;

            var stack = new StackPanel { Orientation = Orientation.Vertical };

            // Top row: Clickable Icon (cycles kind) + Name/Protocol + Pin pill
            var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

            Button pinBtn = VectorVisuals.CreatePillButton(
                pinned ? Localizer.T("dev.pinned") : Localizer.T("dev.pin"),
                pal,
                activeOrPrimary: false,
                onClick: () => _cb.OnTogglePin(capturedId),
                fontSize: 10.5,
                padding: new Thickness(7, 3, 7, 3),
                cornerRadius: pal.ControlRadius,
                customBg: pinned ? pal.AccentSoftBackground : pal.ButtonBackground,
                customHoverBg: pinned ? pal.AccentSoftBackground : pal.ButtonHoverBackground,
                customFg: pinned ? pal.AccentSoftText : pal.TextMuted,
                customBorder: Brushes.Transparent);
            pinBtn.VerticalAlignment = VerticalAlignment.Top;
            pinBtn.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(pinBtn, Dock.Right);
            topRow.Children.Add(pinBtn);

            var idGrid = new Grid();
            idGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            idGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconBox = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(_theme == UiTheme.Telemetry ? 6 : 9),
                Background = pal.IconBadgeBackground,
                BorderBrush = _theme == UiTheme.Telemetry ? pal.CardBorder : Brushes.Transparent,
                BorderThickness = new Thickness(_theme == UiTheme.Telemetry ? 1 : 0),
                Margin = new Thickness(0, 0, 9, 0),
                Cursor = Cursors.Hand,
                ToolTip = $"{Localizer.T("dev.change_icon")} ({Localizer.FormatDeviceKind(d.Kind)})",
                Child = VectorVisuals.CreateDeviceIcon(d.Kind, 17, d.IsOfflineCached ? pal.TextMuted : pal.IconStroke)
            };
            iconBox.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                DeviceKind? nextKind = NextKindOverride(d.Kind, d.RawKind);
                _cb.OnSetDeviceKind(capturedId, nextKind);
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
                FontSize = 10.5,
                Foreground = pal.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(textCol, 1);
            idGrid.Children.Add(textCol);
            topRow.Children.Add(idGrid);
            stack.Children.Add(topRow);

            // Optional inline rename editor
            if (editingThis)
            {
                var editPanel = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var tb = new TextBox
                {
                    Text = d.Name,
                    FontFamily = pal.UiFont,
                    FontSize = 11.5,
                    Padding = new Thickness(6, 3, 6, 3),
                    Background = pal.IconBadgeBackground,
                    Foreground = pal.TextPrimary,
                    CaretBrush = pal.TextPrimary,
                    BorderBrush = pal.AccentPrimary,
                    BorderThickness = new Thickness(1),
                    VerticalContentAlignment = VerticalAlignment.Center
                };

                void CommitRename()
                {
                    string entered = tb.Text.Trim();
                    string? alias = string.IsNullOrEmpty(entered) || string.Equals(entered, d.RawName, StringComparison.Ordinal)
                        ? null
                        : entered;
                    _editingRenameDeviceId = null;
                    _cb.OnRenameDevice(capturedId, alias);
                }

                tb.KeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        e.Handled = true;
                        CommitRename();
                    }
                    else if (e.Key == Key.Escape)
                    {
                        e.Handled = true;
                        _editingRenameDeviceId = null;
                        RebuildVisuals();
                    }
                };

                var editBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0) };
                Button saveBtn = VectorVisuals.CreatePillButton(Localizer.T("dev.rename_save"), pal, true, CommitRename, 10.5, new Thickness(8, 3, 8, 3));
                saveBtn.Margin = new Thickness(0, 0, 4, 0);
                editBtns.Children.Add(saveBtn);
                editBtns.Children.Add(VectorVisuals.CreatePillButton(Localizer.T("dev.rename_cancel"), pal, false, () =>
                {
                    _editingRenameDeviceId = null;
                    RebuildVisuals();
                }, 10.5, new Thickness(7, 3, 7, 3)));
                DockPanel.SetDock(editBtns, Dock.Right);
                editPanel.Children.Add(editBtns);
                editPanel.Children.Add(tb);
                stack.Children.Add(editPanel);

                tb.Loaded += (_, _) =>
                {
                    tb.Focus();
                    tb.SelectAll();
                };
            }

            // Middle row: Large Percent + Link/Charging/Sleep + conservative remaining runtime
            var metricRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            (_, double? estHours) = _cb.HistoryStore.EstimateDischarge(d.Id, d);

            var rightMetaStack = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
            string statusLine;
            Brush statusColor;
            if (d.IsOfflineCached)
            {
                statusLine = d.StatusText;
                statusColor = pal.TextMuted;
            }
            else if (d.IsCharging)
            {
                statusLine = "⚡ " + Localizer.T("dev.charging") + " · " + d.LinkText;
                statusColor = new SolidColorBrush(pal.ChargingColor);
            }
            else
            {
                statusLine = d.LinkText;
                statusColor = pal.TextMuted;
            }

            rightMetaStack.Children.Add(new TextBlock
            {
                Text = statusLine,
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = statusColor,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            if (estHours.HasValue)
            {
                rightMetaStack.Children.Add(new TextBlock
                {
                    Text = Localizer.Tf("dev.est_remaining_fmt", Localizer.FormatDurationHours(estHours.Value)),
                    FontFamily = pal.UiFont,
                    FontSize = 10.5,
                    Foreground = pal.AccentSoftText,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 1, 0, 0)
                });
            }
            DockPanel.SetDock(rightMetaStack, Dock.Right);
            metricRow.Children.Add(rightMetaStack);

            metricRow.Children.Add(new TextBlock
            {
                Text = d.DisplayPercent,
                FontFamily = _theme == UiTheme.Telemetry ? pal.MonoFont : pal.UiFont,
                FontSize = 23,
                FontWeight = FontWeights.Bold,
                Foreground = d.IsOfflineCached ? pal.TextMuted : pal.GetBatteryBrush(d.Percent, d.IsCharging),
                LineHeight = 25
            });
            stack.Children.Add(metricRow);

            // Progress Bar
            stack.Children.Add(_theme == UiTheme.Telemetry
                ? VectorVisuals.CreateLedBar(d.IsOfflineCached ? 0 : d.Percent, d.IsCharging, 16, 7, pal)
                : VectorVisuals.CreateSmoothBar(d.IsOfflineCached ? 0 : d.Percent, d.IsCharging, 6.5, pal));

            // Compact Footer Action Strip: Move Left/Right, Rename, Trend, Hide / Forget
            var actionBar = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var leftActs = new StackPanel { Orientation = Orientation.Horizontal };
            if (totalCount > 1)
            {
                Button leftBtn = MakeTinyCardBtn("←", Localizer.T("dev.move_left"), pal, () => _cb.OnMoveDeviceOrder(capturedId, -1));
                leftBtn.IsEnabled = index > 0;
                leftActs.Children.Add(leftBtn);

                Button rightBtn = MakeTinyCardBtn("→", Localizer.T("dev.move_right"), pal, () => _cb.OnMoveDeviceOrder(capturedId, +1));
                rightBtn.IsEnabled = index < totalCount - 1;
                leftActs.Children.Add(rightBtn);
            }
            leftActs.Children.Add(MakeTinyCardBtn("✎", Localizer.T("dev.rename"), pal, () =>
            {
                _editingRenameDeviceId = editingThis ? null : capturedId;
                RebuildVisuals();
            }));
            leftActs.Children.Add(MakeTinyCardBtn("📈", Localizer.T("dev.view_trend"), pal, () => OpenTrendsTab(capturedId)));

            var rightActs = new StackPanel { Orientation = Orientation.Horizontal };
            if (d.IsOfflineCached)
            {
                rightActs.Children.Add(MakeTinyCardBtn("✕", Localizer.T("dev.forget"), pal, () => _cb.OnForgetOfflineDevice(capturedId)));
            }
            rightActs.Children.Add(MakeTinyCardBtn("⊘", Localizer.T("dev.hide"), pal, () => _cb.OnSetDeviceHidden(capturedId, true)));
            DockPanel.SetDock(rightActs, Dock.Right);

            actionBar.Children.Add(rightActs);
            actionBar.Children.Add(leftActs);
            stack.Children.Add(actionBar);

            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 11, 12, 10),
                Margin = new Thickness(5),
                Opacity = d.IsOfflineCached ? 0.68 : 1.0,
                Child = stack
            };
        }

        private static DeviceKind? NextKindOverride(DeviceKind current, DeviceKind rawKind)
        {
            int idx = Array.IndexOf(CyclableKinds, current);
            DeviceKind next = CyclableKinds[(idx + 1) % CyclableKinds.Length];
            return next == rawKind ? null : next;
        }

        private static Button MakeTinyCardBtn(string symbol, string tooltip, ThemePalette pal, Action onClick)
        {
            Button btn = VectorVisuals.CreatePillButton(
                symbol,
                pal,
                activeOrPrimary: false,
                onClick: onClick,
                fontSize: 10.5,
                padding: new Thickness(6, 2, 6, 2),
                cornerRadius: Math.Max(4, pal.ControlRadius - 2),
                customBg: Brushes.Transparent,
                customBorder: Brushes.Transparent,
                customFg: pal.TextMuted);
            btn.ToolTip = tooltip;
            btn.Margin = new Thickness(0, 0, 3, 0);
            return btn;
        }

        // ==================== TAB 2: BATTERY TRENDS ====================

        private UIElement BuildTrendsTab(ThemePalette pal)
        {
            BatteryReading[] visible = _cb.VisibleReadingsProvider();
            var deviceMap = new Dictionary<string, BatteryReading>(StringComparer.OrdinalIgnoreCase);
            foreach (BatteryReading r in visible)
            {
                if (!string.IsNullOrWhiteSpace(r.Id)) deviceMap[r.Id] = r;
            }

            var candidateIds = new List<string>(deviceMap.Keys);
            foreach (string recordedId in _cb.HistoryStore.GetRecordedDeviceIds())
            {
                if (!deviceMap.ContainsKey(recordedId))
                {
                    candidateIds.Add(recordedId);
                }
            }

            var root = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 8, 12) };

            if (candidateIds.Count == 0)
            {
                root.Children.Add(BuildTrendsEmptyCard(pal));
                return root;
            }

            if (string.IsNullOrWhiteSpace(_selectedTrendDeviceId) || !candidateIds.Any(id => string.Equals(id, _selectedTrendDeviceId, StringComparison.OrdinalIgnoreCase)))
            {
                _selectedTrendDeviceId = candidateIds[0];
            }

            string selectedId = _selectedTrendDeviceId;
            deviceMap.TryGetValue(selectedId, out BatteryReading? selectedReading);

            // Top selector bar: device chips + 24h/7d toggle
            var deviceRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            foreach (string id in candidateIds)
            {
                string cid = id;
                bool active = string.Equals(cid, selectedId, StringComparison.OrdinalIgnoreCase);
                string label = deviceMap.TryGetValue(cid, out BatteryReading? mr)
                    ? mr.Name
                    : (_prefs.OfflineCache.TryGetValue(cid, out CachedDeviceSnapshot? snap) ? (_prefs.GetDeviceOverride(cid)?.Alias ?? snap.RawName) : cid);

                Button devBtn = VectorVisuals.CreatePillButton(label, pal, active, () =>
                {
                    _selectedTrendDeviceId = cid;
                    RebuildVisuals();
                }, fontSize: 11.5, padding: new Thickness(10, 5, 10, 5));
                devBtn.Margin = new Thickness(0, 0, 6, 6);
                deviceRow.Children.Add(devBtn);
            }
            root.Children.Add(deviceRow);

            // Range switch + Clear button
            var rangeBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button clearBtn = VectorVisuals.CreatePillButton(
                Localizer.T("trend.clear_device"),
                pal,
                activeOrPrimary: false,
                onClick: () =>
                {
                    _cb.OnClearDeviceHistory(selectedId);
                    RebuildVisuals();
                },
                fontSize: 11,
                padding: new Thickness(10, 4, 10, 4));
            DockPanel.SetDock(clearBtn, Dock.Right);
            rangeBar.Children.Add(clearBtn);

            var rangePills = new StackPanel { Orientation = Orientation.Horizontal };
            rangePills.Children.Add(MakeOptionPill(Localizer.T("trend.range_24h"), !_trendRange7Days, pal, () =>
            {
                _trendRange7Days = false;
                RebuildVisuals();
            }));
            rangePills.Children.Add(MakeOptionPill(Localizer.T("trend.range_7d"), _trendRange7Days, pal, () =>
            {
                _trendRange7Days = true;
                RebuildVisuals();
            }));
            rangeBar.Children.Add(rangePills);
            root.Children.Add(rangeBar);

            BatteryTrendSummary summary = _cb.HistoryStore.BuildSummary(selectedId, selectedReading, _trendRange7Days);
            IReadOnlyList<BatteryHistorySample> samples = _trendRange7Days ? summary.Samples7d : summary.Samples24h;

            // 4-metric stat strip
            var statGrid = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 0, -4, 12) };
            string currentText = selectedReading?.DisplayPercent ?? (samples.Count > 0 ? $"{samples[samples.Count - 1].Percent}%" : "—");
            string remText = selectedReading?.IsCharging == true
                ? Localizer.T("trend.charging_now")
                : (summary.EstimatedRemainingHours.HasValue ? Localizer.FormatDurationHours(summary.EstimatedRemainingHours.Value) : Localizer.T("trend.collecting"));
            string drainText = summary.DrainRatePerHour.HasValue
                ? Localizer.Tf("trend.rate_fmt", summary.DrainRatePerHour.Value)
                : "—";
            string hiLoText = (summary.MaxPercent.HasValue && summary.MinPercent.HasValue)
                ? $"{summary.MaxPercent.Value}% / {summary.MinPercent.Value}%"
                : "—";

            statGrid.Children.Add(BuildTrendStatTile(Localizer.T("trend.stat_current"), currentText, pal.GetBatteryBrush(selectedReading?.Percent, selectedReading?.IsCharging == true), pal));
            statGrid.Children.Add(BuildTrendStatTile(Localizer.T("trend.stat_remaining"), remText, pal.AccentSoftText, pal));
            statGrid.Children.Add(BuildTrendStatTile(Localizer.T("trend.stat_drain"), drainText, pal.TextPrimary, pal));
            statGrid.Children.Add(BuildTrendStatTile(Localizer.T("trend.stat_range"), hiLoText, pal.TextPrimary, pal));
            root.Children.Add(statGrid);

            // Vector Line Chart Card
            if (samples.Count < 2)
            {
                root.Children.Add(BuildTrendsEmptyCard(pal));
            }
            else
            {
                root.Children.Add(BuildTrendChartCard(samples, _trendRange7Days, pal));
            }

            return root;
        }

        private UIElement BuildTrendStatTile(string label, string value, Brush valueBrush, ThemePalette pal)
        {
            var stack = new StackPanel { Orientation = Orientation.Vertical };
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = pal.UiFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            stack.Children.Add(new TextBlock
            {
                Text = value,
                FontFamily = _theme == UiTheme.Telemetry ? pal.MonoFont : pal.UiFont,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = valueBrush,
                Margin = new Thickness(0, 4, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            return new Border
            {
                CornerRadius = new CornerRadius(pal.ControlRadius + 2),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(4),
                Child = stack
            };
        }

        private UIElement BuildTrendChartCard(IReadOnlyList<BatteryHistorySample> samples, bool range7Days, ThemePalette pal)
        {
            const double canvasW = 532.0;
            const double canvasH = 212.0;
            const double padL = 34.0;
            const double padR = 12.0;
            const double padT = 14.0;
            const double padB = 26.0;
            double plotW = canvasW - padL - padR;
            double plotH = canvasH - padT - padB;

            var canvas = new Canvas { Width = canvasW, Height = canvasH, ClipToBounds = true };

            // Horizontal percentage grid lines (0, 25, 50, 75, 100)
            for (int pct = 0; pct <= 100; pct += 25)
            {
                double y = padT + plotH * (1.0 - pct / 100.0);
                canvas.Children.Add(new Line
                {
                    X1 = padL,
                    X2 = padL + plotW,
                    Y1 = y,
                    Y2 = y,
                    Stroke = pal.DividerBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = pct == 0 ? null : new DoubleCollection { 3, 3 }
                });

                var lbl = new TextBlock
                {
                    Text = $"{pct}%",
                    FontFamily = pal.MonoFont,
                    FontSize = 9.5,
                    Foreground = pal.TextMuted
                };
                Canvas.SetLeft(lbl, 0);
                Canvas.SetTop(lbl, y - 6.5);
                canvas.Children.Add(lbl);
            }

            // Low battery threshold reference line
            double lowY = padT + plotH * (1.0 - _prefs.LowBatteryThreshold / 100.0);
            var lowLineBrush = new SolidColorBrush(Color.FromArgb(120, pal.LowColor.R, pal.LowColor.G, pal.LowColor.B));
            lowLineBrush.Freeze();
            canvas.Children.Add(new Line
            {
                X1 = padL,
                X2 = padL + plotW,
                Y1 = lowY,
                Y2 = lowY,
                Stroke = lowLineBrush,
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 4, 4 }
            });

            long minT = samples[0].UnixSeconds;
            long maxT = samples[samples.Count - 1].UnixSeconds;
            if (maxT <= minT) maxT = minT + 60;

            var points = new Point[samples.Count];
            for (int i = 0; i < samples.Count; i++)
            {
                double ratioX = (samples[i].UnixSeconds - minT) / (double)(maxT - minT);
                double x = padL + Math.Clamp(ratioX, 0, 1) * plotW;
                double y = padT + plotH * (1.0 - Math.Clamp(samples[i].Percent, 0, 100) / 100.0);
                points[i] = new Point(x, y);
            }

            // Soft area fill under curve
            var areaFig = new PathFigure { StartPoint = new Point(points[0].X, padT + plotH), IsClosed = true };
            for (int i = 0; i < points.Length; i++)
            {
                areaFig.Segments.Add(new LineSegment(points[i], false));
            }
            areaFig.Segments.Add(new LineSegment(new Point(points[points.Length - 1].X, padT + plotH), false));

            var areaGeom = new PathGeometry();
            areaGeom.Figures.Add(areaFig);
            areaGeom.Freeze();

            Color fillColor = pal.NormalColor;
            var areaBrush = new LinearGradientBrush(
                Color.FromArgb(72, fillColor.R, fillColor.G, fillColor.B),
                Color.FromArgb(4, fillColor.R, fillColor.G, fillColor.B),
                new Point(0, 0),
                new Point(0, 1));
            areaBrush.Freeze();
            canvas.Children.Add(new Path { Data = areaGeom, Fill = areaBrush });

            // Colored segments (blue for charging, amber for low, green for normal)
            var normalBrush = new SolidColorBrush(pal.NormalColor); normalBrush.Freeze();
            var chargeBrush = new SolidColorBrush(pal.ChargingColor); chargeBrush.Freeze();
            var lowBrush = new SolidColorBrush(pal.LowColor); lowBrush.Freeze();

            for (int i = 1; i < points.Length; i++)
            {
                BatteryHistorySample s = samples[i];
                Brush segBrush = s.IsCharging
                    ? chargeBrush
                    : (s.Percent <= _prefs.LowBatteryThreshold ? lowBrush : normalBrush);
                canvas.Children.Add(new Line
                {
                    X1 = points[i - 1].X,
                    Y1 = points[i - 1].Y,
                    X2 = points[i].X,
                    Y2 = points[i].Y,
                    Stroke = segBrush,
                    StrokeThickness = 2.2,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                });
            }

            // Interactive sample dots (decimated cleanly when > 36 samples)
            int step = Math.Max(1, samples.Count / 36);
            for (int i = 0; i < samples.Count; i++)
            {
                if (i != 0 && i != samples.Count - 1 && i % step != 0)
                {
                    continue;
                }
                BatteryHistorySample s = samples[i];
                Brush dotBrush = s.IsCharging
                    ? chargeBrush
                    : (s.Percent <= _prefs.LowBatteryThreshold ? lowBrush : normalBrush);

                var dot = new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = dotBrush,
                    Stroke = pal.CardBackground,
                    StrokeThickness = 1,
                    ToolTip = $"{s.TimestampUtc.ToLocalTime():MM-dd HH:mm} · {s.Percent}%{(s.IsCharging ? " ⚡" : "")}"
                };
                Canvas.SetLeft(dot, points[i].X - 3);
                Canvas.SetTop(dot, points[i].Y - 3);
                canvas.Children.Add(dot);
            }

            // Bottom X-axis time labels (Start / Mid / End)
            string timeFmt = range7Days ? "MM-dd" : "HH:mm";
            long midT = minT + (maxT - minT) / 2;
            AddAxisLabel(canvas, DateTimeOffset.FromUnixTimeSeconds(minT).ToLocalTime().ToString(timeFmt), padL, canvasH - 18, pal, HorizontalAlignment.Left);
            AddAxisLabel(canvas, DateTimeOffset.FromUnixTimeSeconds(midT).ToLocalTime().ToString(timeFmt), padL + plotW / 2 - 18, canvasH - 18, pal, HorizontalAlignment.Center);
            AddAxisLabel(canvas, DateTimeOffset.FromUnixTimeSeconds(maxT).ToLocalTime().ToString(timeFmt), padL + plotW - 36, canvasH - 18, pal, HorizontalAlignment.Right);

            var cardStack = new StackPanel { Orientation = Orientation.Vertical };
            cardStack.Children.Add(canvas);
            cardStack.Children.Add(new TextBlock
            {
                Text = Localizer.Tf("trend.points_fmt", samples.Count),
                FontFamily = pal.UiFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted,
                Margin = new Thickness(4, 6, 0, 0)
            });

            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 12, 12, 10),
                Child = cardStack
            };
        }

        private static void AddAxisLabel(Canvas canvas, string text, double left, double top, ThemePalette pal, HorizontalAlignment align)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontFamily = pal.MonoFont,
                FontSize = 9.5,
                Foreground = pal.TextMuted,
                HorizontalAlignment = align
            };
            Canvas.SetLeft(tb, left);
            Canvas.SetTop(tb, top);
            canvas.Children.Add(tb);
        }

        private UIElement BuildTrendsEmptyCard(ThemePalette pal)
        {
            var stack = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20, 42, 20, 42) };
            stack.Children.Add(new TextBlock
            {
                Text = Localizer.T("trend.no_data_title"),
                FontFamily = pal.UiFont,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = Localizer.T("trend.no_data_desc"),
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            });

            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Child = stack
            };
        }

        // ==================== TAB 3: PROTOCOLS ====================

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

                var header = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                var catPill = new Border
                {
                    CornerRadius = new CornerRadius(pal.ControlRadius),
                    Background = pal.AccentSoftBackground,
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(6, 0, 0, 0),
                    Child = new TextBlock
                    {
                        Text = proto.Category,
                        FontFamily = pal.UiFont,
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = pal.AccentSoftText
                    }
                };
                DockPanel.SetDock(catPill, Dock.Right);
                header.Children.Add(catPill);

                header.Children.Add(new TextBlock
                {
                    Text = proto.DisplayName,
                    FontFamily = pal.UiFont,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = pal.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                });
                stack.Children.Add(header);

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
                    Padding = new Thickness(11, 10, 11, 10),
                    Margin = new Thickness(4),
                    Child = stack
                });
            }

            return grid;
        }

        // ==================== TAB 4: SETTINGS ====================

        private UIElement BuildSettingsTab(ThemePalette pal)
        {
            var root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(0, 0, 8, 14)
            };

            // 1. Visual Theme
            root.Children.Add(SectionLabel(Localizer.T("set.sec_theme"), pal));
            var themeGrid = new UniformGrid { Columns = 3, Margin = new Thickness(-4, 0, -4, 14) };
            themeGrid.Children.Add(BuildThemePreviewCard(UiTheme.Obsidian, pal));
            themeGrid.Children.Add(BuildThemePreviewCard(UiTheme.Telemetry, pal));
            themeGrid.Children.Add(BuildThemePreviewCard(UiTheme.Studio, pal));
            root.Children.Add(themeGrid);

            // 2. Taskbar & Interaction Card
            root.Children.Add(SectionLabel(Localizer.T("set.sec_dock"), pal));
            var dockCardStack = new StackPanel { Orientation = Orientation.Vertical };

            // Dock Mode + Max items row
            var modeRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
            modeRow.Children.Add(MakeOptionPill(Localizer.T("dock.mode_inline_short"), _prefs.DockMode == DockMode.TaskbarInline, pal, () => ApplyDisplay(dockMode: DockMode.TaskbarInline)));
            modeRow.Children.Add(MakeOptionPill(Localizer.T("dock.mode_floating_short"), _prefs.DockMode == DockMode.AboveTaskbar, pal, () => ApplyDisplay(dockMode: DockMode.AboveTaskbar)));
            modeRow.Children.Add(MakeOptionPill(Localizer.T("dock.mode_tray_short"), _prefs.DockMode == DockMode.TrayOnly, pal, () => ApplyDisplay(dockMode: DockMode.TrayOnly)));
            dockCardStack.Children.Add(BuildInlineSettingRow(Localizer.T("set.dock_mode"), null, modeRow, pal, hasDivider: true));

            var maxRow = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (int n in AppPreferences.AllowedMaxStripItems)
            {
                int cap = n;
                maxRow.Children.Add(MakeOptionPill(Localizer.Tf("set.items_unit_fmt", n), _prefs.MaxStripItems == n, pal, () => ApplyDisplay(maxItems: cap)));
            }
            dockCardStack.Children.Add(BuildInlineSettingRow(Localizer.T("set.max_items"), null, maxRow, pal, hasDivider: true));

            // Target monitor selector
            WinForms.Screen[] screens = WinForms.Screen.AllScreens;
            var monWrap = new WrapPanel();
            monWrap.Children.Add(MakeOptionPill(
                Localizer.T("set.monitor_primary"),
                string.IsNullOrEmpty(_prefs.PreferredMonitorDevice),
                pal,
                () =>
                {
                    _prefs.SetStripPreferences(_prefs.CompactStrip, _prefs.HoverToOpenFlyout, string.Empty, _prefs.HorizontalOffsetPx);
                    _cb.OnPreferencesChanged(false);
                }));
            for (int i = 0; i < screens.Length; i++)
            {
                WinForms.Screen sc = screens[i];
                string devName = sc.DeviceName;
                string tag = sc.Primary ? Localizer.T("set.monitor_primary_tag") : string.Empty;
                string label = Localizer.Tf("set.monitor_item_fmt", i + 1, tag, sc.Bounds.Width, sc.Bounds.Height);
                bool active = string.Equals(_prefs.PreferredMonitorDevice, devName, StringComparison.OrdinalIgnoreCase);
                monWrap.Children.Add(MakeOptionPill(label, active, pal, () =>
                {
                    _prefs.SetStripPreferences(_prefs.CompactStrip, _prefs.HoverToOpenFlyout, devName, _prefs.HorizontalOffsetPx);
                    _cb.OnPreferencesChanged(false);
                }));
            }
            dockCardStack.Children.Add(BuildStackedSettingRow(Localizer.T("set.target_monitor"), null, monWrap, pal, hasDivider: true));

            // Horizontal offset & Reset floating pos
            var offsetControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            offsetControls.Children.Add(MakeStepBtn("-20", pal, () => AdjustHorizontalOffset(-20)));
            offsetControls.Children.Add(MakeStepBtn("-4", pal, () => AdjustHorizontalOffset(-4)));
            offsetControls.Children.Add(new TextBlock
            {
                Text = $"{(_prefs.HorizontalOffsetPx > 0 ? "+" : "")}{_prefs.HorizontalOffsetPx}px",
                FontFamily = pal.MonoFont,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary,
                Width = 52,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            offsetControls.Children.Add(MakeStepBtn("+4", pal, () => AdjustHorizontalOffset(+4)));
            offsetControls.Children.Add(MakeStepBtn("+20", pal, () => AdjustHorizontalOffset(+20)));
            if (_prefs.HorizontalOffsetPx != 0)
            {
                offsetControls.Children.Add(MakeOptionPill(Localizer.T("set.reset"), false, pal, () =>
                {
                    _prefs.SetStripPreferences(_prefs.CompactStrip, _prefs.HoverToOpenFlyout, _prefs.PreferredMonitorDevice, 0);
                    _cb.OnPreferencesChanged(false);
                }));
            }
            if (_prefs.FloatingLeftDip.HasValue || _prefs.FloatingTopDip.HasValue)
            {
                offsetControls.Children.Add(MakeOptionPill(Localizer.T("set.reset_float_pos"), false, pal, _cb.OnResetFloatingPosition));
            }
            dockCardStack.Children.Add(BuildStackedSettingRow(
                Localizer.T("set.h_offset"),
                _prefs.DockMode == DockMode.AboveTaskbar ? Localizer.T("set.float_drag_hint") : Localizer.T("set.h_offset_desc"),
                offsetControls,
                pal,
                hasDivider: true));

            dockCardStack.Children.Add(BuildToggleRow(
                Localizer.T("set.compact_strip"),
                Localizer.T("set.compact_strip_desc"),
                _prefs.CompactStrip,
                pal,
                hasDivider: true,
                onChanged: v =>
                {
                    _prefs.SetStripPreferences(v, _prefs.HoverToOpenFlyout, _prefs.PreferredMonitorDevice, _prefs.HorizontalOffsetPx);
                    _cb.OnPreferencesChanged(false);
                }));

            dockCardStack.Children.Add(BuildToggleRow(
                Localizer.T("set.hover_flyout"),
                Localizer.T("set.hover_flyout_desc"),
                _prefs.HoverToOpenFlyout,
                pal,
                hasDivider: false,
                onChanged: v =>
                {
                    _prefs.SetStripPreferences(_prefs.CompactStrip, v, _prefs.PreferredMonitorDevice, _prefs.HorizontalOffsetPx);
                    _cb.OnPreferencesChanged(false);
                }));

            root.Children.Add(WrapCard(dockCardStack, pal, bottomMargin: 14));

            // 3. Alerts & Data Policy Card
            root.Children.Add(SectionLabel(Localizer.T("set.sec_alerts"), pal));
            var alertCardStack = new StackPanel { Orientation = Orientation.Vertical };

            var intContainer = new StackPanel { Orientation = Orientation.Vertical };
            var intRow = new WrapPanel();
            bool isCustomActive = !_prefs.IsPresetInterval;
            bool showCustomEditor = _customIntervalOpen || isCustomActive;

            foreach (int sec in AppPreferences.PresetIntervalSeconds)
            {
                int capturedSec = sec;
                bool selected = !_customIntervalOpen && _prefs.RefreshIntervalSeconds == sec;
                intRow.Children.Add(MakeOptionPill(Localizer.FormatIntervalSeconds(sec), selected, pal, () =>
                {
                    _customIntervalOpen = false;
                    _customIntervalDraft = null;
                    _customIntervalHasFocus = false;
                    _customIntervalFocusPending = false;
                    ApplyDisplay(intervalSeconds: capturedSec);
                }));
            }

            string customLabel = isCustomActive
                ? Localizer.Tf("set.interval_custom_fmt", Localizer.FormatIntervalSeconds(_prefs.RefreshIntervalSeconds))
                : Localizer.T("set.interval_custom");
            intRow.Children.Add(MakeOptionPill(customLabel, showCustomEditor, pal, () =>
            {
                if (_customIntervalOpen && !isCustomActive)
                {
                    _customIntervalOpen = false;
                    _customIntervalDraft = null;
                    _customIntervalHasFocus = false;
                    _customIntervalFocusPending = false;
                }
                else
                {
                    _customIntervalOpen = true;
                    SyncCustomIntervalDraftFromPrefs();
                    _customIntervalFocusPending = true;
                }
                RebuildVisuals();
            }));
            intContainer.Children.Add(intRow);

            if (showCustomEditor)
            {
                if (_customIntervalDraft == null)
                {
                    SyncCustomIntervalDraftFromPrefs();
                }

                var customBar = new WrapPanel { Margin = new Thickness(0, 4, 0, 2), VerticalAlignment = VerticalAlignment.Center };
                var customBox = new TextBox
                {
                    Text = _customIntervalDraft ?? string.Empty,
                    Width = 64,
                    Height = 26,
                    FontFamily = pal.MonoFont,
                    FontSize = 11.5,
                    Padding = new Thickness(6, 3, 6, 3),
                    Margin = new Thickness(0, 0, 6, 4),
                    Background = pal.IconBadgeBackground,
                    Foreground = pal.TextPrimary,
                    CaretBrush = pal.TextPrimary,
                    BorderBrush = pal.AccentPrimary,
                    BorderThickness = new Thickness(1),
                    VerticalContentAlignment = VerticalAlignment.Center,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    MaxLength = 4
                };

                void CommitCustomInterval()
                {
                    string raw = customBox.Text.Trim();
                    if (!int.TryParse(raw, out int value) || value <= 0)
                    {
                        SyncCustomIntervalDraftFromPrefs();
                        RebuildVisuals();
                        return;
                    }

                    long rawSeconds = _customIntervalUseMinutes ? (long)value * 60L : value;
                    int clamped = AppPreferences.ClampRefreshIntervalSeconds((int)Math.Min(rawSeconds, AppPreferences.MaxRefreshIntervalSeconds));
                    _customIntervalHasFocus = false;
                    _customIntervalFocusPending = false;

                    if (Array.IndexOf(AppPreferences.PresetIntervalSeconds, clamped) >= 0)
                    {
                        _customIntervalOpen = false;
                        _customIntervalDraft = null;
                    }
                    else
                    {
                        _customIntervalOpen = true;
                        _customIntervalUseMinutes = clamped >= 60 && clamped % 60 == 0;
                        _customIntervalDraft = (_customIntervalUseMinutes ? clamped / 60 : clamped).ToString();
                    }

                    ApplyDisplay(intervalSeconds: clamped);
                }

                customBox.PreviewTextInput += (_, e) =>
                {
                    e.Handled = !e.Text.All(char.IsDigit);
                };
                customBox.TextChanged += (_, _) => _customIntervalDraft = customBox.Text;
                customBox.GotKeyboardFocus += (_, _) => _customIntervalHasFocus = true;
                customBox.LostKeyboardFocus += (_, _) => _customIntervalHasFocus = false;
                customBox.KeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        e.Handled = true;
                        CommitCustomInterval();
                    }
                };
                if (_customIntervalFocusPending)
                {
                    _customIntervalFocusPending = false;
                    customBox.Loaded += (_, _) =>
                    {
                        customBox.Focus();
                        customBox.SelectAll();
                    };
                }
                customBar.Children.Add(customBox);

                customBar.Children.Add(MakeOptionPill(Localizer.T("set.unit_sec"), !_customIntervalUseMinutes, pal, () =>
                {
                    if (_customIntervalUseMinutes)
                    {
                        _customIntervalUseMinutes = false;
                        _customIntervalDraft = customBox.Text;
                        RebuildVisuals();
                    }
                }));
                customBar.Children.Add(MakeOptionPill(Localizer.T("set.unit_min"), _customIntervalUseMinutes, pal, () =>
                {
                    if (!_customIntervalUseMinutes)
                    {
                        _customIntervalUseMinutes = true;
                        _customIntervalDraft = customBox.Text;
                        RebuildVisuals();
                    }
                }));

                Button applyBtn = VectorVisuals.CreatePillButton(
                    Localizer.T("set.interval_apply"),
                    pal,
                    activeOrPrimary: true,
                    onClick: CommitCustomInterval,
                    fontSize: 11,
                    padding: new Thickness(11, 5, 11, 5));
                applyBtn.Margin = new Thickness(2, 0, 8, 4);
                customBar.Children.Add(applyBtn);

                customBar.Children.Add(new TextBlock
                {
                    Text = Localizer.T("set.interval_hint"),
                    FontFamily = pal.UiFont,
                    FontSize = 10.5,
                    Foreground = pal.TextMuted,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 4)
                });

                intContainer.Children.Add(customBar);
            }

            alertCardStack.Children.Add(BuildStackedSettingRow(Localizer.T("set.refresh_interval"), null, intContainer, pal, hasDivider: true));

            var lowRow = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (int t in AppPreferences.AllowedLowThresholds)
            {
                int captured = t;
                lowRow.Children.Add(MakeOptionPill($"{t}%", _prefs.LowBatteryThreshold == t, pal, () => ApplyDisplay(lowThreshold: captured)));
            }
            alertCardStack.Children.Add(BuildInlineSettingRow(Localizer.T("set.low_threshold"), null, lowRow, pal, hasDivider: true));

            var cacheRow = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (int h in AppPreferences.AllowedOfflineCacheHours)
            {
                int captured = h;
                string label = h == 0 ? Localizer.T("set.cache_off") : Localizer.Tf("set.hours_fmt", h);
                cacheRow.Children.Add(MakeOptionPill(label, _prefs.OfflineCacheHours == h, pal, () =>
                {
                    _prefs.SetOfflineCacheHours(captured);
                    _cb.OnPreferencesChanged(false);
                }));
            }
            alertCardStack.Children.Add(BuildInlineSettingRow(Localizer.T("set.offline_cache"), null, cacheRow, pal, hasDivider: true));

            var alertModeRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            alertModeRow.Children.Add(MakeOptionPill(Localizer.T("set.alert_mode_toast"), _prefs.AlertMode == AlertDeliveryMode.ThemeToast, pal, () =>
            {
                _prefs.SetAlertMode(AlertDeliveryMode.ThemeToast);
                _cb.OnPreferencesChanged(false);
            }));
            alertModeRow.Children.Add(MakeOptionPill(Localizer.T("set.alert_mode_system"), _prefs.AlertMode == AlertDeliveryMode.WindowsNotification, pal, () =>
            {
                _prefs.SetAlertMode(AlertDeliveryMode.WindowsNotification);
                _cb.OnPreferencesChanged(false);
            }));
            alertModeRow.Children.Add(MakeOptionPill(Localizer.T("set.alert_mode_both"), _prefs.AlertMode == AlertDeliveryMode.Both, pal, () =>
            {
                _prefs.SetAlertMode(AlertDeliveryMode.Both);
                _cb.OnPreferencesChanged(false);
            }));
            Button testAlertBtn = VectorVisuals.CreatePillButton(
                Localizer.T("set.alert_test"),
                pal,
                activeOrPrimary: false,
                onClick: _cb.OnTestAlert,
                fontSize: 11,
                padding: new Thickness(10, 5, 10, 5));
            testAlertBtn.Margin = new Thickness(4, 0, 0, 4);
            alertModeRow.Children.Add(testAlertBtn);
            alertCardStack.Children.Add(BuildStackedSettingRow(Localizer.T("set.alert_mode"), Localizer.T("set.alert_mode_desc"), alertModeRow, pal, hasDivider: true));

            alertCardStack.Children.Add(BuildToggleRow(Localizer.T("set.low_notify"), string.Empty, _prefs.LowBatteryNotifications, pal, true, v =>
            {
                _prefs.SetAlertPreferences(v, _prefs.FullBatteryNotifications, _prefs.FullscreenDoNotDisturb, _prefs.AlertSoundEnabled);
                _cb.OnPreferencesChanged(false);
            }));
            alertCardStack.Children.Add(BuildToggleRow(Localizer.T("set.full_notify"), string.Empty, _prefs.FullBatteryNotifications, pal, true, v =>
            {
                _prefs.SetAlertPreferences(_prefs.LowBatteryNotifications, v, _prefs.FullscreenDoNotDisturb, _prefs.AlertSoundEnabled);
                _cb.OnPreferencesChanged(false);
            }));
            alertCardStack.Children.Add(BuildToggleRow(Localizer.T("set.fullscreen_dnd"), string.Empty, _prefs.FullscreenDoNotDisturb, pal, true, v =>
            {
                _prefs.SetAlertPreferences(_prefs.LowBatteryNotifications, _prefs.FullBatteryNotifications, v, _prefs.AlertSoundEnabled);
                _cb.OnPreferencesChanged(false);
            }));
            alertCardStack.Children.Add(BuildToggleRow(Localizer.T("set.alert_sound"), string.Empty, _prefs.AlertSoundEnabled, pal, true, v =>
            {
                _prefs.SetAlertPreferences(_prefs.LowBatteryNotifications, _prefs.FullBatteryNotifications, _prefs.FullscreenDoNotDisturb, v);
                _cb.OnPreferencesChanged(false);
            }));
            alertCardStack.Children.Add(BuildToggleRow(Localizer.T("set.show_sys_batt"), string.Empty, _prefs.ShowSystemBattery, pal, false, v => ApplyDisplay(showSystemBattery: v)));

            root.Children.Add(WrapCard(alertCardStack, pal, bottomMargin: 14));

            // 4. Language, Startup & Updates Card
            root.Children.Add(SectionLabel(Localizer.T("set.sec_system"), pal));
            var sysCardStack = new StackPanel { Orientation = Orientation.Vertical };

            var langWrap = new WrapPanel();
            langWrap.Children.Add(MakeOptionPill(Localizer.T("set.lang_auto"), _prefs.Language == AppLanguage.Auto, pal, () => _cb.OnSelectLanguage(AppLanguage.Auto)));
            langWrap.Children.Add(MakeOptionPill("简体中文", _prefs.Language == AppLanguage.ZhCn, pal, () => _cb.OnSelectLanguage(AppLanguage.ZhCn)));
            langWrap.Children.Add(MakeOptionPill("繁體中文", _prefs.Language == AppLanguage.ZhTw, pal, () => _cb.OnSelectLanguage(AppLanguage.ZhTw)));
            langWrap.Children.Add(MakeOptionPill("English", _prefs.Language == AppLanguage.En, pal, () => _cb.OnSelectLanguage(AppLanguage.En)));
            langWrap.Children.Add(MakeOptionPill("日本語", _prefs.Language == AppLanguage.Ja, pal, () => _cb.OnSelectLanguage(AppLanguage.Ja)));
            sysCardStack.Children.Add(BuildStackedSettingRow(Localizer.T("set.language"), null, langWrap, pal, hasDivider: true));

            sysCardStack.Children.Add(BuildToggleRow(Localizer.T("set.launch_login"), string.Empty, _prefs.LaunchAtLogin, pal, true, v => _prefs.SetLaunchAtLogin(v)));
            sysCardStack.Children.Add(BuildToggleRow(Localizer.T("set.auto_update"), string.Empty, _prefs.AutoCheckUpdates, pal, true, v => _prefs.SetAutoCheckUpdates(v)));

            // Update check action bar
            var updRow = new DockPanel { Margin = new Thickness(0, 10, 0, 10) };
            var updBtns = new StackPanel { Orientation = Orientation.Horizontal };
            if (_lastUpdateResult?.Status == UpdateCheckStatus.UpdateAvailable && !string.IsNullOrWhiteSpace(_lastUpdateResult.ReleaseUrl))
            {
                string url = _lastUpdateResult.ReleaseUrl;
                Button dlBtn = VectorVisuals.CreatePillButton(Localizer.T("alert.update_action"), pal, true, () => _cb.OnOpenUrl(url), 11.5, new Thickness(11, 5, 11, 5));
                dlBtn.Margin = new Thickness(0, 0, 6, 0);
                updBtns.Children.Add(dlBtn);
            }
            Button chkBtn = VectorVisuals.CreatePillButton(
                _checkingUpdate ? Localizer.T("set.checking_update") : Localizer.T("set.check_update_now"),
                pal,
                activeOrPrimary: false,
                onClick: _cb.OnCheckUpdates,
                fontSize: 11.5,
                padding: new Thickness(11, 5, 11, 5));
            chkBtn.IsEnabled = !_checkingUpdate;
            updBtns.Children.Add(chkBtn);
            DockPanel.SetDock(updBtns, Dock.Right);
            updRow.Children.Add(updBtns);

            string updStatusText = _checkingUpdate
                ? Localizer.T("set.checking_update")
                : _lastUpdateResult?.Status switch
                {
                    UpdateCheckStatus.UpdateAvailable => Localizer.Tf("set.update_available_fmt", _lastUpdateResult.LatestTag ?? ""),
                    UpdateCheckStatus.UpToDate => Localizer.Tf("set.update_up_to_date_fmt", _lastUpdateResult.CurrentVersion),
                    UpdateCheckStatus.Failed => Localizer.T("set.update_failed"),
                    _ => $"VoltDock v{UpdateChecker.GetCurrentVersionString()}"
                };

            var updLabels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            updLabels.Children.Add(new TextBlock
            {
                Text = updStatusText,
                FontFamily = pal.UiFont,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = _lastUpdateResult?.Status == UpdateCheckStatus.UpdateAvailable ? pal.AccentSoftText : pal.TextPrimary
            });
            if (_lastUpdateResult?.Status == UpdateCheckStatus.UpdateAvailable && !string.IsNullOrWhiteSpace(_lastUpdateResult.Highlights))
            {
                updLabels.Children.Add(new TextBlock
                {
                    Text = _lastUpdateResult.Highlights,
                    FontFamily = pal.UiFont,
                    FontSize = 10.5,
                    Foreground = pal.TextMuted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 8, 0)
                });
            }
            updRow.Children.Add(updLabels);
            sysCardStack.Children.Add(updRow);

            root.Children.Add(WrapCard(sysCardStack, pal, bottomMargin: 10));

            root.Children.Add(new TextBlock
            {
                Text = Localizer.Tf("set.version_footer_fmt", UpdateChecker.GetCurrentVersionString()),
                FontFamily = pal.UiFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted,
                Margin = new Thickness(4, 2, 0, ThemePalette.HasEmbeddedMiSans ? 2 : 4)
            });

            if (ThemePalette.HasEmbeddedMiSans)
            {
                root.Children.Add(new TextBlock
                {
                    Text = Localizer.T("set.font_notice_misans"),
                    FontFamily = pal.UiFont,
                    FontSize = 10,
                    Foreground = pal.TextMuted,
                    Opacity = 0.85,
                    Margin = new Thickness(4, 0, 0, 4)
                });
            }

            return root;
        }

        // ==================== TAB 5: HELP & GUIDE ====================

        private UIElement BuildHelpTab(ThemePalette pal)
        {
            var root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(0, 0, 8, 14)
            };

            // 1. Device Card Button Legend (2-column visual badge grid)
            root.Children.Add(SectionLabel(Localizer.T("help.sec_card_buttons"), pal));
            var btnGrid = new UniformGrid { Columns = 2, Margin = new Thickness(-4, 0, -4, 14) };
            btnGrid.Children.Add(BuildHelpLegendCard(
                VectorVisuals.CreateDeviceIcon(DeviceKind.Mouse, 15, pal.IconStroke),
                Localizer.T("help.btn_icon_title"),
                Localizer.T("help.btn_icon_desc"),
                pal));
            btnGrid.Children.Add(BuildHelpLegendCard(
                MakeSymbolBadge("★ / ☆", pal, accent: true),
                Localizer.T("help.btn_pin_title"),
                Localizer.T("help.btn_pin_desc"),
                pal));
            btnGrid.Children.Add(BuildHelpLegendCard(
                MakeSymbolBadge("←  →", pal, accent: false),
                Localizer.T("help.btn_order_title"),
                Localizer.T("help.btn_order_desc"),
                pal));
            btnGrid.Children.Add(BuildHelpLegendCard(
                MakeSymbolBadge("✎", pal, accent: false),
                Localizer.T("help.btn_rename_title"),
                Localizer.T("help.btn_rename_desc"),
                pal));
            btnGrid.Children.Add(BuildHelpLegendCard(
                MakeSymbolBadge("📈", pal, accent: false),
                Localizer.T("help.btn_trend_title"),
                Localizer.T("help.btn_trend_desc"),
                pal));
            btnGrid.Children.Add(BuildHelpLegendCard(
                MakeSymbolBadge("⊘", pal, accent: false),
                Localizer.T("help.btn_hide_title"),
                Localizer.T("help.btn_hide_desc"),
                pal));
            btnGrid.Children.Add(BuildHelpLegendCard(
                MakeSymbolBadge("✕", pal, accent: false),
                Localizer.T("help.btn_forget_title"),
                Localizer.T("help.btn_forget_desc"),
                pal));
            root.Children.Add(btnGrid);

            // 2. Taskbar Mouse Actions & Keyboard Shortcuts
            root.Children.Add(SectionLabel(Localizer.T("help.sec_interactions"), pal));
            var interStack = new StackPanel { Orientation = Orientation.Vertical };
            interStack.Children.Add(BuildHelpActionRow(Localizer.T("help.act_click_badge"), Localizer.T("help.act_click_desc"), pal, hasDivider: true));
            interStack.Children.Add(BuildHelpActionRow(Localizer.T("help.act_dbl_badge"), Localizer.T("help.act_dbl_desc"), pal, hasDivider: true));
            interStack.Children.Add(BuildHelpActionRow(Localizer.T("help.act_right_badge"), Localizer.T("help.act_right_desc"), pal, hasDivider: true));
            interStack.Children.Add(BuildHelpActionRow(Localizer.T("help.act_drag_badge"), Localizer.T("help.act_drag_desc"), pal, hasDivider: true));
            interStack.Children.Add(BuildHelpActionRow(Localizer.T("help.act_keys_badge"), Localizer.T("help.act_keys_desc"), pal, hasDivider: false));
            root.Children.Add(WrapCard(interStack, pal, bottomMargin: 14));

            // 3. Status Colors, Sleep Cache & Runtime Explanation
            root.Children.Add(SectionLabel(Localizer.T("help.sec_status"), pal));
            var statusStack = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 8, 0, 8) };

            var swatches = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            swatches.Children.Add(BuildColorChip(pal.NormalColor, Localizer.T("help.st_normal"), pal));
            swatches.Children.Add(BuildColorChip(pal.LowColor, Localizer.T("help.st_low"), pal));
            swatches.Children.Add(BuildColorChip(pal.CriticalColor, Localizer.T("help.st_crit"), pal));
            swatches.Children.Add(BuildColorChip(pal.ChargingColor, Localizer.T("help.st_chg"), pal));
            swatches.Children.Add(BuildColorChip(ThemePalette.Hex("#64748B"), Localizer.T("help.st_sleep"), pal, dimmed: true));
            statusStack.Children.Add(swatches);

            foreach (string key in new[] { "help.st_detail_1", "help.st_detail_2", "help.st_detail_3" })
            {
                statusStack.Children.Add(new TextBlock
                {
                    Text = Localizer.T(key),
                    FontFamily = pal.UiFont,
                    FontSize = 11,
                    Foreground = pal.TextSecondary,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 17,
                    Margin = new Thickness(0, 0, 0, 5)
                });
            }
            root.Children.Add(WrapCard(statusStack, pal, bottomMargin: 14));

            // 4. FAQ & Quick Action Buttons
            root.Children.Add(SectionLabel(Localizer.T("help.sec_faq"), pal));
            var faqStack = new StackPanel { Orientation = Orientation.Vertical };
            faqStack.Children.Add(BuildFaqRow(Localizer.T("help.faq_1_q"), Localizer.T("help.faq_1_a"), pal, hasDivider: true));
            faqStack.Children.Add(BuildFaqRow(Localizer.T("help.faq_2_q"), Localizer.T("help.faq_2_a"), pal, hasDivider: true));
            faqStack.Children.Add(BuildFaqRow(Localizer.T("help.faq_3_q"), Localizer.T("help.faq_3_a"), pal, hasDivider: true));

            var quickLinks = new WrapPanel { Margin = new Thickness(0, 10, 0, 8) };
            Button diagBtn = VectorVisuals.CreatePillButton(Localizer.T("app.export_diag"), pal, true, _cb.OnExportDiagnostics, 11, new Thickness(11, 5, 11, 5));
            diagBtn.Margin = new Thickness(0, 0, 6, 4);
            quickLinks.Children.Add(diagBtn);

            Button setBtn = VectorVisuals.CreatePillButton(Localizer.T("help.go_settings"), pal, false, () =>
            {
                _activeTab = NavTab.Settings;
                RebuildVisuals();
            }, 11, new Thickness(11, 5, 11, 5));
            setBtn.Margin = new Thickness(0, 0, 6, 4);
            quickLinks.Children.Add(setBtn);

            Button protoBtn = VectorVisuals.CreatePillButton(Localizer.T("help.go_protocols"), pal, false, () =>
            {
                _activeTab = NavTab.Protocols;
                RebuildVisuals();
            }, 11, new Thickness(11, 5, 11, 5));
            protoBtn.Margin = new Thickness(0, 0, 6, 4);
            quickLinks.Children.Add(protoBtn);

            faqStack.Children.Add(quickLinks);
            root.Children.Add(WrapCard(faqStack, pal, bottomMargin: 6));

            return root;
        }

        private UIElement BuildHelpLegendCard(UIElement badge, string title, string desc, ThemePalette pal)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var badgeBox = new Border
            {
                MinWidth = 34,
                Height = 30,
                CornerRadius = new CornerRadius(pal.ControlRadius),
                Background = pal.IconBadgeBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 0, 7, 0),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new Grid { Children = { badge }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Grid.SetColumn(badgeBox, 0);
            grid.Children.Add(badgeBox);

            var textCol = new StackPanel { Orientation = Orientation.Vertical };
            textCol.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = pal.UiFont,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary
            });
            textCol.Children.Add(new TextBlock
            {
                Text = desc,
                FontFamily = pal.UiFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 15,
                Margin = new Thickness(0, 2.5, 0, 0)
            });
            Grid.SetColumn(textCol, 1);
            grid.Children.Add(textCol);

            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(4),
                Child = grid
            };
        }

        private static TextBlock MakeSymbolBadge(string symbol, ThemePalette pal, bool accent)
        {
            return new TextBlock
            {
                Text = symbol,
                FontFamily = pal.MonoFont,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = accent ? pal.AccentSoftText : pal.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
        }

        private static UIElement BuildHelpActionRow(string badgeText, string desc, ThemePalette pal, bool hasDivider)
        {
            var container = new StackPanel();
            var grid = new Grid { Margin = new Thickness(0, 8, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var pill = new Border
            {
                CornerRadius = new CornerRadius(pal.ControlRadius),
                Background = pal.AccentSoftBackground,
                Padding = new Thickness(8, 3, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = badgeText,
                    FontFamily = pal.UiFont,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = pal.AccentSoftText
                }
            };
            Grid.SetColumn(pill, 0);
            grid.Children.Add(pill);

            var descTb = new TextBlock
            {
                Text = desc,
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 17,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(descTb, 1);
            grid.Children.Add(descTb);

            container.Children.Add(grid);
            if (hasDivider)
            {
                container.Children.Add(new Border { Height = 1, Background = pal.DividerBrush });
            }
            return container;
        }

        private static UIElement BuildColorChip(Color color, string label, ThemePalette pal, bool dimmed = false)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = brush,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = dimmed ? pal.TextMuted : pal.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            return new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = pal.IconBadgeBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 3, 9, 3),
                Margin = new Thickness(0, 0, 6, 5),
                Opacity = dimmed ? 0.68 : 1.0,
                Child = row
            };
        }

        private static UIElement BuildFaqRow(string question, string answer, ThemePalette pal, bool hasDivider)
        {
            var container = new StackPanel();
            var body = new StackPanel { Margin = new Thickness(0, 9, 0, 9) };
            body.Children.Add(new TextBlock
            {
                Text = question,
                FontFamily = pal.UiFont,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary
            });
            body.Children.Add(new TextBlock
            {
                Text = answer,
                FontFamily = pal.UiFont,
                FontSize = 11,
                Foreground = pal.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 16.5,
                Margin = new Thickness(0, 3, 0, 0)
            });
            container.Children.Add(body);

            if (hasDivider)
            {
                container.Children.Add(new Border { Height = 1, Background = pal.DividerBrush });
            }
            return container;
        }

        private void AdjustHorizontalOffset(int delta)
        {
            int next = Math.Clamp(_prefs.HorizontalOffsetPx + delta, AppPreferences.MinHorizontalOffsetPx, AppPreferences.MaxHorizontalOffsetPx);
            _prefs.SetStripPreferences(_prefs.CompactStrip, _prefs.HoverToOpenFlyout, _prefs.PreferredMonitorDevice, next);
            _cb.OnPreferencesChanged(false);
        }

        private static Border WrapCard(UIElement child, ThemePalette pal, double bottomMargin)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(pal.CardRadius),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 4, 14, 4),
                Margin = new Thickness(0, 0, 0, bottomMargin),
                Child = child
            };
        }

        private static UIElement BuildInlineSettingRow(string title, string? desc, UIElement rightControl, ThemePalette pal, bool hasDivider)
        {
            var container = new StackPanel();
            var row = new DockPanel { Margin = new Thickness(0, 9, 0, 9) };
            DockPanel.SetDock(rightControl, Dock.Right);
            row.Children.Add(rightControl);

            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            labels.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = pal.UiFont,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary
            });
            if (!string.IsNullOrWhiteSpace(desc))
            {
                labels.Children.Add(new TextBlock
                {
                    Text = desc,
                    FontFamily = pal.UiFont,
                    FontSize = 10.5,
                    Foreground = pal.TextMuted,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            row.Children.Add(labels);
            container.Children.Add(row);

            if (hasDivider)
            {
                container.Children.Add(new Border { Height = 1, Background = pal.DividerBrush });
            }
            return container;
        }

        private static UIElement BuildStackedSettingRow(string title, string? desc, UIElement controls, ThemePalette pal, bool hasDivider)
        {
            var container = new StackPanel();
            var body = new StackPanel { Margin = new Thickness(0, 9, 0, 9) };
            body.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = pal.UiFont,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary
            });
            if (!string.IsNullOrWhiteSpace(desc))
            {
                body.Children.Add(new TextBlock
                {
                    Text = desc,
                    FontFamily = pal.UiFont,
                    FontSize = 10.5,
                    Foreground = pal.TextMuted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            if (controls is FrameworkElement fe)
            {
                fe.Margin = new Thickness(0, 7, 0, 0);
            }
            body.Children.Add(controls);
            container.Children.Add(body);

            if (hasDivider)
            {
                container.Children.Add(new Border { Height = 1, Background = pal.DividerBrush });
            }
            return container;
        }

        private static Button MakeStepBtn(string text, ThemePalette pal, Action onClick)
        {
            Button btn = VectorVisuals.CreatePillButton(text, pal, false, onClick, 11, new Thickness(8, 4, 8, 4), useMono: true);
            btn.Margin = new Thickness(0, 0, 4, 0);
            return btn;
        }

        private UIElement BuildThemePreviewCard(UiTheme targetTheme, ThemePalette currentPal)
        {
            ThemePalette sample = ThemePalette.Get(targetTheme);
            bool selected = _theme == targetTheme;
            string tagline = targetTheme switch
            {
                UiTheme.Telemetry => Localizer.T("set.theme_telemetry_tag"),
                UiTheme.Studio => Localizer.T("set.theme_studio_tag"),
                _ => Localizer.T("set.theme_obsidian_tag")
            };

            var inner = new StackPanel { Orientation = Orientation.Vertical };

            var previewSurface = new Border
            {
                Height = 42,
                CornerRadius = new CornerRadius(7),
                Background = sample.WindowBackground,
                BorderBrush = sample.WindowBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 7)
            };

            var previewGrid = new Grid();
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            previewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            if (targetTheme == UiTheme.Telemetry)
            {
                var ledStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var topLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                topLine.Children.Add(new Border { Width = 14, Height = 7, CornerRadius = new CornerRadius(2), Background = sample.AccentPrimary, Margin = new Thickness(0, 0, 6, 0) });
                topLine.Children.Add(new TextBlock { Text = "97%", FontFamily = sample.MonoFont, FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(sample.NormalColor) });
                ledStack.Children.Add(topLine);
                ledStack.Children.Add(VectorVisuals.CreateLedBar(78, false, 8, 4.5, sample));
                Grid.SetColumnSpan(ledStack, 2);
                previewGrid.Children.Add(ledStack);
            }
            else
            {
                FrameworkElement miniRing = VectorVisuals.CreateBatteryRing(84, false, 26, 2.8, sample);
                miniRing.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(miniRing, 0);
                previewGrid.Children.Add(miniRing);

                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                lines.Children.Add(new Border { Height = 5.5, Width = 50, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Background = sample.TextPrimary, Opacity = 0.85, Margin = new Thickness(0, 0, 0, 4) });
                lines.Children.Add(new Border { Height = 4.5, Width = 34, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2.5), Background = new SolidColorBrush(sample.NormalColor) });
                Grid.SetColumn(lines, 1);
                previewGrid.Children.Add(lines);
            }

            previewSurface.Child = previewGrid;
            inner.Children.Add(previewSurface);

            var head = new DockPanel();
            if (selected)
            {
                var activeBadge = new TextBlock
                {
                    Text = "✓",
                    FontFamily = currentPal.UiFont,
                    FontSize = 11.5,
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
                Text = tagline,
                FontFamily = currentPal.UiFont,
                FontSize = 10,
                Foreground = currentPal.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });

            var card = new Border
            {
                CornerRadius = new CornerRadius(currentPal.CardRadius),
                Background = selected ? currentPal.CardHoverBackground : currentPal.CardBackground,
                BorderBrush = selected ? currentPal.AccentPrimary : currentPal.CardBorder,
                BorderThickness = new Thickness(selected ? 1.8 : 1),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(4),
                Cursor = Cursors.Hand,
                Child = inner
            };

            card.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (_theme != targetTheme)
                {
                    _cb.OnSelectTheme(targetTheme);
                }
            };

            return card;
        }

        private UIElement BuildToggleRow(string title, string desc, bool isChecked, ThemePalette pal, bool hasDivider, Action<bool> onChanged)
        {
            var container = new StackPanel();
            var row = new DockPanel { Margin = new Thickness(0, 9, 0, 9) };

            Border toggle = VectorVisuals.CreateToggleSwitch(isChecked, pal, onChanged);
            toggle.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(toggle, Dock.Right);
            row.Children.Add(toggle);

            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            labels.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = pal.UiFont,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary
            });
            if (!string.IsNullOrWhiteSpace(desc))
            {
                labels.Children.Add(new TextBlock
                {
                    Text = desc,
                    FontFamily = pal.UiFont,
                    FontSize = 10.5,
                    Foreground = pal.TextMuted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            row.Children.Add(labels);
            container.Children.Add(row);

            if (hasDivider)
            {
                container.Children.Add(new Border { Height = 1, Background = pal.DividerBrush });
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
                fontSize: 11,
                padding: new Thickness(10, 5, 10, 5));
            btn.Margin = new Thickness(0, 0, 5, 4);
            return btn;
        }

        private void SyncCustomIntervalDraftFromPrefs()
        {
            int sec = _prefs.RefreshIntervalSeconds;
            if (sec >= 60 && sec % 60 == 0)
            {
                _customIntervalUseMinutes = true;
                _customIntervalDraft = (sec / 60).ToString();
            }
            else
            {
                _customIntervalUseMinutes = false;
                _customIntervalDraft = sec.ToString();
            }
        }

        private void ApplyDisplay(
            int? intervalSeconds = null,
            int? lowThreshold = null,
            DockMode? dockMode = null,
            int? maxItems = null,
            bool? showSystemBattery = null,
            bool? lowNotify = null)
        {
            bool sysToggled = showSystemBattery.HasValue && showSystemBattery.Value != _prefs.ShowSystemBattery;
            _prefs.SaveDisplay(
                intervalSeconds ?? _prefs.RefreshIntervalSeconds,
                lowThreshold ?? _prefs.LowBatteryThreshold,
                dockMode ?? _prefs.DockMode,
                maxItems ?? _prefs.MaxStripItems,
                showSystemBattery ?? _prefs.ShowSystemBattery,
                lowNotify ?? _prefs.LowBatteryNotifications);
            _cb.OnPreferencesChanged(sysToggled);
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
