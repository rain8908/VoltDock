using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    /// <summary>
    /// SteelSeries wireless headsets & mice (VID 1038):
    /// - Arctis Nova 7 / 7X / 7P / Gen 2 / Nova 3P / Nova 3X (0xB0)
    /// - Arctis Nova Pro Wireless (0x06 0xB0)
    /// - Arctis 7 (2018/2019) / Arctis 1 Wireless / Arctis 9 / Arctis Pro Wireless (0x06 0x18)
    /// - Aerox 3 / 5 / 9 Wireless, Rival 3 Wireless, Prime / Prime Mini Wireless (0x00 0xD2)
    /// </summary>
    public sealed class SteelSeriesProtocol : IBatteryProtocol
    {
        private static readonly HashSet<string> Nova7Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "2202", "22a1", "227e", "2206", "220a", "22a5", "22a7", "2269", "226d"
        };

        private static readonly HashSet<string> NovaProPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "12e0", "12e5"
        };

        private static readonly Dictionary<string, string> ClassicArctisPids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["1260"] = "Arctis 7 (2018)",
            ["12ad"] = "Arctis 7 (2019)",
            ["12b3"] = "Arctis 1 Wireless",
            ["12b6"] = "Arctis 1 Wireless Xbox",
            ["12c2"] = "Arctis 9 Wireless",
            ["1290"] = "Arctis Pro Wireless"
        };

        private static readonly Dictionary<string, string> WirelessMousePids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["1838"] = "Aerox 3 Wireless",
            ["1878"] = "Aerox 3 Wireless",
            ["1852"] = "Aerox 5 Wireless",
            ["185c"] = "Aerox 5 Wireless",
            ["1860"] = "Aerox 5 Wireless",
            ["1858"] = "Aerox 9 Wireless",
            ["1874"] = "Aerox 9 Wireless",
            ["1830"] = "Rival 3 Wireless",
            ["1840"] = "Prime Wireless",
            ["1842"] = "Prime Wireless",
            ["184c"] = "Prime Mini Wireless",
            ["184e"] = "Prime Mini Wireless"
        };

        public string Id => "steelseries";
        public string DisplayName => "SteelSeries 赛睿无线外设";
        public string Category => "耳机 / 鼠标";
        public string CoverageSummary => "Arctis Nova 7/3/Pro、Arctis 7/1/9/Pro、Aerox 3/5/9、Rival 3、Prime Wireless";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("1038")).ToArray();
            DiagnosticsLog.Add($"SteelSeries: HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                BatteryReading? reading = null;
                if (Nova7Pids.Contains(iface.Pid))
                {
                    reading = ReadNova7(iface, handle, caps);
                }
                else if (NovaProPids.Contains(iface.Pid))
                {
                    reading = ReadNovaPro(iface, handle, caps);
                }
                else if (ClassicArctisPids.TryGetValue(iface.Pid, out string? arctisName))
                {
                    reading = ReadClassicArctis(iface, handle, caps, arctisName);
                }
                else if (WirelessMousePids.TryGetValue(iface.Pid, out string? mouseName))
                {
                    reading = ReadWirelessMouse(iface, handle, caps, mouseName);
                }

                if (reading != null)
                {
                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, reading);
                }
            }
        }

        private static BatteryReading? ReadNova7(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            if (caps.UsagePage != 0xFFC0 || !iface.Path.Contains("&mi_03", StringComparison.OrdinalIgnoreCase) || caps.InputLength < 4 || caps.OutputLength < 2)
            {
                return null;
            }

            bool isOriginal = iface.Pid is "2202" or "2206" or "220a";
            byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0xB0);
            int? level = ProtocolHelpers.ExchangeHid(handle, req, caps.InputLength, "SteelSeries Nova 7", (d, c) => ParseNova7(d, c, isOriginal), out byte[]? reply);
            if (!level.HasValue || reply == null)
            {
                return null;
            }

            int off = reply[0] == 0 ? 1 : 0;
            bool charging = reply[off + 3] == 1;
            string status = charging ? "充电中" : "已读取";
            if (isOriginal) status += " · 电量估算";

            string name = iface.Pid switch
            {
                "227e" => "Arctis Nova 7 Gen 2",
                "2206" or "22a5" => "Arctis Nova 7X",
                "220a" or "22a7" => "Arctis Nova 7P",
                "2269" => "Arctis Nova 3P Wireless",
                "226d" => "Arctis Nova 3X Wireless",
                _ => "Arctis Nova 7"
            };

            return new BatteryReading(
                id: $"steelseries:nova7:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: name,
                brand: "SteelSeries",
                protocolName: "SteelSeries Nova",
                kind: DeviceKind.Headset,
                percent: level.Value,
                isCharging: charging,
                isEstimated: isOriginal,
                statusText: status,
                linkText: "2.4 GHz");
        }

        private static BatteryReading? ReadNovaPro(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            if ((caps.UsagePage != 0xFFC0 && caps.UsagePage != 0xFF00)
                || caps.InputLength < 16 || caps.OutputLength < 2
                || (!iface.Path.Contains("&mi_03", StringComparison.OrdinalIgnoreCase) && !iface.Path.Contains("&mi_04", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x06, 0xB0);
            int? level = ProtocolHelpers.ExchangeHid(handle, req, caps.InputLength, "SteelSeries Nova Pro", ParseNovaPro, out byte[]? reply);
            if (!level.HasValue || reply == null)
            {
                return null;
            }

            bool charging = reply[15] == 2;
            return new BatteryReading(
                id: $"steelseries:novapro:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: "Arctis Nova Pro Wireless",
                brand: "SteelSeries",
                protocolName: "SteelSeries Nova Pro",
                kind: DeviceKind.Headset,
                percent: level.Value,
                isCharging: charging,
                isEstimated: true,
                statusText: charging ? "充电中 · 电量估算" : "电量估算",
                linkText: "2.4 GHz");
        }

        private static BatteryReading? ReadClassicArctis(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps, string modelName)
        {
            if ((caps.UsagePage != 0xFF43 && caps.UsagePage != 0xFFC0 && caps.UsagePage != 0xFF00) || caps.InputLength < 4 || caps.OutputLength < 2)
            {
                return null;
            }

            byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x06, 0x18);
            int? level = ProtocolHelpers.ExchangeHid(handle, req, caps.InputLength, $"SteelSeries {modelName}", ParseClassicArctis, out _);
            if (!level.HasValue)
            {
                return null;
            }

            return new BatteryReading(
                id: $"steelseries:arctis:{iface.Pid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: modelName,
                brand: "SteelSeries",
                protocolName: "SteelSeries Arctis",
                kind: DeviceKind.Headset,
                percent: level.Value,
                isCharging: false,
                isEstimated: false,
                statusText: "已读取",
                linkText: "2.4 GHz");
        }

        private static BatteryReading? ReadWirelessMouse(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps, string modelName)
        {
            if (caps.UsagePage != 0xFFC0 || caps.InputLength < 3 || caps.OutputLength < 2)
            {
                return null;
            }

            byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0xD2);
            int? level = ProtocolHelpers.ExchangeHid(handle, req, caps.InputLength, $"SteelSeries {modelName}", ParseMouseBattery, out byte[]? reply);
            if (!level.HasValue || reply == null)
            {
                return null;
            }

            int off = reply[0] == 0 ? 1 : 0;
            bool charging = (reply[off + 1] & 0x80) != 0;
            return new BatteryReading(
                id: $"steelseries:mouse:{iface.Pid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: modelName,
                brand: "SteelSeries",
                protocolName: "SteelSeries Mouse",
                kind: DeviceKind.Mouse,
                percent: level.Value,
                isCharging: charging,
                isEstimated: false,
                statusText: charging ? "充电中" : "已读取",
                linkText: "2.4 GHz");
        }

        public static int? ParseNova7(byte[] reply, int count, bool original)
        {
            if (count < 4) return null;
            int off = reply[0] == 0 ? 1 : 0;
            if (count < off + 4 || reply[off] != 0xB0 || reply[off + 1] != 0x03 || reply[off + 3] > 1)
            {
                return null;
            }
            int raw = reply[off + 2];
            if (original)
            {
                return raw <= 4 ? raw * 25 : null;
            }
            return raw <= 100 ? raw : null;
        }

        public static int? ParseNovaPro(byte[] reply, int count)
        {
            if (count < 16 || reply[0] != 0x06 || reply[1] != 0xB0 || reply[6] > 8 || (reply[15] != 2 && reply[15] != 8))
            {
                return null;
            }
            return (reply[6] * 100 + 4) / 8;
        }

        public static int? ParseClassicArctis(byte[] reply, int count)
        {
            if (count < 3) return null;
            if (reply[0] == 0x06 && reply[1] == 0x18 && reply[2] <= 100)
            {
                return reply[2];
            }
            if (count >= 4 && reply[0] == 0x00 && reply[1] == 0x06 && reply[2] == 0x18 && reply[3] <= 100)
            {
                return reply[3];
            }
            return null;
        }

        public static int? ParseMouseBattery(byte[] reply, int count)
        {
            if (count < 2) return null;
            int off = reply[0] == 0 ? 1 : 0;
            if (count < off + 2 || reply[off] != 0xD2)
            {
                return null;
            }
            int raw = reply[off + 1] & 0x7F;
            if (raw == 0 || raw > 100) return null;
            return raw <= 21 ? (raw - 1) * 5 : raw;
        }
    }
}
