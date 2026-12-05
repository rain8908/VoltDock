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
    /// GameSir wireless controllers (VID 3537):
    /// - Nova 2 / Nova 2 Lite / T4N2 (1098 / 100F / 1040, UsagePage 0xFF7A)
    /// - Cyclone 2 (100B / 102A / 1053 / 101D, UsagePage 0xFFF0:0x0040, heartbeat 0x0F 0xF2 0x00 -> state 0x12)
    /// </summary>
    public sealed class GameSirProtocol : IBatteryProtocol
    {
        public readonly struct BatteryInfo
        {
            public readonly int? Percent;
            public readonly bool IsCharging;

            public BatteryInfo(int? percent, bool isCharging)
            {
                Percent = percent;
                IsCharging = isCharging;
            }
        }

        private static readonly HashSet<string> Nova2Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "1098", "100f", "1040"
        };

        private static readonly HashSet<string> Cyclone2Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "100b", "102a", "1053", "101d"
        };

        public string Id => "gamesir";
        public string DisplayName => "GameSir 盖世小鸡手柄";
        public string Category => "手柄";
        public string CoverageSummary => "启明星 2 / Nova 2 Lite (0xFF7A)、飓风 Cyclone 2 (0xFFF0) 无线与有线手柄 (VID 3537)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("3537")).ToArray();
            DiagnosticsLog.Add($"GameSir: VID 3537 HID interfaces={interfaces.Length}");

            ScanNova2(context, interfaces, output);
            ScanCyclone2(context, interfaces, output);
        }

        private static void ScanNova2(ScanContext context, HidInterfaceInfo[] interfaces, List<BatteryReading> output)
        {
            var groups = interfaces
                .Where(i => Nova2Pids.Contains(i.Pid))
                .GroupBy(ProtocolHelpers.DeviceUniqueKey, StringComparer.OrdinalIgnoreCase);

            foreach (var group in groups)
            {
                bool sawCharging = false;
                string? wiredFallbackName = null;
                string? wiredFallbackPid = null;

                var ordered = group
                    .OrderByDescending(i => i.Path.Contains("mi_02", StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                foreach (HidInterfaceInfo iface in ordered)
                {
                    using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                    if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                    {
                        continue;
                    }

                    bool matchChannel = caps.UsagePage == 0xFF7A
                        || (iface.Path.Contains("mi_02", StringComparison.OrdinalIgnoreCase) && caps.OutputLength >= 65);
                    if (!matchChannel || caps.OutputLength < 3 || caps.InputLength < 20)
                    {
                        continue;
                    }

                    byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(65, caps.OutputLength), 0x00, 0x01, 0x01);
                    ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                    if (!DiagnosticsLog.WriteWithLog(handle, req, $"GameSir Nova2 {iface.Pid}"))
                    {
                        continue;
                    }

                    BatteryInfo? info = ProtocolHelpers.ReceiveTyped(
                        handle,
                        caps.InputLength,
                        timeoutMs: 900,
                        ParseNova2Response);
                    if (!info.HasValue)
                    {
                        continue;
                    }

                    string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "盖世小鸡 Nova 2 Lite");
                    bool wired = iface.Pid.Equals("100f", StringComparison.OrdinalIgnoreCase);

                    if (info.Value.Percent.HasValue)
                    {
                        bool charging = sawCharging || info.Value.IsCharging;
                        context.Claim(iface.Path);
                        ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                            id: $"gamesir:nova2:{group.Key}",
                            name: name,
                            brand: "盖世小鸡 GameSir",
                            protocolName: "GameSir HID",
                            kind: DeviceKind.Gamepad,
                            percent: info.Value.Percent.Value,
                            isCharging: charging,
                            isEstimated: false,
                            statusText: charging ? "充电中" : "已读取",
                            linkText: wired ? "USB 有线" : "2.4 GHz"));
                        sawCharging = false;
                        break;
                    }

                    if (info.Value.IsCharging)
                    {
                        sawCharging = true;
                        wiredFallbackName = name;
                        wiredFallbackPid = iface.Pid;
                        context.Claim(iface.Path);
                    }
                }

                if (sawCharging && wiredFallbackPid != null)
                {
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"gamesir:nova2:{group.Key}",
                        name: wiredFallbackName ?? "盖世小鸡 Nova 2 Lite",
                        brand: "盖世小鸡 GameSir",
                        protocolName: "GameSir HID",
                        kind: DeviceKind.Gamepad,
                        percent: null,
                        isCharging: true,
                        isEstimated: false,
                        statusText: "充电中",
                        linkText: wiredFallbackPid.Equals("100f", StringComparison.OrdinalIgnoreCase) ? "USB 有线" : "2.4 GHz"));
                }
            }
        }

        private static void ScanCyclone2(ScanContext context, HidInterfaceInfo[] interfaces, List<BatteryReading> output)
        {
            foreach (HidInterfaceInfo iface in interfaces.Where(i => Cyclone2Pids.Contains(i.Pid)))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.UsagePage != 0xFFF0 || caps.InputLength < 37 || caps.OutputLength < 3)
                {
                    continue;
                }

                byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(64, caps.OutputLength), 0x0F, 0xF2, 0x00);
                ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                if (!DiagnosticsLog.WriteWithLog(handle, req, $"GameSir Cyclone2 {iface.Pid}"))
                {
                    continue;
                }

                BatteryInfo? info = ProtocolHelpers.ReceiveTyped(
                    handle,
                    caps.InputLength,
                    timeoutMs: 700,
                    ParseCyclone2StateReport);
                if (!info.HasValue || !info.Value.Percent.HasValue)
                {
                    continue;
                }

                bool wired = iface.Pid.Equals("1053", StringComparison.OrdinalIgnoreCase)
                    || iface.Pid.Equals("101d", StringComparison.OrdinalIgnoreCase);
                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "盖世小鸡 飓风 Cyclone 2");

                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"gamesir:cyclone2:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: "盖世小鸡 GameSir",
                    protocolName: "GameSir Cyclone",
                    kind: DeviceKind.Gamepad,
                    percent: info.Value.Percent.Value,
                    isCharging: info.Value.IsCharging,
                    isEstimated: false,
                    statusText: info.Value.IsCharging ? "充电中" : "已读取",
                    linkText: wired ? "USB 有线" : "2.4 GHz"));
            }
        }

        public static BatteryInfo? ParseNova2Response(byte[] frame, int count)
        {
            if (frame == null || count < 19)
            {
                return null;
            }

            // Windows ReadFile prepends Report ID 0x00 for unnumbered reports (level at [19]);
            // hidapi-stripped buffers start directly at payload byte 0 (level at [18]).
            int off = (count >= 20 && frame[0] == 0x00) ? 1 : 0;
            if (count < off + 19)
            {
                return null;
            }
            if (frame[off] == 0xF4)
            {
                return null;
            }

            byte val = frame[off + 18];
            if (val == 0xFF)
            {
                return new BatteryInfo(null, isCharging: true);
            }
            if (val >= 1 && val <= 100)
            {
                return new BatteryInfo(val, isCharging: false);
            }
            return null;
        }

        public static BatteryInfo? ParseCyclone2StateReport(byte[] frame, int count)
        {
            if (frame == null || count < 37 || frame[0] != 0x12)
            {
                return null;
            }

            byte chargeState = frame[35];
            byte level = frame[36];
            if (level < 1 || level > 100)
            {
                return null;
            }
            return new BatteryInfo(level, isCharging: chargeState == 1);
        }
    }
}
