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
    /// Corsair wireless peripherals (VID 1B1C):
    /// - VOID PRO / VOID RGB ELITE / HS70 Wireless (0xC9 0x64)
    /// - Bragi Headsets: VOID Wireless v2 / HS80 RGB / HS80 MAX / Virtuoso SE / XT / MAX (0xFF42)
    /// - Slipstream Receivers & Wireless Mice/Keyboards: Dark Core / M65 / M75 / K65 PLUS (0xFF42)
    /// </summary>
    public sealed class CorsairProtocol : IBatteryProtocol
    {
        private static readonly Dictionary<string, string> VoidFamilyPids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["1b1c"] = "VOID Wireless",
            ["1b27"] = "VOID PRO Wireless",
            ["0a14"] = "VOID PRO Wireless",
            ["0a16"] = "VOID Wireless",
            ["0a17"] = "VOID Wireless",
            ["0a1a"] = "VOID Wireless",
            ["0a1d"] = "VOID Wireless",
            ["1b2a"] = "VOID Wireless",
            ["1b23"] = "VOID Wireless",
            ["1b29"] = "VOID Wireless",
            ["0a51"] = "VOID RGB ELITE Wireless",
            ["0a52"] = "VOID RGB ELITE Wireless",
            ["0a55"] = "VOID RGB ELITE Wireless",
            ["0a56"] = "VOID RGB ELITE Wireless",
            ["0a38"] = "Virtuoso Wireless",
            ["0a4f"] = "HS70 PRO Wireless",
            ["0a4e"] = "HS70 Wireless",
            ["0a2b"] = "HS70 Wireless",
            ["0a75"] = "HS70 Wireless"
        };

        private static readonly HashSet<string> BragiNewHeadsetPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "2a08", "0a97", "2a02", "2a03", "2a0f", "2a0c", "2a05", "2a12", "2a09"
        };

        private static readonly HashSet<string> BragiClassicHeadsetPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "0a3e", "0a3d", "0a40", "0a64", "0a6b", "0a3f", "0a69", "0a62"
        };

        private static readonly HashSet<string> SlipstreamReceiverPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1bdc", "1b7f", "1ba6", "1b81", "1b66", "1b65", "2b00", "1b94", "2b07"
        };

        private static readonly HashSet<string> SlipstreamCablePids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1bb5", "1bd6", "1b80", "1b7e", "1b4c", "1b5e", "1bb8", "1bdb", "2b22", "1bf1", "2b08", "1bf2", "1bb2", "2b32", "2b2e", "1b98",
            "2b02", "2b10", "2b11", "2b23", "1bab", "1bb6", "2b04"
        };

        public string Id => "corsair";
        public string DisplayName => "Corsair 海盗船无线外设";
        public string Category => "耳机 / 键鼠";
        public string CoverageSummary => "VOID / HS70 / HS80 / Virtuoso SE·XT·MAX 耳机、Slipstream 无线键鼠与 K65 PLUS (VID 1B1C)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("1b1c")).ToArray();
            DiagnosticsLog.Add($"Corsair: VID 1B1C HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                if (context.IsClaimed(iface.Path)) continue;

                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                // 1. Bragi & Slipstream (UsagePage 0xFF42)
                if (caps.UsagePage == 0xFF42 && caps.InputLength >= 6 && caps.OutputLength >= 64)
                {
                    if (BragiNewHeadsetPids.Contains(iface.Pid))
                    {
                        TryReadBragiNewHeadset(context, iface, handle, caps, output);
                        continue;
                    }
                    if (BragiClassicHeadsetPids.Contains(iface.Pid) && (caps.Usage == 0x0001 || caps.Usage == 0))
                    {
                        TryReadBragiClassicHeadset(context, iface, handle, caps, output);
                        continue;
                    }
                    if ((SlipstreamReceiverPids.Contains(iface.Pid) || SlipstreamCablePids.Contains(iface.Pid)) && caps.Usage == 0x0001)
                    {
                        TryReadSlipstream(context, iface, handle, caps, output);
                        continue;
                    }
                }

                // 2. Classic VOID / HS70 (0xC9 0x64)
                if (!VoidFamilyPids.ContainsKey(iface.Pid)) continue;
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

        private static void TryReadBragiNewHeadset(ScanContext context, HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps, List<BatteryReading> output)
        {
            bool wired = iface.Pid.Equals("2a09", StringComparison.OrdinalIgnoreCase);
            byte target = wired ? (byte)0x08 : (byte)0x09;
            if (!wired)
            {
                // Wake receiver + headset gently without entering software mode
                ExchangeBragi(handle, caps, withZeroPrefix: true, target: 0x08, prop: 0x13);
                ExchangeBragi(handle, caps, withZeroPrefix: true, target: 0x08, prop: 0x12);
                ExchangeBragi(handle, caps, withZeroPrefix: true, target: 0x09, prop: 0x12);
            }

            int? pct = ExchangeBragi(handle, caps, withZeroPrefix: true, target: target, prop: 0x0F);
            if (!pct.HasValue || pct.Value < 0) return;

            string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "Corsair HS80 MAX / VOID v2");
            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"corsair:bragi:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: name,
                brand: "Corsair",
                protocolName: "Corsair Bragi HID",
                kind: DeviceKind.Headset,
                percent: pct.Value,
                isCharging: false,
                isEstimated: false,
                statusText: "已读取",
                linkText: wired ? "USB 有线" : "2.4 GHz"));
        }

        private static void TryReadBragiClassicHeadset(ScanContext context, HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps, List<BatteryReading> output)
        {
            bool wiredSelf = iface.Pid.Equals("0a69", StringComparison.OrdinalIgnoreCase) || iface.Pid.Equals("0a62", StringComparison.OrdinalIgnoreCase);
            byte target = wiredSelf ? (byte)0x08 : (byte)0x09;
            int? pct = ExchangeBragi(handle, caps, withZeroPrefix: false, target: target, prop: 0x0F);
            if (!pct.HasValue || pct.Value < 0) return;

            string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "Corsair HS80 / Virtuoso Wireless");
            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"corsair:bragi-classic:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: name,
                brand: "Corsair",
                protocolName: "Corsair Bragi HID",
                kind: DeviceKind.Headset,
                percent: pct.Value,
                isCharging: false,
                isEstimated: false,
                statusText: "已读取",
                linkText: wiredSelf ? "USB 有线" : "2.4 GHz"));
        }

        private static void TryReadSlipstream(ScanContext context, HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps, List<BatteryReading> output)
        {
            bool wired = SlipstreamCablePids.Contains(iface.Pid);
            byte target = wired ? (byte)0x08 : (byte)0x09;
            byte expectedSrc = (byte)(target - 0x08);

            byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(65, caps.OutputLength), 0x00, target, 0x02, 0x0F);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            int? pct = null;
            if (DiagnosticsLog.WriteWithLog(handle, req, $"Corsair Slipstream {iface.Pid}"))
            {
                pct = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, (b, c) => ParseSlipstreamOlhReply(b, c, expectedSrc));
            }
            if (!pct.HasValue)
            {
                pct = ExchangeBragi(handle, caps, withZeroPrefix: true, target: target, prop: 0x0F);
            }
            if (!pct.HasValue || pct.Value < 0) return;

            bool isKeyboard = iface.Pid.Equals("2b07", StringComparison.OrdinalIgnoreCase)
                || iface.Pid is "2b02" or "2b10" or "2b11" or "2b23" or "1bab" or "1bb6" or "2b04";
            string fallback = isKeyboard ? "Corsair 无线键盘" : "Corsair Slipstream 鼠标";
            string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), fallback);
            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"corsair:slipstream:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: name,
                brand: "Corsair",
                protocolName: "Corsair Slipstream",
                kind: isKeyboard ? DeviceKind.Keyboard : DeviceKind.Mouse,
                percent: pct.Value,
                isCharging: false,
                isEstimated: false,
                statusText: "已读取",
                linkText: wired ? "USB 有线" : "Slipstream 2.4G"));
        }

        private static int? ExchangeBragi(SafeFileHandle handle, HidCapsInfo caps, bool withZeroPrefix, byte target, byte prop)
        {
            byte[] req = withZeroPrefix
                ? ProtocolHelpers.BuildPaddedPacket(Math.Max(65, caps.OutputLength), 0x00, 0x02, target, 0x02, prop, 0x00)
                : ProtocolHelpers.BuildPaddedPacket(Math.Max(64, caps.OutputLength), 0x02, target, 0x02, prop, 0x00);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, $"Corsair Bragi t={target:X2} p={prop:X2}"))
            {
                return null;
            }
            byte expectedSrc = target == 0x09 ? (byte)0x01 : (byte)0x00;
            return ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 500, (b, c) => ParseBragiReply(b, c, expectedSrc, prop == 0x0F));
        }

        public static int? ParseBragiReply(byte[] frame, int count, byte expectedSource, bool expectBatteryPercent)
        {
            if (frame == null || count < 6) return null;
            int off = (count >= 7 && frame[0] == 0x00 && frame[1] == 0x01) ? 1 : 0;
            if (count < off + 6 || frame[off] != 0x01 || frame[off + 2] != 0x02) return null;
            if (frame[off + 3] == 0x05) return -1; // offline
            if (frame[off + 1] != expectedSource || frame[off + 3] != 0x00) return null;
            if (!expectBatteryPercent) return 0;

            int tenths = frame[off + 4] | (frame[off + 5] << 8);
            if (tenths < 1 || tenths > 1000) return null;
            return Math.Clamp((int)Math.Round(tenths / 10.0), 0, 100);
        }

        public static int? ParseSlipstreamOlhReply(byte[] frame, int count, byte expectedSource)
        {
            if (frame == null || count < 5) return null;
            int off = (count >= 6 && frame[0] == 0x00 && frame[1] == expectedSource && frame[2] == 0x02) ? 1 : 0;
            if (count < off + 5 || frame[off] != expectedSource || frame[off + 1] != 0x02) return null;
            if (frame[off + 2] == 0x05) return -1; // offline
            if (frame[off + 2] != 0x00) return null;
            int tenths = frame[off + 3] | (frame[off + 4] << 8);
            if (tenths < 1 || tenths > 1000) return null;
            return Math.Clamp((int)Math.Round(tenths / 10.0), 0, 100);
        }
    }
}
