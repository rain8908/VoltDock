using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;
using VoltDock.UI;
using DrawingIcon = System.Drawing.Icon;
using DrawingPoint = System.Drawing.Point;
using DrawingRect = System.Drawing.Rectangle;
using DrawingSize = System.Drawing.Size;
using WinForms = System.Windows.Forms;

namespace VoltDock
{
    public sealed class VoltDockApplication : IDisposable
    {
        private readonly Application _wpfApp;
        private readonly bool _demoMode;
        private readonly AppPreferences _prefs;
        private readonly BatteryHistoryStore _history;
        private readonly WinForms.NotifyIcon _tray;

        private readonly DockStripWindow _strip;
        private readonly QuickFlyoutWindow _quickFlyout;
        private readonly ControlCenterWindow _controlCenter;
        private readonly TrayMenuWindow _trayMenu;
        private readonly AlertToastWindow _alertToast;

        private readonly DispatcherTimer _pollTimer = new();
        private readonly DispatcherTimer _hotplugDebounce = new();
        private readonly DispatcherTimer _layoutTimer = new();
        private readonly DispatcherTimer _clickDisambig = new();
        private readonly DispatcherTimer _hoverOpenTimer = new();
        private readonly DispatcherTimer _hoverCloseTimer = new();
        private readonly DispatcherTimer _startupUpdateTimer = new();

        private DrawingIcon _currentTrayIcon;
        private BatteryReading[] _liveReadings = Array.Empty<BatteryReading>();
        private BatteryReading[] _visibleReadings = Array.Empty<BatteryReading>();
        private BatteryReading[] _hiddenReadings = Array.Empty<BatteryReading>();
        private BatteryReading[] _summary = Array.Empty<BatteryReading>();

        private readonly HashSet<string> _notifiedLowDevices = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _wasChargingNotFull = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _notifiedFullDevices = new(StringComparer.OrdinalIgnoreCase);
        private readonly InstanceSignalListener? _instanceListener;
        private Action? _lastBalloonAction;

        private bool _refreshing;
        private bool _checkingUpdates;
        private bool _closing;
        private bool _inspectingTaskbar;
        private bool _forceDockRescan;
        private bool _wasFullscreen;
        private bool _saveErrorNotified;
        private int _scanGeneration;
        private string? _lastScanError;

        private bool _pointerInStrip;
        private bool _pointerInFlyout;
        private bool _flyoutOpenedByHover;

        private bool _pendingClickFromTray;
        private DrawingPoint _pendingClickPos;
        private int _pendingClickTick;

        private DateTime? _lastRefresh;
        private DateTime _lastDockScanUtc;
        private TaskbarBandSnapshot? _lastDockSnapshot;
        private DrawingSize _lastScannedStripSize;

