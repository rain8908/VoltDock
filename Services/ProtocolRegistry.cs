using System;
using System.Collections.Generic;
using System.Linq;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Protocols;

namespace VoltDock.Services
{
    public static class ProtocolRegistry
    {
        public static readonly IBatteryProtocol[] All =
        {
            new LogitechHidppProtocol(),
            new AtkCompxProtocol(),
            new CompXKeyboardProtocol(),
            new RazerProtocol(),
            new SteelSeriesProtocol(),
            new AsusRogProtocol(),
            new CorsairProtocol(),
            new RapooProtocol(),
            new MchoseProtocol(),
            new HyperXProtocol(),
            new SonyProtocol(),
            new CherryProtocol(),
            new EdifierHecateProtocol(),
            new AudezeRaceProtocol(),
            new SinowealthMouseProtocol(),
            new BekenMouseProtocol(),
            new BloodyMouseProtocol(),
            new DarmosharkProtocol(),
            new YjxMouseProtocol(),
            new DomesticKeyboardProtocol(),
            new KeychronAkkoProtocol(),
            new RongYuanProtocol(),
            new FlydigiProtocol(),
            new GameSirProtocol(),
            new BetopProtocol(),
            new EightBitDoProtocol(),
            new NintendoSwitchProtocol(),
            new XboxControllerProtocol(),
            new BluetoothPnpProtocol(),
            new StandardHidBatteryProtocol(),
            new SystemBatteryProtocol()
        };

        public static BatteryReading[] PollAll(bool includeSystemBattery)
        {
            var context = new ScanContext(HidNative.Discover(), includeSystemBattery);
            var combined = new List<BatteryReading>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (IBatteryProtocol protocol in All)
            {
                var batch = new List<BatteryReading>();
                try
                {
                    protocol.Scan(context, batch);
                }
                catch (Exception ex)
                {
                    DiagnosticsLog.Add($"[{protocol.Id}] unhandled error: {ex.GetType().Name}");
                }

                foreach (BatteryReading item in batch)
                {
                    if (!string.IsNullOrEmpty(item.Id) && seenIds.Add(item.Id))
                    {
                        combined.Add(item);
                    }
                }
            }

            return DeduplicateReadings(combined).ToArray();
        }

        /// <summary>
        /// Merges duplicate readings from overlapping channels — notably Xbox controllers
        /// connected via Bluetooth where both Windows Bluetooth PnP (exact %) and XInput (4-step estimate) report simultaneously.
        /// </summary>
        public static List<BatteryReading> DeduplicateReadings(IList<BatteryReading> readings)
        {
            if (readings == null || readings.Count <= 1)
            {
                return readings != null ? new List<BatteryReading>(readings) : new List<BatteryReading>();
            }

            int exactBtXboxCount = readings.Count(r =>
                r.Id.StartsWith("bluetooth:", StringComparison.OrdinalIgnoreCase)
                && r.Percent.HasValue
                && !r.IsEstimated
                && (r.RawName.Contains("xbox", StringComparison.OrdinalIgnoreCase)
                    || r.Name.Contains("xbox", StringComparison.OrdinalIgnoreCase)));

            if (exactBtXboxCount <= 0)
            {
                return new List<BatteryReading>(readings);
            }

            var result = new List<BatteryReading>(readings.Count);
            int suppressRemaining = exactBtXboxCount;
            foreach (BatteryReading r in readings)
            {
                if (suppressRemaining > 0
                    && r.Id.StartsWith("xbox:xinput:", StringComparison.OrdinalIgnoreCase)
                    && r.IsEstimated)
                {
                    suppressRemaining--;
                    DiagnosticsLog.Add($"Dedup: suppressed coarse {r.Id} ({r.DisplayPercent}) in favor of exact Bluetooth PnP Xbox reading.");
                    continue;
                }
                result.Add(r);
            }
            return result;
        }

