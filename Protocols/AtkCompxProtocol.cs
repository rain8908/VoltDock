using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    /// <summary>
    /// Unified ATK / VXE / VGN / Pulsar / CHERRY XTRFY / CompX wireless mouse protocol.
    /// Supports BOTH:
    ///   1) ATK BitMouse 64-byte HID (VID 373B, UsagePage 0xFF05, Usage 0x0001, ReportId 0x08) - checksummed + legacy
    ///   2) CompX 17-byte HID (VID 373B / 3554 / 3710 / 046A:0330, UsagePage 0xFF02, Usage 0x0002, ReportId 0x08)
    /// Includes both curated model names and generic VID+UsagePage auto-discovery for newer ATK/VXE/VGN/Lamzu/Darmoshark/Scyrox mice.
    /// </summary>
    public sealed class AtkCompxProtocol : IBatteryProtocol
    {
        private readonly struct KnownDevice
        {
            internal readonly string Brand;
            internal readonly string Name;
            internal readonly bool IsWired;
            internal readonly bool UseModelChallenge;

            internal KnownDevice(string brand, string name, bool isWired, bool useModelChallenge = false)
            {
                Brand = brand;
                Name = name;
                IsWired = isWired;
                UseModelChallenge = useModelChallenge;
            }
        }

        private static readonly Dictionary<string, KnownDevice> KnownModels = new Dictionary<string, KnownDevice>(StringComparer.OrdinalIgnoreCase)
        {
            // ---- ATK / VXE (VID 373B) ----
            ["373b:1154"] = new KnownDevice("ATK", "ATK 烈空 ZERO", isWired: true),
            ["373b:1155"] = new KnownDevice("ATK", "ATK 烈空 ZERO", isWired: false),
            ["373b:124f"] = new KnownDevice("ATK", "ATK 8K 无线鼠标", isWired: false),
            ["373b:1216"] = new KnownDevice("ATK / VXE", "ATK / VXE 星闪无线鼠标", isWired: false),
            ["373b:12cc"] = new KnownDevice("ATK", "ATK 无线鼠标", isWired: false),
            ["373b:101a"] = new KnownDevice("ATK", "ATK X1 Pro", isWired: false),
            ["373b:101b"] = new KnownDevice("ATK", "ATK 烈空 X / Fire X 8K", isWired: false),
            ["373b:102e"] = new KnownDevice("ATK", "ATK 烈空 F1 系列", isWired: true),
            ["373b:1031"] = new KnownDevice("ATK", "ATK 烈空 F1 Ultimate", isWired: false),
            ["373b:103f"] = new KnownDevice("ATK / VXE", "VXE MAD R", isWired: true),
            ["373b:1040"] = new KnownDevice("ATK / VXE", "VXE MAD R", isWired: false),
            ["373b:104c"] = new KnownDevice("ATK / VXE", "VXE MAD R Major+", isWired: true),
            ["373b:104d"] = new KnownDevice("ATK / VXE", "VXE MAD R Major+", isWired: false),
            ["373b:1085"] = new KnownDevice("ATK / VXE", "VXE R1 SE+", isWired: false),
            ["373b:11b6"] = new KnownDevice("ATK", "ATK A9 系列", isWired: true),
            ["373b:1178"] = new KnownDevice("ATK", "ATK A9 Pro", isWired: false),
            ["373b:11d9"] = new KnownDevice("ATK", "ATK A9 Ultimate", isWired: false),

            // ---- CompX / VXE / VGN / Pulsar (VID 3554) ----
            ["3554:f58a"] = new KnownDevice("ATK / VXE", "VXE R1 Pro Max", isWired: false),
            ["3554:f58c"] = new KnownDevice("ATK / VXE", "VXE R1 Pro Max", isWired: true),
            ["3554:f58e"] = new KnownDevice("ATK / VXE", "VXE R1 SE+", isWired: false),
            ["3554:f58f"] = new KnownDevice("ATK / VXE", "VXE R1 SE+", isWired: true),
            ["3554:f502"] = new KnownDevice("VGN", "VGN 蜻蜓 F1 Pro / Max", isWired: true),
            ["3554:f503"] = new KnownDevice("VGN", "VGN 蜻蜓 F1 Pro / Max", isWired: false),
            ["3554:f504"] = new KnownDevice("VGN", "VGN 蜻蜓 F1 MOBA", isWired: true),
            ["3554:f505"] = new KnownDevice("VGN", "VGN 蜻蜓 F1 MOBA", isWired: false),
            ["3554:f507"] = new KnownDevice("Pulsar", "Pulsar X2H", isWired: true, useModelChallenge: true),
            ["3554:f508"] = new KnownDevice("Pulsar", "Pulsar X2H", isWired: false, useModelChallenge: true),
            ["3554:f509"] = new KnownDevice("Pulsar", "Pulsar X2H", isWired: false, useModelChallenge: true),

            // ---- Pulsar / CompX (VID 3710) ----
            ["3710:3414"] = new KnownDevice("Pulsar", "Pulsar X2 CrazyLight Mini", isWired: true),
            ["3710:5406"] = new KnownDevice("Pulsar", "Pulsar X2 CrazyLight Mini", isWired: false),

            // ---- CHERRY XTRFY CompX ----
            ["046a:0330"] = new KnownDevice("CHERRY", "CHERRY XTRFY 无线鼠标", isWired: false),
        };

        public string Id => "atk-compx";
        public string DisplayName => "ATK / VXE / VGN / CompX 鼠标";
        public string Category => "无线鼠标";
        public string CoverageSummary => "ATK ZERO/F1/X1/A9/8K、VXE R1/MAD R、VGN F1、Pulsar X2H/CrazyLight 及通用 CompX (VID 373B/3554/3710)";

        public static bool IsCandidateInterface(HidInterfaceInfo iface)
        {
            if (iface.MatchesVid("373b") || iface.MatchesVid("3554") || iface.MatchesVid("3710"))
            {
                return true;
            }
            return iface.Matches("046a", "0330");
        }

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var candidates = context.HidInterfaces
                .Where(IsCandidateInterface)
                .OrderBy(i => KnownModels.TryGetValue($"{i.Vid}:{i.Pid}", out KnownDevice kd) && kd.IsWired ? 0 : 1)
                .ToArray();

            DiagnosticsLog.Add($"ATK/CompX: candidate HID interfaces={candidates.Length}");
            var handledContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (HidInterfaceInfo iface in candidates)
            {
                string key = ProtocolHelpers.DeviceUniqueKey(iface);
                string vidPid = $"{iface.Vid}:{iface.Pid}";
                bool hasKnown = KnownModels.TryGetValue(vidPid, out KnownDevice known);

                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                DiagnosticsLog.Add($"ATK/CompX [{vidPid}] ('{HidNative.ReadProductName(iface.Path) ?? ""}'): {caps.UsagePage:X4}:{caps.Usage:X4} in={caps.InputLength} out={caps.OutputLength}");

                // Branch 1: ATK BitMouse 64-byte protocol (VID 373B, UsagePage 0xFF05, Usage 0x0001)
                if (iface.MatchesVid("373b") && caps.UsagePage == 0xFF05 && caps.Usage == 0x0001 && caps.InputLength >= 9 && caps.OutputLength >= 64)
                {
                    if (handledContainers.Contains("bitmouse:" + key))
                    {
                        continue;
                    }

                    bool isWired = hasKnown && known.IsWired;
                    int? level = QueryBitMouse(handle, caps.OutputLength, caps.InputLength, wireless: !isWired, legacy: false, out bool charging);
                    if (!level.HasValue)
                    {
                        level = QueryBitMouse(handle, caps.OutputLength, caps.InputLength, wireless: !isWired, legacy: true, out charging);
                    }

                    if (level.HasValue)
                    {
                        context.Claim(iface.Path);
                        handledContainers.Add("bitmouse:" + key);

                        string? usbName = HidNative.ReadProductName(iface.Path);
                        string brand = hasKnown ? known.Brand : InferBrand(iface.Vid, usbName);
                        string name = hasKnown ? known.Name : ProtocolHelpers.CleanProductName(usbName, "ATK 无线鼠标");
                        string link = isWired ? "USB 有线" : "2.4 GHz";
                        string status = charging ? "充电中" : "已读取";

                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"atk-bitmouse:{key}",
                            name: name,
                            brand: brand,
                            protocolName: "ATK BitMouse",
                            kind: DeviceKind.Mouse,
                            percent: level.Value,
                            isCharging: charging,
                            isEstimated: false,
                            statusText: status,
                            linkText: link));
                    }
                    continue;
                }

                // Branch 2: CompX 17-byte protocol (UsagePage >= 0xFF00, Input=17, Output=17, ReportId 0x08)
                bool compXShape = caps.InputLength == 17
                    && caps.OutputLength == 17
                    && ((caps.UsagePage == 0xFF02 && caps.Usage == 0x0002) || (hasKnown && known.UseModelChallenge && caps.UsagePage >= 0xFF00));

                if (!compXShape)
                {
                    continue;
                }

                if (handledContainers.Contains("compx:" + key))
                {
                    continue;
                }

                if (!HidNative.HasReportId(handle, 0, 0x08) || !HidNative.HasReportId(handle, 1, 0x08))
                {
                    DiagnosticsLog.Add($"ATK/CompX [{vidPid}]: missing ReportID 0x08");
                    continue;
                }

                bool wiredMode = hasKnown && known.IsWired;
                bool interruptFirst = !(hasKnown && known.UseModelChallenge);

                // For Pulsar X2H wireless, check online status first (cmd 0x03)
                if (hasKnown && known.UseModelChallenge && !wiredMode)
                {
                    byte[]? online = ProtocolHelpers.ExchangeCompX(handle, ProtocolHelpers.BuildCompXFrame(0x03), interruptFirst: false);
                    if (online == null || online[6] != 1)
                    {
                        continue;
                    }
                }

                byte[]? battReply = ProtocolHelpers.ExchangeCompX(handle, ProtocolHelpers.BuildCompXFrame(0x04), interruptFirst: interruptFirst);
                int? compXLevel = ProtocolHelpers.DecodeCompXBattery(battReply, out bool compXCharging);
                if (!compXLevel.HasValue || battReply == null)
                {
                    continue;
                }

                // Verify wireless online state if not charging and not wired
                if (!wiredMode && !compXCharging && !(hasKnown && known.UseModelChallenge))
                {
                    byte[]? linkReply = ProtocolHelpers.ExchangeCompX(handle, ProtocolHelpers.BuildCompXFrame(0x03), interruptFirst: true);
                    if (linkReply != null && linkReply[6] != 1)
                    {
                        DiagnosticsLog.Add($"ATK/CompX [{vidPid}]: mouse offline/sleeping (cmd 03 status={linkReply[6]})");
                        continue;
                    }
                }

                string? productStr = HidNative.ReadProductName(iface.Path);
                string resolvedBrand = hasKnown ? known.Brand : InferBrand(iface.Vid, productStr);
                string resolvedName = hasKnown ? known.Name : ProtocolHelpers.CleanProductName(productStr, $"{resolvedBrand} 无线鼠标");

                if (hasKnown && known.UseModelChallenge)
                {
                    byte[] challenge = ProtocolHelpers.BuildCompXFrame(0x01);
                    challenge[5] = 8;
                    byte[] ticks = BitConverter.GetBytes(Environment.TickCount);
                    Buffer.BlockCopy(ticks, 0, challenge, 6, ticks.Length);
                    challenge[16] = ProtocolHelpers.ComputeCompXChecksum(challenge);
                    int? modelId = DecodePulsarModelId(challenge, ProtocolHelpers.ExchangeCompX(handle, challenge, interruptFirst: false));
                    if (modelId == 1548 || modelId == 1549)
                    {
                        resolvedName = "Pulsar X2H";
                    }
                    else if (!string.IsNullOrWhiteSpace(productStr))
                    {
                        resolvedName = productStr.Trim();
                    }
                }

                context.Claim(iface.Path);
                handledContainers.Add("compx:" + key);

                string compXStatus = compXCharging ? (wiredMode ? "USB 供电" : "充电中") : "已读取";
                string compXLink = wiredMode ? "USB 有线" : "2.4 GHz";

                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"compx:{key}",
                    name: resolvedName,
                    brand: resolvedBrand,
                    protocolName: "ATK / CompX",
                    kind: DeviceKind.Mouse,
                    percent: compXLevel.Value,
                    isCharging: compXCharging,
                    isEstimated: false,
                    statusText: compXStatus,
                    linkText: compXLink));
            }
        }

        private static string InferBrand(string vid, string? productName)
        {
            if (!string.IsNullOrWhiteSpace(productName))
            {
                string upper = productName.ToUpperInvariant();
                if (upper.Contains("ATK")) return "ATK";
                if (upper.Contains("VXE")) return "ATK / VXE";
                if (upper.Contains("VGN")) return "VGN";
                if (upper.Contains("PULSAR")) return "Pulsar";
                if (upper.Contains("LAMZU")) return "Lamzu";
                if (upper.Contains("DARMOSHARK")) return "Darmoshark";
                if (upper.Contains("ATTACK SHARK")) return "Attack Shark";
                if (upper.Contains("SCYROX")) return "Scyrox";
                if (upper.Contains("ZAOPIN")) return "Zaopin";
                if (upper.Contains("INCOTT")) return "Incott";
                if (upper.Contains("CHERRY")) return "CHERRY";
            }
            return vid.Equals("373b", StringComparison.OrdinalIgnoreCase) ? "ATK" :
                   vid.Equals("3710", StringComparison.OrdinalIgnoreCase) ? "Pulsar" :
                   "CompX";
        }

        private static int? QueryBitMouse(SafeFileHandle handle, int outputSize, int inputSize, bool wireless, bool legacy, out bool charging)
        {
            charging = false;
            string stage = legacy ? "ATK BitMouse legacy" : "ATK BitMouse checksum";
            byte[] request = BuildBitMouseRequest(outputSize, wireless, legacy);
            if (!DiagnosticsLog.WriteWithLog(handle, request, stage))
            {
                return null;
            }

            byte[] buf = new byte[inputSize];
            var sw = Stopwatch.StartNew();
            int unmatched = 0;
            while (sw.ElapsedMilliseconds < 500)
            {
                int remaining = Math.Max(1, 500 - (int)sw.ElapsedMilliseconds);
                int read = HidNative.Transfer(handle, buf, write: false, remaining);
                if (read <= 0)
                {
                    break;
                }
                int? level = ParseBitMouseResponse(buf, read);
                if (level.HasValue)
                {
                    charging = buf[1] == 0x72 && buf[3] == 0x3B;
                    DiagnosticsLog.Add($"{stage}: battery={level.Value}% charging={charging}");
                    return level;
                }
                unmatched++;
            }

            DiagnosticsLog.Add($"{stage}: no reply (unmatched={unmatched})");
            return null;
        }

        public static byte[] BuildBitMouseRequest(int size, bool wireless, bool legacy = false)
        {
            byte[] packet = new byte[size];
            packet[0] = 0x08;
            packet[2] = 0x72;
            packet[5] = (byte)(wireless ? 1 : 0);
            packet[6] = 0x07;
            packet[7] = 0x01;
            if (!legacy)
            {
                packet[3] = 0x02;
                packet[1] = ComputeBitMouseChecksum(packet);
            }
            return packet;
        }

        public static byte ComputeBitMouseChecksum(byte[] packet)
        {
            int sum = 0;
            int limit = Math.Min(packet.Length, 64);
            for (int i = 2; i < limit; i++)
            {
                sum += packet[i];
            }
            return (byte)sum;
        }

        public static int? ParseBitMouseResponse(byte[] response, int count)
        {
            // Checksummed 64-byte format
            if (count >= 64
                && response[0] == 0x08
                && response[2] == 0x72
                && response[1] == ComputeBitMouseChecksum(response)
                && response[3] != 0xFF
                && response[6] == 0x07
                && response[7] >= 1
                && response[8] <= 100)
            {
                return response[8];
            }

            // Legacy 10-byte format
            if (count >= 10
                && response[0] == 0x08
                && response[1] == 0x72
                && response[5] == 0x07
                && response[6] == 0x01
                && response[7] <= 100)
            {
                return response[7];
            }

            return null;
        }

        public static int? DecodePulsarModelId(byte[] sent, byte[]? reply)
        {
            if (reply == null || reply.Length < 12)
            {
                return null;
            }
            for (int i = 0; i < 4; i++)
            {
                int expected = reply[6 + i] - (i + 1) * sent[6 + i] - sent[6 + (i + 1) % 4];
                byte actual = (byte)(i < 2 ? reply[10 + i] : 0);
                if ((byte)expected != actual)
                {
                    return null;
                }
            }
            return (reply[10] << 8) | reply[11];
        }
    }
}
