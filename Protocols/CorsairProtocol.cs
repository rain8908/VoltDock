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
    /// Corsair wireless headsets (VID 1B1C): Void Pro / Void Elite / HS70 Pro Wireless.
    /// Uses passive telemetry packet (0xC9 0x64) without entering software mode.
    /// </summary>
    public sealed class CorsairProtocol : IBatteryProtocol
    {
        private static readonly Dictionary<string, string> VoidFamilyPids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["1b27"] = "VOID PRO Wireless",
            ["0a14"] = "VOID PRO Wireless",
            ["0a16"] = "VOID Wireless",
            ["0a51"] = "VOID RGB ELITE Wireless",
            ["0a55"] = "VOID RGB ELITE Wireless",
            ["0a3e"] = "HS70 Wireless",
            ["0a4f"] = "HS70 PRO Wireless",
            ["0a4e"] = "HS70 Wireless"
        };

        public string Id => "corsair";
        public string DisplayName => "Corsair 海盗船无线外设";
        public string Category => "耳机";
        public string CoverageSummary => "VOID PRO / VOID RGB ELITE / HS70 Wireless (0xC9 0x64 静默轮询，不干扰灯效)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("1b1c") && VoidFamilyPids.ContainsKey(i.Pid)).ToArray();
            DiagnosticsLog.Add($"Corsair: matching HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.UsagePage < 0xFF00 || caps.InputLength < 5 || caps.OutputLength < 2)
                {
                    continue;
                }

                byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0xC9, 0x64);
                int? level = ProtocolHelpers.ExchangeHid(handle, req, caps.InputLength, "Corsair VOID/HS70", ParseVoidResponse, out byte[]? reply);
                if (!level.HasValue || reply == null)
                {
                    continue;
                }

                bool charging = IsVoidCharging(reply);
                string modelName = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), VoidFamilyPids[iface.Pid]);

                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"corsair:{iface.Pid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: modelName,
                    brand: "Corsair",
                    protocolName: "Corsair HID",
                    kind: DeviceKind.Headset,
                    percent: level.Value,
                    isCharging: charging,
                    isEstimated: false,
                    statusText: charging ? "充电中" : "已读取",
                    linkText: "2.4 GHz"));
            }
        }

        public static int? ParseVoidResponse(byte[] reply, int count)
        {
            // Typical Corsair VOID response: [0xC9, 0x00, batteryByte, statusByte, ...]
            // Or with leading 0x00 report id: [0x00, 0xC9, 0x00, batteryByte, statusByte, ...]
            if (count < 5)
            {
                return null;
            }

            int off = reply[0] == 0xC9 ? 0 : (reply[0] == 0x00 && reply[1] == 0xC9 ? 1 : -1);
            if (off < 0 || count < off + 5)
            {
                return null;
            }

            byte raw = reply[off + 2];
            byte status = reply[off + 4];
            // Disconnected headsets report status == 0x00 with level 0
            if (status == 0x00 && raw == 0x00)
            {
                return null;
            }

            int percent = raw & 0x7F; // Bit 7 marks mic-up / charging flag on Void firmware
            if (percent > 100)
            {
                return null;
            }
            return percent;
        }

        public static bool IsVoidCharging(byte[] reply)
        {
            int off = reply[0] == 0xC9 ? 0 : 1;
            if (reply.Length <= off + 4) return false;
            return reply[off + 4] == 0x04 || reply[off + 4] == 0x05;
        }
    }
}
