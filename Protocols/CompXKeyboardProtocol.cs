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
    /// CompX 2.4G wireless mechanical keyboard 20-byte protocol (VID 3554:FA09 and compatible receivers).
    /// Covers AULA F75 / F87 Pro / F99, Leobog Hi75C Pro, Redragon and other CompX 20-byte FF02:0002 keyboards.
    /// Report ID 0x13, Command 0x4A, additive checksum in byte 19.
    /// </summary>
    public sealed class CompXKeyboardProtocol : IBatteryProtocol
    {
        public string Id => "compx-keyboard";
        public string DisplayName => "CompX / 狼蛛 2.4G 无线键盘";
        public string Category => "无线键盘";
        public string CoverageSummary => "AULA 狼蛛 F75 / F87 Pro / F99、Leobog 等 CompX 20 字节 2.4G 键盘 (3554:FA09, Report 0x13)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var candidates = context.HidInterfaces
                .Where(i => i.MatchesVid("3554") || i.MatchesVid("373b"))
                .ToArray();

            var handledContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (HidInterfaceInfo iface in candidates)
            {
                string key = ProtocolHelpers.DeviceUniqueKey(iface);
                if (handledContainers.Contains(key)) continue;

                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.UsagePage != 0xFF02 || caps.Usage != 0x0002 || caps.InputLength != 20 || caps.OutputLength != 20)
                {
                    continue;
                }

                string? productStr = HidNative.ReadProductName(iface.Path);
                DiagnosticsLog.Add($"CompX Keyboard [{iface.Vid}:{iface.Pid}]: name='{productStr ?? "(none)"}' FF02:0002 20B");

                byte[] req = BuildBatteryQuery();
                int? level = ExchangeQuery(handle, req, out byte[]? reply);
                if (!level.HasValue || reply == null)
                {
                    continue;
                }

                bool charging = reply[6] == 0x10;
                string brand = InferBrand(productStr);
                string name = ProtocolHelpers.CleanProductName(productStr, iface.Pid.Equals("fa09", StringComparison.OrdinalIgnoreCase) ? "AULA / CompX 无线键盘" : "CompX 无线键盘");

                handledContainers.Add(key);
                context.Claim(iface.Path);
                DiagnosticsLog.Add($"CompX Keyboard: {name} => {level.Value}% (charging={charging})");

                output.Add(new BatteryReading(
                    id: $"compx-kbd:{iface.Vid}:{iface.Pid}:{key}",
                    name: name,
                    brand: brand,
                    protocolName: "CompX 20B",
                    kind: DeviceKind.Keyboard,
                    percent: level.Value,
                    isCharging: charging,
                    isEstimated: false,
                    statusText: charging ? "充电中" : "已读取",
                    linkText: "2.4 GHz"));
            }
        }

        private static int? ExchangeQuery(SafeFileHandle handle, byte[] request, out byte[]? reply)
        {
            // Try interrupt write first, then control OutputReport fallback
            int? level = ProtocolHelpers.ExchangeHid(handle, request, 20, "CompX 20B interrupt", ParseBatteryReply, out reply, timeoutMs: 450);
            if (level.HasValue)
            {
                return level;
            }

            if (HidNative.HidD_SetOutputReport(handle, request, request.Length))
            {
                DiagnosticsLog.Add("CompX 20B control output: sent");
                return ProtocolHelpers.ReceiveHid(handle, 20, 450, "CompX 20B control", ParseBatteryReply, out reply);
            }

            reply = null;
            return null;
        }

        private static string InferBrand(string? productName)
        {
            if (string.IsNullOrWhiteSpace(productName)) return "AULA / CompX";
            string upper = productName.ToUpperInvariant();
            if (upper.Contains("AULA") || upper.Contains("F75") || upper.Contains("F87") || upper.Contains("F99")) return "AULA 狼蛛";
            if (upper.Contains("LEOBOG") || upper.Contains("HI75")) return "LEOBOG";
            if (upper.Contains("REDRAGON")) return "Redragon";
            if (upper.Contains("MCHOSE")) return "MCHOSE";
            if (upper.Contains("ATK")) return "ATK";
            if (upper.Contains("VXE")) return "VXE";
            if (upper.Contains("VGN")) return "VGN";
            return "CompX";
        }

        public static byte ComputeChecksum(byte[] frame)
        {
            int sum = 0;
            for (int i = 0; i < 19; i++)
            {
                sum += frame[i];
            }
            return (byte)sum;
        }

        public static byte[] BuildBatteryQuery()
        {
            byte[] packet = new byte[20];
            packet[0] = 0x13;
            packet[1] = 0x4A;
            packet[19] = ComputeChecksum(packet);
            return packet;
        }

        public static int? ParseBatteryReply(byte[] reply, int count)
        {
            if (count < 20 || reply[0] != 0x13 || reply[1] != 0x4A)
            {
                return null;
            }
            if (reply[19] != ComputeChecksum(reply))
            {
                return null;
            }
            int percent = reply[5];
            if (percent < 1 || percent > 100)
            {
                return null;
            }
            if (reply[6] != 0x01 && reply[6] != 0x10 && reply[6] != 0x00)
            {
                return null;
            }
            return percent;
        }
    }
}
