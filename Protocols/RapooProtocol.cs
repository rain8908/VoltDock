using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    public sealed class RapooProtocol : IBatteryProtocol
    {
        private static readonly HashSet<string> StandardMousePids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "14a9", "1413", "4613"
        };

        private static readonly HashSet<string> NordicMousePids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1417", "4617", "1414", "4614"
        };

        private static readonly HashSet<string> KeyboardPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1924", "4824"
        };

        public string Id => "rapoo";
        public string DisplayName => "Rapoo 雷柏无线外设";
        public string Category => "键鼠";
        public string CoverageSummary => "VT9 Pro V2、VT7 Gen 2、VT3 Max Gen 2、VT9 Gen 2 Nordic、V700DIY-98 无线键盘";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("24ae")).ToArray();
            DiagnosticsLog.Add($"Rapoo: HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                BatteryReading? reading = null;
                if (StandardMousePids.Contains(iface.Pid))
                {
                    reading = ReadStandardMouse(iface, handle, caps);
                }
                else if (NordicMousePids.Contains(iface.Pid))
                {
                    reading = ReadNordicMouse(iface, handle, caps);
                }
                else if (KeyboardPids.Contains(iface.Pid))
                {
                    reading = ReadKeyboard(iface, handle, caps);
                }

                if (reading != null)
                {
                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, reading);
                }
            }
        }

        private static BatteryReading? ReadStandardMouse(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            bool isVt9Pro = iface.Pid.Equals("14a9", StringComparison.OrdinalIgnoreCase);
            if (caps.UsagePage != 0xFF00 || (caps.Usage != 14 && (isVt9Pro || caps.Usage != 2)) || caps.InputLength < 8 || !HidNative.HasReportId(handle, 0, 7))
            {
                return null;
            }

            string model = isVt9Pro ? "VT9 Pro V2" : "VT7 Gen 2";
            int? level = ProtocolHelpers.ReceiveHid(handle, caps.InputLength, 4200, $"Rapoo {model}", ParseStandardMouse, out byte[]? reply);
            if (!level.HasValue || reply == null)
            {
                return null;
            }

            bool charging = reply[6] == 2;
            bool wireless = !iface.Pid.Equals("4613", StringComparison.OrdinalIgnoreCase);
            return new BatteryReading(
                id: $"rapoo:{model}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: model,
                brand: "Rapoo",
                protocolName: "Rapoo HID",
                kind: DeviceKind.Mouse,
                percent: level.Value,
                isCharging: charging,
                isEstimated: false,
                statusText: charging ? "充电中" : "已读取",
                linkText: wireless ? "2.4 GHz" : "USB 有线");
        }

        private static BatteryReading? ReadNordicMouse(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            if (caps.UsagePage != 0xFF00 || caps.Usage != 2 || (caps.InputLength != 13 && caps.InputLength != 16 && caps.InputLength != 19))
            {
                return null;
            }

            bool isVt3Max = iface.Pid.Equals("1417", StringComparison.OrdinalIgnoreCase) || iface.Pid.Equals("4617", StringComparison.OrdinalIgnoreCase);
            int expectedModelId = isVt3Max ? 17943 : 17940;
            string model = isVt3Max ? "VT3 Max Gen 2" : "VT9 Gen 2";

            int? level = ProtocolHelpers.ReceiveHid(handle, caps.InputLength, 4200, $"Rapoo {model}", (d, c) => ParseNordicMouse(d, c, expectedModelId), out byte[]? reply);
            if (!level.HasValue || reply == null)
            {
                return null;
            }

            bool charging = reply[7] == 2;
            bool wireless = (reply[1] & 0x0F) != 2;
            return new BatteryReading(
                id: $"rapoo:nordic:{model}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: model,
                brand: "Rapoo",
                protocolName: "Rapoo Nordic",
                kind: DeviceKind.Mouse,
                percent: level.Value,
                isCharging: charging,
                isEstimated: false,
                statusText: charging ? "充电中" : "已读取",
                linkText: wireless ? "2.4 GHz" : "USB 有线");
        }

        private static BatteryReading? ReadKeyboard(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            if (caps.UsagePage != 0xFF00 || caps.InputLength < 9 || !HidNative.HasReportId(handle, 0, 0xBD))
            {
                return null;
            }

            int? level = ProtocolHelpers.ReceiveHid(handle, caps.InputLength, 4200, "Rapoo V700DIY-98", ParseKeyboard, out byte[]? reply);
            if (!level.HasValue || reply == null)
            {
                return null;
            }

            bool charging = reply[7] == 2;
            bool wireless = !iface.Pid.Equals("4824", StringComparison.OrdinalIgnoreCase);
            return new BatteryReading(
                id: $"rapoo:v700diy98:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: "V700DIY-98",
                brand: "Rapoo",
                protocolName: "Rapoo HID",
                kind: DeviceKind.Keyboard,
                percent: level.Value,
                isCharging: charging,
                isEstimated: false,
                statusText: charging ? "充电中" : "已读取",
                linkText: wireless ? "2.4 GHz" : "USB 有线");
        }

        public static int? ParseStandardMouse(byte[] reply, int count)
        {
            if (count < 8 || reply[0] != 7 || (reply[6] != 1 && reply[6] != 2) || reply[7] > 100)
            {
                return null;
            }
            return reply[7];
        }

        public static int? ParseNordicMouse(byte[] reply, int count, int expectedModelId)
        {
            if ((count != 13 && count != 16 && count != 19)
                || reply[0] != 7
                || ((reply[1] & 0x0F) != 0 && (reply[1] & 0x0F) != 2)
                || (reply[7] != 1 && reply[7] != 2)
                || reply[8] > 100)
            {
                return null;
            }
            if (count >= 15 && (reply[13] | (reply[14] << 8)) != expectedModelId)
            {
                return null;
            }
            return reply[8];
        }

        public static int? ParseKeyboard(byte[] reply, int count)
        {
            if (count < 9 || reply[0] != 0xBD || (reply[7] != 1 && reply[7] != 2) || reply[8] > 100)
            {
                return null;
            }
            return reply[8];
        }
    }
}
