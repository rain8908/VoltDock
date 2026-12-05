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
    /// 8BitDo (八位堂) wireless controllers (VID 2DC8):
    /// - D-Input Ultimate 2 Wireless (6012), Ultimate 2 BT (6011), Ultimate 3 (202F) via passive report byte[14]
    /// - Shared X-Input 2.4G dongle (310B) on 0xFF7A:0x0001 (confirms Ultimate 2 dongle 0x6013 before querying battery)
    /// </summary>
    public sealed class EightBitDoProtocol : IBatteryProtocol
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

        private static readonly Dictionary<string, string> DInputPids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["6012"] = "八位堂 猎户座 Ultimate 2",
            ["6011"] = "八位堂 猎户座 Ultimate 2 BT",
            ["202f"] = "八位堂 猎户座 Ultimate 3"
        };

        public string Id => "8bitdo";
        public string DisplayName => "8BitDo 八位堂手柄";
        public string Category => "手柄";
        public string CoverageSummary => "猎户座 Ultimate 2 (2.4G / 蓝牙 / D-Input)、Ultimate 3 (VID 2DC8，免切模式安全读取)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("2dc8")).ToArray();
            DiagnosticsLog.Add($"8BitDo: VID 2DC8 HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                // Path 1: D-Input passive report on gamepad collection (0x01:0x04 / 0x05)
                if (DInputPids.TryGetValue(iface.Pid, out string? dinputName)
                    && caps.UsagePage == 0x0001
                    && (caps.Usage == 0x0004 || caps.Usage == 0x0005)
                    && caps.InputLength >= 15)
                {
                    BatteryInfo? info = ProtocolHelpers.ReceiveTyped(
                        handle,
                        caps.InputLength,
                        timeoutMs: 650,
                        ParseDInputReport);
                    if (info.HasValue)
                    {
                        string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), dinputName);
                        context.Claim(iface.Path);
                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"8bitdo:{iface.Pid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                            name: name,
                            brand: "八位堂 8BitDo",
                            protocolName: "8BitDo HID",
                            kind: DeviceKind.Gamepad,
                            percent: info.Value.Percent,
                            isCharging: info.Value.IsCharging,
                            isEstimated: false,
                            statusText: info.Value.IsCharging ? "充电中" : "已读取",
                            linkText: iface.Pid.Equals("6011", StringComparison.OrdinalIgnoreCase) ? "Bluetooth" : "2.4 GHz / USB"));
                    }
                    continue;
                }

                // Path 2: Shared X-Input dongle 2DC8:310B -> verify 0x6013 (Ultimate 2 on 2.4G dongle) first
                if (iface.Pid.Equals("310b", StringComparison.OrdinalIgnoreCase)
                    && caps.UsagePage == 0xFF7A
                    && caps.Usage == 0x0001
                    && caps.InputLength >= 24
                    && caps.OutputLength >= 7)
                {
                    byte[] idReq = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x81, 0x04, 0x00, 0x01);
                    ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                    if (!DiagnosticsLog.WriteWithLog(handle, idReq, "8BitDo 310B identify"))
                    {
                        continue;
                    }

                    int? devType = ProtocolHelpers.ReceiveTyped(
                        handle,
                        caps.InputLength,
                        timeoutMs: 600,
                        ParseDongleDeviceType);
                    if (devType != 0x6013)
                    {
                        continue;
                    }

                    byte[] battReq = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x81, 0x04, 0x21, 0x01, 0x00, 0x00, 0x06);
                    if (!DiagnosticsLog.WriteWithLog(handle, battReq, "8BitDo Ultimate2 battery"))
                    {
                        continue;
                    }

                    BatteryInfo? info = ProtocolHelpers.ReceiveTyped(
                        handle,
                        caps.InputLength,
                        timeoutMs: 650,
                        ParseUltimate2DongleReport);
                    if (info.HasValue)
                    {
                        context.Claim(iface.Path);
                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"8bitdo:ultimate2-dongle:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                            name: "八位堂 猎户座 Ultimate 2",
                            brand: "八位堂 8BitDo",
                            protocolName: "8BitDo 2.4G HID",
                            kind: DeviceKind.Gamepad,
                            percent: info.Value.Percent,
                            isCharging: info.Value.IsCharging,
                            isEstimated: false,
                            statusText: info.Value.IsCharging ? "充电中" : "已读取",
                            linkText: "2.4 GHz"));
                    }
                }
            }
        }

        public static BatteryInfo? ParseDInputReport(byte[] frame, int count)
        {
            if (frame == null || count < 15)
            {
                return null;
            }
            if (frame[0] != 0x01 && frame[0] != 0x03 && frame[0] != 0x04)
            {
                return null;
            }

            int level = frame[14] & 0x7F;
            if (level < 1 || level > 100)
            {
                return null;
            }
            bool charging = level < 100 && (frame[14] & 0x80) != 0;
            return new BatteryInfo(level, charging);
        }

        public static int? ParseDongleDeviceType(byte[] frame, int count)
        {
            if (frame == null || count < 24 || frame[0] != 0x02 || frame[1] != 0x04 || frame[4] == 0x21 || frame[5] != 0x01)
            {
                return null;
            }
            return frame[22] | (frame[23] << 8);
        }

        public static BatteryInfo? ParseUltimate2DongleReport(byte[] frame, int count)
        {
            if (frame == null || count < 19 || frame[0] != 0x02 || frame[1] != 0x04 || frame[4] != 0x21 || frame[5] != 0x01)
            {
                return null;
            }
            int level = frame[18] & 0x7F;
            if (level < 1 || level > 100)
            {
                return null;
            }
            bool charging = level < 100 && (frame[18] & 0x80) != 0;
            return new BatteryInfo(level, charging);
        }
    }
}
