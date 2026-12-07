using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using VoltDock.Models;

namespace VoltDock.Services
{
    public sealed class DeviceOverride
    {
        public string? Alias { get; set; }
        public bool Hidden { get; set; }
        public DeviceKind? KindOverride { get; set; }

        public bool IsEmpty => string.IsNullOrWhiteSpace(Alias) && !Hidden && !KindOverride.HasValue;
    }

    public sealed class CachedDeviceSnapshot
    {
        public string Id { get; set; } = string.Empty;
        public string RawName { get; set; } = string.Empty;
        public string Brand { get; set; } = string.Empty;
        public string ProtocolName { get; set; } = string.Empty;
        public DeviceKind RawKind { get; set; }
        public int Percent { get; set; }
        public bool IsEstimated { get; set; }
        public string LinkText { get; set; } = string.Empty;
        public DateTime LastSeenUtc { get; set; }
    }

    public sealed class AppPreferences
    {
        private const string LegacyRegistrySubKey = @"Software\VoltDock";
        private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "VoltDock";

        public const int MinRefreshIntervalSeconds = 5;
        public const int MaxRefreshIntervalSeconds = 3600;
        public const int DefaultRefreshIntervalSeconds = 300;

        public static readonly int[] PresetIntervalSeconds = { 10, 30, 60, 180, 300 };
        public static readonly int[] AllowedLowThresholds = { 10, 20, 30 };
        public static readonly int[] AllowedMaxStripItems = { 2, 3, 4 };
        public static readonly int[] AllowedOfflineCacheHours = { 0, 6, 24, 72 };
        public const int MinHorizontalOffsetPx = -200;
        public const int MaxHorizontalOffsetPx = 200;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly bool _demoMode;
        private readonly string _dataDirectory;
        private readonly string _settingsFilePath;

        public string DataDirectory => _dataDirectory;

        // Core display & polling
        public int RefreshIntervalSeconds { get; private set; } = DefaultRefreshIntervalSeconds;
        public bool IsPresetInterval => Array.IndexOf(PresetIntervalSeconds, RefreshIntervalSeconds) >= 0;
        public int LowBatteryThreshold { get; private set; } = 20;
        public DockMode DockMode { get; private set; } = DockMode.TaskbarInline;
        public int MaxStripItems { get; private set; } = 3;
        public bool ShowSystemBattery { get; private set; }
        public UiTheme Theme { get; private set; } = UiTheme.Obsidian;
        public AppLanguage Language { get; private set; } = AppLanguage.Auto;
        public bool LaunchAtLogin { get; private set; }

        // Alerts & offline cache
        public bool LowBatteryNotifications { get; private set; } = true;
        public bool FullBatteryNotifications { get; private set; } = true;
        public bool FullscreenDoNotDisturb { get; private set; } = true;
        public bool AlertSoundEnabled { get; private set; } = true;
        public AlertDeliveryMode AlertMode { get; private set; } = AlertDeliveryMode.ThemeToast;
        public int OfflineCacheHours { get; private set; } = 24;

        // Taskbar strip & multi-monitor customization
        public bool CompactStrip { get; private set; }
        public bool HoverToOpenFlyout { get; private set; }
        public string PreferredMonitorDevice { get; private set; } = string.Empty;
        public int HorizontalOffsetPx { get; private set; }
        public double? FloatingLeftDip { get; private set; }
        public double? FloatingTopDip { get; private set; }

        // Updates
        public bool AutoCheckUpdates { get; private set; } = true;
        public DateTime? LastUpdateCheckUtc { get; private set; }
        public string? LastUpdateEtag { get; private set; }
        public DateTime? UpdateBackoffUntilUtc { get; private set; }
        public string? LastSaveError { get; private set; }