        /// <summary>
        /// Applies per-device overrides (alias/icon/hidden), appends non-expired offline sleep caches,
        /// and sorts devices by pinned priority + user custom order.
        /// </summary>
        public static BatteryReading[] MergeWithPreferences(
            BatteryReading[] liveReadings,
            AppPreferences prefs,
            out BatteryReading[] hiddenDevices,
            DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            var deduped = DeduplicateReadings(liveReadings);
            var combined = new List<BatteryReading>(deduped.Count + prefs.OfflineCache.Count);
            var liveIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (BatteryReading r in deduped)
            {
                if (string.IsNullOrWhiteSpace(r.Id)) continue;
                liveIds.Add(r.Id);
                DeviceOverride? ov = prefs.GetDeviceOverride(r.Id);
                combined.Add(ov != null ? r.WithOverrides(ov.Alias, ov.KindOverride) : r);
            }

            if (prefs.OfflineCacheHours > 0)
            {
                foreach (CachedDeviceSnapshot snap in prefs.OfflineCache.Values)
                {
                    if (string.IsNullOrWhiteSpace(snap.Id) || liveIds.Contains(snap.Id))
                    {
                        continue;
                    }
                    double ageHours = (now - snap.LastSeenUtc).TotalHours;
                    if (ageHours < -0.25 || ageHours > prefs.OfflineCacheHours)
                    {
                        continue;
                    }

                    DeviceOverride? ov = prefs.GetDeviceOverride(snap.Id);
                    string offlineStatus = Localizer.Tf("dev.offline_last_fmt", Localizer.FormatRelativeAge(snap.LastSeenUtc, now));
                    combined.Add(BatteryReading.CreateOfflineCached(
                        id: snap.Id,
                        rawName: snap.RawName,
                        alias: ov?.Alias,
                        brand: snap.Brand,
                        protocolName: snap.ProtocolName,
                        rawKind: snap.RawKind,
                        kindOverride: ov?.KindOverride,
                        percent: snap.Percent,
                        isEstimated: snap.IsEstimated,
                        linkText: snap.LinkText,
                        lastSeenUtc: snap.LastSeenUtc,
                        offlineStatusText: offlineStatus));
                }
            }

            var visible = new List<BatteryReading>(combined.Count);
            var hidden = new List<BatteryReading>();
            foreach (BatteryReading item in combined)
            {
                if (prefs.IsHidden(item.Id))
                {
                    hidden.Add(item);
                }
                else
                {
                    visible.Add(item);
                }
            }

            var orderIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < prefs.DeviceOrder.Count; i++)
            {
                if (!orderIndex.ContainsKey(prefs.DeviceOrder[i]))
                {
                    orderIndex[prefs.DeviceOrder[i]] = i;
                }
            }

            var pinIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < prefs.PinnedDeviceIds.Count; i++)
            {
                if (!pinIndex.ContainsKey(prefs.PinnedDeviceIds[i]))
                {
                    pinIndex[prefs.PinnedDeviceIds[i]] = i;
                }
            }

            var sorted = visible
                .Select((r, originalIdx) => (Reading: r, OriginalIdx: originalIdx))
                .OrderBy(x => pinIndex.ContainsKey(x.Reading.Id) ? 0 : 1)
                .ThenBy(x => orderIndex.TryGetValue(x.Reading.Id, out int oi) ? oi : int.MaxValue)
                .ThenBy(x => pinIndex.TryGetValue(x.Reading.Id, out int pi) ? pi : int.MaxValue)
                .ThenBy(x => x.Reading.IsOfflineCached ? 1 : 0)
                .ThenBy(x => x.OriginalIdx)
                .Select(x => x.Reading)
                .ToArray();

            hiddenDevices = hidden.ToArray();
            return sorted;
        }

        public static BatteryReading[] SelectSummary(BatteryReading[] available, IReadOnlyList<string> pinnedIds, int limit)
        {
            int cap = Math.Clamp(limit, 1, 4);
            var selected = new List<BatteryReading>(cap);

            foreach (string pinned in pinnedIds)
            {
                if (selected.Count >= cap) break;
                if (string.IsNullOrWhiteSpace(pinned)) continue;

                BatteryReading? match = Array.Find(available, r =>
                    r.Percent.HasValue && string.Equals(r.Id, pinned, StringComparison.OrdinalIgnoreCase));
                if (match != null && !selected.Contains(match))
                {
                    selected.Add(match);
                }
            }

            foreach (BatteryReading item in available)
            {
                if (selected.Count >= cap) break;
                if (item.Percent.HasValue && !string.IsNullOrWhiteSpace(item.Id) && !selected.Contains(item))
                {
                    selected.Add(item);
                }
            }

            return selected.ToArray();
        }

        public static BatteryReading[] CreateDemoReadings()
        {
            return new[]
            {
                new BatteryReading("demo:atk-f1", "ATK 烈空 F1 Ultimate", "ATK", "ATK / CompX", DeviceKind.Mouse, 86, false, false, "已读取", "2.4 GHz"),
                new BatteryReading("demo:logitech-g915x", "G915 X LIGHTSPEED TKL", "Logitech", "HID++ 2.0", DeviceKind.Keyboard, 72, false, false, "已读取", "LIGHTSPEED"),
                new BatteryReading("demo:hyperx-cloud3s", "Cloud III S Wireless", "HyperX", "HyperX HID", DeviceKind.Headset, 18, false, false, "低电量提醒", "2.4 GHz"),
                new BatteryReading("demo:sony-dualsense", "DualSense 无线手柄", "Sony", "DualSense HID", DeviceKind.Gamepad, 94, true, true, "充电中", "Bluetooth")
            };
        }
    }
}
