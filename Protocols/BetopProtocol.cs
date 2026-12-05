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
    /// Betop (北通) wireless gamepads (VID 20BC): Kunpeng 20 (5191) and compatible vendor-interface receivers.
    /// Read-only status command: Report ID 0x02, header 0x15 (cmd=5, subcmd=1).
    /// Reply: 02 15 <percent 0..100> <xx> <flags (low nibble != 0 => charging)>.
    /// </summary>
    public sealed class BetopProtocol : IBatteryProtocol
    {
        public readonly struct BatteryInfo
        {
            public readonly int Percent;
            public readonly bool IsCharging;

            public BatteryInfo(int percent, bool isCharging)
            {
                Percent = percent;
                IsCharging = isCharging;
            }
        }

        public string Id => "betop";
        public string DisplayName => "Betop 北通无线手柄";
        public string Category => "手柄";
        public string CoverageSummary => "北通鲲鹏 20 (BTP-KP20EB) 及同协议家族 2.4G 无线手柄 (VID 20BC, 命令 0x02 0x15)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("20bc")).ToArray();
            DiagnosticsLog.Add($"Betop: VID 20BC HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                // Windows HID may report vendor page 0xFF00 byte-swapped as 0x00FF on some Betop receivers.
                bool vendorPage = caps.UsagePage == 0xFF00 || caps.UsagePage == 0x00FF;
                if (!vendorPage || caps.Usage != 0x0003 || caps.InputLength < 5 || caps.OutputLength < 2)
                {
                    continue;
                }

                byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x02, 0x15);
                ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                if (!DiagnosticsLog.WriteWithLog(handle, req, $"Betop {iface.Pid}"))
                {
                    continue;
                }

                BatteryInfo? info = ProtocolHelpers.ReceiveTyped(
                    handle,
                    caps.InputLength,
                    timeoutMs: 650,
                    ParseStatusReport);
                if (!info.HasValue)
                {
                    continue;
                }

                string fallback = iface.Pid.Equals("5191", StringComparison.OrdinalIgnoreCase)
                    ? "北通鲲鹏 20"
                    : "北通无线手柄";
                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), fallback);

                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"betop:{iface.Pid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: "北通 Betop",
                    protocolName: "Betop HID",
                    kind: DeviceKind.Gamepad,
                    percent: info.Value.Percent,
                    isCharging: info.Value.IsCharging,
                    isEstimated: false,
                    statusText: info.Value.IsCharging ? "充电中" : "已读取",
                    linkText: "2.4 GHz"));
            }
        }

        public static BatteryInfo? ParseStatusReport(byte[] frame, int count)
        {
            if (frame == null || count < 5 || frame[0] != 0x02 || frame[1] != 0x15)
            {
                return null;
            }

            int percent = frame[2];
            bool charging = (frame[4] & 0x0F) != 0;
            if (percent > 100 || (percent == 0 && !charging))
            {
                return null;
            }
            return new BatteryInfo(percent, charging);
        }
    }
}
