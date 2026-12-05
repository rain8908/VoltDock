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
    /// Audeze Maxwell / Maxwell 2 (VID 3329) & Skullcandy PLYR / Crusher PLYR 720 (VID 34F0).
    /// Speaks the Airoha RACE framing over 62-byte HID reports using native HidD_GetInputReport (no external scripts).
    /// </summary>
    public sealed class AudezeRaceProtocol : IBatteryProtocol
    {
        public readonly struct BatteryInfo
        {
            public readonly int Percent;
            public readonly bool IsOffline;

            public BatteryInfo(int percent, bool isOffline = false)
            {
                Percent = percent;
                IsOffline = isOffline;
            }
        }

        private static readonly Dictionary<string, (string Brand, string Name)> KnownDevices = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["3329:4b19"] = ("Audeze", "Audeze Maxwell"),
            ["3329:4b18"] = ("Audeze", "Audeze Maxwell Xbox"),
            ["3329:4b29"] = ("Audeze", "Audeze Maxwell 2"),
            ["3329:4b28"] = ("Audeze", "Audeze Maxwell 2 Xbox"),
            ["3329:4b1e"] = ("Audeze", "Audeze Maxwell (USB)"),
            ["3329:4ba9"] = ("Audeze", "Audeze Maxwell 2 ANC"),
            ["34f0:3210"] = ("Skullcandy", "Skullcandy PLYR"),
            ["34f0:5310"] = ("Skullcandy", "Skullcandy Crusher PLYR 720")
        };

        public string Id => "audeze-race";
        public string DisplayName => "Audeze / Skullcandy 无线耳机";
        public string Category => "耳机";
        public string CoverageSummary => "Audeze Maxwell / Maxwell 2 (PC & Xbox)、Skullcandy PLYR / 720 (Airoha RACE HID)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var groups = context.HidInterfaces
                .Where(i => KnownDevices.ContainsKey($"{i.Vid}:{i.Pid}"))
                .GroupBy(ProtocolHelpers.DeviceUniqueKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            DiagnosticsLog.Add($"Audeze/RACE: matching device groups={groups.Length}");

            foreach (var group in groups)
            {
                HidInterfaceInfo first = group.First();
                var meta = KnownDevices[$"{first.Vid}:{first.Pid}"];

                var ordered = new List<(HidInterfaceInfo Iface, HidCapsInfo Caps, int Priority)>();
                foreach (HidInterfaceInfo iface in group)
                {
                    using SafeFileHandle probe = HidNative.Open(iface.Path, overlapped: false, metadataOnly: true);
                    if (probe.IsInvalid || !HidNative.TryGetCaps(probe, out HidCapsInfo caps))
                    {
                        continue;
                    }
                    int prio = (caps.UsagePage == 0xFF13 && caps.Usage == 0x0001) ? 2 : (caps.UsagePage >= 0xFF00 ? 1 : 0);
                    if (prio > 0 && caps.OutputLength >= 10 && caps.InputLength >= 10)
                    {
                        ordered.Add((iface, caps, prio));
                    }
                }

                foreach (var item in ordered.OrderByDescending(x => x.Priority))
                {
                    BatteryInfo? info = QueryRaceBattery(item.Iface.Path, item.Caps);
                    if (!info.HasValue)
                    {
                        continue;
                    }
                    if (info.Value.IsOffline)
                    {
                        break;
                    }

                    foreach (HidInterfaceInfo iface in group) context.Claim(iface.Path);
                    string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(item.Iface.Path), meta.Name);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"audeze:{group.Key}",
                        name: name,
                        brand: meta.Brand,
                        protocolName: "Airoha RACE HID",
                        kind: DeviceKind.Headset,
                        percent: info.Value.Percent,
                        isCharging: false,
                        isEstimated: false,
                        statusText: "已读取",
                        linkText: first.Pid.Equals("4b1e", StringComparison.OrdinalIgnoreCase) ? "USB 有线" : "2.4 GHz"));
                    break;
                }
            }
        }

        private static BatteryInfo? QueryRaceBattery(string path, HidCapsInfo caps)
        {
            using SafeFileHandle handle = HidNative.Open(path, overlapped: true);
            if (handle.IsInvalid)
            {
                return null;
            }

            byte[] req = BuildBatteryRequest(Math.Max(62, caps.OutputLength));
            bool sent = HidNative.Transfer(handle, req, write: true, 300) == req.Length
                || HidNative.HidD_SetOutputReport(handle, req, req.Length);
            if (!sent)
            {
                return null;
            }

            var reports = new List<byte[]>(7);
            int inLen = Math.Max(62, caps.InputLength);
            byte[] replyIds = { 0x07, 0x06 };

            for (int i = 0; i < 7; i++)
            {
                Thread.Sleep(25);
                byte[]? fetched = null;
                foreach (byte rid in replyIds)
                {
                    byte[] buf = new byte[inLen];
                    buf[0] = rid;
                    if (HidNative.HidD_GetInputReport(handle, buf, buf.Length))
                    {
                        fetched = buf;
                        break;
                    }
                }

                if (fetched == null)
                {
                    byte[] buf = new byte[inLen];
                    if (HidNative.Transfer(handle, buf, write: false, 80) > 0)
                    {
                        fetched = buf;
                    }
                }

                if (fetched != null)
                {
                    reports.Add(fetched);
                    BatteryInfo? parsed = ParseRaceReports(reports);
                    if (parsed.HasValue)
                    {
                        return parsed;
                    }
                }
            }

            return ParseRaceReports(reports);
        }

        public static byte[] BuildBatteryRequest(int length = 62)
        {
            // Report 0x06, fragLen 7, route 0x80 (headset), RACE: 05 5A 03 00 D6 0C 00
            return ProtocolHelpers.BuildPaddedPacket(Math.Max(10, length), 0x06, 0x07, 0x80, 0x05, 0x5A, 0x03, 0x00, 0xD6, 0x0C, 0x00);
        }

        public static BatteryInfo? ParseRaceReports(IReadOnlyList<byte[]> reports)
        {
            var stream = new List<byte>(256);
            foreach (byte[] report in reports)
            {
                if (report == null || report.Length < 4) continue;
                int fragLen = report[1];
                if (fragLen <= 0) continue;
                int copyLen = Math.Min(fragLen, report.Length - 3);
                for (int k = 0; k < copyLen; k++)
                {
                    stream.Add(report[3 + k]);
                }
            }

            int i = 0;
            while (i + 4 <= stream.Count)
            {
                if (stream[i] != 0x05)
                {
                    i++;
                    continue;
                }

                byte type = stream[i + 1];
                int size = stream[i + 2] | (stream[i + 3] << 8);
                if (size < 0 || i + 4 + size > stream.Count)
                {
                    break;
                }

                if (size >= 3 && stream[i + 4] == 0xD6 && stream[i + 5] == 0x0C)
                {
                    if (type == 0x5D && size >= 5)
                    {
                        return new BatteryInfo(Math.Min(100, (int)stream[i + 8]));
                    }
                    if (type == 0x5B && stream[i + 6] != 0x00)
                    {
                        return new BatteryInfo(0, isOffline: true);
                    }
                }

                i += 4 + size;
            }

            return null;
        }
    }
}
