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
    /// Beken / Xenta 2.4G passive-broadcast mice (VID 1D57: FA60, FA61, FA55, FA65, 2015).
    /// Covers Attack Shark (X3 Max / X6 / X11 / R1 / V3 Pro / V6), Delux M900 Pro, Inphic, IO Nova SE.
    /// Completely passive read-only listening (zero writes); falls back to read-only handle when vendor software is open.
    /// </summary>
    public sealed class BekenMouseProtocol : IBatteryProtocol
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

        private static readonly HashSet<string> SupportedPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "fa60", "fa61", "fa55", "fa65", "2015"
        };

        private static readonly HashSet<byte> FuryQuarterTiers = new HashSet<byte>
        {
            0x13, 0x33, 0x73, 0xF3, 0x17, 0x37, 0x77, 0xF7
        };

        public string Id => "beken-mouse";
        public string DisplayName => "攻击鲨 / 多彩 / 英菲克 (博通 2.4G)";
        public string Category => "无线鼠标";
        public string CoverageSummary => "攻击鲨 X3 Max/X6/X11/R1/V3 Pro/V6、多彩 M900 Pro、英菲克等博通纯被动广播鼠标 (VID 1D57)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var groups = context.HidInterfaces
                .Where(i => i.MatchesVid("1d57") && SupportedPids.Contains(i.Pid))
                .GroupBy(ProtocolHelpers.DeviceUniqueKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            DiagnosticsLog.Add($"Beken 1D57: matching device groups={groups.Length}");

            foreach (var group in groups)
            {
                var vendorChannels = new List<(HidInterfaceInfo Iface, HidCapsInfo Caps)>();
                foreach (HidInterfaceInfo iface in group)
                {
                    using SafeFileHandle probe = HidNative.Open(iface.Path, overlapped: false, metadataOnly: true);
                    if (!probe.IsInvalid
                        && HidNative.TryGetCaps(probe, out HidCapsInfo caps)
                        && caps.UsagePage != 0x0001
                        && caps.UsagePage != 0x000C
                        && caps.InputLength >= 5)
                    {
                        vendorChannels.Add((iface, caps));
                    }
                }

                // Status collection UsagePage 0x000A first
                foreach (var ch in vendorChannels.OrderByDescending(x => x.Caps.UsagePage == 0x000A))
                {
                    BatteryInfo? info = ListenPassive(ch.Iface, ch.Caps);
                    if (!info.HasValue)
                    {
                        continue;
                    }

                    bool wired = ch.Iface.Pid.Equals("2015", StringComparison.OrdinalIgnoreCase);
                    string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(ch.Iface.Path), "博通 2.4G 无线鼠标");

                    foreach (HidInterfaceInfo iface in group) context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"beken:{group.Key}",
                        name: name,
                        brand: "Beken 2.4G",
                        protocolName: "Beken Passive HID",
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

        private static BatteryInfo? ListenPassive(HidInterfaceInfo iface, HidCapsInfo caps)
        {
            SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                handle = HidNative.OpenReadOnly(iface.Path, overlapped: true);
            }
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }

            using (handle)
            {
                var frames = new List<BatteryInfo>(4);
                byte[] buf = new byte[caps.InputLength];
                var sw = Stopwatch.StartNew();

                // Broadcasts arrive roughly every ~2 s; listen up to 2.6 s and confirm as soon as 2 matching frames arrive.
                while (sw.ElapsedMilliseconds < 2600)
                {
                    int remaining = Math.Max(1, 2600 - (int)sw.ElapsedMilliseconds);
                    int read = HidNative.Transfer(handle, buf, write: false, Math.Min(remaining, 150));
                    if (read <= 0)
                    {
                        continue;
                    }

                    BatteryInfo? parsed = ParseBroadcastFrame(buf, read, iface.Pid);
                    if (!parsed.HasValue)
                    {
                        continue;
                    }

                    frames.Add(parsed.Value);
                    if (frames.Count >= 2 && PickConfirmed(frames) is BatteryInfo confirmed)
                    {
                        return confirmed;
                    }
                }

                return PickConfirmed(frames);
            }
        }

        public static BatteryInfo? ParseBroadcastFrame(byte[] frame, int count, string productIdHex)
        {
            if (frame == null || count < 5 || frame[0] != 0x03)
            {
                return null;
            }

            // ARDOR Fury V2 (model 0x00) quarter-tier state encoding
            if (frame[1] == 0x00 && frame[2] == 0x40 && FuryQuarterTiers.Contains(frame[3]))
            {
                int tier = (frame[3] >> 4) switch
                {
                    0x1 => 25,
                    0x3 => 50,
                    0x7 => 75,
                    _ => 100
                };
                return new BatteryInfo(tier, isCharging: false);
            }

            if ((frame[2] != 0x40 && frame[2] != 0x41) || frame[4] > 100)
            {
                return null;
            }

            int level = frame[4];
            bool isR1OrStandard = productIdHex.Equals("fa60", StringComparison.OrdinalIgnoreCase)
                || productIdHex.Equals("fa61", StringComparison.OrdinalIgnoreCase);
            if (isR1OrStandard && frame[1] == 0x10 && level <= 10)
            {
                level *= 10;
            }

            if (productIdHex.Equals("fa65", StringComparison.OrdinalIgnoreCase) && frame[3] == 0x02)
            {
                return new BatteryInfo(100, isCharging: false);
            }

            if (level < 1)
            {
                return null;
            }
            return new BatteryInfo(level, isCharging: frame[3] == 0x03);
        }

        public static BatteryInfo? PickConfirmed(IReadOnlyList<BatteryInfo> frames)
        {
            for (int i = 1; i < frames.Count; i++)
            {
                if (frames[i].Percent == frames[i - 1].Percent && frames[i].IsCharging == frames[i - 1].IsCharging)
                {
                    return frames[i];
                }
            }

            if (frames.Count == 0)
            {
                return null;
            }

            BatteryInfo last = frames[^1];
            // A lone 100% frame without charging right after wake-up can be a link-up placeholder.
            if (frames.Count == 1 && last.Percent == 100 && !last.IsCharging)
            {
                return null;
            }
            return last;
        }
    }
}
