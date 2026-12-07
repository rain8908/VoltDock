using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using VoltDock.Models;

namespace VoltDock.Services
{
    public sealed class BatteryHistorySample
    {
        public long UnixSeconds { get; set; }
        public int Percent { get; set; }
        public bool IsCharging { get; set; }

        public DateTime TimestampUtc => DateTimeOffset.FromUnixTimeSeconds(UnixSeconds).UtcDateTime;
    }

    public sealed class BatteryTrendSummary
    {
        public IReadOnlyList<BatteryHistorySample> Samples24h { get; }
        public IReadOnlyList<BatteryHistorySample> Samples7d { get; }
        public double? DrainRatePerHour { get; }
        public double? EstimatedRemainingHours { get; }
        public int? MinPercent { get; }
        public int? MaxPercent { get; }

        public BatteryTrendSummary(
            IReadOnlyList<BatteryHistorySample> samples24h,
            IReadOnlyList<BatteryHistorySample> samples7d,
            double? drainRatePerHour,
            double? estimatedRemainingHours,
            int? minPercent,
            int? maxPercent)
        {
            Samples24h = samples24h;
            Samples7d = samples7d;
            DrainRatePerHour = drainRatePerHour;
            EstimatedRemainingHours = estimatedRemainingHours;
            MinPercent = minPercent;
            MaxPercent = maxPercent;
        }
    }

    public sealed class BatteryHistoryStore
    {
        public const int RetentionDays = 14;
        public const int MaxSamplesPerDevice = 2000;
        private const int PeriodicSampleSeconds = 15 * 60;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = false,
            PropertyNameCaseInsensitive = true
        };

        private readonly bool _demoMode;
        private readonly string _historyFilePath;
        private readonly Dictionary<string, List<BatteryHistorySample>> _series = new(StringComparer.OrdinalIgnoreCase);

        public BatteryHistoryStore(string dataDirectory, bool demoMode)
        {
            _demoMode = demoMode;
            _historyFilePath = Path.Combine(string.IsNullOrWhiteSpace(dataDirectory) ? AppPreferences.DefaultDataDirectory : dataDirectory, "history.json");

            if (_demoMode)
            {
                SeedDemoHistory(DateTime.UtcNow);
            }
            else
            {
                Load();
            }
        }

