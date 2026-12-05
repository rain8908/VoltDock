using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    /// <summary>
    /// Edifier HECATE wireless gaming headsets (VID 35BB): G5 Max, G5 Max Dock, G5 MAX v2 (wireless & cable).
    /// Queries D0/E0 35 BB 01 00; sends LED wake (ED 01) only on silence and throttled to once per 5 minutes to avoid audio crackle.
    /// </summary>
    public sealed class EdifierHecateProtocol : IBatteryProtocol
    {
        public readonly struct BatteryInfo
        {
            public readonly int Percent;
            public readonly bool IsCharging;
            public readonly bool IsOffline;

            public BatteryInfo(int percent, bool isCharging, bool isOffline = false)
            {
                Percent = percent;
                IsCharging = isCharging;
                IsOffline = isOffline;
            }
        }

        private readonly struct ModelSpec
        {
            internal readonly string Name;
            internal readonly byte ReportId;
            internal readonly string QueryPathHint;
            internal readonly string WakePathHint;
            internal readonly bool Wired;

            internal ModelSpec(string name, byte reportId, string queryHint, string wakeHint, bool wired)
            {
                Name = name;
                ReportId = reportId;
                QueryPathHint = queryHint;
                WakePathHint = wakeHint;
                Wired = wired;
            }
        }

        private static readonly Dictionary<string, ModelSpec> KnownPids = new Dictionary<string, ModelSpec>(StringComparer.OrdinalIgnoreCase)
        {
            ["a00b"] = new ModelSpec("漫步者 HECATE G5 Max", 0xD0, "mi_03&col03", "mi_03&col04", wired: false),
            ["a228"] = new ModelSpec("漫步者 HECATE G5 Max 底座版", 0xD0, "mi_04&col03", "mi_04&col04", wired: false),
            ["a23f"] = new ModelSpec("漫步者 HECATE G5 MAX v2", 0xD0, "mi_04&col03", "mi_04&col04", wired: false),
            ["a211"] = new ModelSpec("漫步者 HECATE G5 Max", 0xE0, "mi_03&col02", "mi_03&col03", wired: true),
            ["a229"] = new ModelSpec("漫步者 HECATE G5 Max", 0xE0, "mi_03&col02", "mi_03&col03", wired: true),
            ["a23e"] = new ModelSpec("漫步者 HECATE G5 MAX v2", 0xE0, "mi_03&col02", "mi_03&col03", wired: true),
        };

        private static readonly Dictionary<string, DateTime> LastWakeByKey = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan WakeCooldown = TimeSpan.FromMinutes(5);

        public string Id => "edifier-hecate";
        public string DisplayName => "EDIFIER 漫步者电竞 HECATE";
        public string Category => "耳机";
        public string CoverageSummary => "漫步者电竞 HECATE G5 Max / 底座版 / G5 MAX v2 2.4G 与有线耳机 (VID 35BB)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var groups = context.HidInterfaces
                .Where(i => i.MatchesVid("35bb") && KnownPids.ContainsKey(i.Pid))
                .GroupBy(ProtocolHelpers.DeviceUniqueKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            DiagnosticsLog.Add($"HECATE: matching device groups={groups.Length}");

            foreach (var group in groups)
            {
                HidInterfaceInfo first = group.First();
                ModelSpec spec = KnownPids[first.Pid];

                HidInterfaceInfo? queryIface = group.FirstOrDefault(i => i.Path.Contains(spec.QueryPathHint, StringComparison.OrdinalIgnoreCase));
                if (queryIface == null)
                {
                    foreach (HidInterfaceInfo candidate in group)
                    {
                        using SafeFileHandle probe = HidNative.Open(candidate.Path, overlapped: false, metadataOnly: true);
                        if (!probe.IsInvalid && HidNative.TryGetCaps(probe, out HidCapsInfo pCaps) && pCaps.UsagePage == 0xFF02 && pCaps.Usage == 0x0002)
                        {
                            queryIface = candidate;
                            break;
                        }
                    }
                }

                if (queryIface == null)
                {
                    continue;
                }

                BatteryInfo? result = QueryChannel(queryIface, spec.ReportId);

                // If silent (newly plugged receiver), send a throttled wake packet on the LED collection once per 5 minutes.
                if (!result.HasValue)
                {
                    HidInterfaceInfo? wakeIface = group.FirstOrDefault(i => i.Path.Contains(spec.WakePathHint, StringComparison.OrdinalIgnoreCase));
                    if (wakeIface != null && CanWake(group.Key))
                    {
                        SendWake(wakeIface);
                        Thread.Sleep(200);
                        result = QueryChannel(queryIface, spec.ReportId);
                    }
                }

                if (!result.HasValue || result.Value.IsOffline)
                {
                    continue;
                }

                foreach (HidInterfaceInfo iface in group) context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"hecate:{group.Key}",
                    name: spec.Name,
                    brand: "漫步者 HECATE",
                    protocolName: "HECATE HID",
                    kind: DeviceKind.Headset,
                    percent: result.Value.Percent,
                    isCharging: result.Value.IsCharging,
                    isEstimated: false,
                    statusText: result.Value.IsCharging ? "充电中" : "已读取",
                    linkText: spec.Wired ? "USB 有线" : "2.4 GHz"));
            }
        }

        private static bool CanWake(string key)
        {
            DateTime now = DateTime.UtcNow;
            if (LastWakeByKey.TryGetValue(key, out DateTime prev) && now - prev < WakeCooldown)
            {
                return false;
            }
            LastWakeByKey[key] = now;
            return true;
        }

        private static void SendWake(HidInterfaceInfo wakeIface)
        {
            using SafeFileHandle handle = HidNative.Open(wakeIface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps) || caps.OutputLength < 2)
            {
                return;
            }
            byte[] wakeReq = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0xED, 0x01);
            DiagnosticsLog.WriteWithLog(handle, wakeReq, "HECATE wake");
        }

        private static BatteryInfo? QueryChannel(HidInterfaceInfo iface, byte reportId)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps) || caps.OutputLength < 5 || caps.InputLength < 8)
            {
                return null;
            }

            byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, reportId, 0x35, 0xBB, 0x01, 0x00);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, $"HECATE {iface.Pid}"))
            {
                return null;
            }

            return ProtocolHelpers.ReceiveTyped(
                handle,
                caps.InputLength,
                timeoutMs: 650,
                (buf, count) => ParseResponse(buf, count, reportId));
        }

        public static BatteryInfo? ParseResponse(byte[] frame, int count, byte expectedReportId)
        {
            if (frame == null || count < 8 || frame[0] != expectedReportId || frame[1] != 0x35 || frame[2] != 0xBB || frame[3] < 3 || frame[4] != 0x00)
            {
                return null;
            }

            if (expectedReportId == 0xD0 && frame[5] != 0x01)
            {
                return new BatteryInfo(0, isCharging: false, isOffline: true);
            }

            int level = frame[6] % 101;
            if (level < 1)
            {
                return null;
            }

            bool charging = frame[3] >= 4 && (frame[7] % 3) == 1;
            return new BatteryInfo(level, charging);
        }
    }
}
