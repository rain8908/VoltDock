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
    /// Nintendo Switch Pro Controller (057E:2009, including compatible third-party pads) & Joy-Con L/R (2006 / 2007).
    /// Queries read-only Device Info subcommand 0x02 (zero rumble) and decodes report 0x21 / 0x30 byte[2].
    /// </summary>
    public sealed class NintendoSwitchProtocol : IBatteryProtocol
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

        private static int _packetCounter;
        private static readonly int[] LevelSteps = { 10, 25, 50, 75, 100 };

        private static readonly Dictionary<string, string> KnownPids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["2009"] = "Nintendo Switch Pro 手柄",
            ["2006"] = "Nintendo Joy-Con (L)",
            ["2007"] = "Nintendo Joy-Con (R)"
        };

        public string Id => "nintendo-switch";
        public string DisplayName => "Nintendo Switch / Joy-Con 手柄";
        public string Category => "手柄";
        public string CoverageSummary => "Switch Pro Controller（含兼容副厂）、Joy-Con (L/R) 蓝牙与 USB 手柄 (VID 057E)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces
                .Where(i => i.MatchesVid("057e") && KnownPids.ContainsKey(i.Pid))
                .ToArray();

            DiagnosticsLog.Add($"NintendoSwitch: matching HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.UsagePage != 0x0001 || (caps.Usage != 0x0004 && caps.Usage != 0x0005) || caps.InputLength < 3 || caps.OutputLength < 11)
                {
                    continue;
                }

                byte counter = (byte)(Interlocked.Increment(ref _packetCounter) & 0x0F);
                byte[] req = BuildDeviceInfoRequest(counter, caps.OutputLength);
                ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                if (!DiagnosticsLog.WriteWithLog(handle, req, $"Switch {iface.Pid}"))
                {
                    continue;
                }

                BatteryInfo? info = ProtocolHelpers.ReceiveTyped(
                    handle,
                    caps.InputLength,
                    timeoutMs: 900,
                    ParseInputReport);
                if (!info.HasValue)
                {
                    continue;
                }

                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), KnownPids[iface.Pid]);
                bool isUsb = PnpNative.IsUsbBacked(iface.DevNode);

                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"nintendo:{iface.Pid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: "Nintendo",
                    protocolName: "Switch HID",
                    kind: DeviceKind.Gamepad,
                    percent: info.Value.Percent,
                    isCharging: info.Value.IsCharging,
                    isEstimated: true,
                    statusText: info.Value.IsCharging ? "充电中 (分档估算)" : "分档估算",
                    linkText: isUsb ? "USB 有线" : "Bluetooth"));
            }
        }

        public static byte[] BuildDeviceInfoRequest(byte counter, int outputLength)
        {
            return ProtocolHelpers.BuildPaddedPacket(
                Math.Max(11, outputLength),
                0x01,
                (byte)(counter & 0x0F),
                0x00, 0x01, 0x40, 0x40,
                0x00, 0x01, 0x40, 0x40,
                0x02);
        }

        public static BatteryInfo? ParseInputReport(byte[] frame, int count)
        {
            if (frame == null || count < 3 || (frame[0] != 0x21 && frame[0] != 0x30))
            {
                return null;
            }

            int tier = frame[2] >> 5;
            if (tier > 4)
            {
                return null;
            }
            bool charging = (frame[2] & 0x10) != 0;
            return new BatteryInfo(LevelSteps[tier], charging);
        }
    }
}
