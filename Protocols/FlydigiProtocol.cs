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
    /// Flydigi wireless controllers (VID 37D7): Vader 4/5 Pro, Apex 4/5/6.
    /// Sends read-only GET_INFO (5A A5 01 02 03 / 00) on 0xFFA0:0x0001 without taking control from Space Station.
    /// </summary>
    public sealed class FlydigiProtocol : IBatteryProtocol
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

        private static readonly Dictionary<string, string> KnownPids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["2401"] = "飞智黑武士 Vader 4/5 Pro",
            ["2501"] = "飞智八爪鱼 Apex 4/5",
            ["2502"] = "飞智八爪鱼 Apex 6"
        };

        public string Id => "flydigi";
        public string DisplayName => "Flydigi 飞智无线手柄";
        public string Category => "手柄";
        public string CoverageSummary => "黑武士 Vader 4 / 5 Pro、八爪鱼 Apex 4 / 5 / 6 无线手柄 (VID 37D7，只读 GET_INFO)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var candidates = context.HidInterfaces
                .Where(i => i.MatchesVid("37d7") && KnownPids.ContainsKey(i.Pid))
                .ToArray();

            DiagnosticsLog.Add($"Flydigi: matching HID interfaces={candidates.Length}");

            foreach (HidInterfaceInfo iface in candidates)
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.UsagePage != 0xFFA0 || caps.Usage != 0x0001 || caps.InputLength < 12 || caps.OutputLength < 6)
                {
                    continue;
                }

                bool isApex45 = iface.Pid.Equals("2501", StringComparison.OrdinalIgnoreCase);
                bool isApex6 = iface.Pid.Equals("2502", StringComparison.OrdinalIgnoreCase);
                byte rid = isApex45 ? (byte)0x03 : (byte)0x00;

                byte[][] requests =
                {
                    BuildGetInfoRequest(rid, caps.OutputLength, modeByte: 0x03),
                    BuildGetInfoRequest(rid, caps.OutputLength, modeByte: 0x00)
                };

                BatteryInfo? parsed = null;
                foreach (byte[] req in requests)
                {
                    ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                    if (!DiagnosticsLog.WriteWithLog(handle, req, $"Flydigi {iface.Pid}"))
                    {
                        continue;
                    }
                    parsed = ProtocolHelpers.ReceiveTyped(
                        handle,
                        caps.InputLength,
                        timeoutMs: 550,
                        (buf, count) => ParseResponse(buf, count, isApex6));
                    if (parsed.HasValue)
                    {
                        break;
                    }
                }

                if (!parsed.HasValue)
                {
                    continue;
                }

                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), KnownPids[iface.Pid]);
                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"flydigi:{iface.Pid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: "飞智 Flydigi",
                    protocolName: "Flydigi HID",
                    kind: DeviceKind.Gamepad,
                    percent: parsed.Value.Percent,
                    isCharging: parsed.Value.IsCharging,
                    isEstimated: !isApex6,
                    statusText: parsed.Value.IsCharging ? "充电中" : "已读取",
                    linkText: "2.4 GHz / USB"));
            }
        }

        public static byte[] BuildGetInfoRequest(byte reportId, int outputLength, byte modeByte)
        {
            return ProtocolHelpers.BuildPaddedPacket(Math.Max(6, outputLength), reportId, 0x5A, 0xA5, 0x01, 0x02, modeByte);
        }

        public static BatteryInfo? ParseResponse(byte[] frame, int count, bool isApex6)
        {
            if (frame == null || count < 12)
            {
                return null;
            }

            int off = (count >= 13 && frame[1] == 0x5A && frame[2] == 0xA5)
                ? 1
                : (frame[0] == 0x5A && frame[1] == 0xA5 ? 0 : -1);
            if (off < 0 || count < off + 12 || frame[off + 2] != 0x01)
            {
                return null;
            }

            byte raw = frame[off + 11];
            int status = raw >> 4;
            if (status > 2)
            {
                return null;
            }
            if (status == 2)
            {
                return new BatteryInfo(100, isCharging: false);
            }

            int step = isApex6 ? 10 : 20;
            int level = (raw & 0x0F) * step;
            if (level < 1 || level > 100)
            {
                return null;
            }
            return new BatteryInfo(level, isCharging: status == 1);
        }
    }
}
