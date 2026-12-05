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
    public sealed class MchoseProtocol : IBatteryProtocol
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

        private static readonly HashSet<string> NewMouse4DPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1014", "1016", "1018", "101c", "101d",
            "4026", "4027", "4028", "4029", "402a", "4030", "4031", "4032", "4033", "4034",
            "4035", "4037", "4038", "403a", "403b", "403d", "403e", "4041"
        };

        private static readonly HashSet<string> ExtraRealtekIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "41e4:1101", "41e4:1102", "0bda:4762"
        };

        private static int _qhwSeq;

        public string Id => "mchose";
        public string DisplayName => "MCHOSE 迈从全系外设";
        public string Category => "键鼠 / 耳机";
        public string CoverageSummary => "M7/L7/A7/K7/A5 V3/G3 鼠标、V9 Turbo+/V9 Pro 2/X9 耳机、G75/G87/K87/K99 2.4G 键盘 (VID 3837/5253)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces
                .Where(i => i.MatchesVid("5253") || i.MatchesVid("3837") || i.Matches("291d", "385d") || i.Matches("3142", "00c3")
                    || ExtraRealtekIds.Contains($"{i.Vid}:{i.Pid}"))
                .ToArray();

            DiagnosticsLog.Add($"MCHOSE: candidate HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                if (context.IsClaimed(iface.Path))
                {
                    continue;
                }

                // 1. Headsets: V9 Turbo+ (3837:600A), X9 (3837:6045), V9 PRO C-Media (291D:385D), FIFINE HT6 (3142:00C3)
                if ((iface.MatchesVid("3837") && (iface.Pid.Equals("600a", StringComparison.OrdinalIgnoreCase) || iface.Pid.Equals("6045", StringComparison.OrdinalIgnoreCase)))
                    || iface.Matches("291d", "385d")
                    || iface.Matches("3142", "00c3"))
                {
                    TryScanHeadset5565(context, iface, output);
                    continue;
                }

                // 2. Headset: V9 Pro 2 (3837:6011, MC protocol on 0xFF07:0x0222)
                if (iface.Matches("3837", "6011"))
                {
                    TryScanV9Pro2(context, iface, output);
                    continue;
                }

                // 3. Keyboards: G75 V2 / G87 V2 / K87S / K99 V3 (3837:3033) & K87 V3 / G87 V3 (3837:1015)
                if (iface.Matches("3837", "3033"))
                {
                    TryScanKeyboard3033(context, iface, output);
                    continue;
                }
                if (iface.Matches("3837", "1015"))
                {
                    TryScanKeyboardQhw(context, iface, output);
                    continue;
                }

                // 4. Newer mice (4D 01 protocol): A5 V3, A7 V3, K7 V2, R7 Ultra, V7 Pro, G3 V3
                if (iface.MatchesVid("3837") && NewMouse4DPids.Contains(iface.Pid))
                {
                    TryScanNewMouse4D(context, iface, output);
                    continue;
                }

                // 5. Realtek XOR-inverted Feature protocol (M7 / L7 / A7 / A7 V2 Ultra / K7 Ultra / A5 V2 Ultra / G3 Ultra)
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: false);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if ((caps.UsagePage != 0xFF01 && caps.UsagePage != 0xFF0B) || caps.FeatureLength < 14)
                {
                    continue;
                }

                byte[] reportIds = { 0x11, 0x12 };
                foreach (byte reportId in reportIds)
                {
                    byte[] req = new byte[caps.FeatureLength];
                    req[0] = reportId;
                    req[1] = 0xF9;
                    for (int i = 2; i < req.Length; i++)
                    {
                        req[i] = 0xFF;
                    }

                    if (!HidNative.HidD_SetFeature(handle, req, req.Length))
                    {
                        continue;
                    }

                    Thread.Sleep(60);
                    byte[] resp = new byte[caps.FeatureLength];
                    resp[0] = reportId;
                    if (!HidNative.HidD_GetFeature(handle, resp, resp.Length))
                    {
                        continue;
                    }

                    bool isM7Wired = iface.Pid.Equals("0031", StringComparison.OrdinalIgnoreCase);
                    int? level = ParseResponse(resp, reportId, strictM7: isM7Wired);
                    if (!level.HasValue)
                    {
                        continue;
                    }

                    int off = HeaderOffset(resp, reportId);
                    int modelCode = (resp[off + 2] ^ 0xFF) | ((resp[off + 3] ^ 0xFF) << 8);
                    bool charging = (resp[off + 10] ^ 0xFF) == 1;

                    string? usbName = HidNative.ReadProductName(iface.Path);
                    string modelName = iface.Pid.ToLowerInvariant() switch
                    {
                        "1001" => "K7 Ultra",
                        "100b" => "A7 V2 Ultra",
                        "1021" => "A7",
                        _ => modelCode switch
                        {
                            49 => "M7 Ultra",
                            176 => "L7 Pro",
                            _ => ProtocolHelpers.CleanProductName(usbName, "MCHOSE 无线鼠标")
                        }
                    };

                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"mchose:{modelName}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                        name: modelName,
                        brand: "MCHOSE",
                        protocolName: "MCHOSE Realtek",
                        kind: DeviceKind.Mouse,
                        percent: level.Value,
                        isCharging: charging,
                        isEstimated: false,
                        statusText: charging ? "充电中" : "已读取",
                        linkText: isM7Wired ? "USB 有线" : "2.4 GHz"));
                    break;
                }
            }
        }

        private static int HeaderOffset(byte[] reply, byte reportId)
        {
            if (reply.Length >= 14 && reply[0] == reportId && reply[1] == 0xF9)
            {
                int vidLo = reply[2] ^ 0xFF;
                int vidHi = reply[3] ^ 0xFF;
                bool knownVid = (vidLo == 0x53 && vidHi == 0x52)   // 5253
                    || (vidLo == 0x37 && vidHi == 0x38)            // 3837
                    || (vidLo == 0xE4 && vidHi == 0x41)            // 41E4
                    || (vidLo == 0xDA && vidHi == 0x0B);           // 0BDA
                if (knownVid)
                {
                    return 2;
                }
            }
            return -1;
        }

        public static int? ParseResponse(byte[] reply, byte reportId, bool strictM7 = false)
        {
            int off = HeaderOffset(reply, reportId);
            if (off < 0)
            {
                return null;
            }
            if (reply[off + 2] == 0xFF && reply[off + 3] == 0xFF)
            {
                return null;
            }
            if (strictM7 && ((reply[off + 2] ^ 0xFF) != 49 || reply[off + 3] != 0xFF))
            {
                return null;
            }
            if ((reply[off + 10] ^ 0xFF) > 2)
            {
                return null;
            }
            int percent = reply[off + 9] ^ 0xFF;
            return percent >= 1 && percent <= 100 ? percent : null;
        }

        private static void TryScanNewMouse4D(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if ((caps.UsagePage != 0xFF01 && caps.UsagePage != 0xFF0B) || caps.OutputLength < 9 || caps.InputLength < 21) return;

            byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(64, caps.OutputLength), 0x4D, 0x01, 0x01, 0x00, 0x00, 0x09, 0x00, 0x00, 0x08);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, $"MCHOSE 4D {iface.Pid}")) return;

            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, ParseNewMouse4D);
            if (!info.HasValue) return;

            string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "MCHOSE V3 无线鼠标");
            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"mchose:4d:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: name,
                brand: "MCHOSE",
                protocolName: "MCHOSE 4D HID",
                kind: DeviceKind.Mouse,
                percent: info.Value.Percent,
                isCharging: info.Value.IsCharging,
                isEstimated: false,
                statusText: info.Value.IsCharging ? "充电中" : "已读取",
                linkText: "2.4 GHz"));
        }

        private static void TryScanHeadset5565(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0xFF90 || caps.OutputLength < 3 || caps.InputLength < 4) return;

            byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(64, caps.OutputLength), 0x55, 0x65, 0x01);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, $"MCHOSE Headset {iface.Vid}:{iface.Pid}")) return;

            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 600, ParseHeadset5565);
            if (!info.HasValue || info.Value.IsOffline) return;

            bool isFifine = iface.MatchesVid("3142");
            string fallback = isFifine ? "FIFINE HT6" : (iface.Pid.Equals("6045", StringComparison.OrdinalIgnoreCase) ? "MCHOSE X9 耳机" : "MCHOSE V9 无线耳机");
            string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), fallback);
            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"mchose:headset:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: name,
                brand: isFifine ? "FIFINE" : "MCHOSE",
                protocolName: "MCHOSE 55/65 HID",
                kind: DeviceKind.Headset,
                percent: info.Value.Percent,
                isCharging: info.Value.IsCharging,
                isEstimated: false,
                statusText: info.Value.IsCharging ? "充电中" : "已读取",
                linkText: "2.4 GHz"));
        }

        private static void TryScanV9Pro2(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0xFF07 || caps.Usage != 0x0222 || caps.OutputLength < 9 || caps.InputLength < 10) return;

            byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(64, caps.OutputLength), 0x55, 0xAA, 0x01, 0x00, 0x01, 0x00, 0x01, 0x0B, 0x00);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, "MCHOSE V9 Pro 2")) return;

            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 600, ParseV9Pro2);
            if (!info.HasValue || info.Value.IsOffline) return;

            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"mchose:v9pro2:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "MCHOSE V9 Pro 2"),
                brand: "MCHOSE",
                protocolName: "MCHOSE MC HID",
                kind: DeviceKind.Headset,
                percent: info.Value.Percent,
                isCharging: info.Value.IsCharging,
                isEstimated: false,
                statusText: info.Value.IsCharging ? "充电中" : "已读取",
                linkText: "2.4 GHz"));
        }

        private static void TryScanKeyboard3033(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0x0001 || caps.Usage != 0x0000 || caps.OutputLength < 65 || caps.InputLength < 41) return;

            byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0x55, 0x05, 0x00, 0x38, 0x38, 0x00, 0x00, 0x00);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, "MCHOSE Kbd 3033")) return;

            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 600, ParseKeyboard3033);
            if (!info.HasValue) return;

            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"mchose:kbd3033:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "MCHOSE G75/K99 无线键盘"),
                brand: "MCHOSE",
                protocolName: "MCHOSE GLW HID",
                kind: DeviceKind.Keyboard,
                percent: info.Value.Percent,
                isCharging: info.Value.IsCharging,
                isEstimated: false,
                statusText: info.Value.IsCharging ? "充电中" : "已读取",
                linkText: "2.4 GHz"));
        }

        private static void TryScanKeyboardQhw(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0xFF80 || caps.Usage != 0x0001 || caps.OutputLength < 9 || caps.InputLength < 10) return;

            byte seq = (byte)(Interlocked.Increment(ref _qhwSeq) & 0xFF);
            byte[] req = BuildQhwRequest(seq, caps.OutputLength);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, "MCHOSE Kbd QHW")) return;

            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 600, ParseKeyboardQhw);
            if (!info.HasValue) return;

            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"mchose:kbdqhw:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "MCHOSE K87/G87 V3 键盘"),
                brand: "MCHOSE",
                protocolName: "MCHOSE QHW HID",
                kind: DeviceKind.Keyboard,
                percent: info.Value.Percent,
                isCharging: info.Value.IsCharging,
                isEstimated: false,
                statusText: info.Value.IsCharging ? "充电中" : "已读取",
                linkText: "2.4 GHz"));
        }

        public static byte[] BuildQhwRequest(byte seq, int outputLength = 64)
        {
            byte xor = (byte)(3 ^ 0 ^ 4 ^ 9 ^ 0 ^ seq);
            return ProtocolHelpers.BuildPaddedPacket(Math.Max(9, outputLength), 0x4D, 0x01, 0x03, 0x00, 0x04, 0x09, 0x00, seq, xor);
        }

        public static BatteryInfo? ParseNewMouse4D(byte[] frame, int count)
        {
            if (frame == null || count < 21 || frame[0] != 0x4D || frame[4] != 0x00 || frame[5] != 0x09 || frame[8] == 0xFF) return null;
            if (frame[20] < 1 || frame[20] > 100) return null;
            return new BatteryInfo(frame[20], isCharging: frame[19] == 0x01);
        }

        public static BatteryInfo? ParseHeadset5565(byte[] frame, int count)
        {
            if (frame == null || count < 4 || frame[0] != 0x55) return null;
            if (frame[1] == 0x0A) return new BatteryInfo(0, false, isOffline: true);
            if (frame[1] != 0x65) return null;
            if (frame[3] == 0x1A || frame[2] == 0) return new BatteryInfo(0, false, isOffline: true);
            if (frame[3] < 2 || frame[3] > 4 || frame[2] > 100) return null;
            return new BatteryInfo(frame[2], isCharging: frame[3] == 3);
        }

        public static BatteryInfo? ParseV9Pro2(byte[] frame, int count)
        {
            if (frame == null || count < 10 || frame[0] != 0x55 || frame[1] != 0xAA || frame[5] != 0x00) return null;
            bool isReply = frame[6] == 0x01 && frame[7] == 0x0B;
            bool isPushed = frame[6] == 0x04 && frame[7] == 0x22;
            if (!isReply && !isPushed) return null;
            if (frame[8] == 0x00) return new BatteryInfo(0, false, isOffline: true);
            int level = Math.Min(100, frame[9] & 0x7F);
            if (level < 1) return null;
            return new BatteryInfo(level, isCharging: (frame[9] & 0x80) != 0);
        }

        public static BatteryInfo? ParseKeyboard3033(byte[] frame, int count)
        {
            if (frame == null || count < 41) return null;
            int off = (count >= 42 && frame[0] == 0x00 && frame[1] == 0xAA) ? 1 : 0;
            if (count < off + 41 || frame[off] != 0xAA || frame[off + 1] != 0x05 || frame[off + 5] != 0 || frame[off + 6] != 0) return null;
            int level = frame[off + 40] & 0x7F;
            if (level < 1 || level > 100) return null;
            return new BatteryInfo(level, isCharging: (frame[off + 40] & 0x80) != 0);
        }

        public static BatteryInfo? ParseKeyboardQhw(byte[] frame, int count)
        {
            if (frame == null || count < 10 || frame[0] != 0x4D || frame[1] != 1 || frame[2] != 3 || frame[3] != 2 || frame[4] != 4 || frame[5] != 9)
            {
                return null;
            }
            if (frame[8] > 2 || frame[9] < 1 || frame[9] > 100) return null;
            return new BatteryInfo(frame[9], isCharging: frame[8] == 1);
        }
    }
}
