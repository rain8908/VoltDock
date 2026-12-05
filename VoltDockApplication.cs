using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
        private readonly WinForms.NotifyIcon _tray;

        private readonly DockStripWindow _strip;
        private readonly QuickFlyoutWindow _quickFlyout;
        private readonly ControlCenterWindow _controlCenter;
        private readonly TrayMenuWindow _trayMenu;

        private readonly DispatcherTimer _pollTimer = new();
        private readonly DispatcherTimer _hotplugDebounce = new();
        private readonly DispatcherTimer _layoutTimer = new();
        private readonly DispatcherTimer _clickDisambig = new();

        private DrawingIcon _currentTrayIcon;
        private BatteryReading[] _allReadings = Array.Empty<BatteryReading>();
        private BatteryReading[] _summary = Array.Empty<BatteryReading>();
        private readonly HashSet<string> _notifiedLowDevices = new(StringComparer.OrdinalIgnoreCase);

        private bool _refreshing;
        private bool _closing;
        private bool _inspectingTaskbar;

        private bool _pendingClickFromTray;
        private DrawingPoint _pendingClickPos;
        private int _pendingClickTick;

        private DateTime? _lastRefresh;
        private DateTime _lastDockScanUtc;
        private TaskbarBandSnapshot? _lastDockSnapshot;
        private DrawingSize _lastScannedStripSize;

        public VoltDockApplication(Application wpfApp, bool demoMode, UiTheme? overrideTheme = null)
        {
            _wpfApp = wpfApp;
            _demoMode = demoMode;
            _prefs = new AppPreferences(demoMode);
            if (overrideTheme.HasValue)
            {
                _prefs.SetTheme(overrideTheme.Value);
            }
            ThemePalette.LowBatteryThreshold = _prefs.LowBatteryThreshold;

            _currentTrayIcon = ThemePalette.CreateProgrammaticTrayIcon(_prefs.Theme, null, false);
            _tray = new WinForms.NotifyIcon
            {
                Text = "VoltDock 外设电量坞",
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

            _trayMenu = new TrayMenuWindow(
                () => _allReadings.Length,
                () => OpenPanel(controlCenter: false),
                () => OpenPanel(controlCenter: true),
                SelectTheme,
                TriggerRefresh,
                ExportDiagnostics,
                ExitApplication);
            _trayMenu.ApplyTheme(_prefs.Theme);

            _strip = new DockStripWindow(demoMode, () => _summary);
            _strip.ApplyTheme(_prefs.Theme);
            _strip.EnsureNativeHandle();

            _quickFlyout = new QuickFlyoutWindow(
                demoMode,
                () => _summary,
                TriggerRefresh,
                () => OpenPanel(controlCenter: true));
            _quickFlyout.ApplyTheme(_prefs.Theme);
            _quickFlyout.BoundsNeedReanchor += (_, _) =>
            {
                if (WinForms.Screen.PrimaryScreen != null && _quickFlyout.IsVisible)
                {
                    AnchorPopup(_quickFlyout, QuickFlyoutWindow.ShadowGutter, WinForms.Screen.PrimaryScreen.WorkingArea);
                }
            };

            _controlCenter = new ControlCenterWindow(
                demoMode,
                _prefs,
                () => _allReadings,
                TriggerRefresh,
                ExportDiagnostics,
                () => OpenPanel(controlCenter: false),
                SelectTheme,
                ApplyDisplayPreferences,
                ToggleDevicePin);

            _strip.PrimaryClicked += (_, _) => HandlePrimaryClick(fromTray: false);
            _strip.ContextMenuRequested += (_, _) => ShowContextMenuAtCursor();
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

            _hotplugDebounce.Interval = TimeSpan.FromMilliseconds(1200);
            _hotplugDebounce.Tick += (_, _) =>
            {
                if (!_refreshing)
                {
                    _hotplugDebounce.Stop();
                    TriggerRefresh();
                }
            };

            _pollTimer.Interval = TimeSpan.FromMinutes(_prefs.RefreshIntervalMinutes);
            _pollTimer.Tick += (_, _) => TriggerRefresh();

            _layoutTimer.Interval = TimeSpan.FromMilliseconds(650);
            _layoutTimer.Tick += (_, _) => UpdateLayoutAndDock();

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
        }

        public void Start()
        {
            if (_closing) return;
            UpdateLayoutAndDock();
            _pollTimer.Start();
            _layoutTimer.Start();
            TriggerRefresh();

            if (_demoMode)
            {
                OpenPanel(controlCenter: true, openSettings: true);
            }
        }

        private void ShowContextMenuAtCursor()
        {
            if (_closing) return;
            _clickDisambig.Stop();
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
            UpdateTrayIcon();

            _lastDockSnapshot = null;
            _lastDockScanUtc = DateTime.MinValue;
            UpdateLayoutAndDock();
        }

        private void HandlePrimaryClick(bool fromTray)
        {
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

        private void ApplyDisplayPreferences(
            int intervalMinutes,
            int lowThreshold,
            DockMode dockMode,
            int maxStripItems,
            bool showSystemBattery,
            bool lowBatteryNotifications)
        {
            bool systemBatteryToggled = showSystemBattery != _prefs.ShowSystemBattery;
            _prefs.SaveDisplay(intervalMinutes, lowThreshold, dockMode, maxStripItems, showSystemBattery, lowBatteryNotifications);
            ThemePalette.LowBatteryThreshold = _prefs.LowBatteryThreshold;
            _pollTimer.Interval = TimeSpan.FromMinutes(_prefs.RefreshIntervalMinutes);
            _lastDockScanUtc = DateTime.MinValue;
            _lastDockSnapshot = null;

            RebuildSummaryAndVisuals();
            if (systemBatteryToggled)
            {
                TriggerRefresh();
            }
        }

        private void ToggleDevicePin(string deviceId)
        {
            _prefs.TogglePin(deviceId);
            RebuildSummaryAndVisuals();
        }

        private void ExportDiagnostics()
        {
            try
            {
                string path = DiagnosticsLog.RunAndWriteReport();
                WinForms.DialogResult result = WinForms.MessageBox.Show(
                    $"诊断报告已导出：\n{path}\n\n是否立即打开查看？",
                    "VoltDock 设备诊断",
                    WinForms.MessageBoxButtons.YesNo,
                    WinForms.MessageBoxIcon.Information);
                if (result == WinForms.DialogResult.Yes)
                {
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                WinForms.MessageBox.Show($"导出诊断报告失败：{ex.Message}", "VoltDock", WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Warning);
            }
        }

        private DrawingSize GetStripPhysicalSize(double dpiScale)
        {
            return new DrawingSize(
                Math.Max(1, (int)Math.Round(_strip.Width * dpiScale)),
                Math.Max(1, (int)Math.Round(_strip.Height * dpiScale)));
        }

        private async void InspectTaskbarSlotAsync(TaskbarBandSnapshot band, DrawingSize stripPx, int marginPx)
        {
            _inspectingTaskbar = true;
            _lastDockScanUtc = DateTime.UtcNow;
            TaskbarBandSnapshot? inspected = null;
            try
            {
                inspected = await Task.Run(() => TaskbarDockLocator.InspectFreeSlot(band, stripPx, marginPx)).ConfigureAwait(false);
            }
            catch
            {
                inspected = null;
            }

            await _wpfApp.Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    if (!_closing && inspected != null && _summary.Length > 0)
                    {
                        double currentScale = WindowNative.GetDpiScale(_strip.Handle);
                        if (GetStripPhysicalSize(currentScale) == stripPx)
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

        private void UpdateLayoutAndDock()
        {
            if (_closing) return;
            WinForms.Screen? primary = WinForms.Screen.PrimaryScreen;
            if (primary == null) return;

            DrawingRect workArea = primary.WorkingArea;
            IntPtr taskbarHwnd = WindowNative.FindWindow("Shell_TrayWnd", null);
            double dpiScale = WindowNative.GetDpiScale(taskbarHwnd != IntPtr.Zero ? taskbarHwnd : _strip.Handle);

            bool fullscreen = WindowNative.IsFullscreenActive(
                primary.Bounds,
                _strip.Handle,
                _quickFlyout.Handle,
                _controlCenter.Handle,
                _trayMenu.Handle);

            bool hasDevices = _summary.Length > 0;
            bool menuOpen = _trayMenu.IsVisible;
            if (!menuOpen && _strip.SyncWidth(_summary.Length))
            {
                _lastDockSnapshot = null;
                _lastDockScanUtc = DateTime.MinValue;
            }

            DrawingSize stripPx = GetStripPhysicalSize(dpiScale);
            bool dockedInline = false;
            var posPx = new DrawingPoint(
                workArea.Right - stripPx.Width - (int)Math.Round(14 * dpiScale),
                workArea.Bottom - stripPx.Height - (int)Math.Round(6 * dpiScale));

            if (hasDevices && _prefs.DockMode == DockMode.TaskbarInline && !fullscreen)
            {
                int marginPx = Math.Max(4, (int)Math.Round(7 * dpiScale));
                TaskbarBandSnapshot? band = TaskbarDockLocator.CaptureBand(primary.Bounds, stripPx);
                if (band != null)
                {
                    double sinceScanSec = (DateTime.UtcNow - _lastDockScanUtc).TotalSeconds;
                    if (!_inspectingTaskbar && (!band.MatchesGeometry(_lastDockSnapshot) || sinceScanSec >= 2.0) && sinceScanSec > 0.35)
                    {
                        InspectTaskbarSlotAsync(band, stripPx, marginPx);
                    }

                    if (_lastScannedStripSize == stripPx
                        && _lastDockSnapshot?.DockPosition != null
                        && (DateTime.UtcNow - _lastDockSnapshot.CapturedUtc).TotalSeconds < 6.0)
                    {
                        if (band.MatchesGeometry(_lastDockSnapshot))
                        {
                            posPx = _lastDockSnapshot.DockPosition.Value;
                            dockedInline = true;
                        }
                        else if (band.TaskbarHandle == _lastDockSnapshot.TaskbarHandle
                            && band.BandBounds == _lastDockSnapshot.BandBounds
                            && (DateTime.UtcNow - _lastDockSnapshot.CapturedUtc).TotalSeconds < 2.0)
                        {
                            // Smoothly step leftward if the tray/right-side widgets expanded while async UIA rescan runs
                            int safeX = Math.Min(_lastDockSnapshot.DockPosition.Value.X, band.TrayBounds.Left - marginPx - stripPx.Width);
                            if (safeX >= band.BandBounds.Left + band.BandBounds.Width / 2)
                            {
                                posPx = new DrawingPoint(safeX, _lastDockSnapshot.DockPosition.Value.Y);
                                dockedInline = true;
                            }
                        }
                    }
                }
            }

            _strip.SetTaskbarStyle(dockedInline);
            bool shouldShowStrip = hasDevices && _prefs.DockMode != DockMode.TrayOnly && !fullscreen;

            if (!menuOpen)
            {
                double dipX = posPx.X / dpiScale;
                double dipY = posPx.Y / dpiScale;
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
                ? "仅系统托盘"
                : dockedInline ? "任务栏同排嵌入" : "任务栏上方悬浮";
            _controlCenter.SetDockStatus(dockStatus);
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

            double bottomAnchor = _strip.IsVisible ? Math.Min(workBottom, _strip.Top) : workBottom;
            double targetLeft = Math.Max(workLeft - shadowGutter + 8, workRight - (popupW - shadowGutter) - 14);
            double targetTop = Math.Max(workTop - shadowGutter + 8, bottomAnchor - (popupH - shadowGutter) - 10);

            if (double.IsNaN(popup.Left) || Math.Abs(popup.Left - targetLeft) > 0.5) popup.Left = targetLeft;
            if (double.IsNaN(popup.Top) || Math.Abs(popup.Top - targetTop) > 0.5) popup.Top = targetTop;
        }

        private void OpenPanel(bool controlCenter, bool openSettings = false)
        {
            if (_closing) return;
            _clickDisambig.Stop();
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

            if (WinForms.Screen.PrimaryScreen != null)
            {
                AnchorPopup(target, gutter, WinForms.Screen.PrimaryScreen.WorkingArea);
            }
            target.Show();
            target.Activate();
        }

        private void UpdateTrayIcon()
        {
            int? lowest = _summary.Where(r => r.Percent.HasValue).Select(r => r.Percent).Min();
            bool anyCharging = _summary.Any(r => r.IsCharging);
            DrawingIcon nextIcon = ThemePalette.CreateProgrammaticTrayIcon(_prefs.Theme, lowest, anyCharging);
            DrawingIcon oldIcon = _currentTrayIcon;
            _currentTrayIcon = nextIcon;
            _tray.Icon = nextIcon;
            oldIcon.Dispose();
        }

        private void RebuildSummaryAndVisuals()
        {
            _summary = ProtocolRegistry.SelectSummary(_allReadings, _prefs.PinnedDeviceIds, _prefs.MaxStripItems);

            string joined = string.Join(" / ", _summary.Select(r => $"{r.Name} {r.DisplayPercent}"));
            string tooltip = "VoltDock" + (_demoMode ? " (演示)" : "") + (joined.Length > 0 ? "\n" + joined : " - 暂无外设");
            _tray.Text = tooltip.Length > 127 ? tooltip.Substring(0, 124) + "..." : tooltip;

            UpdateTrayIcon();

            _strip.RebuildVisuals();
            _quickFlyout.UpdateState(_refreshing, _lastRefresh, _prefs.RefreshIntervalMinutes);
            _controlCenter.SyncUiState();
            UpdateLayoutAndDock();
        }

        private void UpdateRefreshLabels()
        {
            _quickFlyout.UpdateState(_refreshing, _lastRefresh, _prefs.RefreshIntervalMinutes);
            _controlCenter.SetRefreshState(_refreshing, _lastRefresh);
        }

        private void CheckLowBatteryAlerts()
        {
            if (!_prefs.LowBatteryNotifications || _demoMode)
            {
                return;
            }

            var lowAlerts = new List<string>();
            foreach (BatteryReading r in _allReadings)
            {
                if (!r.Percent.HasValue) continue;
                if (r.IsCharging || r.Percent.Value > _prefs.LowBatteryThreshold + 5)
                {
                    _notifiedLowDevices.Remove(r.Id);
                }
                else if (r.Percent.Value <= _prefs.LowBatteryThreshold && _notifiedLowDevices.Add(r.Id))
                {
                    lowAlerts.Add($"{r.Name} ({r.Percent.Value}%)");
                }
            }

            if (lowAlerts.Count > 0)
            {
                _tray.BalloonTipTitle = "VoltDock 低电量提醒";
                _tray.BalloonTipText = "以下外设电量偏低，请及时充电：" + string.Join("、", lowAlerts);
                _tray.BalloonTipIcon = WinForms.ToolTipIcon.Warning;
                _tray.ShowBalloonTip(5000);
            }
        }

        private async void TriggerRefresh()
        {
            if (!_wpfApp.Dispatcher.CheckAccess())
            {
                _ = _wpfApp.Dispatcher.BeginInvoke(new Action(TriggerRefresh));
                return;
            }

            if (_refreshing || _closing) return;

            _refreshing = true;
            _trayMenu.SetRefreshing(true);
            UpdateRefreshLabels();

            bool includeSys = _prefs.ShowSystemBattery;
            BatteryReading[] scanned;
            try
            {
                if (_demoMode)
                {
                    await Task.Delay(160).ConfigureAwait(false);
                    scanned = ProtocolRegistry.CreateDemoReadings();
                }
                else
                {
                    scanned = await Task.Run(() => ProtocolRegistry.PollAll(includeSys)).ConfigureAwait(false);
                }
            }
            catch
            {
                scanned = Array.Empty<BatteryReading>();
            }

            await _wpfApp.Dispatcher.InvokeAsync(() =>
            {
                if (_closing) return;

                _allReadings = scanned;
                _lastRefresh = DateTime.Now;
                _refreshing = false;
                _trayMenu.SetRefreshing(false);

                RebuildSummaryAndVisuals();
                UpdateRefreshLabels();
                CheckLowBatteryAlerts();
            });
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

            _layoutTimer.Stop();
            _pollTimer.Stop();
            _hotplugDebounce.Stop();
            _clickDisambig.Stop();

            _tray.Visible = false;
            _tray.Dispose();
            _currentTrayIcon.Dispose();

            try { _trayMenu.Close(); } catch { }
            try { _controlCenter.Close(); } catch { }
            try { _quickFlyout.Close(); } catch { }
            try { _strip.Close(); } catch { }
        }
    }
}
