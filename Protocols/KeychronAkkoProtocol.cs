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
    /// Keychron (渴创) / SKN / Akko (阿考) / Wobkey (雨75 同厂) wireless peripherals:
    /// - Keychron Ultra-Link 8K (3434:D028), SKN Ultra-Link 8K (362D:D028), VGN Keychron platform (391D): 0xFFC1:0x0001 B3 06 -> B4 06 / B6 E2
    /// - Keychron Nape Pro (3434:D026/D027/0440): 0xFF60:0x0061 B2 link check -> A7 31
    /// - Akko 8K / Wobkey / Telink mice & keyboards: 0xFF1C:0x0092 Report 0x04 0x1A 0x06 (excludes CHERRY VID 046A)
    /// </summary>
    public sealed class KeychronAkkoProtocol : IBatteryProtocol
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

        private static readonly HashSet<string> VgnKeychronPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "103c", "103d", "1045", "1023", "1024", "1042", "1043", "1025", "1026",
            "1a35", "1a36", "1a3e", "1a20", "1a21", "1a3b", "1a3c", "1a22", "1a23"
        };

        private static readonly HashSet<string> NapeProPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "d026", "d027", "0440"
        };

        public string Id => "keychron-akko";
        public string DisplayName => "Keychron 渴创 / SKN / Akko 阿考 / Wobkey";
        public string Category => "键鼠";
        public string CoverageSummary => "Keychron / SKN Ultra-Link 8K & Nape Pro、VGN 渴创平台、Akko 8K / Wobkey / Telink (0xFF1C:0x0092)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            foreach (HidInterfaceInfo iface in context.HidInterfaces)
            {
                if (context.IsClaimed(iface.Path))
                {
                    continue;
                }

                // 1. Keychron / SKN / VGN Ultra-Link 8K (0xFFC1:0x0001)
                bool isUltraLink = (iface.Matches("3434", "d028") || iface.Matches("362d", "d028")
                    || (iface.MatchesVid("391d") && VgnKeychronPids.Contains(iface.Pid)));
                if (isUltraLink)
                {
                    TryScanUltraLink(context, iface, output);
                    continue;
                }

                // 2. Keychron Nape Pro (3434:D026/D027/0440 on 0xFF60:0x0061)
                if (iface.MatchesVid("3434") && NapeProPids.Contains(iface.Pid))
                {
                    TryScanNapePro(context, iface, output);
                    continue;
                }

                // 3. Akko / Wobkey / Telink 0xFF1C:0x0092 (skip CHERRY VID 046A which has its own CherryProtocol)
                if (!iface.MatchesVid("046a"))
                {
                    TryScanAkkoWobkey(context, iface, output);
                }
            }
        }

        private static void TryScanUltraLink(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0xFFC1 || caps.Usage != 0x0001 || caps.OutputLength < 2 || caps.InputLength < 6) return;

            byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(64, caps.OutputLength), 0xB3, 0x06);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, $"Keychron Ultra-Link {iface.Vid}:{iface.Pid}")) return;

            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 650, ParseUltraLinkReply);
            if (!info.HasValue || info.Value.IsOffline) return;

            string brand = iface.MatchesVid("362d") ? "SKN" : (iface.MatchesVid("391d") ? "VGN" : "Keychron 渴创");
            string fallback = iface.MatchesVid("362d") ? "SKN Ultra-Link 8K" : (iface.MatchesVid("391d") ? "VGN 无线鼠标" : "Keychron Ultra-Link 8K");
            string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), fallback);

            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"keychron:ulink:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: name,
                brand: brand,
                protocolName: "Keychron B3/B4 HID",
                kind: DeviceKind.Mouse,
                percent: info.Value.Percent,
                isCharging: info.Value.IsCharging,
                isEstimated: false,
                statusText: info.Value.IsCharging ? "充电中" : "已读取",
                linkText: "2.4 GHz"));
        }

        private static void TryScanNapePro(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0xFF60 || caps.Usage != 0x0061 || caps.OutputLength < 3 || caps.InputLength < 4) return;

            bool wired = iface.Pid.Equals("0440", StringComparison.OrdinalIgnoreCase);
            if (!wired)
            {
                byte[] slotReq = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0xB2);
                ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                if (!DiagnosticsLog.WriteWithLog(handle, slotReq, "Keychron Link-KM slots")) return;
                bool? linked = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 500, ParseNapeSlotReply);
                if (linked != true) return;
            }

            byte[] battReq = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0xA7, 0x31);
            if (!DiagnosticsLog.WriteWithLog(handle, battReq, "Keychron Nape Pro battery")) return;
            BatteryInfo? info = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 550, ParseNapeBatteryReply);
            if (!info.HasValue) return;

            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"keychron:nape:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: "Keychron Nape Pro",
                brand: "Keychron 渴创",
                protocolName: "Keychron ZMK HID",
                kind: DeviceKind.Mouse,
                percent: info.Value.Percent,
                isCharging: info.Value.IsCharging,
                isEstimated: false,
                statusText: info.Value.IsCharging ? "充电中" : "已读取",
                linkText: wired ? "USB 有线" : "2.4 GHz"));
        }

        private static void TryScanAkkoWobkey(ScanContext context, HidInterfaceInfo iface, List<BatteryReading> output)
        {
            using SafeFileHandle probe = HidNative.Open(iface.Path, overlapped: false, metadataOnly: true);
            if (probe.IsInvalid || !HidNative.TryGetCaps(probe, out HidCapsInfo caps)) return;
            if (caps.UsagePage != 0xFF1C || caps.Usage != 0x0092 || caps.OutputLength < 5 || caps.InputLength < 10) return;

            using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid) return;

            byte[] req1 = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x04, 0x00, 0x00, 0x1A, 0x06);
            byte[] req2 = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x04, 0x20, 0x00, 0x1A, 0x06);

            BatteryInfo? info = AskAkko(handle, caps.InputLength, req1, $"Akko/Wobkey {iface.Vid}:{iface.Pid}");
            if (!info.HasValue)
            {
                info = AskAkko(handle, caps.InputLength, req2, $"Akko/Wobkey summed {iface.Vid}:{iface.Pid}");
            }
            if (!info.HasValue || info.Value.IsOffline) return;

            string? usbName = HidNative.ReadProductName(iface.Path);
            string brand = iface.MatchesVid("38ee") ? "Akko / Wobkey" : "Telink / Akko";
            string name = ProtocolHelpers.CleanProductName(usbName, "Akko / Wobkey 无线外设");
            DeviceKind kind = BluetoothPnpProtocol.InferDeviceKind(name);
            if (kind == DeviceKind.Generic)
            {
                kind = iface.MatchesVid("38ee") && iface.Pid.Equals("000f", StringComparison.OrdinalIgnoreCase)
                    ? DeviceKind.Keyboard
                    : DeviceKind.Mouse;
            }

            context.Claim(iface.Path);
            ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                id: $"akko:{iface.Vid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: name,
                brand: brand,
                protocolName: "Akko / Telink HID",
                kind: kind,
                percent: info.Value.Percent,
                isCharging: info.Value.IsCharging,
                isEstimated: false,
                statusText: info.Value.IsCharging ? "充电中" : "已读取",
                linkText: "2.4 GHz"));
        }

        private static BatteryInfo? AskAkko(SafeFileHandle handle, int inputLength, byte[] req, string label)
        {
            ProtocolHelpers.DrainInput(handle, inputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, label)) return null;
            return ProtocolHelpers.ReceiveTyped(handle, inputLength, timeoutMs: 600, ParseAkkoReply);
        }

        public static BatteryInfo? ParseUltraLinkReply(byte[] frame, int count)
        {
            if (frame == null || count < 6) return null;

            // Receiver pushed monitor frame: B6 E2 <mode> <linked==1> <charging> <percent>
            if (frame[0] == 0xB6 && frame[1] == 0xE2)
            {
                if (frame[3] != 0x01 || frame[5] < 1 || frame[5] > 100) return null;
                return new BatteryInfo(frame[5], isCharging: frame[4] != 0);
            }

            // Direct reply: B4 06 ... byte[20] = level | (charging ? 0x80 : 0)
            if (count < 21 || frame[0] != 0xB4 || frame[1] != 0x06) return null;
            int level = frame[20] & 0x7F;
            if (level == 0 || level > 100) return new BatteryInfo(0, isCharging: false, isOffline: true);
            return new BatteryInfo(level, isCharging: frame[20] >= 0x80);
        }

        public static bool? ParseNapeSlotReply(byte[] frame, int count)
        {
            if (frame == null || count < 17) return null;
            int off = (count >= 18 && frame[0] == 0x00 && frame[1] == 0xB2) ? 1 : 0;
            if (count < off + 17 || frame[off] != 0xB2) return null;

            int[] slotOffsets = { 2, 7, 12 };
            foreach (int slot in slotOffsets)
            {
                int pid = (frame[off + slot + 3] << 8) | frame[off + slot + 2];
                if (pid == 0x0440 && frame[off + slot + 4] == 1)
                {
                    return true;
                }
            }
            return false;
        }

        public static BatteryInfo? ParseNapeBatteryReply(byte[] frame, int count)
        {
            if (frame == null || count < 4) return null;
            int off = (count >= 5 && frame[0] == 0x00 && frame[1] == 0xA7) ? 1 : 0;
            if (count < off + 4 || frame[off] != 0xA7 || frame[off + 1] != 0x31) return null;
            if (frame[off + 2] < 1 || frame[off + 2] > 100) return null;
            return new BatteryInfo(frame[off + 2], isCharging: frame[off + 3] == 0x01);
        }

        public static BatteryInfo? ParseAkkoReply(byte[] frame, int count)
        {
            if (frame == null || count < 10 || frame[0] != 0x04 || frame[3] != 0x1A) return null;
            if (frame[8] > 100) return null;
            if (frame[8] == 0) return new BatteryInfo(0, isCharging: false, isOffline: true);
            return new BatteryInfo(frame[8], isCharging: frame[9] == 0x01);
        }
    }
}