        // Per-device customization & offline persistence
        public List<string> PinnedDeviceIds { get; private set; } = new();
        public List<string> DeviceOrder { get; private set; } = new();
        public Dictionary<string, DeviceOverride> DeviceOverrides { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, CachedDeviceSnapshot> OfflineCache { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

        public static string DefaultDataDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoltDock");

        public static string DefaultLogsDirectory =>
            Path.Combine(DefaultDataDirectory, "logs");

        public static bool IsLightTaskbar()
        {
            try
            {
                object? val = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "SystemUsesLightTheme",
                    1);
                return Equals(val, 1);
            }
            catch
            {
                return false;
            }
        }

        public AppPreferences(bool demoMode)
            : this(demoMode, DefaultDataDirectory, allowRegistryMigration: true)
        {
        }

        internal AppPreferences(bool demoMode, string dataDirectory, bool allowRegistryMigration)
        {
            _demoMode = demoMode;
            _dataDirectory = string.IsNullOrWhiteSpace(dataDirectory) ? DefaultDataDirectory : dataDirectory;
            _settingsFilePath = Path.Combine(_dataDirectory, "settings.json");

            if (_demoMode)
            {
                Localizer.SetLanguage(Language);
                return;
            }

            bool loadedFromJson = LoadFromJson();
            if (!loadedFromJson && allowRegistryMigration)
            {
                bool migrated = MigrateFromLegacyRegistry();
                if (migrated)
                {
                    SaveToJson();
                }
            }

            if (allowRegistryMigration)
            {
                LoadLaunchAtLoginState();
            }

            Localizer.SetLanguage(Language);
        }

        private sealed class SettingsDto
        {
            public int SchemaVersion { get; set; } = 2;
            public int? RefreshIntervalSeconds { get; set; }
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public int? RefreshIntervalMinutes { get; set; }
            public int LowBatteryThreshold { get; set; } = 20;
            public DockMode DockMode { get; set; } = DockMode.TaskbarInline;
            public int MaxStripItems { get; set; } = 3;
            public bool ShowSystemBattery { get; set; }
            public UiTheme Theme { get; set; } = UiTheme.Obsidian;
            public AppLanguage Language { get; set; } = AppLanguage.Auto;

            public bool LowBatteryNotifications { get; set; } = true;
            public bool FullBatteryNotifications { get; set; } = true;
            public bool FullscreenDoNotDisturb { get; set; } = true;
            public bool AlertSoundEnabled { get; set; } = true;
            public AlertDeliveryMode AlertMode { get; set; } = AlertDeliveryMode.ThemeToast;
            public int OfflineCacheHours { get; set; } = 24;

            public bool CompactStrip { get; set; }
            public bool HoverToOpenFlyout { get; set; }
            public string PreferredMonitorDevice { get; set; } = string.Empty;
            public int HorizontalOffsetPx { get; set; }
            public double? FloatingLeftDip { get; set; }
            public double? FloatingTopDip { get; set; }

            public bool AutoCheckUpdates { get; set; } = true;
            public DateTime? LastUpdateCheckUtc { get; set; }
            public string? LastUpdateEtag { get; set; }
            public DateTime? UpdateBackoffUntilUtc { get; set; }

            public List<string>? PinnedDeviceIds { get; set; }
            public List<string>? DeviceOrder { get; set; }
            public Dictionary<string, DeviceOverride>? DeviceOverrides { get; set; }
            public Dictionary<string, CachedDeviceSnapshot>? OfflineCache { get; set; }
        }

        private bool LoadFromJson()
        {
            try
            {
                if (!File.Exists(_settingsFilePath))
                {
                    return false;
                }

                string json = File.ReadAllText(_settingsFilePath);
                SettingsDto? dto = JsonSerializer.Deserialize<SettingsDto>(json, JsonOptions);
                if (dto == null)
                {
                    return false;
                }

                if (dto.RefreshIntervalSeconds.HasValue && dto.RefreshIntervalSeconds.Value > 0)
                {
                    RefreshIntervalSeconds = ClampRefreshIntervalSeconds(dto.RefreshIntervalSeconds.Value);
                }
                else if (dto.RefreshIntervalMinutes.HasValue && dto.RefreshIntervalMinutes.Value > 0)
                {
                    RefreshIntervalSeconds = ClampRefreshIntervalSeconds(dto.RefreshIntervalMinutes.Value * 60);
                }
                else
                {
                    RefreshIntervalSeconds = DefaultRefreshIntervalSeconds;
                }
                LowBatteryThreshold = Array.IndexOf(AllowedLowThresholds, dto.LowBatteryThreshold) >= 0 ? dto.LowBatteryThreshold : 20;
                DockMode = Enum.IsDefined(typeof(DockMode), dto.DockMode) ? dto.DockMode : DockMode.TaskbarInline;
                MaxStripItems = Array.IndexOf(AllowedMaxStripItems, dto.MaxStripItems) >= 0 ? dto.MaxStripItems : 3;
                ShowSystemBattery = dto.ShowSystemBattery;
                Theme = Enum.IsDefined(typeof(UiTheme), dto.Theme) ? dto.Theme : UiTheme.Obsidian;
                Language = Enum.IsDefined(typeof(AppLanguage), dto.Language) ? dto.Language : AppLanguage.Auto;

                LowBatteryNotifications = dto.LowBatteryNotifications;
                FullBatteryNotifications = dto.FullBatteryNotifications;
                FullscreenDoNotDisturb = dto.FullscreenDoNotDisturb;
                AlertSoundEnabled = dto.AlertSoundEnabled;
                AlertMode = Enum.IsDefined(typeof(AlertDeliveryMode), dto.AlertMode) ? dto.AlertMode : AlertDeliveryMode.ThemeToast;
                OfflineCacheHours = Array.IndexOf(AllowedOfflineCacheHours, dto.OfflineCacheHours) >= 0 ? dto.OfflineCacheHours : 24;

                CompactStrip = dto.CompactStrip;
                HoverToOpenFlyout = dto.HoverToOpenFlyout;
                PreferredMonitorDevice = dto.PreferredMonitorDevice ?? string.Empty;
                HorizontalOffsetPx = Math.Clamp(dto.HorizontalOffsetPx, MinHorizontalOffsetPx, MaxHorizontalOffsetPx);
                FloatingLeftDip = dto.FloatingLeftDip;
                FloatingTopDip = dto.FloatingTopDip;

                AutoCheckUpdates = dto.AutoCheckUpdates;
                LastUpdateCheckUtc = dto.LastUpdateCheckUtc;
                LastUpdateEtag = string.IsNullOrWhiteSpace(dto.LastUpdateEtag) ? null : dto.LastUpdateEtag.Trim();
                UpdateBackoffUntilUtc = dto.UpdateBackoffUntilUtc;

                PinnedDeviceIds = (dto.PinnedDeviceIds ?? new List<string>())
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                DeviceOrder = (dto.DeviceOrder ?? new List<string>())
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                DeviceOverrides = new Dictionary<string, DeviceOverride>(StringComparer.OrdinalIgnoreCase);
                if (dto.DeviceOverrides != null)
                {
                    foreach (var kv in dto.DeviceOverrides)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value != null && !kv.Value.IsEmpty)
                        {
                            DeviceOverrides[kv.Key] = kv.Value;
                        }
                    }
                }

                OfflineCache = new Dictionary<string, CachedDeviceSnapshot>(StringComparer.OrdinalIgnoreCase);
                if (dto.OfflineCache != null)
                {
                    foreach (var kv in dto.OfflineCache)
                    {
                        if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value != null && !string.IsNullOrWhiteSpace(kv.Value.Id))
                        {
                            OfflineCache[kv.Key] = kv.Value;
                        }
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool MigrateFromLegacyRegistry()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(LegacyRegistrySubKey);
                if (key == null)
                {
                    return false;
                }

                bool foundAny = false;
                if (key.GetValue("PinnedDevices") is string[] pinned)
                {
                    PinnedDeviceIds = pinned.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    foundAny = true;
                }

                string display = Convert.ToString(key.GetValue("Display", ""), CultureInfo.InvariantCulture) ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(display))
                {
                    foundAny = true;
                    string[] parts = display.Split('|');
                    if (parts.Length >= 3
                        && int.TryParse(parts[0], out int intervalMin) && intervalMin >= 1 && intervalMin <= 60
                        && int.TryParse(parts[1], out int low) && Array.IndexOf(AllowedLowThresholds, low) >= 0
                        && int.TryParse(parts[2], out int mode) && mode >= 0 && mode <= 2)
                    {
                        RefreshIntervalSeconds = ClampRefreshIntervalSeconds(intervalMin * 60);
                        LowBatteryThreshold = low;
                        DockMode = (DockMode)mode;
                    }
                    if (parts.Length >= 4 && int.TryParse(parts[3], out int maxItems) && Array.IndexOf(AllowedMaxStripItems, maxItems) >= 0)
                    {
                        MaxStripItems = maxItems;
                    }
                    if (parts.Length >= 5 && int.TryParse(parts[4], out int sysBatt))
                    {
                        ShowSystemBattery = sysBatt != 0;
                    }
                    if (parts.Length >= 6 && int.TryParse(parts[5], out int notify))
                    {
                        LowBatteryNotifications = notify != 0;
                    }
                }

                string? themeRaw = key.GetValue("Theme") as string;
                if (!string.IsNullOrWhiteSpace(themeRaw) && Enum.TryParse(themeRaw, ignoreCase: true, out UiTheme parsedTheme) && Enum.IsDefined(typeof(UiTheme), parsedTheme))
                {
                    Theme = parsedTheme;
                    foundAny = true;
                }

                return foundAny;
            }
            catch
            {
                return false;
            }
        }

