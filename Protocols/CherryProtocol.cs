using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    public sealed class CherryProtocol : IBatteryProtocol
    {
        private static readonly HashSet<string> SupportedPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "00ea", "00e3", "01e4"
        };

        public string Id => "cherry";
        public string DisplayName => "CHERRY 樱桃无线键盘";
        public string Category => "无线键盘";
        public string CoverageSummary => "MX 3.0S Wireless、PIXIU 75 (VID 046A)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("046a") && SupportedPids.Contains(i.Pid)).ToArray();
            DiagnosticsLog.Add($"CHERRY: matching HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.UsagePage != 0xFF1C || caps.Usage != 0x0092 || caps.InputLength < 10 || caps.OutputLength < 64 || !HidNative.HasReportId(handle, 1, 4))
                {
                    continue;
                }

                int? level = ProtocolHelpers.ExchangeHid(handle, BuildRequest(caps.OutputLength), caps.InputLength, "CHERRY Keyboard", ParseResponse, out byte[]? reply);
                if (!level.HasValue || reply == null)
                {
                    continue;
                }

                bool wired = iface.Pid.Equals("00e3", StringComparison.OrdinalIgnoreCase);
                bool usbPowered = reply[9] != 0;
                string model = iface.Pid.Equals("01e4", StringComparison.OrdinalIgnoreCase) ? "PIXIU 75" : "MX 3.0S Wireless";

                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"cherry:{model}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: model,
                    brand: "CHERRY",
                    protocolName: "CHERRY HID",
                    kind: DeviceKind.Keyboard,
                    percent: level.Value,
                    isCharging: usbPowered,
                    isEstimated: false,
                    statusText: usbPowered ? "USB 供电" : "已读取",
                    linkText: wired ? "USB 有线" : "2.4 GHz"));
            }
        }

        public static byte[] BuildRequest(int length)
        {
            byte[] packet = new byte[length];
            packet[0] = 4;
            packet[1] = 114;
            packet[3] = 26;
            packet[4] = 3;
            packet[7] = 85;
            return packet;
        }

        public static int? ParseResponse(byte[] reply, int count)
        {
            if (count < 10 || reply[0] != 4 || reply[3] != 26 || reply[8] > 100)
            {
                return null;
            }
            int sum = 0;
            int limit = Math.Min(count, 64);
            for (int i = 3; i < limit; i++) sum += reply[i];
            if ((reply[1] | (reply[2] << 8)) != sum)
            {
                return null;
            }
            return reply[8];
        }
    }
}
