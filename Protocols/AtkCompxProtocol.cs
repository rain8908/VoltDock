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

        private static readonly HashSet<string> HoltekPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "10f0", "10f1", "1178"
        };

        private static readonly HashSet<string> NearLinkPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "108b", "108c", "1156", "1179", "11b5"
        };

        private static readonly HashSet<string> HechiPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1147", "1148", "1196"
        };

        private static readonly HashSet<string> DuckbillPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1282", "1283"
        };

        private static readonly HashSet<string> PulsarFusion2Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "5402", "5403", "5404", "3401", "3409", "3410"
        };

        private static readonly HashSet<string> VgnCompXPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1005", "1a05", "101d", "1a1a", "1032", "102d", "1034", "1a2f", "1035", "1a30", "1036", "1a31", "1038", "1a32", "1039", "1a33"
        };

        public string Id => "atk-compx";
        public string DisplayName => "ATK / VXE / VGN / Pulsar / CompX 鼠标";
        public string Category => "无线鼠标";
        public string CoverageSummary => "ATK ZERO/F1/X1/A9/星闪/Holtek、VXE R1/MAD R、VGN F1/MasterGT、Pulsar X2H/Fusion2、红龙/XM2we 及通用 CompX";

        public static bool IsCandidateInterface(HidInterfaceInfo iface)
        {
            if (iface.Matches("3554", "fa0a") || iface.Matches("3554", "fc0a"))
            {
                return false; // Handled by Lofree / specialized entries
            }
            if (iface.MatchesVid("373b") || iface.MatchesVid("3554") || iface.MatchesVid("3710")
                || iface.MatchesVid("25a7") || iface.MatchesVid("260d") || iface.MatchesVid("379a"))
            {
                return true;
            }
            if (iface.MatchesVid("391d") && VgnCompXPids.Contains(iface.Pid))
            {
                return true;
            }
            return iface.Matches("046a", "0330") || iface.Matches("33e4", "3854") || iface.Matches("3367", "1961");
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

                DiagnosticsLog.Add($"ATK/CompX [{vidPid}] ('{HidNative.ReadProductName(iface.Path) ?? ""}'): {caps.UsagePage:X4}:{caps.Usage:X4} in={caps.InputLength} out={caps.OutputLength} feat={caps.FeatureLength}");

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

                // Branch 1B: ATK Holtek receivers (373B:10F0/10F1/1178 on 0xFF10:0x0001)
                if (iface.MatchesVid("373b") && HoltekPids.Contains(iface.Pid) && caps.UsagePage == 0xFF10 && caps.Usage == 0x0001 && caps.FeatureLength >= 9 && caps.InputLength >= 9)
                {
                    byte[] hReq = ProtocolHelpers.BuildPaddedPacket(caps.FeatureLength, 0x00, 0x82);
                    var holtek = ProtocolHelpers.ExchangeFeatureToInput(handle, hReq, caps.InputLength, ParseHoltekReply, timeoutMs: 700);
                    if (holtek.HasValue && holtek.Value.Level > 0)
                    {
                        context.Claim(iface.Path);
                        handledContainers.Add("atk-holtek:" + key);
                        string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "ATK 8K Holtek 鼠标");
                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"atk-holtek:{key}", name: name, brand: "ATK", protocolName: "ATK Holtek HID",
                            kind: DeviceKind.Mouse, percent: holtek.Value.Level, isCharging: holtek.Value.Charging,
                            isEstimated: false, statusText: holtek.Value.Charging ? "充电中" : "已读取", linkText: "2.4 GHz"));
                    }
                    continue;
                }

                // Branch 1C: ATK NearLink (373B:108B/108C/1156/1179/11B5 on 0xFFB2:0x0001)
                if (iface.MatchesVid("373b") && NearLinkPids.Contains(iface.Pid) && caps.UsagePage == 0xFFB2 && caps.Usage == 0x0001 && caps.InputLength >= 10 && caps.OutputLength >= 4)
                {
                    byte firstRid = iface.Pid.Equals("108c", StringComparison.OrdinalIgnoreCase) ? (byte)0x05 : (byte)0x04;
                    byte secondRid = firstRid == 0x05 ? (byte)0x04 : (byte)0x05;
                    var nl = TryQueryNearLink(handle, caps, firstRid) ?? TryQueryNearLink(handle, caps, secondRid);
                    if (nl.HasValue && nl.Value.Level > 0)
                    {
                        context.Claim(iface.Path);
                        handledContainers.Add("atk-nearlink:" + key);
                        string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "ATK 星闪 NearLink 鼠标");
                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"atk-nearlink:{key}", name: name, brand: "ATK", protocolName: "ATK NearLink HID",
                            kind: DeviceKind.Mouse, percent: nl.Value.Level, isCharging: nl.Value.Charging,
                            isEstimated: false, statusText: nl.Value.Charging ? "充电中" : "已读取", linkText: "星闪 NearLink"));
                    }
                    continue;
                }

                // Branch 1D: ATK A9 PRO MAX (Hechi 373B:1147/1148/1196 on 0xFFA0:0x0002)
                if (iface.MatchesVid("373b") && HechiPids.Contains(iface.Pid) && caps.UsagePage == 0xFFA0 && caps.Usage == 0x0002 && caps.InputLength >= 19 && caps.OutputLength >= 2)
                {
                    var hechi = TryQueryHechi(handle, caps);
                    if (hechi.HasValue && hechi.Value.Level > 0)
                    {
                        context.Claim(iface.Path);
                        string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "ATK A9 PRO MAX");
                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"atk-hechi:{key}", name: name, brand: "ATK", protocolName: "ATK Hechi HID",
                            kind: DeviceKind.Mouse, percent: hechi.Value.Level, isCharging: hechi.Value.Charging,
                            isEstimated: false, statusText: hechi.Value.Charging ? "充电中" : "已读取",
                            linkText: iface.Pid.Equals("1147", StringComparison.OrdinalIgnoreCase) ? "USB 有线" : "2.4 GHz"));
                    }
                    continue;
                }

                // Branch 1E: ATK Duckbill ELITE (Waizowl 373B:1282/1283 on 0xFF02:0x0002 Feature 0x02)
                if (iface.MatchesVid("373b") && DuckbillPids.Contains(iface.Pid) && caps.UsagePage == 0xFF02 && caps.Usage == 0x0002 && caps.FeatureLength >= 7)
                {
                    byte[] dReq = ProtocolHelpers.BuildPaddedPacket(caps.FeatureLength, 0x02, 0x0E, 0x81, 0x01);
                    var duck = ProtocolHelpers.ExchangeFeature(handle, dReq, 0x02, caps.FeatureLength, ParseDuckbillReply, waitMs: 25, attempts: 5);
                    if (duck.HasValue && duck.Value.Level > 0)
                    {
                        context.Claim(iface.Path);
                        string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "ATK Duckbill ELITE");
                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"atk-duckbill:{key}", name: name, brand: "ATK", protocolName: "ATK Waizowl HID",
                            kind: DeviceKind.Mouse, percent: duck.Value.Level, isCharging: duck.Value.Charging,
                            isEstimated: false, statusText: duck.Value.Charging ? "充电中" : "已读取",
                            linkText: iface.Pid.Equals("1282", StringComparison.OrdinalIgnoreCase) ? "USB 有线" : "2.4 GHz"));
                    }
                    continue;
                }

                // Branch 1F: Pulsar Fusion2 (3710:5402/5403/5404/3401/3409/3410 on MI_03 Feature 0)
                if (iface.MatchesVid("3710") && PulsarFusion2Pids.Contains(iface.Pid) && iface.Path.Contains("mi_03", StringComparison.OrdinalIgnoreCase) && caps.FeatureLength >= 65)
                {
                    var f2 = TryQueryPulsarFusion2(handle, caps.FeatureLength);
                    if (f2.HasValue && f2.Value.Level > 0)
                    {
                        context.Claim(iface.Path);
                        bool isCable = iface.Pid.StartsWith("34", StringComparison.OrdinalIgnoreCase);
                        string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "Pulsar Fusion2 无线鼠标");
                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"pulsar-fusion2:{key}", name: name, brand: "Pulsar", protocolName: "Pulsar Fusion2 HID",
                            kind: DeviceKind.Mouse, percent: f2.Value.Level, isCharging: f2.Value.Charging,
                            isEstimated: false, statusText: f2.Value.Charging ? "充电中" : "已读取",
                            linkText: isCable ? "USB 有线" : "2.4 GHz"));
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

        private static (int Level, bool Charging)? TryQueryNearLink(SafeFileHandle handle, HidCapsInfo caps, byte rid)
        {
            byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(64, caps.OutputLength), rid, 0x01, 0x00, 0x1A);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (!DiagnosticsLog.WriteWithLog(handle, req, $"ATK NearLink rid={rid}")) return null;
            return ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 500, ParseNearLinkReply);
        }

        private static (int Level, bool Charging)? TryQueryHechi(SafeFileHandle handle, HidCapsInfo caps)
        {
            byte[] wakeReq = ProtocolHelpers.BuildPaddedPacket(Math.Max(64, caps.OutputLength), 0x0B, 0x14);
            ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
            if (DiagnosticsLog.WriteWithLog(handle, wakeReq, "ATK Hechi awake"))
            {
                bool? awake = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 400,
                    (b, c) => (c >= 5 && b[0] == 0x0B && b[1] == 0x14) ? (bool?)(b[4] != 0) : null);
                if (awake == false) return null;
            }
            byte[] battReq = ProtocolHelpers.BuildPaddedPacket(Math.Max(64, caps.OutputLength), 0x0B, 0x13);
            if (!DiagnosticsLog.WriteWithLog(handle, battReq, "ATK Hechi battery")) return null;
            return ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 500, ParseHechiReply);
        }

        private static (int Level, bool Charging)? TryQueryPulsarFusion2(SafeFileHandle handle, int featureLength)
        {
            byte[] lvlReq = BuildPulsarFusion2Request(0x81, featureLength);
            int? level = ProtocolHelpers.ExchangeFeature(handle, lvlReq, 0x00, featureLength, raw => ParsePulsarFusion2Reply(raw, 0x81), waitMs: 25, attempts: 12);
            if (!level.HasValue || level.Value <= 0) return null;

            byte[] chgReq = BuildPulsarFusion2Request(0x83, featureLength);
            int? chg = ProtocolHelpers.ExchangeFeature(handle, chgReq, 0x00, featureLength, raw => ParsePulsarFusion2Reply(raw, 0x83), waitMs: 25, attempts: 8);
            return (level.Value, chg == 1);
        }

        public static (int Level, bool Charging)? ParseHoltekReply(byte[] frame, int count)
        {
            if (frame == null || count < 9) return null;
            int off = (count >= 10 && frame[0] == 0x00 && frame[1] == 0x82) ? 1 : 0;
            if (count < off + 9 || frame[off] != 0x82) return null;
            if (count >= off + 10 && frame[off + 9] == 0x00) return (0, false);
            int level = frame[off + 8] & 0x7F;
            if (level < 1 || level > 100) return null;
            return (level, frame[off + 8] >= 0x80);
        }

        public static (int Level, bool Charging)? ParseNearLinkReply(byte[] frame, int count)
        {
            if (frame == null || count < 10 || frame[1] != 0x01 || frame[2] != 0x00) return null;
            if (frame[8] == 0) return (0, false);
            return (Math.Min(100, (int)frame[8]), frame[9] > 0);
        }

        public static (int Level, bool Charging)? ParseHechiReply(byte[] frame, int count)
        {
            if (frame == null || count < 19 || frame[0] != 0x0B || frame[1] != 0x13 || frame[18] < 1) return null;
            return (Math.Min(100, (int)frame[18]), frame[17] == 0x01);
        }

        public static (int Level, bool Charging)? ParseDuckbillReply(byte[] frame)
        {
            if (frame == null || frame.Length < 7 || frame[0] != 0x02 || frame[3] != 0x01) return null;
            if (frame[6] == 0x02) return (0, false);
            if (frame[5] < 1 || frame[5] > 100) return null;
            return (frame[5], frame[6] == 0x01);
        }

        public static byte[] BuildPulsarFusion2Request(byte register, int length = 65)
        {
            byte[] req = new byte[Math.Max(65, length)];
            req[2] = 0x08;
            req[3] = register;
            req[4] = 0x01;
            int sum = 0;
            for (int i = 1; i < 63; i++) sum += req[i];
            req[63] = (byte)(sum & 0xFF);
            req[64] = (byte)((sum >> 8) & 0xFF);
            return req;
        }

        public static int? ParsePulsarFusion2Reply(byte[] frame, byte register)
        {
            if (frame == null || frame.Length < 8 || frame[2] != 0x08 || frame[3] != register) return null;
            if (frame[1] == 0x05) return 0; // offline
            if (frame[1] != 0x01) return null;
            if (register == 0x81)
            {
                if (frame[7] == 0xFF) return 0;
                return frame[7] >= 1 && frame[7] <= 100 ? frame[7] : null;
            }
            return frame[7];
        }
    }
}
