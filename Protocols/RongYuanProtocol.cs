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
    /// Shenzhen RongYuan / YZW (VID 3151) wireless & wired keyboard/dongle protocol.
    /// Covers AUSDOM (阿斯盾) 98Pro (3151:4021), Akko, MonsGeek (魔极客), and compatible RY 0xFFFF:0x0002 devices.
    /// Wire format (MIT ry5088-flasher protocol spec):
    ///   - 64-byte HID Feature reports (Report ID 0 => 65-byte Windows buffer) on UsagePage 0xFFFF, Usage 0x0002.
    ///   - Bit7 header checksum: payload[7] = 0xFF - (sum(payload[0..6]) & 0xFF).
    ///   - 2.4G dongle read-only status/battery query: opcode 0xF7 (checksum 0x08).
    ///   - Wired keyboard FEA_GET_KBVALUE query: opcode 0x82 (checksum 0x7D).
    ///   - Strictly excludes DFU bootloader PID 502A and UsagePage 0xFF01.
    /// </summary>
    public sealed class RongYuanProtocol : IBatteryProtocol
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

        private static readonly HashSet<string> BootloaderPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "502a"
        };

        public string Id => "rongyuan-ry";
        public string DisplayName => "融源 RongYuan / 阿斯盾 / Akko / 魔极客 (VID 3151)";
        public string Category => "无线键盘 / 键鼠";
        public string CoverageSummary => "融源 VID 3151 三模键盘与 2.4G 接收器 (阿斯盾 AUSDOM 98Pro、Akko、魔极客 MonsGeek 等，0xFFFF:0x0002)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var handledDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidates = context.HidInterfaces
                .Where(i => !context.IsClaimed(i.Path) && i.MatchesVid("3151"))
                .ToList();

            DiagnosticsLog.Add($"RongYuan 3151: candidate HID interfaces={candidates.Count}");
            if (candidates.Count == 0)
            {
                return;
            }

            foreach (HidInterfaceInfo iface in candidates)
            {
                if (BootloaderPids.Contains(iface.Pid))
                {
                    DiagnosticsLog.Add($"RongYuan [3151:{iface.Pid}]: skipped DFU bootloader PID");
                    continue;
                }

                string devKey = ProtocolHelpers.DeviceUniqueKey(iface);
                if (handledDevices.Contains(devKey))
                {
                    continue;
                }

                using SafeFileHandle probe = HidNative.Open(iface.Path, overlapped: false, metadataOnly: true);
                if (probe.IsInvalid || !HidNative.TryGetCaps(probe, out HidCapsInfo caps))
                {
                    continue;
                }

                string? usbName = HidNative.ReadProductName(iface.Path);
                if (caps.UsagePage >= 0xFF00)
                {
                    DiagnosticsLog.Add($"RongYuan [3151:{iface.Pid}] ('{usbName ?? "(none)"}'): UP=0x{caps.UsagePage:X4}:0x{caps.Usage:X4} in={caps.InputLength} out={caps.OutputLength} feat={caps.FeatureLength}");
                }

                // Strictly require normal-mode 0xFFFF:0x0002 64-byte (+ ReportId 0) Feature channel; never touch 0xFF01 DFU.
                if (caps.UsagePage != 0xFFFF || caps.Usage != 0x0002 || caps.FeatureLength < 65)
                {
                    continue;
                }

                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: false, metadataOnly: false);
                if (handle.IsInvalid)
                {
                    DiagnosticsLog.Add($"RongYuan [3151:{iface.Pid}]: failed to open R/W handle on 0xFFFF:0x0002");
                    continue;
                }

                bool isDongle = IsDongleInterface(iface.Pid, usbName);
                BatteryInfo? info = null;
                string linkText = isDongle ? "2.4 GHz" : "USB 有线";

                if (isDongle)
                {
                    info = QueryFeatureCommand(handle, caps.FeatureLength, 0xF7, ParseDongleF7Reply, $"RongYuan [3151:{iface.Pid}] 0xF7", waitMs: 35, attempts: 4);
                    if (!info.HasValue)
                    {
                        info = QueryFeatureCommand(handle, caps.FeatureLength, 0x82, ParseWired82Reply, $"RongYuan [3151:{iface.Pid}] 0x82-fallback", waitMs: 30, attempts: 3);
                    }
                }
                else
                {
                    info = QueryFeatureCommand(handle, caps.FeatureLength, 0x82, ParseWired82Reply, $"RongYuan [3151:{iface.Pid}] 0x82", waitMs: 25, attempts: 3);
                }

                if (!info.HasValue)
                {
                    continue;
                }

                handledDevices.Add(devKey);
                context.Claim(iface.Path);

                string brand = InferBrand(iface.Pid, usbName);
                string fallbackName = iface.Pid.Equals("4021", StringComparison.OrdinalIgnoreCase)
                    ? "AUSDOM 98Pro"
                    : (isDongle ? "RongYuan 2.4G 无线键盘" : "RongYuan 有线键盘");
                string name = ProtocolHelpers.CleanProductName(usbName, fallbackName);
                if (iface.Pid.Equals("4021", StringComparison.OrdinalIgnoreCase) && IsGenericReceiverName(name))
                {
                    name = "AUSDOM 98Pro";
                }

                DeviceKind kind = BluetoothPnpProtocol.InferDeviceKind(name);
                if (kind == DeviceKind.Generic)
                {
                    kind = DeviceKind.Keyboard;
                }

                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"rongyuan:{devKey}",
                    name: name,
                    brand: brand,
                    protocolName: "RongYuan Feature HID",
                    kind: kind,
                    percent: info.Value.Percent,
                    isCharging: info.Value.IsCharging,
                    isEstimated: false,
                    statusText: info.Value.IsCharging ? "充电中" : "已读取",
                    linkText: linkText));
            }
        }

        private static BatteryInfo? QueryFeatureCommand(
            SafeFileHandle handle,
            int featureLength,
            byte opcode,
            Func<byte[], int, BatteryInfo?> parser,
            string tag,
            int waitMs,
            int attempts)
        {
            byte[] req = BuildFeatureRequest(opcode, featureLength);
            bool setOk = HidNative.HidD_SetFeature(handle, req, req.Length);
            if (!setOk)
            {
                DiagnosticsLog.Add($"{tag}: SetFeature failed");
                return null;
            }

            byte[]? lastReply = null;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                Thread.Sleep(waitMs);
                byte[] resp = new byte[req.Length];
                resp[0] = 0x00;
                if (!HidNative.HidD_GetFeature(handle, resp, resp.Length))
                {
                    continue;
                }

                lastReply = resp;
                BatteryInfo? parsed = parser(resp, resp.Length);
                if (parsed.HasValue)
                {
                    DiagnosticsLog.Add($"{tag}: OK -> {parsed.Value.Percent}% (chg={parsed.Value.IsCharging}) raw={FormatHexPrefix(resp, 16)}");
                    return parsed;
                }

                // If dongle explicitly reports busy (0xAA), keep polling; otherwise no need to hammer after 2nd read.
                if (resp.Length > 1 && resp[1] != 0xAA && attempt >= 1)
                {
                    break;
                }
            }

            if (lastReply != null)
            {
                DiagnosticsLog.Add($"{tag}: no match, raw={FormatHexPrefix(lastReply, 16)}");
            }
            else
            {
                DiagnosticsLog.Add($"{tag}: GetFeature failed");
            }

            return null;
        }

        /// <summary>
        /// Builds a 65-byte (Report ID 0 + 64-byte payload) RongYuan Feature report with Bit7 header checksum.
        /// payload[0..6] + payload[7] == 0xFF (mod 256).
        /// </summary>
        public static byte[] BuildFeatureRequest(byte opcode, int featureLength = 65)
        {
            int len = Math.Max(65, featureLength);
            byte[] buf = new byte[len];
            buf[0] = 0x00;
            buf[1] = opcode;
            int sum = 0;
            for (int i = 1; i <= 7; i++)
            {
                sum += buf[i];
            }
            buf[8] = (byte)(0xFF - (sum & 0xFF));
            return buf;
        }

        /// <summary>
        /// Parses RongYuan 2.4G dongle 0xF7 status Feature reply (Windows buffer with Report ID 0 at index 0).
        /// Payload: p0=status/echo (0x00 ready or 0xF7 echo; 0xAA=busy), p1=battery 1..100 (0x00/0xFF=offline).
        /// </summary>
        public static BatteryInfo? ParseDongleF7Reply(byte[] resp, int length)
        {
            if (resp == null || length < 9)
            {
                return null;
            }

            int off = resp[0] == 0x00 ? 1 : 0;
            if (length < off + 8)
            {
                return null;
            }

            byte p0 = resp[off];
            byte p1 = resp[off + 1];
            byte p7 = resp[off + 7];

            // 0xAA = dongle busy relaying RF frame; retry
            if (p0 == 0xAA)
            {
                return null;
            }

            // Reject untouched request echo [F7 00 00 00 00 00 00 08]
            if (p0 == 0xF7 && p1 == 0x00 && p7 == 0x08)
            {
                return null;
            }

            if ((p0 == 0x00 || p0 == 0xF7) && p1 >= 1 && p1 <= 100)
            {
                return new BatteryInfo(p1, isCharging: false);
            }

            return null;
        }

        /// <summary>
        /// Parses RongYuan wired FEA_GET_KBVALUE (0x82) Feature reply (Windows buffer with Report ID 0 at index 0).
        /// Payload: p0=0x82 echo, p1=battery 1..100, p2=charging flag (1=charging).
        /// </summary>
        public static BatteryInfo? ParseWired82Reply(byte[] resp, int length)
        {
            if (resp == null || length < 9)
            {
                return null;
            }

            int off = resp[0] == 0x00 ? 1 : 0;
            if (length < off + 8)
            {
                return null;
            }

            byte p0 = resp[off];
            byte p1 = resp[off + 1];
            byte p2 = resp[off + 2];
            byte p7 = resp[off + 7];

            if (p0 != 0x82)
            {
                return null;
            }

            // Reject untouched request echo [82 00 00 00 00 00 00 7D]
            if (p1 == 0x00 && p7 == 0x7D)
            {
                return null;
            }

            if (p1 >= 1 && p1 <= 100)
            {
                return new BatteryInfo(p1, isCharging: p2 == 1);
            }

            return null;
        }

        private static bool IsDongleInterface(string pid, string? usbName)
        {
            if (pid.StartsWith("40", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (!string.IsNullOrWhiteSpace(usbName))
            {
                string lower = usbName.ToLowerInvariant();
                if (lower.Contains("2.4g") || lower.Contains("dongle") || lower.Contains("receiver") || lower.Contains("wireless"))
                {
                    return true;
                }
            }
            return false;
        }

        private static string InferBrand(string pid, string? usbName)
        {
            if (!string.IsNullOrWhiteSpace(usbName))
            {
                string lower = usbName.ToLowerInvariant();
                if (lower.Contains("ausdom") || lower.Contains("hola") || lower.Contains("阿斯盾")) return "阿斯盾 AUSDOM";
                if (lower.Contains("monsgeek") || lower.Contains("魔极客")) return "MonsGeek 魔极客";
                if (lower.Contains("akko")) return "Akko";
                if (lower.Contains("ajazz") || lower.Contains("黑爵")) return "黑爵 AJAZZ";
            }
            if (pid.Equals("4021", StringComparison.OrdinalIgnoreCase))
            {
                return "阿斯盾 AUSDOM";
            }
            return "融源 RongYuan";
        }

        private static bool IsGenericReceiverName(string name)
        {
            string lower = name.Trim().ToLowerInvariant();
            return lower == "2.4g receiver"
                || lower == "2.4g wireless receiver"
                || lower == "2.4g wireless keyboard"
                || lower == "2.4g keyboard"
                || lower == "wireless keyboard"
                || lower == "wireless receiver"
                || lower == "usb receiver"
                || lower == "usb gaming keyboard"
                || lower == "gaming keyboard";
        }

        private static string FormatHexPrefix(byte[] data, int maxBytes)
        {
            int count = Math.Min(data.Length, maxBytes);
            return BitConverter.ToString(data, 0, count).Replace('-', ' ');
        }
    }
}