        private void LoadLaunchAtLoginState()
        {
            try
            {
                using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(RunSubKey);
                string? current = runKey?.GetValue(RunValueName) as string;
                LaunchAtLogin = !string.IsNullOrWhiteSpace(current);
                if (LaunchAtLogin)
                {
                    string existingPath = (current ?? string.Empty).Trim().Trim('"');
                    if (!string.Equals(existingPath, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    {
                        string? existingFile = Path.GetFileName(existingPath);
                        // Only auto-repair the Run path when the previously registered executable no longer exists on disk
                        // (e.g. user moved a portable copy). Never silently hijack a valid installed copy's startup entry.
                        if (!File.Exists(existingPath)
                            && string.Equals(existingFile, Path.GetFileName(Application.ExecutablePath), StringComparison.OrdinalIgnoreCase))
                        {
                            SetLaunchAtLogin(true);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[AppPreferences.LoadLaunchAtLoginState] {ex.Message}");
            }
        }

        public void SaveToJson()
        {
            if (_demoMode)
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(_dataDirectory);
                var dto = new SettingsDto
                {
                    SchemaVersion = 2,
                    RefreshIntervalSeconds = RefreshIntervalSeconds,
                    LowBatteryThreshold = LowBatteryThreshold,
                    DockMode = DockMode,
                    MaxStripItems = MaxStripItems,
                    ShowSystemBattery = ShowSystemBattery,
                    Theme = Theme,
                    Language = Language,
                    LowBatteryNotifications = LowBatteryNotifications,
                    FullBatteryNotifications = FullBatteryNotifications,
                    FullscreenDoNotDisturb = FullscreenDoNotDisturb,
                    AlertSoundEnabled = AlertSoundEnabled,
                    AlertMode = AlertMode,
                    OfflineCacheHours = OfflineCacheHours,
                    CompactStrip = CompactStrip,
                    HoverToOpenFlyout = HoverToOpenFlyout,
                    PreferredMonitorDevice = PreferredMonitorDevice,
                    HorizontalOffsetPx = HorizontalOffsetPx,
                    FloatingLeftDip = FloatingLeftDip,
                    FloatingTopDip = FloatingTopDip,
                    AutoCheckUpdates = AutoCheckUpdates,
                    LastUpdateCheckUtc = LastUpdateCheckUtc,
                    LastUpdateEtag = LastUpdateEtag,
                    UpdateBackoffUntilUtc = UpdateBackoffUntilUtc,
                    PinnedDeviceIds = PinnedDeviceIds,
                    DeviceOrder = DeviceOrder,
                    DeviceOverrides = DeviceOverrides,
                    OfflineCache = OfflineCache
                };

                string json = JsonSerializer.Serialize(dto, JsonOptions);
                string tmp = _settingsFilePath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, _settingsFilePath, overwrite: true);
                LastSaveError = null;
            }
            catch (Exception ex)
            {
                LastSaveError = ex.Message;
                DiagnosticsLog.Add($"[AppPreferences.SaveToJson] {ex.GetType().Name}: {ex.Message}");
            }
        }

        public static int ClampRefreshIntervalSeconds(int seconds)
        {
            return Math.Clamp(seconds, MinRefreshIntervalSeconds, MaxRefreshIntervalSeconds);
        }

        public void SetRefreshIntervalSeconds(int intervalSeconds)
        {
            RefreshIntervalSeconds = ClampRefreshIntervalSeconds(intervalSeconds);
            SaveToJson();
        }

        public void SaveDisplay(
            int intervalSeconds,
            int lowThreshold,
            DockMode dockMode,
            int maxStripItems,
            bool showSystemBattery,
            bool lowBatteryNotifications)
        {
            RefreshIntervalSeconds = ClampRefreshIntervalSeconds(intervalSeconds);
            LowBatteryThreshold = Array.IndexOf(AllowedLowThresholds, lowThreshold) >= 0 ? lowThreshold : 20;
            DockMode = dockMode;
            MaxStripItems = Array.IndexOf(AllowedMaxStripItems, maxStripItems) >= 0 ? maxStripItems : 3;
            ShowSystemBattery = showSystemBattery;
            LowBatteryNotifications = lowBatteryNotifications;
            SaveToJson();
        }

        public void SetAlertPreferences(bool lowBattery, bool fullBattery, bool fullscreenDnd, bool soundEnabled)
        {
            LowBatteryNotifications = lowBattery;
            FullBatteryNotifications = fullBattery;
            FullscreenDoNotDisturb = fullscreenDnd;
            AlertSoundEnabled = soundEnabled;
            SaveToJson();
        }

        public void SetAlertMode(AlertDeliveryMode mode)
        {
            AlertMode = Enum.IsDefined(typeof(AlertDeliveryMode), mode) ? mode : AlertDeliveryMode.ThemeToast;
            SaveToJson();
        }

        public void SetOfflineCacheHours(int hours)
        {
            OfflineCacheHours = Array.IndexOf(AllowedOfflineCacheHours, hours) >= 0 ? hours : 24;
            SaveToJson();
        }

        public void SetStripPreferences(bool compactStrip, bool hoverToOpenFlyout, string preferredMonitorDevice, int horizontalOffsetPx)
        {
            CompactStrip = compactStrip;
            HoverToOpenFlyout = hoverToOpenFlyout;
            PreferredMonitorDevice = preferredMonitorDevice ?? string.Empty;
            HorizontalOffsetPx = Math.Clamp(horizontalOffsetPx, MinHorizontalOffsetPx, MaxHorizontalOffsetPx);
            SaveToJson();
        }

        public void SaveFloatingPosition(double leftDip, double topDip)
        {
            FloatingLeftDip = Math.Round(leftDip, 1);
            FloatingTopDip = Math.Round(topDip, 1);
            SaveToJson();
        }

        public void ResetFloatingPosition()
        {
            FloatingLeftDip = null;
            FloatingTopDip = null;
            SaveToJson();
        }

        public void SetAutoCheckUpdates(bool enabled)
        {
            AutoCheckUpdates = enabled;
            SaveToJson();
        }

        public void MarkUpdateCheckedUtc(DateTime utcNow, string? etag = null, DateTime? backoffUntilUtc = null)
        {
            LastUpdateCheckUtc = utcNow;
            if (!string.IsNullOrWhiteSpace(etag))
            {
                LastUpdateEtag = etag.Trim();
            }
            UpdateBackoffUntilUtc = backoffUntilUtc;
            SaveToJson();
        }

        public void SetUpdateBackoffUntilUtc(DateTime backoffUntilUtc)
        {
            UpdateBackoffUntilUtc = backoffUntilUtc;
            SaveToJson();
        }

        public void SetLanguage(AppLanguage language)
        {
            Language = Enum.IsDefined(typeof(AppLanguage), language) ? language : AppLanguage.Auto;
            Localizer.SetLanguage(Language);
            SaveToJson();
        }

        public void SetTheme(UiTheme theme)
        {
            Theme = Enum.IsDefined(typeof(UiTheme), theme) ? theme : UiTheme.Obsidian;
            SaveToJson();
        }

        public void SavePinnedDevices(IEnumerable<string> deviceIds)
        {
            PinnedDeviceIds = deviceIds
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            SaveToJson();
        }

        public bool TogglePin(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return false;
            }

            var updated = new List<string>(PinnedDeviceIds);
            int idx = updated.FindIndex(x => string.Equals(x, deviceId, StringComparison.OrdinalIgnoreCase));
            bool pinnedNow;
            if (idx >= 0)
            {
                updated.RemoveAt(idx);
                pinnedNow = false;
            }
            else
            {
                updated.Insert(0, deviceId);
                pinnedNow = true;
            }
            SavePinnedDevices(updated);
            return pinnedNow;
        }

        public bool IsPinned(string deviceId)
        {
            return !string.IsNullOrWhiteSpace(deviceId)
                && PinnedDeviceIds.Any(x => string.Equals(x, deviceId, StringComparison.OrdinalIgnoreCase));
        }

        public DeviceOverride? GetDeviceOverride(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return null;
            }
            return DeviceOverrides.TryGetValue(deviceId, out DeviceOverride? ov) ? ov : null;
        }

        public bool IsHidden(string deviceId)
        {
            return GetDeviceOverride(deviceId)?.Hidden == true;
        }

        public void SetDeviceAlias(string deviceId, string? alias)
        {
            if (string.IsNullOrWhiteSpace(deviceId)) return;
            DeviceOverride ov = GetOrCreateOverride(deviceId);
            ov.Alias = string.IsNullOrWhiteSpace(alias) ? null : alias.Trim();
            CleanupOverrideIfEmpty(deviceId, ov);
            SaveToJson();
        }

        public void SetDeviceKindOverride(string deviceId, DeviceKind? kindOverride)
        {
            if (string.IsNullOrWhiteSpace(deviceId)) return;
            DeviceOverride ov = GetOrCreateOverride(deviceId);
            ov.KindOverride = kindOverride;
            CleanupOverrideIfEmpty(deviceId, ov);
            SaveToJson();
        }

        public void SetDeviceHidden(string deviceId, bool hidden)
        {
            if (string.IsNullOrWhiteSpace(deviceId)) return;
            DeviceOverride ov = GetOrCreateOverride(deviceId);
            ov.Hidden = hidden;
            CleanupOverrideIfEmpty(deviceId, ov);
            if (hidden)
            {
                PinnedDeviceIds.RemoveAll(x => string.Equals(x, deviceId, StringComparison.OrdinalIgnoreCase));
            }
            SaveToJson();
        }

        public void MoveDeviceOrder(string deviceId, int delta, IReadOnlyList<string> currentVisibleIds)
        {
            if (string.IsNullOrWhiteSpace(deviceId) || delta == 0 || currentVisibleIds.Count < 2)
            {
                return;
            }

            var list = new List<string>(currentVisibleIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
            int idx = list.FindIndex(x => string.Equals(x, deviceId, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
            {
                return;
            }

            int targetIdx = Math.Clamp(idx + (delta < 0 ? -1 : 1), 0, list.Count - 1);
            if (targetIdx == idx)
            {
                return;
            }

            string item = list[idx];
            list.RemoveAt(idx);
            list.Insert(targetIdx, item);

            // Preserve any previously known non-visible device IDs after visible ones
            foreach (string existing in DeviceOrder)
            {
                if (!list.Any(x => string.Equals(x, existing, StringComparison.OrdinalIgnoreCase)))
                {
                    list.Add(existing);
                }
            }

            DeviceOrder = list;

            // Keep pinned order consistent if both swapped items are pinned
            if (PinnedDeviceIds.Count > 1)
            {
                PinnedDeviceIds = PinnedDeviceIds
                    .OrderBy(id =>
                    {
                        int pos = DeviceOrder.FindIndex(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
                        return pos >= 0 ? pos : int.MaxValue;
                    })
                    .ToList();
            }

            SaveToJson();
        }

        public void UpdateOfflineCache(IEnumerable<BatteryReading> liveReadings, DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            bool changed = false;

            foreach (BatteryReading r in liveReadings)
            {
                if (string.IsNullOrWhiteSpace(r.Id) || !r.Percent.HasValue || r.IsOfflineCached)
                {
                    continue;
                }
                // System laptop battery doesn't need offline sleep caching
                if (r.Kind == DeviceKind.Laptop && r.Id.StartsWith("system:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                OfflineCache[r.Id] = new CachedDeviceSnapshot
                {
                    Id = r.Id,
                    RawName = r.RawName,
                    Brand = r.Brand,
                    ProtocolName = r.ProtocolName,
                    RawKind = r.RawKind,
                    Percent = r.Percent.Value,
                    IsEstimated = r.IsEstimated,
                    LinkText = r.LinkText,
                    LastSeenUtc = nowUtc ?? r.LastSeenUtc ?? now
                };
                changed = true;
            }

            // Prune snapshots older than 7 days to keep settings.json clean
            var stale = OfflineCache
                .Where(kv => (now - kv.Value.LastSeenUtc).TotalDays > 7.0)
                .Select(kv => kv.Key)
                .ToList();
            foreach (string key in stale)
            {
                OfflineCache.Remove(key);
                changed = true;
            }

            if (changed)
            {
                SaveToJson();
            }
        }

        public void ForgetOfflineDevice(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId)) return;
            bool removed = OfflineCache.Remove(deviceId);
            PinnedDeviceIds.RemoveAll(x => string.Equals(x, deviceId, StringComparison.OrdinalIgnoreCase));
            DeviceOrder.RemoveAll(x => string.Equals(x, deviceId, StringComparison.OrdinalIgnoreCase));
            if (removed)
            {
                SaveToJson();
            }
        }

        public void SetLaunchAtLogin(bool enabled)
        {
            LaunchAtLogin = enabled;
            if (_demoMode)
            {
                return;
            }

            try
            {
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunSubKey);
                if (enabled)
                {
                    key.SetValue(RunValueName, $"\"{Application.ExecutablePath}\"");
                }
                else
                {
                    key.DeleteValue(RunValueName, throwOnMissingValue: false);
                }
            }
            catch
            {
                // Ignore registry write failures
            }
        }

        private DeviceOverride GetOrCreateOverride(string deviceId)
        {
            if (!DeviceOverrides.TryGetValue(deviceId, out DeviceOverride? ov))
            {
                ov = new DeviceOverride();
                DeviceOverrides[deviceId] = ov;
            }
            return ov;
        }

        private void CleanupOverrideIfEmpty(string deviceId, DeviceOverride ov)
        {
            if (ov.IsEmpty)
            {
                DeviceOverrides.Remove(deviceId);
            }
        }
    }
}
