using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    /// <summary>
    /// Chinese domestic wireless keyboards & companion peripherals:
    /// - AJAZZ 黑爵 (AK820 Pro / AK820 MAX / AJ200), AULA 狼蛛 (F108 Pro / F87 Pro V2C / MINI60 HE / SONiX FEFE), EWEADN 前行者, GANSS 高斯 (GS3075T)
    /// - NuPhy (NuPhy IO: WH80 / Air / Halo V2)
    /// - Lofree 洛斐 (Flow Lite84, CompX keyboard flag 0x80)
    /// - VGN (V98Pro V4 BYTech SDK 0x87, Dragonfly F1 V2 Extreme / Falcon3 0xA0)
    /// </summary>
    public sealed class DomesticKeyboardProtocol : IBatteryProtocol
    {
        public readonly struct BatteryInfo
        {
            public readonly int Percent;
            public readonly bool IsCharging;
            public readonly bool IsEstimated;
            public readonly bool NeedsFallback;

            public BatteryInfo(int percent, bool isCharging, bool isEstimated = false, bool needsFallback = false)
            {
                Percent = percent;
                IsCharging = isCharging;
                IsEstimated = isEstimated;
                NeedsFallback = needsFallback;
            }
        }

        private static readonly HashSet<string> AjazzAj200Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ed00", "ed05", "ed08", "ed0a", "ed0c", "ed1c", "ed1e", "ed26", "fc08", "fc0a", "fc0c", "fc1c", "fc1e", "fc26"
        };

        private static readonly HashSet<string> NuphyPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "a011", "8f01", "2620"
        };

        private static readonly HashSet<string> VgnV98Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "2a03", "2a04", "2a0a"
        };

        private static readonly HashSet<string> VgnLdMsPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "101b", "1a18", "102e", "1a2a", "1037", "1a29"
        };

        private static readonly Regex AulaF108Rx = new Regex(@"F108\s*Pro", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex GanssRx = new Regex(@"GS3075T", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Mini60Rx = new Regex(@"MINI\s*60\s*HE", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public string Id => "domestic-keyboards";
        public string DisplayName => "黑爵 / 狼蛛 / NuPhy / 洛斐 / 高斯 / VGN";
        public string Category => "无线键盘 / 鼠标";
        public string CoverageSummary => "黑爵 AK820/AJ200、狼蛛 SONiX/F108/MINI60、前行者、高斯、NuPhy IO、洛斐 Flow Lite84、VGN V98Pro V4";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            foreach (HidInterfaceInfo iface in context.HidInterfaces)
            {
                if (context.IsClaimed(iface.Path))
                {
                    continue;
                }

                if (iface.MatchesVid("0c45"))
                {
                    TryScanSonix(context, iface, output);
                }
                else if (iface.Matches("05ac", "024f"))
                {
                    TryScanBorrowedAppleId(context, iface, output);
                }
                else if (iface.Matches("3554", "fa0a"))
                {
                    TryScanLofree(context, iface, output);
                }
                else if (iface.MatchesVid("363c") && AjazzAj200Pids.Contains(iface.Pid))
                {
                    TryScanAjazzAj200(context, iface, output);
                }
                else if (iface.MatchesVid("19f5") && NuphyPids.Contains(iface.Pid))
                {
                    TryScanNuphy(context, iface, output);
                }
                else if (iface.MatchesVid("391d"))
                {
                    TryScanVgn(context, iface, output);
                }
            }
        }

        private static void TryScanSonix(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            string pid = iface.Pid.ToLowerInvariant();
            if (pid != "fefe" && pid != "fdfd" && pid != "fefc" && pid != "8032")
            {
                return;
            }

            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
            {
                return;
            }

            string? usbName = HidNative.ReadProductName(iface.Path);

            // 1. AULA / EWEADN / GANSS on 0C45:FEFE (0xFF60:0x0061)
            if (pid == "fefe" && caps.UsagePage == 0xFF60 && caps.Usage == 0x0061 && caps.OutputLength >= 33 && caps.InputLength >= 4)
            {
                bool isGanss = usbName != null && GanssRx.IsMatch(usbName);
                BatteryInfo? info = null;
                if (isGanss)
                {
                    info = QuerySonixDeviceInfo(handle, caps, lengthByte: 0x18);
                }
                else
                {
                    info = QuerySonix2001(handle, caps);
                    if (!info.HasValue)
                    {
                        info = QuerySonixDeviceInfo(handle, caps, lengthByte: 0x18);
                    }
                }

                if (info.HasValue)
                {
                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"sonix:fefe:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                        name: ProtocolHelpers.CleanProductName(usbName, isGanss ? "高斯 GANSS GS3075T" : "狼蛛 / 前行者 2.4G 键盘"),
                        brand: isGanss ? "高斯 GANSS" : "狼蛛 / 前行者",
                        protocolName: "SONiX 2.4G HID",
                        kind: DeviceKind.Keyboard,
                        percent: info.Value.Percent,
                        isCharging: info.Value.IsCharging,
                        isEstimated: false,
                        statusText: info.Value.IsCharging ? "充电中" : "已读取",
                        linkText: "2.4 GHz"));
                }
                return;
            }

            // 2. AJAZZ AK820 Pro on 0C45:FDFD (MI_03 / 0xFF60)
            if (pid == "fdfd" && (caps.UsagePage == 0xFF60 || iface.Path.Contains("mi_03", StringComparison.OrdinalIgnoreCase)) && caps.OutputLength >= 33 && caps.InputLength >= 4)
            {
                BatteryInfo? info = QuerySonix2001(handle, caps, allowZeroMarker: true);
                if (info.HasValue && info.Value.NeedsFallback)
                {
                    byte[] barsReq = BuildSonixChecksummed33(0x02, 0x00);
                    ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                    if (DiagnosticsLog.WriteWithLog(handle, barsReq, "AJAZZ AK820 Pro bars"))
                    {
                        info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, ParseAk820BarsReply);
                    }
                }

                if (info.HasValue && !info.Value.NeedsFallback)
                {
                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"ajazz:ak820pro:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                        name: ProtocolHelpers.CleanProductName(usbName, "黑爵 AJAZZ AK820 Pro"),
                        brand: "黑爵 AJAZZ",
                        protocolName: "AJAZZ SONiX HID",
                        kind: DeviceKind.Keyboard,
                        percent: info.Value.Percent,
                        isCharging: false,
                        isEstimated: info.Value.IsEstimated,
                        statusText: info.Value.IsEstimated ? "分档估算" : "已读取",
                        linkText: "2.4 GHz"));
                }
                return;
            }

            // 3. AJAZZ AK820 MAX / AULA F87 Pro V2C on 0C45:FEFC (0xFF80:0x0001)
            if (pid == "fefc" && caps.UsagePage == 0xFF80 && caps.Usage == 0x0001 && caps.OutputLength >= 33 && caps.InputLength >= 27)
            {
                BatteryInfo? info = QuerySonixDeviceInfo(handle, caps, lengthByte: 0x18);
                if (info.HasValue)
                {
                    // Send second chunk as AJAZZ driver expects to complete the 48B read cleanly
                    byte[] second = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0xAA, 0x10, 0x18, 24, 0x00, 0x00, 0x01, 0x00);
                    DiagnosticsLog.WriteWithLog(handle, second, "AJAZZ FEFC chunk2");

                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"ajazz:fefc:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                        name: ProtocolHelpers.CleanProductName(usbName, "黑爵 AK820 MAX / 狼蛛 F87 Pro"),
                        brand: "黑爵 / 狼蛛",
                        protocolName: "SONiX Info HID",
                        kind: DeviceKind.Keyboard,
                        percent: info.Value.Percent,
                        isCharging: info.Value.IsCharging,
                        isEstimated: false,
                        statusText: info.Value.IsCharging ? "充电中" : "已读取",
                        linkText: "2.4 GHz"));
                }
                return;
            }

            // 4. AULA MINI60 HE cable on 0C45:8032 (0xFF68 only; never touch 0xFF67)
            if (pid == "8032" && caps.UsagePage == 0xFF68 && caps.OutputLength >= 65 && caps.InputLength >= 27 && usbName != null && Mini60Rx.IsMatch(usbName))
            {
                byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0xAA, 0x10, 0x30, 0x00, 0x00, 0x00, 0x01, 0x00);
                ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                if (DiagnosticsLog.WriteWithLog(handle, req, "AULA MINI60 HE"))
                {
                    BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, ParseSonixDeviceInfoReply);
                    if (info.HasValue)
                    {
                        context.Claim(iface.Path);
                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"aula:mini60:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                            name: ProtocolHelpers.CleanProductName(usbName, "狼蛛 AULA MINI60 HE"),
                            brand: "狼蛛 AULA",
                            protocolName: "SONiX Info HID",
                            kind: DeviceKind.Keyboard,
                            percent: info.Value.Percent,
                            isCharging: info.Value.IsCharging,
                            isEstimated: false,
                            statusText: info.Value.IsCharging ? "充电中" : "已读取",
                            linkText: "USB 有线"));
                    }
                }
            }
        }

        private static void TryScanBorrowedAppleId(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            string? usbName = HidNative.ReadProductName(iface.Path);
            if (string.IsNullOrWhiteSpace(usbName))
            {
                return;
            }

            if (AulaF108Rx.IsMatch(usbName))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
                if (caps.UsagePage != 0xFF60 || caps.Usage != 0x0061 || caps.OutputLength < 33 || caps.InputLength < 4) return;

                BatteryInfo? info = QuerySonix2001(handle, caps);
                if (info.HasValue)
                {
                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"aula:f108pro:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                        name: "狼蛛 AULA F108 Pro",
                        brand: "狼蛛 AULA",
                        protocolName: "AULA 2.4G HID",
                        kind: DeviceKind.Keyboard,
                        percent: info.Value.Percent,
                        isCharging: false,
                        isEstimated: false,
                        statusText: "已读取",
                        linkText: "2.4 GHz"));
                }
            }
            else if (usbName.Trim().Equals("2.4G Wireless Receiver", StringComparison.OrdinalIgnoreCase))
            {
                TryScanLofree(context, iface, output);
            }
        }

        private static void TryScanLofree(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            string? usbName = HidNative.ReadProductName(iface.Path);
            if (usbName == null || !usbName.Trim().Equals("2.4G Wireless Receiver", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0xFF02 || caps.Usage != 0x0002 || caps.OutputLength < 17 || caps.InputLength < 8) return;

            byte[] onlineReq = BuildLofreeFrame(0x03, caps.OutputLength);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, onlineReq, "Lofree online")) return;
            bool? online = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 450, ParseLofreeOnlineReply);
            if (online != true) return;

            byte[] battReq = BuildLofreeFrame(0x04, caps.OutputLength);
            if (!DiagnosticsLog.WriteWithLog(handle, battReq, "Lofree battery")) return;
            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, ParseLofreeBatteryReply);
            if (info.HasValue)
            {
                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"lofree:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: "洛斐 Lofree Flow Lite84",
                    brand: "洛斐 Lofree",
                    protocolName: "Lofree CompX HID",
                    kind: DeviceKind.Keyboard,
                    percent: info.Value.Percent,
                    isCharging: info.Value.IsCharging,
                    isEstimated: false,
                    statusText: info.Value.IsCharging ? "充电中" : "已读取",
                    linkText: "2.4 GHz"));
            }
        }

        private static void TryScanAjazzAj200(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0xFFA0 || caps.Usage != 0x0002 || caps.OutputLength < 3 || caps.InputLength < 21) return;

            byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x0B, 0x13, 0x00);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, $"AJAZZ AJ200 {iface.Pid}")) return;

            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, ParseAjazzAj200Reply);
            if (info.HasValue)
            {
                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "黑爵 AJAZZ AJ200");
                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"ajazz:aj200:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: "黑爵 AJAZZ",
                    protocolName: "AJAZZ NL-AI HID",
                    kind: DeviceKind.Mouse,
                    percent: info.Value.Percent,
                    isCharging: info.Value.IsCharging,
                    isEstimated: false,
                    statusText: info.Value.IsCharging ? "充电中" : "已读取",
                    linkText: "2.4 GHz"));
            }
        }

        private static void TryScanNuphy(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0x0001 || caps.Usage != 0x0000 || caps.OutputLength < 9 || caps.InputLength < 9) return;

            int offset = 0x20;
            byte[] baseReq = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0x55, 0x04, 0x00, 0x10, 0x10, 0x00, 0x00, 0x00);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (DiagnosticsLog.WriteWithLog(handle, baseReq, "NuPhy GetBase"))
            {
                int? mode = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 450, ParseNuphyModeReply);
                if (mode.HasValue)
                {
                    offset = mode.Value * 64 + 32;
                }
            }

            byte[] funcReq = BuildNuphyFuncRequest(offset, caps.OutputLength);
            if (!DiagnosticsLog.WriteWithLog(handle, funcReq, "NuPhy GetFunc")) return;

            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, (b, c) => ParseNuphyBatteryReply(b, c, offset));
            if (info.HasValue)
            {
                bool wired = iface.Pid.Equals("a011", StringComparison.OrdinalIgnoreCase);
                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "NuPhy 无线键盘");
                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"nuphy:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: "NuPhy",
                    protocolName: "NuPhy IO HID",
                    kind: DeviceKind.Keyboard,
                    percent: info.Value.Percent,
                    isCharging: info.Value.IsCharging,
                    isEstimated: false,
                    statusText: info.Value.IsCharging ? "充电中" : "已读取",
                    linkText: wired ? "USB 有线" : "2.4 GHz"));
            }
        }

        private static void TryScanVgn(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            if (VgnV98Pids.Contains(iface.Pid))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
                if (caps.UsagePage != 0xFF60 || caps.Usage != 0x0061 || caps.OutputLength < 64 || caps.InputLength < 9) return;

                byte[] req = BuildVgnV98Request(caps.OutputLength);
                ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                if (!DiagnosticsLog.WriteWithLog(handle, req, $"VGN V98Pro V4 {iface.Pid}")) return;

                BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, ParseVgnV98Reply);
                if (info.HasValue)
                {
                    string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "VGN V98Pro V4");
                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"vgn:v98:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                        name: name,
                        brand: "VGN",
                        protocolName: "VGN BYTech HID",
                        kind: DeviceKind.Keyboard,
                        percent: info.Value.Percent,
                        isCharging: info.Value.IsCharging,
                        isEstimated: false,
                        statusText: info.Value.IsCharging ? "充电中" : "已读取",
                        linkText: "2.4 GHz"));
                }
            }
            else if (VgnLdMsPids.Contains(iface.Pid))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
                if (caps.UsagePage != 0xFFA0 || caps.Usage != 0x0002 || caps.OutputLength < 3 || caps.InputLength < 4) return;

                byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0xA0, 0x02, 0x25);
                ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                if (!DiagnosticsLog.WriteWithLog(handle, req, $"VGN Extreme {iface.Pid}")) return;

                int? level = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, ParseVgnLdMsReply);
                if (level.HasValue)
                {
                    string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "VGN 蜻蜓 Extreme / Falcon3");
                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"vgn:ldms:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                        name: name,
                        brand: "VGN",
                        protocolName: "VGN 0xA0 HID",
                        kind: DeviceKind.Mouse,
                        percent: level.Value,
                        isCharging: false,
                        isEstimated: false,
                        statusText: "已读取",
                        linkText: "2.4 GHz"));
                }
            }
        }

        private static BatteryInfo? QuerySonix2001(SafeFileHandle handle, HidCapsInfo caps, bool allowZeroMarker = false)
        {
            byte[] req = BuildSonixChecksummed33(0x20, 0x01, caps.OutputLength);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, "SONiX 20 01")) return null;
            return ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, (b, c) => ParseSonix2001Reply(b, c, allowZeroMarker));
        }

        private static BatteryInfo? QuerySonixDeviceInfo(SafeFileHandle handle, HidCapsInfo caps, byte lengthByte)
        {
            byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0xAA, 0x10, lengthByte, 0x00, 0x00, 0x00, 0x00, 0x00);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, "SONiX AA 10")) return null;
            return ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, ParseSonixDeviceInfoReply);
        }

        public static byte[] BuildSonixChecksummed33(byte b1, byte b2, int outputLength = 33)
        {
            byte[] req = new byte[Math.Max(33, outputLength)];
            req[0] = 0x00;
            req[1] = b1;
            req[2] = b2;
            req[32] = (byte)((b1 + b2) & 0xFF);
            return req;
        }

        public static BatteryInfo? ParseSonix2001Reply(byte[] frame, int count, bool allowZeroMarker = false)
        {
            if (frame == null || count < 4) return null;
            int off = (count >= 5 && frame[0] == 0x00 && frame[1] == 0x20) ? 1 : 0;
            if (count < off + 4 || frame[off] != 0x20 || frame[off + 1] != 0x01 || frame[off + 2] != 0x00) return null;
            int val = frame[off + 3];
            if (val == 0)
            {
                return allowZeroMarker ? new BatteryInfo(0, isCharging: false, needsFallback: true) : null;
            }
            return new BatteryInfo(Math.Min(100, val), isCharging: false);
        }

        public static BatteryInfo? ParseAk820BarsReply(byte[] frame, int count)
        {
            if (frame == null || count < 4) return null;
            int off = (count >= 5 && frame[0] == 0x00 && frame[1] == 0x02) ? 1 : 0;
            if (count < off + 4 || frame[off] != 0x02 || frame[off + 1] != 0x00 || frame[off + 2] != 0x00) return null;
            int bars = frame[off + 3] >> 4;
            if ((frame[off + 3] & 0x0F) != 0 || bars < 1 || bars > 4) return null;
            return new BatteryInfo(bars * 25, isCharging: false, isEstimated: true);
        }

        public static BatteryInfo? ParseSonixDeviceInfoReply(byte[] frame, int count)
        {
            if (frame == null || count < 27) return null;
            int off = (count >= 28 && frame[0] == 0x00 && frame[1] == 0x55) ? 1 : 0;
            if (count < off + 27 || frame[off] != 0x55 || frame[off + 1] != 0x10) return null;
            if (frame[off + 3] != 0x00 || frame[off + 4] != 0x00) return null;
            int level = frame[off + 25];
            if (level < 1 || level > 100) return null;
            bool charging = frame[off + 26] == 0x01 || frame[off + 26] == 0x02;
            return new BatteryInfo(level, charging);
        }

        public static byte[] BuildLofreeFrame(byte command, int outputLength = 17)
        {
            byte[] f = new byte[Math.Max(17, outputLength)];
            f[0] = 0x08;
            f[1] = command;
            f[5] = 0x80;
            int sum = 0;
            for (int i = 0; i < 16; i++) sum += f[i];
            f[16] = (byte)((0x55 - sum) & 0xFF);
            return f;
        }

        public static bool? ParseLofreeOnlineReply(byte[] frame, int count)
        {
            if (frame == null || count < 7 || frame[0] != 0x08 || frame[1] != 0x03) return null;
            return frame[6] == 0x01;
        }

        public static BatteryInfo? ParseLofreeBatteryReply(byte[] frame, int count)
        {
            if (frame == null || count < 8 || frame[0] != 0x08 || frame[1] != 0x04) return null;
            if (frame[6] < 1 || frame[6] > 100) return null;
            return new BatteryInfo(frame[6], isCharging: frame[7] != 0);
        }

        public static BatteryInfo? ParseAjazzAj200Reply(byte[] frame, int count)
        {
            if (frame == null || count < 21 || (frame[0] != 0x0A && frame[0] != 0x0B) || frame[1] != 0x13 || frame[2] < 18 || frame[3] != 0x00)
            {
                return null;
            }
            if (frame[18] < 1 || frame[18] > 100) return null;
            bool charging = frame[17] == 0x01 && frame[20] != 0x01;
            return new BatteryInfo(frame[18], charging);
        }

        public static byte[] BuildNuphyFuncRequest(int offset, int outputLength = 65)
        {
            byte lo = (byte)(offset & 0xFF);
            byte hi = (byte)((offset >> 8) & 0xFF);
            byte sum = (byte)((1 + lo + hi) & 0xFF);
            return ProtocolHelpers.BuildPaddedPacket(Math.Max(9, outputLength), 0x00, 0x55, 0x05, 0x00, sum, 0x01, lo, hi, 0x00);
        }

        public static int? ParseNuphyModeReply(byte[] frame, int count)
        {
            if (frame == null || count < 9) return null;
            int off = (count >= 10 && frame[0] == 0x00 && frame[1] == 0xAA) ? 1 : 0;
            if (count < off + 9 || frame[off] != 0xAA || frame[off + 1] != 0x04 || frame[off + 5] != 0 || frame[off + 6] != 0) return null;
            return frame[off + 8] <= 7 ? frame[off + 8] : 0;
        }

        public static BatteryInfo? ParseNuphyBatteryReply(byte[] frame, int count, int expectedOffset)
        {
            if (frame == null || count < 9) return null;
            int off = (count >= 10 && frame[0] == 0x00 && frame[1] == 0xAA) ? 1 : 0;
            if (count < off + 9
                || frame[off] != 0xAA
                || frame[off + 1] != 0x05
                || frame[off + 2] != 0x00
                || frame[off + 4] != 0x01
                || frame[off + 5] != (byte)(expectedOffset & 0xFF)
                || frame[off + 6] != (byte)((expectedOffset >> 8) & 0xFF)
                || frame[off + 7] != 0x00)
            {
                return null;
            }

            int sum = 0;
            for (int i = off + 4; i < count; i++) sum += frame[i];
            if ((sum & 0xFF) != frame[off + 3]) return null;

            int level = frame[off + 8] & 0x7F;
            if (level < 1 || level > 100) return null;
            return new BatteryInfo(level, isCharging: (frame[off + 8] & 0x80) != 0);
        }

        public static byte[] BuildVgnV98Request(int outputLength = 64)
        {
            byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(64, outputLength), 0x09, 0x87, 0x00, 0x00, 0x01, 0x00, 0x00);
            int sum = 0;
            for (int i = 0; i < 63; i++) sum += req[i];
            req[63] = (byte)(0xFF - (sum % 256));
            return req;
        }

        public static BatteryInfo? ParseVgnV98Reply(byte[] frame, int count)
        {
            if (frame == null || count < 8) return null;
            int off = frame[0] == 0x09 ? 1 : 0;
            if (count < off + 8 || frame[off] != 0x87 || frame[off + 1] != 0x00 || frame[off + 3] != 0x01 || frame[off + 4] != 0x00)
            {
                return null;
            }
            if (frame[off + 5] < 2 || frame[off + 5] > 56 || frame[off + 6] < 1 || frame[off + 6] > 100)
            {
                return null;
            }
            return new BatteryInfo(frame[off + 6], isCharging: (frame[off + 7] & 0xF0) != 0);
        }

        public static int? ParseVgnLdMsReply(byte[] frame, int count)
        {
            if (frame == null || count < 4 || frame[0] != 0xA0 || frame[1] != 0x02 || frame[2] != 0x25) return null;
            return frame[3] >= 1 && frame[3] <= 100 ? frame[3] : null;
        }
    }
}
