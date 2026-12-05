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
    /// Shared Feature-0x83 wireless mouse protocol (65-byte Feature Report 0):
    /// - WLmouse 万灵 (VID 36A7: Beast X / Beast X Max / Mini)
    /// - LAMZU 兰族 (VID 373E / 37B0: Maya / Maya X / Atlantis / Thorn / Paro / Inca / Tachi)
    /// - Attack Shark 攻击鲨 R5 Ultra (373E:0047)
    /// - Glorious (VID 258A: Model O / O- / D / D- Wireless)
    /// - MCHOSE 迈从 A5 Pro / Pro Max 1K/4K legacy dongles (VID 2023)
    /// </summary>
    public sealed class SinowealthMouseProtocol : IBatteryProtocol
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

        private static readonly HashSet<string> GloriousWiredPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "2011", "2012", "2013", "2014" };
        private static readonly HashSet<string> GloriousWirelessPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "2022", "2023", "2024", "2025" };

        public string Id => "sinowealth-mouse";
        public string DisplayName => "万灵 / LAMZU / Glorious 鼠标";
        public string Category => "无线鼠标";
        public string CoverageSummary => "万灵 WLmouse Beast X、LAMZU Maya / Atlantis / Thorn、攻击鲨 R5 Ultra、Glorious Model O/D、迈从 A5";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var groups = context.HidInterfaces
                .Where(IsCandidateVendor)
                .GroupBy(ProtocolHelpers.DeviceUniqueKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            DiagnosticsLog.Add($"Sinowealth/WLmouse/LAMZU: candidate groups={groups.Length}");

            foreach (var group in groups)
            {
                HidInterfaceInfo first = group.First();
                string vid = first.Vid.ToLowerInvariant();
                string pid = first.Pid.ToLowerInvariant();
                string vidPid = $"{vid}:{pid}";

                bool isGlorious = vid == "258a" && (GloriousWiredPids.Contains(pid) || GloriousWirelessPids.Contains(pid));
                bool isFfffOnly = vid == "36a7" || vidPid == "373e:0047";
                bool isLayoutVendor = vid == "373e" || vid == "37b0" || vid == "2023";

                if (!isGlorious && !isFfffOnly && !isLayoutVendor)
                {
                    continue;
                }

                var inspected = new List<(HidInterfaceInfo Iface, HidCapsInfo Caps)>();
                foreach (HidInterfaceInfo iface in group)
                {
                    using SafeFileHandle probe = HidNative.Open(iface.Path, overlapped: false, metadataOnly: true);
                    if (!probe.IsInvalid && HidNative.TryGetCaps(probe, out HidCapsInfo caps))
                    {
                        inspected.Add((iface, caps));
                    }
                }

                if (!isGlorious && !isFfffOnly)
                {
                    bool hasLayout = inspected.Any(x => x.Caps.UsagePage == 0xFFA0) && inspected.Any(x => x.Caps.UsagePage == 0xFFFF);
                    if (!hasLayout)
                    {
                        continue;
                    }
                }

                var channels = inspected
                    .Where(x => x.Caps.FeatureLength >= 9
                        && (x.Caps.UsagePage == 0xFFFF
                            || (isGlorious && x.Iface.Path.Contains("mi_02", StringComparison.OrdinalIgnoreCase))
                            || (vidPid == "373e:0047" && x.Caps.UsagePage >= 0xFF00)))
                    .OrderByDescending(x => x.Caps.UsagePage == 0xFFFF)
                    .ThenByDescending(x => x.Iface.Path.Contains("mi_02", StringComparison.OrdinalIgnoreCase))
                    .ThenByDescending(x => x.Caps.Usage == 0x0001)
                    .ToArray();

                bool wired = isGlorious && GloriousWiredPids.Contains(pid);
                foreach (var ch in channels)
                {
                    using SafeFileHandle handle = HidNative.Open(ch.Iface.Path, overlapped: false);
                    if (handle.IsInvalid)
                    {
                        continue;
                    }

                    byte[] req = BuildRequest(ch.Caps.FeatureLength);
                    BatteryInfo? info = ProtocolHelpers.ExchangeFeature(
                        handle,
                        req,
                        replyReportId: 0x00,
                        featureLength: ch.Caps.FeatureLength,
                        raw => ParseReply(raw, wired, vid),
                        waitMs: 45,
                        attempts: 5);

                    if (!info.HasValue)
                    {
                        continue;
                    }
                    if (info.Value.IsOffline)
                    {
                        break;
                    }

                    (string brand, string fallbackName) = ResolveBrand(vid, pid);
                    string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(ch.Iface.Path), fallbackName);

                    foreach (HidInterfaceInfo iface in group) context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"sinowealth:{vid}:{group.Key}",
                        name: name,
                        brand: brand,
                        protocolName: "Feature 0x83 HID",
                        kind: DeviceKind.Mouse,
                        percent: info.Value.Percent,
                        isCharging: info.Value.IsCharging,
                        isEstimated: false,
                        statusText: info.Value.IsCharging ? "充电中" : "已读取",
                        linkText: wired ? "USB 有线" : "2.4 GHz"));
                    break;
                }
            }
        }

        private static bool IsCandidateVendor(HidInterfaceInfo iface)
        {
            return iface.MatchesVid("36a7")
                || iface.MatchesVid("373e")
                || iface.MatchesVid("37b0")
                || iface.MatchesVid("258a")
                || iface.MatchesVid("2023");
        }

        private static (string Brand, string Fallback) ResolveBrand(string vid, string pid)
        {
            if (vid == "36a7") return ("万灵 WLmouse", "万灵 WLmouse 无线鼠标");
            if (vid == "373e" && pid == "0047") return ("攻击鲨 Attack Shark", "攻击鲨 R5 Ultra");
            if (vid == "373e" || vid == "37b0") return ("LAMZU", "LAMZU 无线鼠标");
            if (vid == "2023") return ("MCHOSE", "MCHOSE A5 Pro 无线鼠标");
            return ("Glorious", "Glorious Wireless 鼠标");
        }

        public static byte[] BuildRequest(int length = 65)
        {
            byte[] req = new byte[Math.Max(9, length)];
            req[0] = 0x00;
            req[3] = 0x02;
            req[4] = 0x02;
            req[6] = 0x83;
            return req;
        }

        public static BatteryInfo? ParseReply(byte[] raw, bool wired, string vendorIdHex)
        {
            if (raw == null || raw.Length < 9 || raw[6] != 0x83)
            {
                return null;
            }
            if (raw[1] == 0xA4)
            {
                return new BatteryInfo(0, isCharging: false, isOffline: true);
            }

            bool isWl = vendorIdHex.Equals("36a7", StringComparison.OrdinalIgnoreCase);
            bool isMchoseA5 = vendorIdHex.Equals("2023", StringComparison.OrdinalIgnoreCase) && raw[8] >= 1 && raw[8] <= 100;
            if (raw[1] != 0xA1 && !(isWl && raw[1] == 0xA2) && !isMchoseA5)
            {
                return null;
            }

            int level = Math.Clamp((int)raw[8], 1, 100);
            bool charging = raw[7] == 0x01 || (wired && level < 100);
            return new BatteryInfo(level, charging);
        }
    }
}