        public VoltDockApplication(Application wpfApp, bool demoMode, UiTheme? overrideTheme = null, AppLanguage? overrideLang = null)
        {
            _wpfApp = wpfApp;
            _demoMode = demoMode;
            _prefs = new AppPreferences(demoMode);
            if (overrideTheme.HasValue)
            {
                _prefs.SetTheme(overrideTheme.Value);
            }
            if (overrideLang.HasValue)
            {
                _prefs.SetLanguage(overrideLang.Value);
            }
            ThemePalette.LowBatteryThreshold = _prefs.LowBatteryThreshold;
            _history = new BatteryHistoryStore(_prefs.DataDirectory, demoMode);

            _currentTrayIcon = ThemePalette.CreateProgrammaticTrayIcon(_prefs.Theme, null, false);
            _tray = new WinForms.NotifyIcon
            {
                Text = Localizer.T("app.title"),
                Icon = _currentTrayIcon,
                Visible = true
            };
            _tray.MouseUp += (_, e) =>
            {
                if (e.Button == WinForms.MouseButtons.Left)
                {
                    _wpfApp.Dispatcher.BeginInvoke(new Action(() => HandlePrimaryClick(fromTray: true)));
                }
                else if (e.Button == WinForms.MouseButtons.Right)
                {
                    _wpfApp.Dispatcher.BeginInvoke(new Action(ShowContextMenuAtCursor));
                }
            };
            _tray.BalloonTipClicked += (_, _) =>
            {
                Action? act = _lastBalloonAction;
                if (act != null)
                {
                    _wpfApp.Dispatcher.BeginInvoke(act);
                }
            };

            _alertToast = new AlertToastWindow();
            _alertToast.ApplyTheme(_prefs.Theme);

            _trayMenu = new TrayMenuWindow(
                () => _visibleReadings.Count(r => !r.IsOfflineCached),
                () => OpenPanel(controlCenter: false),
                () => OpenPanel(controlCenter: true),
                SelectTheme,
                TriggerRefresh,
                ExportDiagnostics,
                ExitApplication);
            _trayMenu.ApplyTheme(_prefs.Theme);

            _strip = new DockStripWindow(demoMode, () => _summary);
            _strip.SetCompact(_prefs.CompactStrip);
            _strip.ApplyTheme(_prefs.Theme);
            _strip.EnsureNativeHandle();

            _quickFlyout = new QuickFlyoutWindow(
                demoMode,
                () => _summary,
                r => _history.EstimateDischarge(r.Id, r).RemainingHours,
                TriggerRefresh,
                () => OpenPanel(controlCenter: true));
            _quickFlyout.ApplyTheme(_prefs.Theme);
            _quickFlyout.BoundsNeedReanchor += (_, _) =>
            {
                WinForms.Screen? target = ResolveTargetScreen();
                if (target != null && _quickFlyout.IsVisible)
                {
                    AnchorPopup(_quickFlyout, QuickFlyoutWindow.ShadowGutter, target.WorkingArea);
                }
            };
            _quickFlyout.PointerEntered += (_, _) =>
            {
                _pointerInFlyout = true;
                _hoverCloseTimer.Stop();
            };
            _quickFlyout.PointerLeft += (_, _) =>
            {
                _pointerInFlyout = false;
                if (_flyoutOpenedByHover && !_pointerInStrip)
                {
                    _hoverCloseTimer.Stop();
                    _hoverCloseTimer.Start();
                }
            };

            _controlCenter = new ControlCenterWindow(
                demoMode,
                _prefs,
                new ControlCenterCallbacks
                {
                    VisibleReadingsProvider = () => _visibleReadings,
                    HiddenReadingsProvider = () => _hiddenReadings,
                    HistoryStore = _history,
                    OnRefresh = TriggerRefresh,
                    OnExportDiagnostics = ExportDiagnostics,
                    OnSwitchToFlyout = () => OpenPanel(controlCenter: false),
                    OnSelectTheme = SelectTheme,
                    OnSelectLanguage = SelectLanguage,
                    OnPreferencesChanged = OnPreferencesChanged,
                    OnResetFloatingPosition = ResetFloatingPosition,
                    OnTogglePin = ToggleDevicePin,
                    OnRenameDevice = RenameDevice,
                    OnSetDeviceKind = SetDeviceKind,
                    OnSetDeviceHidden = SetDeviceHidden,
                    OnMoveDeviceOrder = MoveDeviceOrder,
                    OnForgetOfflineDevice = ForgetOfflineDevice,
                    OnClearDeviceHistory = ClearDeviceHistory,
                    OnCheckUpdates = () => _ = CheckForUpdatesAsync(silent: false),
                    OnOpenUrl = OpenExternalUrl,
                    OnTestAlert = SendTestAlert
                });

            _strip.PrimaryClicked += (_, _) => HandlePrimaryClick(fromTray: false);
            _strip.ContextMenuRequested += (_, _) => ShowContextMenuAtCursor();
            _strip.HoverEntered += (_, _) =>
            {
                _pointerInStrip = true;
                _hoverCloseTimer.Stop();
                if (_prefs.HoverToOpenFlyout && !_trayMenu.IsVisible && !_controlCenter.IsVisible && !_strip.IsDragging && !_quickFlyout.IsVisible)
                {
                    _hoverOpenTimer.Stop();
                    _hoverOpenTimer.Start();
                }
            };
            _strip.HoverLeft += (_, _) =>
            {
                _pointerInStrip = false;
                _hoverOpenTimer.Stop();
                if (_flyoutOpenedByHover && _quickFlyout.IsVisible && !_pointerInFlyout)
                {
                    _hoverCloseTimer.Stop();
                    _hoverCloseTimer.Start();
                }
            };
            _strip.FloatingDragged += OnStripFloatingDragged;
            _strip.HardwareChanged += (_, _) =>
            {
                if (!_demoMode && !_closing)
                {
                    _hotplugDebounce.Stop();
                    _hotplugDebounce.Start();
                }
            };

            _clickDisambig.Interval = TimeSpan.FromMilliseconds(WinForms.SystemInformation.DoubleClickTime + 25);
            _clickDisambig.Tick += (_, _) =>
            {
                _clickDisambig.Stop();
                OpenPanel(controlCenter: false);
            };

            _hoverOpenTimer.Interval = TimeSpan.FromMilliseconds(350);
            _hoverOpenTimer.Tick += (_, _) =>
            {
                _hoverOpenTimer.Stop();
                if (_pointerInStrip && _prefs.HoverToOpenFlyout && !_trayMenu.IsVisible && !_controlCenter.IsVisible && !_strip.IsDragging)
                {
                    OpenFlyoutByHover();
                }
            };

            _hoverCloseTimer.Interval = TimeSpan.FromMilliseconds(320);
            _hoverCloseTimer.Tick += (_, _) =>
            {
                _hoverCloseTimer.Stop();
                if (_flyoutOpenedByHover && !_pointerInStrip && !_pointerInFlyout && _quickFlyout.IsVisible)
                {
                    _flyoutOpenedByHover = false;
                    _quickFlyout.Hide();
                }
            };

            _hotplugDebounce.Interval = TimeSpan.FromMilliseconds(1200);
            _hotplugDebounce.Tick += (_, _) =>
            {
                if (!_refreshing)
                {
                    _hotplugDebounce.Stop();
                    TriggerRefresh();
                }
            };

            _pollTimer.Interval = TimeSpan.FromSeconds(_prefs.RefreshIntervalSeconds);
            _pollTimer.Tick += (_, _) => TriggerRefresh();

            _layoutTimer.Interval = TimeSpan.FromMilliseconds(650);
            _layoutTimer.Tick += (_, _) => UpdateLayoutAndDock();

            _startupUpdateTimer.Interval = TimeSpan.FromSeconds(6);
            _startupUpdateTimer.Tick += (_, _) =>
            {
                _startupUpdateTimer.Stop();
                if (!_demoMode && !_closing && _prefs.AutoCheckUpdates && ShouldRunSilentUpdateCheck())
                {
                    _ = CheckForUpdatesAsync(silent: true);
                }
            };

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            if (!demoMode)
            {
                _instanceListener = new InstanceSignalListener(
                    onActivate: () => _wpfApp.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!_closing)
                        {
                            OpenPanel(controlCenter: true);
                        }
                    })),
                    onGracefulExit: () => _wpfApp.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!_closing)
                        {
                            ExitApplication();
                        }
                    })));
            }
        }

        public void Start()
        {
            if (_closing) return;
            UpdateLayoutAndDock();
            _pollTimer.Start();
            _layoutTimer.Start();
            TriggerRefresh();

            if (!_demoMode && _prefs.AutoCheckUpdates)
            {
                _startupUpdateTimer.Start();
            }

            if (_demoMode)
            {
                OpenPanel(controlCenter: true, openSettings: false);
            }
        }

        private bool ShouldRunSilentUpdateCheck()
        {
            DateTime now = DateTime.UtcNow;
            if (_prefs.UpdateBackoffUntilUtc.HasValue && now < _prefs.UpdateBackoffUntilUtc.Value)
            {
                return false;
            }
            return !_prefs.LastUpdateCheckUtc.HasValue
                || (now - _prefs.LastUpdateCheckUtc.Value).TotalHours >= 24.0;
        }

        private async Task CheckForUpdatesAsync(bool silent)
        {
            if (_checkingUpdates || _closing) return;
            _checkingUpdates = true;
            _controlCenter.SetUpdateState(checking: true, result: null);

            string? cachedEtag = silent ? _prefs.LastUpdateEtag : null;
            UpdateCheckResult result = await UpdateChecker.CheckLatestAsync(cachedEtag).ConfigureAwait(false);
            await _wpfApp.Dispatcher.InvokeAsync(() =>
            {
                _checkingUpdates = false;
                if (_closing) return;

                if (result.Status != UpdateCheckStatus.Failed)
                {
                    _prefs.MarkUpdateCheckedUtc(DateTime.UtcNow, etag: result.ETag, backoffUntilUtc: null);
                }
                else if (result.IsRateLimited)
                {
                    _prefs.SetUpdateBackoffUntilUtc(DateTime.UtcNow.AddHours(6));
                }
                _controlCenter.SetUpdateState(checking: false, result: result);

                if (result.Status == UpdateCheckStatus.UpdateAvailable
                    && !string.IsNullOrWhiteSpace(result.LatestTag)
                    && !IsFullscreenSuppressed())
                {
                    string body = !string.IsNullOrWhiteSpace(result.Highlights)
                        ? result.Highlights
                        : Localizer.Tf("set.update_available_fmt", result.LatestTag);
                    string url = result.ReleaseUrl ?? UpdateChecker.RepoReleasesPage;

                    ShowToast(
                        AlertToastKind.UpdateAvailable,
                        Localizer.Tf("alert.update_title_fmt", result.LatestTag),
                        body,
                        Localizer.T("alert.update_action"),
                        () => OpenExternalUrl(url),
                        playSound: !silent,
                        durationSeconds: 8.0);
                }
            });
        }

        private static void OpenExternalUrl(string url)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(url) && (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                {
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
            }
            catch
            {
                // Ignore browser launch errors
            }
        }

        private void ShowContextMenuAtCursor()
        {
            if (_closing) return;
            _clickDisambig.Stop();
            _hoverOpenTimer.Stop();
            _flyoutOpenedByHover = false;
            _quickFlyout.Hide();

            DrawingPoint pt = WinForms.Cursor.Position;
            DrawingRect bounds = WinForms.Screen.FromPoint(pt).Bounds;
            _trayMenu.ShowAtScreenPoint(pt.X, pt.Y, bounds);
        }

        private void SelectTheme(UiTheme theme)
        {
            if (_closing) return;
            _prefs.SetTheme(theme);

            _strip.ApplyTheme(theme);
            _quickFlyout.ApplyTheme(theme);
            _controlCenter.ApplyTheme(theme);
            _trayMenu.ApplyTheme(theme);
            _alertToast.ApplyTheme(theme);
            UpdateTrayIcon();

            RequestDockRescan();
            UpdateLayoutAndDock();
        }

        private void SelectLanguage(AppLanguage language)
        {
            if (_closing) return;
            _prefs.SetLanguage(language);
            RebuildFromLiveReadings();
            _trayMenu.RebuildVisuals();
        }

        private void OnPreferencesChanged(bool systemBatteryToggled)
        {
            if (_closing) return;
            ThemePalette.LowBatteryThreshold = _prefs.LowBatteryThreshold;
            _pollTimer.Interval = TimeSpan.FromSeconds(_prefs.RefreshIntervalSeconds);
            _strip.SetCompact(_prefs.CompactStrip);
            if (!_prefs.HoverToOpenFlyout)
            {
                _hoverOpenTimer.Stop();
                _hoverCloseTimer.Stop();
                _flyoutOpenedByHover = false;
            }
            RequestDockRescan();
            RebuildFromLiveReadings();

            if (systemBatteryToggled)
            {
                TriggerRefresh();
            }
        }

        private void ResetFloatingPosition()
        {
            _prefs.ResetFloatingPosition();
            RequestDockRescan();
            UpdateLayoutAndDock();
            _controlCenter.SyncUiState();
        }

        private void OnStripFloatingDragged(double leftDip, double topDip)
        {
            if (_closing) return;
            DrawingRect virtualBoundsPx = WinForms.SystemInformation.VirtualScreen;
            double scale = WindowNative.GetDpiScale(_strip.Handle);
            double minL = virtualBoundsPx.Left / scale + 4;
            double minT = virtualBoundsPx.Top / scale + 4;
            double maxL = virtualBoundsPx.Right / scale - _strip.Width - 4;
            double maxT = virtualBoundsPx.Bottom / scale - _strip.Height - 4;

            double clampedL = Math.Clamp(leftDip, minL, Math.Max(minL, maxL));
            double clampedT = Math.Clamp(topDip, minT, Math.Max(minT, maxT));
            _strip.Left = clampedL;
            _strip.Top = clampedT;
            _prefs.SaveFloatingPosition(clampedL, clampedT);
            _controlCenter.SyncUiState();
        }

        private void ToggleDevicePin(string deviceId)
        {
            _prefs.TogglePin(deviceId);
            RebuildFromLiveReadings();
        }

        private void RenameDevice(string deviceId, string? alias)
        {
            _prefs.SetDeviceAlias(deviceId, alias);
            RebuildFromLiveReadings();
        }

        private void SetDeviceKind(string deviceId, DeviceKind? kindOverride)
        {
            _prefs.SetDeviceKindOverride(deviceId, kindOverride);
            RebuildFromLiveReadings();
        }

        private void SetDeviceHidden(string deviceId, bool hidden)
        {
            _prefs.SetDeviceHidden(deviceId, hidden);
            RebuildFromLiveReadings();
        }

        private void MoveDeviceOrder(string deviceId, int delta)
        {
            var ids = _visibleReadings.Select(r => r.Id).ToList();
            _prefs.MoveDeviceOrder(deviceId, delta, ids);
            RebuildFromLiveReadings();
        }

        private void ForgetOfflineDevice(string deviceId)
        {
            _prefs.ForgetOfflineDevice(deviceId);
            RebuildFromLiveReadings();
        }

        private void ClearDeviceHistory(string deviceId)
        {
            _history.ClearDeviceHistory(deviceId);
            RebuildFromLiveReadings();
        }

        private void HandlePrimaryClick(bool fromTray)
        {
            _hoverOpenTimer.Stop();
            _flyoutOpenedByHover = false;

            DrawingPoint nowPos = WinForms.Cursor.Position;
            DrawingSize dblSize = WinForms.SystemInformation.DoubleClickSize;
            int nowTick = Environment.TickCount;

            if (_clickDisambig.IsEnabled
                && _pendingClickFromTray == fromTray
                && (uint)(nowTick - _pendingClickTick) <= (uint)WinForms.SystemInformation.DoubleClickTime
                && Math.Abs(nowPos.X - _pendingClickPos.X) <= dblSize.Width / 2
                && Math.Abs(nowPos.Y - _pendingClickPos.Y) <= dblSize.Height / 2)
            {
                _clickDisambig.Stop();
                OpenPanel(controlCenter: true);
                return;
            }

            _clickDisambig.Stop();
            _pendingClickFromTray = fromTray;
            _pendingClickPos = nowPos;
            _pendingClickTick = nowTick;
            _clickDisambig.Start();
        }

        private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume && !_closing)
            {
                _wpfApp.Dispatcher.BeginInvoke(new Action(TriggerRefresh));
            }
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs e)
        {
            if (!_closing)
            {
                _wpfApp.Dispatcher.BeginInvoke(new Action(() =>
                {
                    ClearDockCache();
                    UpdateLayoutAndDock();
                    if (_controlCenter.IsVisible)
                    {
                        _controlCenter.SyncUiState();
                    }
                }));
            }
        }

        private void RequestDockRescan()
        {
            // Keep _lastDockSnapshot intact while rescanning in the background so the taskbar strip
            // stays docked inline instead of transiently bouncing to floating mode on every settings change.
            _forceDockRescan = true;
            _lastDockScanUtc = DateTime.MinValue;
        }

        private void ClearDockCache()
        {
            _lastDockSnapshot = null;
            _lastDockScanUtc = DateTime.MinValue;
            _forceDockRescan = true;
        }

        private void ExportDiagnostics()
        {
            try
            {
                string path = DiagnosticsLog.RunAndWriteReport();
                WinForms.DialogResult result = WinForms.MessageBox.Show(
                    Localizer.Tf("app.diag_saved_msg_fmt", path),
                    Localizer.T("app.diag_saved_title"),
                    WinForms.MessageBoxButtons.YesNo,
                    WinForms.MessageBoxIcon.Information);
                if (result == WinForms.DialogResult.Yes)
                {
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                WinForms.MessageBox.Show(
                    Localizer.Tf("app.diag_failed_fmt", ex.Message),
                    "VoltDock",
                    WinForms.MessageBoxButtons.OK,
                    WinForms.MessageBoxIcon.Warning);
            }
        }

        private WinForms.Screen? ResolveTargetScreen()
        {
            WinForms.Screen[] all = WinForms.Screen.AllScreens;
            if (!string.IsNullOrWhiteSpace(_prefs.PreferredMonitorDevice))
            {
                WinForms.Screen? match = Array.Find(all, s => string.Equals(s.DeviceName, _prefs.PreferredMonitorDevice, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    return match;
                }
            }
            return WinForms.Screen.PrimaryScreen ?? (all.Length > 0 ? all[0] : null);
        }

        private bool IsFullscreenSuppressed()
        {
            if (!_prefs.FullscreenDoNotDisturb)
            {
                return false;
            }
            WinForms.Screen? primary = WinForms.Screen.PrimaryScreen;
            WinForms.Screen? target = ResolveTargetScreen();
            if (target != null && IsScreenFullscreen(target.Bounds))
            {
                return true;
            }
            if (primary != null && (target == null || primary.Bounds != target.Bounds) && IsScreenFullscreen(primary.Bounds))
            {
                return true;
            }
            return false;
        }

        private bool IsScreenFullscreen(DrawingRect screenBounds)
        {
            return WindowNative.IsFullscreenActive(
                screenBounds,
                _strip.Handle,
                _quickFlyout.Handle,
                _controlCenter.Handle,
                _trayMenu.Handle,
                _alertToast.Handle);
        }

        private DrawingSize GetStripPhysicalSize(double dpiScale)
        {
            return new DrawingSize(
                Math.Max(1, (int)Math.Round(_strip.Width * dpiScale)),
                Math.Max(1, (int)Math.Round(_strip.Height * dpiScale)));
        }

        private static void FireAndForget(Task task, string operationName)
        {
            task.ContinueWith(
                t =>
                {
                    if (t.Exception != null)
                    {
                        DiagnosticsLog.Add($"[{operationName}] {t.Exception.GetBaseException().GetType().Name}: {t.Exception.GetBaseException().Message}");
                    }
                },
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
        }

        private async Task InspectTaskbarSlotAsync(TaskbarBandSnapshot band, DrawingSize stripPx, int marginPx, int offsetPx)
        {
            _inspectingTaskbar = true;
            _forceDockRescan = false;
            _lastDockScanUtc = DateTime.UtcNow;
            TaskbarBandSnapshot? inspected = null;
            try
            {
                inspected = await Task.Run(() => TaskbarDockLocator.InspectFreeSlot(band, stripPx, marginPx, offsetPx)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[InspectTaskbarSlotAsync] {ex.GetType().Name}: {ex.Message}");
                inspected = null;
            }

            try
            {
                await _wpfApp.Dispatcher.InvokeAsync(() =>
                {
                    try
                    {
                        if (!_closing && inspected != null && _summary.Length > 0)
                        {
                            double currentScale = WindowNative.GetDpiScale(band.TaskbarHandle != IntPtr.Zero ? band.TaskbarHandle : _strip.Handle);
                            if (GetStripPhysicalSize(currentScale) == stripPx && inspected.AppliedOffsetPx == _prefs.HorizontalOffsetPx)
                            {
                                _lastDockSnapshot = inspected;
                                _lastScannedStripSize = stripPx;
                            }
                        }
                        else if (inspected == null)
                        {
                            _lastDockSnapshot = null;
                        }
                    }
                    finally
                    {
                        _inspectingTaskbar = false;
                    }

                    if (!_closing)
                    {
                        UpdateLayoutAndDock();
                    }
                });
            }
            catch
            {
                _inspectingTaskbar = false;
            }
        }

        private void UpdateLayoutAndDock()
        {
            if (_closing || _strip.IsDragging) return;
            WinForms.Screen? targetScreen = ResolveTargetScreen();
            if (targetScreen == null) return;

            DrawingRect workArea = targetScreen.WorkingArea;
            IntPtr taskbarHwnd = TaskbarDockLocator.FindTaskbarForScreen(targetScreen.Bounds, out _);
            if (taskbarHwnd == IntPtr.Zero)
            {
                taskbarHwnd = WindowNative.FindWindow("Shell_TrayWnd", null);
            }
            double dpiScale = WindowNative.GetDpiScale(taskbarHwnd != IntPtr.Zero ? taskbarHwnd : _strip.Handle);

            bool fullscreen = IsScreenFullscreen(targetScreen.Bounds);
            bool exitedFullscreen = _wasFullscreen && !fullscreen;
            _wasFullscreen = fullscreen;
            bool hasDevices = _summary.Length > 0;
            bool menuOpen = _trayMenu.IsVisible;
            if (!menuOpen && _strip.SyncWidth(_summary.Length))
            {
                RequestDockRescan();
            }

            DrawingSize stripPx = GetStripPhysicalSize(dpiScale);
            bool dockedInline = false;
            int offsetPx = _prefs.HorizontalOffsetPx;
            var posPx = new DrawingPoint(
                workArea.Right - stripPx.Width - (int)Math.Round(14 * dpiScale),
                workArea.Bottom - stripPx.Height - (int)Math.Round(6 * dpiScale));

            if (hasDevices && _prefs.DockMode == DockMode.TaskbarInline && !fullscreen)
            {
                int marginPx = Math.Max(4, (int)Math.Round(7 * dpiScale));
                TaskbarBandSnapshot? band = TaskbarDockLocator.CaptureBand(targetScreen.Bounds, stripPx);
                if (band != null)
                {
                    double sinceScanSec = (DateTime.UtcNow - _lastDockScanUtc).TotalSeconds;
                    bool sizeChanged = _lastScannedStripSize != stripPx;
                    bool offsetChanged = _lastDockSnapshot != null && _lastDockSnapshot.AppliedOffsetPx != offsetPx;
                    bool needScan = _forceDockRescan
                        || !band.MatchesGeometry(_lastDockSnapshot)
                        || sizeChanged
                        || offsetChanged
                        || sinceScanSec >= 2.0;

                    if (!_inspectingTaskbar && needScan && (_forceDockRescan || sizeChanged || offsetChanged || sinceScanSec > 0.30))
                    {
                        FireAndForget(InspectTaskbarSlotAsync(band, stripPx, marginPx, offsetPx), "InspectTaskbarSlot");
                    }

                    if (_lastDockSnapshot?.DockPosition != null
                        && (DateTime.UtcNow - _lastDockSnapshot.CapturedUtc).TotalSeconds < 12.0)
                    {
                        if (!sizeChanged && !offsetChanged && band.MatchesGeometry(_lastDockSnapshot))
                        {
                            posPx = _lastDockSnapshot.DockPosition.Value;
                            dockedInline = true;
                        }
                        else if (band.TaskbarHandle == _lastDockSnapshot.TaskbarHandle
                            && band.BandBounds == _lastDockSnapshot.BandBounds)
                        {
                            DrawingPoint? optimistic = TaskbarDockLocator.ComputeOptimisticInlinePosition(
                                band,
                                _lastDockSnapshot,
                                _lastScannedStripSize,
                                stripPx,
                                marginPx,
                                offsetPx);
                            if (optimistic.HasValue)
                            {
                                posPx = optimistic.Value;
                                dockedInline = true;
                            }
                        }
                    }
                }
            }

            bool allowFloatingDrag = !dockedInline && _prefs.DockMode == DockMode.AboveTaskbar;
            _strip.SetTaskbarStyle(dockedInline, floatingDraggable: allowFloatingDrag);
            bool shouldShowStrip = hasDevices && _prefs.DockMode != DockMode.TrayOnly && !fullscreen;

            if (!menuOpen)
            {
                double dipX = posPx.X / dpiScale;
                double dipY = posPx.Y / dpiScale;

                if (allowFloatingDrag && _prefs.FloatingLeftDip.HasValue && _prefs.FloatingTopDip.HasValue)
                {
                    DrawingRect virtPx = WinForms.SystemInformation.VirtualScreen;
                    double minL = virtPx.Left / dpiScale + 4;
                    double minT = virtPx.Top / dpiScale + 4;
                    double maxL = virtPx.Right / dpiScale - _strip.Width - 4;
                    double maxT = virtPx.Bottom / dpiScale - _strip.Height - 4;
                    dipX = Math.Clamp(_prefs.FloatingLeftDip.Value, minL, Math.Max(minL, maxL));
                    dipY = Math.Clamp(_prefs.FloatingTopDip.Value, minT, Math.Max(minT, maxT));
                }

                if (double.IsNaN(_strip.Left) || Math.Abs(_strip.Left - dipX) > 0.5) _strip.Left = dipX;
                if (double.IsNaN(_strip.Top) || Math.Abs(_strip.Top - dipY) > 0.5) _strip.Top = dipY;

                if (shouldShowStrip && !_strip.IsVisible)
                {
                    _strip.Show();
                }
                else if (!shouldShowStrip && _strip.IsVisible)
                {
                    _strip.Hide();
                }

                if (dockedInline && _strip.IsVisible)
                {
                    WindowNative.RaiseTopMostNoActivate(_strip.Handle);
                }
            }

            if (_quickFlyout.IsVisible)
            {
                AnchorPopup(_quickFlyout, QuickFlyoutWindow.ShadowGutter, workArea);
            }
            if (_controlCenter.IsVisible && !_controlCenter.WasManuallyMoved)
            {
                AnchorPopup(_controlCenter, ControlCenterWindow.ShadowGutter, workArea);
            }

            string dockStatus = (!hasDevices || _prefs.DockMode == DockMode.TrayOnly)
                ? Localizer.T("dock.tray_only")
                : dockedInline ? Localizer.T("dock.inline") : Localizer.T("dock.floating");
            _controlCenter.SetDockStatus(dockStatus);

            if (exitedFullscreen && !_closing)
            {
                CheckBatteryAlerts();
            }
        }

        private void AnchorPopup(Window popup, double shadowGutter, DrawingRect workAreaPx)
        {
            IntPtr refHwnd = _strip.Handle;
            double scale = WindowNative.GetDpiScale(refHwnd);

            double workLeft = workAreaPx.Left / scale;
            double workTop = workAreaPx.Top / scale;
            double workRight = workAreaPx.Right / scale;
            double workBottom = workAreaPx.Bottom / scale;

            double popupW = popup.ActualWidth > 1 ? popup.ActualWidth : popup.Width;
            double popupH = popup.ActualHeight > 1 ? popup.ActualHeight : popup.Height;
            if (double.IsNaN(popupH) || popupH <= 1)
            {
                popup.Measure(new Size(popupW, 640));
                popupH = popup.DesiredSize.Height > 1 ? popup.DesiredSize.Height : 340;
            }

            double visibleW = popupW - shadowGutter * 2;
            double visibleH = popupH - shadowGutter * 2;

            double targetLeft = workRight - visibleW - 14 - shadowGutter;
            double bottomAnchor = _strip.IsVisible ? Math.Min(workBottom, _strip.Top) : workBottom;
            double targetTop = bottomAnchor - visibleH - 10 - shadowGutter;

            // If floating strip was dragged near top edge, open flyout below strip instead
            if (_strip.IsVisible && targetTop < workTop - shadowGutter + 8)
            {
                targetTop = _strip.Top + _strip.Height + 10 - shadowGutter;
            }
            if (_strip.IsVisible && _prefs.DockMode == DockMode.AboveTaskbar)
            {
                targetLeft = _strip.Left + _strip.Width - visibleW - shadowGutter;
            }

            targetLeft = Math.Clamp(targetLeft, workLeft - shadowGutter + 8, Math.Max(workLeft - shadowGutter + 8, workRight - visibleW - 8 - shadowGutter));
            targetTop = Math.Clamp(targetTop, workTop - shadowGutter + 8, Math.Max(workTop - shadowGutter + 8, workBottom - visibleH - 8 - shadowGutter));

            if (double.IsNaN(popup.Left) || Math.Abs(popup.Left - targetLeft) > 0.5) popup.Left = targetLeft;
            if (double.IsNaN(popup.Top) || Math.Abs(popup.Top - targetTop) > 0.5) popup.Top = targetTop;
        }

        private void OpenFlyoutByHover()
        {
            if (_closing) return;
            _flyoutOpenedByHover = true;
            _quickFlyout.RebuildVisuals();
            WinForms.Screen? target = ResolveTargetScreen();
            if (target != null)
            {
                AnchorPopup(_quickFlyout, QuickFlyoutWindow.ShadowGutter, target.WorkingArea);
            }
            _quickFlyout.ShowActivated = false;
            _quickFlyout.Show();
            WindowNative.RaiseTopMostNoActivate(_quickFlyout.Handle);
            _quickFlyout.ShowActivated = true;
        }

        private void OpenPanel(bool controlCenter, bool openSettings = false)
        {
            if (_closing) return;
            _clickDisambig.Stop();
            _hoverOpenTimer.Stop();
            _hoverCloseTimer.Stop();
            _flyoutOpenedByHover = false;
            _trayMenu.Hide();

            Window target;
            double gutter;
            if (controlCenter)
            {
                _quickFlyout.Hide();
                if (openSettings)
                {
                    _controlCenter.OpenSettingsTab();
                }
                else
                {
                    _controlCenter.SyncUiState();
                }
                target = _controlCenter;
                gutter = ControlCenterWindow.ShadowGutter;
            }
            else
            {
                _controlCenter.Hide();
                _quickFlyout.RebuildVisuals();
                target = _quickFlyout;
                gutter = QuickFlyoutWindow.ShadowGutter;
            }

            WinForms.Screen? scr = ResolveTargetScreen();
            if (scr != null)
            {
                AnchorPopup(target, gutter, scr.WorkingArea);
            }
            target.Show();
            target.Activate();
        }

        private void UpdateTrayIcon()
        {
            var onlineSummary = _summary.Where(r => !r.IsOfflineCached && r.Percent.HasValue).ToList();
            var pool = onlineSummary.Count > 0 ? onlineSummary : _summary.Where(r => r.Percent.HasValue).ToList();
            int? lowest = pool.Count > 0 ? pool.Min(r => r.Percent) : null;
            bool anyCharging = pool.Any(r => r.IsCharging);

            DrawingIcon nextIcon = ThemePalette.CreateProgrammaticTrayIcon(_prefs.Theme, lowest, anyCharging);
            DrawingIcon oldIcon = _currentTrayIcon;
            _currentTrayIcon = nextIcon;
            _tray.Icon = nextIcon;
            oldIcon.Dispose();
        }

        private void RebuildFromLiveReadings(bool fromBackgroundPoll = false)
        {
            _visibleReadings = ProtocolRegistry.MergeWithPreferences(_liveReadings, _prefs, out _hiddenReadings);
            _summary = ProtocolRegistry.SelectSummary(_visibleReadings, _prefs.PinnedDeviceIds, _prefs.MaxStripItems);

            string joined = string.Join(" / ", _summary.Select(r => $"{r.Name} {r.DisplayPercent}{(r.IsOfflineCached ? "*" : "")}"));
            string tooltip = "VoltDock" + (_demoMode ? $" ({Localizer.T("app.demo")})" : "") + (joined.Length > 0 ? "\n" + joined : " - " + Localizer.T("app.no_devices"));
            _tray.Text = tooltip.Length > 127 ? tooltip.Substring(0, 124) + "..." : tooltip;

            UpdateTrayIcon();
            _strip.RebuildVisuals();
            _quickFlyout.UpdateState(_refreshing, _lastRefresh, _prefs.RefreshIntervalSeconds);
            _controlCenter.SyncUiState(fromBackgroundPoll);
            UpdateLayoutAndDock();
        }

        private void UpdateRefreshLabels()
        {
            _quickFlyout.UpdateState(_refreshing, _lastRefresh, _prefs.RefreshIntervalSeconds);
            _controlCenter.SetRefreshState(_refreshing, _lastRefresh, _lastScanError);
        }

        private void SendTestAlert()
        {
            if (_closing) return;
            ShowToast(
                AlertToastKind.LowBattery,
                Localizer.T("alert.low_title"),
                Localizer.Tf("alert.low_body_fmt", Localizer.T("alert.test_device")),
                Localizer.T("app.quick_flyout"),
                () => OpenPanel(controlCenter: false),
                playSound: true,
                durationSeconds: 6.0);
        }

        private void ShowToast(
            AlertToastKind kind,
            string title,
            string body,
            string? actionText,
            Action? onAction,
            bool playSound,
            double durationSeconds = 6.0)
        {
            AlertDeliveryMode mode = _prefs.AlertMode;
            bool useToast = mode == AlertDeliveryMode.ThemeToast || mode == AlertDeliveryMode.Both;
            bool useSystem = mode == AlertDeliveryMode.WindowsNotification || mode == AlertDeliveryMode.Both;

            if (useToast)
            {
                WinForms.Screen? scr = ResolveTargetScreen();
                if (scr != null)
                {
                    _alertToast.ShowAlert(kind, title, body, actionText, onAction, scr.WorkingArea, durationSeconds);
                }
            }

            if (useSystem)
            {
                try
                {
                    _lastBalloonAction = onAction;
                    _tray.BalloonTipTitle = title;
                    _tray.BalloonTipText = body;
                    _tray.BalloonTipIcon = kind == AlertToastKind.LowBattery
                        ? WinForms.ToolTipIcon.Warning
                        : WinForms.ToolTipIcon.Info;
                    _tray.ShowBalloonTip((int)Math.Round(Math.Clamp(durationSeconds, 3.0, 15.0) * 1000));
                }
                catch
                {
                    // Ignore Windows shell notification failures
                }
            }

            // Windows native notifications already emit their own chime; avoid double-beeping in System/Both mode
            if (playSound && _prefs.AlertSoundEnabled && !useSystem)
            {
                try
                {
                    if (kind == AlertToastKind.LowBattery)
                    {
                        SystemSounds.Exclamation.Play();
                    }
                    else
                    {
                        SystemSounds.Asterisk.Play();
                    }
                }
                catch
                {
                    // Ignore audio failures
                }
            }
        }

        internal static (List<string> LowAlerts, List<string> FullAlerts) EvaluateBatteryAlerts(
            IReadOnlyList<BatteryReading> readings,
            int lowThreshold,
            bool lowEnabled,
            bool fullEnabled,
            bool suppressed,
            HashSet<string> notifiedLow,
            HashSet<string> wasChargingNotFull,
            HashSet<string> notifiedFull)
        {
            var lowAlerts = new List<string>();
            var fullAlerts = new List<string>();

            foreach (BatteryReading r in readings)
            {
                if (!r.Percent.HasValue || r.IsOfflineCached) continue;

                // Low battery state machine: always track recovery, but NEVER consume the alert while fullscreen-suppressed
                if (r.IsCharging || r.Percent.Value > lowThreshold + 5)
                {
                    notifiedLow.Remove(r.Id);
                }
                else if (!suppressed && lowEnabled && r.Percent.Value <= lowThreshold && notifiedLow.Add(r.Id))
                {
                    lowAlerts.Add($"{r.Name} ({r.Percent.Value}%)");
                }

                // Full charge (100%) state machine: always track charging < 100%, only consume & notify when not suppressed
                if (r.IsCharging && r.Percent.Value < 100)
                {
                    wasChargingNotFull.Add(r.Id);
                    notifiedFull.Remove(r.Id);
                }
                else if (r.Percent.Value < 98 && !r.IsCharging)
                {
                    wasChargingNotFull.Remove(r.Id);
                    notifiedFull.Remove(r.Id);
                }
                else if (!suppressed
                    && fullEnabled
                    && r.Percent.Value == 100
                    && wasChargingNotFull.Contains(r.Id)
                    && notifiedFull.Add(r.Id))
                {
                    wasChargingNotFull.Remove(r.Id);
                    fullAlerts.Add(r.Name);
                }
            }

            return (lowAlerts, fullAlerts);
        }

        private void CheckBatteryAlerts()
        {
            if (_demoMode)
            {
                return;
            }

            bool suppressed = IsFullscreenSuppressed();
            var (lowAlerts, fullAlerts) = EvaluateBatteryAlerts(
                _visibleReadings,
                _prefs.LowBatteryThreshold,
                _prefs.LowBatteryNotifications,
                _prefs.FullBatteryNotifications,
                suppressed,
                _notifiedLowDevices,
                _wasChargingNotFull,
                _notifiedFullDevices);

            if (suppressed)
            {
                return;
            }

            if (lowAlerts.Count > 0)
            {
                ShowToast(
                    AlertToastKind.LowBattery,
                    Localizer.T("alert.low_title"),
                    Localizer.Tf("alert.low_body_fmt", string.Join("、", lowAlerts)),
                    Localizer.T("app.quick_flyout"),
                    () => OpenPanel(controlCenter: false),
                    playSound: true,
                    durationSeconds: 6.5);
            }
            else if (fullAlerts.Count > 0)
            {
                ShowToast(
                    AlertToastKind.FullBattery,
                    Localizer.T("alert.full_title"),
                    Localizer.Tf("alert.full_body_fmt", string.Join("、", fullAlerts)),
                    Localizer.T("alert.dismiss"),
                    null,
                    playSound: true,
                    durationSeconds: 6.0);
            }
        }

        private void TriggerRefresh()
        {
            FireAndForget(TriggerRefreshAsync(), "TriggerRefresh");
        }

        private async Task TriggerRefreshAsync()
        {
            if (!_wpfApp.Dispatcher.CheckAccess())
            {
                await _wpfApp.Dispatcher.InvokeAsync(TriggerRefresh);
                return;
            }

            if (_refreshing || _closing) return;

            _refreshing = true;
            int myGen = ++_scanGeneration;
            _trayMenu.SetRefreshing(true);
            UpdateRefreshLabels();

            bool includeSys = _prefs.ShowSystemBattery;
            BatteryReading[]? scanned = null;
            string? scanError = null;
            try
            {
                if (_demoMode)
                {
                    await Task.Delay(140).ConfigureAwait(false);
                    scanned = ProtocolRegistry.CreateDemoReadings();
                }
                else
                {
                    Task<BatteryReading[]> scanTask = Task.Run(() => ProtocolRegistry.PollAll(includeSys));
                    Task completed = await Task.WhenAny(scanTask, Task.Delay(15000)).ConfigureAwait(false);
                    if (completed == scanTask)
                    {
                        scanned = await scanTask.ConfigureAwait(false);
                    }
                    else
                    {
                        scanError = Localizer.T("dev.scan_timeout");
                        DiagnosticsLog.Add("[TriggerRefresh] Hardware scan timed out after 15s.");
                        FireAndForget(scanTask, "TriggerRefresh.TimedOutTail");
                    }
                }
            }
            catch (Exception ex)
            {
                scanError = ex.Message;
                DiagnosticsLog.Add($"[TriggerRefresh] {ex.GetType().Name}: {ex.Message}");
            }

            try
            {
                await _wpfApp.Dispatcher.InvokeAsync(() =>
                {
                    try
                    {
                        if (_closing || myGen != _scanGeneration) return;

                        _lastScanError = scanError;
                        if (scanned != null)
                        {
                            _liveReadings = scanned;
                            _lastRefresh = DateTime.Now;
                            if (!_demoMode)
                            {
                                _prefs.UpdateOfflineCache(_liveReadings);
                                _history.RecordLiveReadings(_liveReadings);
                            }
                        }

                        if (!_saveErrorNotified && !string.IsNullOrWhiteSpace(_prefs.LastSaveError))
                        {
                            _saveErrorNotified = true;
                            ShowToast(
                                AlertToastKind.LowBattery,
                                Localizer.T("app.title"),
                                Localizer.Tf("alert.save_failed_fmt", _prefs.LastSaveError),
                                Localizer.T("alert.dismiss"),
                                null,
                                playSound: false,
                                durationSeconds: 6.0);
                        }
                    }
                    finally
                    {
                        if (myGen == _scanGeneration)
                        {
                            _refreshing = false;
                            _trayMenu.SetRefreshing(false);
                        }
                    }

                    if (!_closing && myGen == _scanGeneration)
                    {
                        RebuildFromLiveReadings(fromBackgroundPoll: true);
                        UpdateRefreshLabels();
                        CheckBatteryAlerts();
                    }
                });
            }
            catch
            {
                if (myGen == _scanGeneration)
                {
                    _refreshing = false;
                }
            }
        }

        private void ExitApplication()
        {
            Dispose();
            _wpfApp.Shutdown();
        }

        public void Dispose()
        {
            if (_closing) return;
            _closing = true;

            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

            _layoutTimer.Stop();
            _pollTimer.Stop();
            _hotplugDebounce.Stop();
            _clickDisambig.Stop();
            _hoverOpenTimer.Stop();
            _hoverCloseTimer.Stop();
            _startupUpdateTimer.Stop();
            _instanceListener?.Dispose();

            _tray.Visible = false;
            _tray.Dispose();
            _currentTrayIcon.Dispose();

            try { _alertToast.Close(); } catch { }
            try { _trayMenu.Close(); } catch { }
            try { _controlCenter.Close(); } catch { }
            try { _quickFlyout.Close(); } catch { }
            try { _strip.Close(); } catch { }
        }
    }
}
