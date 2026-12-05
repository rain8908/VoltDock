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
    /// YJX (永嘉鑫) platform wireless mice on collection 0xFF01:0x0010:
    /// - VGN Dragonfly Y2 / F1 V2 (VID 391D & 3837:4042)
    /// - MCHOSE G3 A & YJX OEM receivers (VID A8A4 / A8A5 / A8A6 / 249A / 3837)
    /// </summary>
    public sealed class YjxMouseProtocol : IBatteryProtocol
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

        private static readonly HashSet<string> YjxVendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "a8a4", "a8a5", "a8a6", "249a"
        };

        private static readonly HashSet<string> VgnYjxPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1001", "1a01", "1003", "1a03", "100a", "1a09", "100b", "1a0a", "1017", "1a14", "1019", "1a16"
        };

        private static readonly Regex G3ARegex = new Regex(@"\bg3\s*a\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public string Id => "yjx-mouse";
        public string DisplayName => "永嘉鑫 YJX 方案鼠标 (VGN Y2 / 迈从 G3 A)";
        public string Category => "无线鼠标";
        public string CoverageSummary => "VGN 蜻蜓 Y2 / F1 V2、迈从 G3 A、NACODEX 等永嘉鑫 0xFF01:0x0010 无线鼠标";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var candidates = context.HidInterfaces
                .Where(i => YjxVendors.Contains(i.Vid) || i.MatchesVid("391d") || i.MatchesVid("3837"))
                .ToArray();

            DiagnosticsLog.Add($"YJX: candidate HID interfaces={candidates.Length}");

            foreach (HidInterfaceInfo iface in candidates)
            {
                if (context.IsClaimed(iface.Path))
                {
                    continue;
                }

                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.UsagePage != 0xFF01 || caps.Usage != 0x0010 || caps.InputLength < 10 || caps.OutputLength < 3)
                {
                    continue;
                }

                string? usbName = HidNative.ReadProductName(iface.Path);
                bool isVgn = (iface.MatchesVid("391d") && VgnYjxPids.Contains(iface.Pid)) || iface.Matches("3837", "4042");
                bool isG3a = (iface.MatchesVid("3837") || iface.MatchesVid("a8a4") || iface.MatchesVid("a8a5"))
                    && !string.IsNullOrEmpty(usbName) && G3ARegex.IsMatch(usbName);
                bool isGenericYjx = YjxVendors.Contains(iface.Vid);

                if (!isVgn && !isG3a && !isGenericYjx)
                {
                    continue;
                }

                // For G3 A, verify link status (55 ED) so a receiver does not return stale battery after power-off.
                if (isG3a)
                {
                    byte[] pingReq = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0x55, 0xED);
                    ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                    if (DiagnosticsLog.WriteWithLog(handle, pingReq, "YJX G3A status"))
                    {
                        bool? online = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 450, ParseStatusReply);
                        if (online == false)
                        {
                            continue;
                        }
                    }
                }

                byte[] primaryReq = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0x55, 0x30, 0xA5, 0x0B, 0x2E, 0x01, 0x01, 0x01);
                BatteryInfo? result = Ask(handle, caps.InputLength, primaryReq, $"YJX {iface.Vid}:{iface.Pid}");

                if (!result.HasValue && isVgn)
                {
                    byte[] vgnReq = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x00, 0x55, 0x30);
                    result = Ask(handle, caps.InputLength, vgnReq, $"YJX VGN {iface.Pid}");
                }

                if (!result.HasValue || result.Value.IsOffline)
                {
                    continue;
                }

                string brand = isVgn ? "VGN" : (isG3a ? "MCHOSE" : "YJX 无线鼠标");
                string fallback = isVgn ? "VGN 蜻蜓 Y2 / F1 V2" : (isG3a ? "MCHOSE G3 A" : "YJX 无线鼠标");
                string name = ProtocolHelpers.CleanProductName(usbName, fallback);

                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"yjx:{iface.Vid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: brand,
                    protocolName: "YJX HID",
                    kind: DeviceKind.Mouse,
                    percent: result.Value.Percent,
                    isCharging: result.Value.IsCharging,
                    isEstimated: false,
                    statusText: result.Value.IsCharging ? "充电中" : "已读取",
                    linkText: "2.4 GHz"));
            }
        }

        private static BatteryInfo? Ask(SafeFileHandle handle, int inputLength, byte[] req, string label)
        {
            ProtocolHelpers.DrainInput(handle, inputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, label))
            {
                return null;
            }
            return ProtocolHelpers.ReceiveTyped(handle, inputLength, timeoutMs: 600, ParseBatteryReply);
        }

        public static bool? ParseStatusReply(byte[] frame, int count)
        {
            if (frame == null || count < 9)
            {
                return null;
            }
            int off = (count >= 10 && frame[0] == 0x00 && frame[1] == 0xAA) ? 1 : 0;
            if (count < off + 9 || frame[off] != 0xAA || frame[off + 1] != 0xED)
            {
                return null;
            }
            if (frame[off + 8] == 1) return false;
            if (frame[off + 8] == 2) return true;
            return null;
        }

        public static BatteryInfo? ParseBatteryReply(byte[] frame, int count)
        {
            if (frame == null || count < 10)
            {
                return null;
            }
            int off = (count >= 11 && frame[0] == 0x00 && frame[1] == 0xAA) ? 1 : 0;
            if (count < off + 10 || frame[off] != 0xAA || frame[off + 1] != 0x30)
            {
                return null;
            }
            int level = frame[off + 8];
            if (level == 0 || level > 100)
            {
                return new BatteryInfo(0, isCharging: false, isOffline: true);
            }
            return new BatteryInfo(level, isCharging: frame[off + 9] == 0x01);
        }
    }
}