        private sealed class HistoryDto
        {
            public int SchemaVersion { get; set; } = 1;
            public Dictionary<string, List<BatteryHistorySample>>? Devices { get; set; }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_historyFilePath))
                {
                    return;
                }
                string json = File.ReadAllText(_historyFilePath);
                HistoryDto? dto = JsonSerializer.Deserialize<HistoryDto>(json, JsonOptions);
                if (dto?.Devices == null)
                {
                    return;
                }

                long cutoff = DateTimeOffset.UtcNow.AddDays(-RetentionDays).ToUnixTimeSeconds();
                foreach (var kv in dto.Devices)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value == null) continue;
                    var cleaned = kv.Value
                        .Where(s => s.UnixSeconds >= cutoff && s.Percent >= 0 && s.Percent <= 100)
                        .OrderBy(s => s.UnixSeconds)
                        .TakeLast(MaxSamplesPerDevice)
                        .ToList();
                    if (cleaned.Count > 0)
                    {
                        _series[kv.Key] = cleaned;
                    }
                }
            }
            catch
            {
                // Ignore corrupted history and start fresh
            }
        }

        private void Save()
        {
            if (_demoMode)
            {
                return;
            }
            try
            {
                string? dir = Path.GetDirectoryName(_historyFilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var dto = new HistoryDto
                {
                    SchemaVersion = 1,
                    Devices = _series
                };
                string json = JsonSerializer.Serialize(dto, JsonOptions);
                string tmp = _historyFilePath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, _historyFilePath, overwrite: true);
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[BatteryHistoryStore.Save] {ex.GetType().Name}: {ex.Message}");
            }
        }

        public bool RecordLiveReadings(IEnumerable<BatteryReading> readings, DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            long nowSec = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)).ToUnixTimeSeconds();
            long cutoff = nowSec - (long)RetentionDays * 24 * 3600;
            bool changed = false;

            foreach (BatteryReading r in readings)
            {
                if (string.IsNullOrWhiteSpace(r.Id) || !r.Percent.HasValue || r.IsOfflineCached)
                {
                    continue;
                }

                if (!_series.TryGetValue(r.Id, out List<BatteryHistorySample>? list))
                {
                    list = new List<BatteryHistorySample>();
                    _series[r.Id] = list;
                }

                bool shouldAdd = list.Count == 0;
                if (!shouldAdd)
                {
                    BatteryHistorySample last = list[list.Count - 1];
                    long elapsed = nowSec - last.UnixSeconds;
                    if (elapsed < 0)
                    {
                        continue;
                    }
                    if (last.Percent != r.Percent.Value
                        || last.IsCharging != r.IsCharging
                        || elapsed >= PeriodicSampleSeconds)
                    {
                        shouldAdd = true;
                    }
                }

                if (shouldAdd)
                {
                    list.Add(new BatteryHistorySample
                    {
                        UnixSeconds = nowSec,
                        Percent = r.Percent.Value,
                        IsCharging = r.IsCharging
                    });
                    changed = true;
                }

                if (list.Count > 0 && list[0].UnixSeconds < cutoff)
                {
                    list.RemoveAll(s => s.UnixSeconds < cutoff);
                    changed = true;
                }
                if (list.Count > MaxSamplesPerDevice)
                {
                    list.RemoveRange(0, list.Count - MaxSamplesPerDevice);
                    changed = true;
                }
            }

            if (changed)
            {
                Save();
            }

            return changed;
        }

        public IReadOnlyList<BatteryHistorySample> GetSamples(string deviceId, TimeSpan window, DateTime? nowUtc = null)
        {
            if (string.IsNullOrWhiteSpace(deviceId) || !_series.TryGetValue(deviceId, out List<BatteryHistorySample>? list) || list.Count == 0)
            {
                return Array.Empty<BatteryHistorySample>();
            }

            DateTime now = nowUtc ?? DateTime.UtcNow;
            long cutoff = new DateTimeOffset(DateTime.SpecifyKind(now - window, DateTimeKind.Utc)).ToUnixTimeSeconds();
            return list.Where(s => s.UnixSeconds >= cutoff).ToList();
        }

        public IReadOnlyList<string> GetRecordedDeviceIds()
        {
            return _series.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key).ToList();
        }

        public void ClearDeviceHistory(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId)) return;
            if (_series.Remove(deviceId))
            {
                Save();
            }
        }

        public BatteryTrendSummary BuildSummary(string deviceId, BatteryReading? current, bool range7Days, DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            IReadOnlyList<BatteryHistorySample> s24 = GetSamples(deviceId, TimeSpan.FromHours(24), now);
            IReadOnlyList<BatteryHistorySample> s7d = GetSamples(deviceId, TimeSpan.FromDays(7), now);
            IReadOnlyList<BatteryHistorySample> active = range7Days ? s7d : s24;

            int? minPct = active.Count > 0 ? active.Min(s => s.Percent) : current?.Percent;
            int? maxPct = active.Count > 0 ? active.Max(s => s.Percent) : current?.Percent;

            (double? drainRate, double? remainingHours) = EstimateDischarge(deviceId, current, now);
            return new BatteryTrendSummary(s24, s7d, drainRate, remainingHours, minPct, maxPct);
        }

        public (double? DrainRatePerHour, double? RemainingHours) EstimateDischarge(string deviceId, BatteryReading? current, DateTime? nowUtc = null)
        {
            if (current == null
                || !current.Percent.HasValue
                || current.Percent.Value <= 0
                || current.IsCharging
                || current.IsOfflineCached
                || string.IsNullOrWhiteSpace(deviceId)
                || !_series.TryGetValue(deviceId, out List<BatteryHistorySample>? all)
                || all.Count < 2)
            {
                return (null, null);
            }

            DateTime now = nowUtc ?? DateTime.UtcNow;
            long windowStart = new DateTimeOffset(DateTime.SpecifyKind(now.AddHours(-36), DateTimeKind.Utc)).ToUnixTimeSeconds();
            var recent = all.Where(s => s.UnixSeconds >= windowStart).ToList();
            if (recent.Count < 2)
            {
                return (null, null);
            }

            // Walk backward from the latest sample to extract the latest contiguous discharge segment
            // Break if charging occurred, battery jumped upward (>= +3%), or there was a >4h sleep gap.
            var segment = new List<BatteryHistorySample>();
            for (int i = recent.Count - 1; i >= 0; i--)
            {
                BatteryHistorySample cur = recent[i];
                if (cur.IsCharging)
                {
                    break;
                }

                if (segment.Count > 0)
                {
                    BatteryHistorySample newer = segment[segment.Count - 1];
                    long gapSec = newer.UnixSeconds - cur.UnixSeconds;
                    if (gapSec > 4 * 3600)
                    {
                        break;
                    }
                    if (newer.Percent - cur.Percent >= 3)
                    {
                        break;
                    }
                }

                segment.Add(cur);
            }

            if (segment.Count < 2)
            {
                return (null, null);
            }

            BatteryHistorySample oldest = segment[segment.Count - 1];
            BatteryHistorySample newest = segment[0];

            double elapsedHours = (newest.UnixSeconds - oldest.UnixSeconds) / 3600.0;
            int dropPercent = oldest.Percent - newest.Percent;

            // Conservative thresholds so coarse-step or freshly connected devices never show noisy guesses
            double minHours = current.IsEstimated ? 2.0 : 0.5;
            int minDrop = current.IsEstimated ? 15 : 2;
            if (elapsedHours < minHours || dropPercent < minDrop)
            {
                return (null, null);
            }

            double drainPerHour = dropPercent / elapsedHours;
            if (drainPerHour < 0.15 || drainPerHour > 45.0)
            {
                return (null, null);
            }

            double remainingHours = current.Percent.Value / drainPerHour;
            if (remainingHours < 0.2 || remainingHours > 720.0)
            {
                return (null, null);
            }

            return (Math.Round(drainPerHour, 2), Math.Round(remainingHours, 1));
        }

        private void SeedDemoHistory(DateTime nowUtc)
        {
            long nowSec = new DateTimeOffset(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)).ToUnixTimeSeconds();

            void AddCurve(string id, (double HoursAgo, int Pct, bool Chg)[] pts)
            {
                _series[id] = pts
                    .OrderByDescending(p => p.HoursAgo)
                    .Select(p => new BatteryHistorySample
                    {
                        UnixSeconds = nowSec - (long)(p.HoursAgo * 3600),
                        Percent = p.Pct,
                        IsCharging = p.Chg
                    })
                    .ToList();
            }

            AddCurve("demo:atk-f1", new[]
            {
                (72.0, 98, false), (58.0, 82, false), (42.0, 65, false), (30.0, 52, false),
                (26.0, 68, true),  (24.0, 99, true),  (20.0, 97, false), (14.0, 94, false),
                (8.0, 91, false),  (4.0, 89, false),  (2.0, 87, false),  (0.0, 86, false)
            });

            AddCurve("demo:logitech-g915x", new[]
            {
                (96.0, 94, false), (72.0, 88, false), (48.0, 82, false), (24.0, 77, false),
                (16.0, 76, false), (10.0, 75, false), (5.0, 73, false),  (0.0, 72, false)
            });

            AddCurve("demo:hyperx-cloud3s", new[]
            {
                (48.0, 92, false), (32.0, 74, false), (20.0, 56, false), (12.0, 40, false),
                (6.0, 29, false),  (3.0, 23, false),  (1.0, 20, false),  (0.0, 18, false)
            });

            AddCurve("demo:sony-dualsense", new[]
            {
                (30.0, 78, false), (18.0, 54, false), (8.0, 32, false), (3.0, 26, false),
                (2.0, 48, true),   (1.0, 76, true),   (0.3, 89, true),  (0.0, 94, true)
            });
        }
    }
}
