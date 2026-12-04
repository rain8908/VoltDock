using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;
using VoltDock.Models;

namespace VoltDock.Services
{
    public sealed class AppPreferences
    {
        private const string SettingsSubKey = @"Software\VoltDock";
        private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "VoltDock";

        public static readonly int[] AllowedIntervals = { 1, 3, 5, 10, 15 };
        public static readonly int[] AllowedLowThresholds = { 10, 20, 30 };
        public static readonly int[] AllowedMaxStripItems = { 2, 3, 4 };

        private readonly bool _demoMode;

        public int RefreshIntervalMinutes { get; private set; } = 5;
        public int LowBatteryThreshold { get; private set; } = 20;
        public DockMode DockMode { get; private set; } = DockMode.TaskbarInline;
        public int MaxStripItems { get; private set; } = 3;
        public bool ShowSystemBattery { get; private set; }
        public bool LowBatteryNotifications { get; private set; } = true;
        public bool LaunchAtLogin { get; private set; }
        public UiTheme Theme { get; private set; } = UiTheme.Obsidian;
        public List<string> PinnedDeviceIds { get; private set; } = new List<string>();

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
        {
            _demoMode = demoMode;
            if (demoMode)
            {
                return;
            }

            try
            {
                using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(SettingsSubKey))
                {
                    if (key != null)
                    {
                        if (key.GetValue("PinnedDevices") is string[] pinned)
                        {
                            PinnedDeviceIds = pinned.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        }

                        string display = Convert.ToString(key.GetValue("Display", ""), CultureInfo.InvariantCulture) ?? "";
                        string[] parts = display.Split('|');
                        if (parts.Length >= 3
                            && int.TryParse(parts[0], out int interval) && Array.IndexOf(AllowedIntervals, interval) >= 0
                            && int.TryParse(parts[1], out int low) && Array.IndexOf(AllowedLowThresholds, low) >= 0
                            && int.TryParse(parts[2], out int mode) && mode >= 0 && mode <= 2)
                        {
                            RefreshIntervalMinutes = interval;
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

                        string? themeRaw = key.GetValue("Theme") as string;
                        if (!string.IsNullOrWhiteSpace(themeRaw) && Enum.TryParse(themeRaw, ignoreCase: true, out UiTheme parsedTheme) && Enum.IsDefined(typeof(UiTheme), parsedTheme))
                        {
                            Theme = parsedTheme;
                        }
                    }
                }

                using (RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(RunSubKey))
                {
                    string? current = runKey?.GetValue(RunValueName) as string;
                    LaunchAtLogin = !string.IsNullOrWhiteSpace(current);
                    if (LaunchAtLogin && !string.Equals(current?.Trim('"'), Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                    {
                        string? existingFile = Path.GetFileName(current?.Trim('"'));
                        if (string.Equals(existingFile, Path.GetFileName(Application.ExecutablePath), StringComparison.OrdinalIgnoreCase))
                        {
                            SetLaunchAtLogin(true);
                        }
                    }
                }
            }
            catch
            {
                // Ignore registry read failures and use defaults
            }
        }

        public void SaveDisplay(
            int intervalMinutes,
            int lowThreshold,
            DockMode dockMode,
            int maxStripItems,
            bool showSystemBattery,
            bool lowBatteryNotifications)
        {
            RefreshIntervalMinutes = intervalMinutes;
            LowBatteryThreshold = lowThreshold;
            DockMode = dockMode;
            MaxStripItems = maxStripItems;
            ShowSystemBattery = showSystemBattery;
            LowBatteryNotifications = lowBatteryNotifications;

            if (_demoMode)
            {
                return;
            }

            using RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsSubKey);
            string encoded = string.Format(
                CultureInfo.InvariantCulture,
                "{0}|{1}|{2}|{3}|{4}|{5}",
                intervalMinutes,
                lowThreshold,
                (int)dockMode,
                maxStripItems,
                showSystemBattery ? 1 : 0,
                lowBatteryNotifications ? 1 : 0);
            key.SetValue("Display", encoded, RegistryValueKind.String);
        }

        public void SavePinnedDevices(IEnumerable<string> deviceIds)
        {
            PinnedDeviceIds = deviceIds
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (_demoMode)
            {
                return;
            }

            using RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsSubKey);
            key.SetValue("PinnedDevices", PinnedDeviceIds.ToArray(), RegistryValueKind.MultiString);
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

        public void SetTheme(UiTheme theme)
        {
            if (!Enum.IsDefined(typeof(UiTheme), theme))
            {
                theme = UiTheme.Obsidian;
            }
            Theme = theme;
            if (_demoMode)
            {
                return;
            }

            try
            {
                using RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsSubKey);
                key.SetValue("Theme", theme.ToString(), RegistryValueKind.String);
            }
            catch
            {
                // Ignore registry write failures
            }
        }

        public void SetLaunchAtLogin(bool enabled)
        {
            LaunchAtLogin = enabled;
            if (_demoMode)
            {
                return;
            }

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
    }
}
