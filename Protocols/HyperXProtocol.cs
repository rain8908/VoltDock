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
    public sealed class HyperXProtocol : IBatteryProtocol
    {
        private sealed class DualChannel : IDisposable
        {
            internal readonly SafeFileHandle Handle;
            internal readonly int InputLen;
            internal readonly int OutputLen;
            internal readonly bool Preferred;

            internal DualChannel(SafeFileHandle handle, int inputLen, int outputLen, bool preferred)
            {
                Handle = handle;
                InputLen = inputLen;
                OutputLen = outputLen;
                Preferred = preferred;
            }

            public void Dispose() => Handle.Dispose();
        }

        private static readonly HashSet<string> Cloud3SPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "02cc", "06be" };
        private static readonly HashSet<string> Cloud2OldPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "0696", "018b" };
        private static readonly HashSet<string> CloudStinger2Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "0d93" };
        private static readonly HashSet<string> Cloud2CorePids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "0995", "0795", "069f" };
        private static readonly HashSet<string> Cloud3Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "05b7", "0c9d", "0fcc" };
        private static readonly HashSet<string> StatusProtocolPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "08be", "0ab5", "0f98", "0d97" };
        private static readonly HashSet<string> CloudFlightPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "16c4", "1723", "1749", "0e90" };
        private static readonly HashSet<string> CloudFlightSPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "16ea", "16eb", "1718", "0b92" };

        private static readonly (int Mv, int Pct)[] CloudFlightCurve =
        {
            (3975, 100), (3900, 80), (3800, 50), (3700, 25), (3648, 8), (0, 0)
        };

        public string Id => "hyperx";
        public string DisplayName => "HyperX 极度未知外设";
        public string Category => "耳机 / 鼠标";
        public string CoverageSummary => "Cloud Alpha / Alpha 2 / Flight / Flight S / II / III / III S / Stinger 2、Pulsefire Haste 2";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("03f0") || i.MatchesVid("0951")).ToArray();
            DiagnosticsLog.Add($"HyperX: VID 03F0/0951 HID interfaces={interfaces.Length}");

            ScanCloud3S(context, interfaces, output);

            foreach (HidInterfaceInfo iface in interfaces)
            {
                if (Cloud3SPids.Contains(iface.Pid) || context.IsClaimed(iface.Path)) continue;

                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                BatteryReading? reading = null;
                if (iface.Matches("03f0", "098d"))
                {
                    reading = ReadCloudAlphaWireless(iface, handle, caps);
                }
                else if ((iface.MatchesVid("0951") || iface.Matches("03f0", "0e90")) && CloudFlightPids.Contains(iface.Pid))
                {
                    reading = ReadCloudFlight(iface, handle, caps);
                }
                else if (iface.MatchesVid("0951") && CloudFlightSPids.Contains(iface.Pid))
                {
                    reading = ReadCloudFlightS(iface, handle, caps);
                }
                else if (iface.MatchesVid("03f0") && (Cloud2OldPids.Contains(iface.Pid) || CloudStinger2Pids.Contains(iface.Pid) || Cloud2CorePids.Contains(iface.Pid) || Cloud3Pids.Contains(iface.Pid)))
                {
                    reading = ReadCloudFamily(iface, handle, caps);
                }
                else if (iface.MatchesVid("03f0") && StatusProtocolPids.Contains(iface.Pid))
                {
                    reading = ReadAlphaOrHaste(iface, handle, caps);
                }

                if (reading != null)
                {
                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, reading);
                }
            }
        }

        private static void ScanCloud3S(ScanContext context, HidInterfaceInfo[] interfaces, List<BatteryReading> output)
        {
            var groups = interfaces
                .Where(i => Cloud3SPids.Contains(i.Pid))
                .GroupBy(i => PnpNative.ContainerId(i.DevNode) ?? $"03f0:{i.Pid}")
                .ToArray();

            foreach (var group in groups)
            {
                var channels = new List<DualChannel>();
                try
                {
                    foreach (HidInterfaceInfo iface in group)
                    {
                        SafeFileHandle h = HidNative.Open(iface.Path, overlapped: true);
                        if (h.IsInvalid || !HidNative.TryGetCaps(h, out HidCapsInfo caps))
                        {
                            h.Dispose();
                            continue;
                        }

                        bool pref = caps.UsagePage == 0x01C0 && caps.Usage == 1;
                        int inLen = (caps.InputLength >= 7 && (pref || HidNative.HasReportId(h, 0, 12))) ? caps.InputLength : 0;
                        int outLen = (caps.OutputLength >= 6 && (pref || HidNative.HasReportId(h, 1, 12))) ? caps.OutputLength : 0;
                        if (inLen == 0 && outLen == 0)
                        {
                            h.Dispose();
                            continue;
                        }
                        channels.Add(new DualChannel(h, inLen, outLen, pref));
                    }

                    foreach (DualChannel writer in channels.Where(c => c.OutputLen > 0).OrderByDescending(c => c.Preferred))
                    {
                        int? level = QueryCloud3S(channels, writer);
                        if (!level.HasValue) continue;

                        foreach (HidInterfaceInfo iface in group) context.Claim(iface.Path);
                        output.Add(new BatteryReading(
                            id: $"hyperx:cloud3s:{group.Key}",
                            name: "Cloud III S Wireless",
                            brand: "HyperX",
                            protocolName: "HyperX Cloud III S",
                            kind: DeviceKind.Headset,
                            percent: level.Value,
                            isCharging: false,
                            isEstimated: false,
                            statusText: "已读取",
                            linkText: "2.4 GHz"));
                        break;
                    }
                }
                finally
                {
                    foreach (DualChannel ch in channels) ch.Dispose();
                }
            }
        }

        private static int? QueryCloud3S(List<DualChannel> channels, DualChannel writer)
        {
            var readers = channels.Where(c => c.InputLen > 0).OrderBy(c => c == writer ? 0 : 1).ToArray();
            if (readers.Length == 0) return null;

            byte[] req = BuildCloud3SRequest(writer.OutputLen);
            if (!DiagnosticsLog.WriteWithLog(writer.Handle, req, "HyperX Cloud III S"))
            {
                return null;
            }

            foreach (DualChannel reader in readers)
            {
                int timeout = (reader == writer || readers.Length == 1) ? 750 : 200;
                var sw = Stopwatch.StartNew();
                byte[] buf = new byte[reader.InputLen];
                while (sw.ElapsedMilliseconds < timeout)
                {
                    int read = HidNative.Transfer(reader.Handle, buf, write: false, Math.Max(1, timeout - (int)sw.ElapsedMilliseconds));
                    if (read <= 0) break;
                    int? level = ParseCloud3SResponse(buf, read);
                    if (level.HasValue) return level;
                }
            }
            return null;
        }

        private static BatteryReading? ReadCloudFamily(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            bool isOld = Cloud2OldPids.Contains(iface.Pid) || CloudStinger2Pids.Contains(iface.Pid);
            bool isStinger2 = CloudStinger2Pids.Contains(iface.Pid);
            bool isCore = Cloud2CorePids.Contains(iface.Pid);

            if (isOld)
            {
                int minOut = isStinger2 ? 20 : 52;
                if (caps.UsagePage != 0xFF90 || caps.Usage != 0x0303 || caps.InputLength < 8 || caps.OutputLength < minOut)
                    return null;
            }
            else if (isCore)
            {
                if (caps.InputLength < 5 || caps.OutputLength < 52 || caps.UsagePage < 0xFF00)
                    return null;
            }
            else
            {
                if (caps.InputLength < 5 || caps.OutputLength < 52 || caps.UsagePage != 0xFF13 || caps.Usage != 1)
                    return null;
            }

            byte[] req = isOld
                ? ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x06, 0xFF, 0xBB, 0x02)
                : ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x66, 0x89);

            int? level = ProtocolHelpers.ExchangeHid(handle, req, caps.InputLength, "HyperX Cloud", (d, c) => ParseCloudResponse(d, c, isOld), out _);
            if (!level.HasValue && !isOld && !isCore && caps.FeatureLength == 62)
            {
                byte[] featReq = ProtocolHelpers.BuildPaddedPacket(caps.FeatureLength, 0x66, 0x89);
                if (HidNative.HidD_SetFeature(handle, featReq, featReq.Length))
                {
                    level = ProtocolHelpers.ReceiveHid(handle, caps.InputLength, 450, "HyperX Cloud III feature", (d, c) => ParseCloudResponse(d, c, old: false), out _);
                }
            }

            if (!level.HasValue) return null;

            string model = isStinger2 ? "Cloud Stinger 2 Wireless" : (isOld ? "Cloud II Wireless" : (isCore ? "Cloud II Core Wireless" : "Cloud III Wireless"));
            return new BatteryReading(
                id: $"hyperx:{model}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: model,
                brand: "HyperX",
                protocolName: "HyperX HID",
                kind: DeviceKind.Headset,
                percent: level.Value,
                isCharging: false,
                isEstimated: false,
                statusText: "已读取",
                linkText: "2.4 GHz");
        }

        private static BatteryReading? ReadAlphaOrHaste(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            bool isAlpha = iface.Pid.Equals("08be", StringComparison.OrdinalIgnoreCase);
            if (caps.InputLength < 8 || caps.OutputLength < 64) return null;

            if (isAlpha)
            {
                if (caps.UsagePage != 0xFF13 || caps.Usage != 0xFF00) return null;
            }
            else
            {
                if (caps.UsagePage < 0xFF00 || !iface.Path.Contains("&mi_02", StringComparison.OrdinalIgnoreCase)) return null;
            }

            if (!isAlpha)
            {
                int? linkStatus = ProtocolHelpers.ExchangeHid(
                    handle,
                    ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x52, 0x01),
                    caps.InputLength,
                    "HyperX Haste link",
                    (d, c) => (c >= 3 && d[0] == 0x53 && d[1] == 0x01 && d[2] <= 1) ? d[2] : null,
                    out _);
                if (linkStatus == 0) return null;
            }

            int? level = ProtocolHelpers.ExchangeHid(
                handle,
                ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, 0x50, 0x02),
                caps.InputLength,
                "HyperX status battery",
                (d, c) => (c >= 7 && d[0] == 0x51 && d[1] == 0x02 && d[2] <= 100 && (isAlpha || d[3] <= 2)) ? d[2] : null,
                out byte[]? reply);

            if (!level.HasValue || reply == null) return null;

            bool charging = isAlpha ? (reply[6] & 0x80) != 0 : reply[3] == 1;
            string model = isAlpha
                ? "Cloud Alpha 2 Wireless"
                : (iface.Pid.Equals("0ab5", StringComparison.OrdinalIgnoreCase) ? "Pulsefire Haste 2 Core Wireless" : "Pulsefire Haste 2 Wireless");

            return new BatteryReading(
                id: $"hyperx:{iface.Pid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: model,
                brand: "HyperX",
                protocolName: "HyperX Status",
                kind: isAlpha ? DeviceKind.Headset : DeviceKind.Mouse,
                percent: level.Value,
                isCharging: charging,
                isEstimated: false,
                statusText: charging ? "充电中" : "已读取",
                linkText: "2.4 GHz");
        }

        public static byte[] BuildCloud3SRequest(int size)
        {
            byte[] req = new byte[size];
            req[0] = 12;
            req[1] = 2;
            req[2] = 3;
            req[3] = 1;
            req[5] = 6;
            return req;
        }

        public static int? ParseCloud3SResponse(byte[] response, int count)
        {
            if (count < 7 || response[0] != 12 || response[5] != 6 || response[6] > 100)
            {
                return null;
            }
            return response[6];
        }

        public static int? ParseCloudResponse(byte[] report, int count, bool old)
        {
            if (old)
            {
                if (count < 8 || report[0] != 0x06 || report[1] != 0xFF || report[2] != 0xBB || report[3] != 0x02 || report[7] > 100)
                {
                    return null;
                }
                return report[7];
            }

            if (count < 5 || report[0] != 0x66 || (report[1] != 0x89 && report[1] != 0x0D) || (report[2] == 0 && report[3] == 0) || report[4] > 100)
            {
                return null;
            }
            return report[4];
        }

        private static BatteryReading? ReadCloudAlphaWireless(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            if (caps.UsagePage < 0xFF00 || caps.InputLength < 4 || caps.OutputLength < 3) return null;

            // 1. Offline check (0x03 -> 0x01 means off)
            int? offFlag = ProtocolHelpers.ExchangeHid(handle, ProtocolHelpers.BuildPaddedPacket(Math.Max(31, caps.OutputLength), 0x21, 0xBB, 0x03),
                caps.InputLength, "HyperX Alpha state", (d, c) => ParseCloudAlphaReply(d, c, 0x03), out _);
            if (offFlag == 1) return null;

            // 2. Charging check (0x0C -> 0x01 means charging)
            int? chgFlag = ProtocolHelpers.ExchangeHid(handle, ProtocolHelpers.BuildPaddedPacket(Math.Max(31, caps.OutputLength), 0x21, 0xBB, 0x0C),
                caps.InputLength, "HyperX Alpha charge", (d, c) => ParseCloudAlphaReply(d, c, 0x0C), out _);
            bool charging = chgFlag == 1;

            // 3. Battery percent (0x0B -> byte[3])
            int? level = ProtocolHelpers.ExchangeHid(handle, ProtocolHelpers.BuildPaddedPacket(Math.Max(31, caps.OutputLength), 0x21, 0xBB, 0x0B),
                caps.InputLength, "HyperX Alpha battery", (d, c) => ParseCloudAlphaReply(d, c, 0x0B), out _);
            if (!level.HasValue || level.Value <= 0 || level.Value > 100) return null;

            return new BatteryReading(
                id: $"hyperx:alpha:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: "Cloud Alpha Wireless",
                brand: "HyperX",
                protocolName: "HyperX Alpha HID",
                kind: DeviceKind.Headset,
                percent: level.Value,
                isCharging: charging,
                isEstimated: false,
                statusText: charging ? "充电中" : "已读取",
                linkText: "2.4 GHz");
        }

        private static BatteryReading? ReadCloudFlight(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            if (caps.UsagePage < 0xFF00 || caps.InputLength < 15 || caps.OutputLength < 20) return null;
            byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(20, caps.OutputLength), 0x21, 0xFF, 0x05);
            int? level = ProtocolHelpers.ExchangeHid(handle, req, caps.InputLength, "HyperX Cloud Flight",
                (d, c) => ParseCloudFlightReply(d, c, out _), out byte[]? reply);
            if (!level.HasValue || reply == null) return null;

            ParseCloudFlightReply(reply, reply.Length, out bool charging);
            return new BatteryReading(
                id: $"hyperx:flight:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: "Cloud Flight Wireless",
                brand: "HyperX",
                protocolName: "HyperX Flight HID",
                kind: DeviceKind.Headset,
                percent: level.Value,
                isCharging: charging,
                isEstimated: true,
                statusText: charging ? "充电中" : "电压估算",
                linkText: "2.4 GHz");
        }

        private static BatteryReading? ReadCloudFlightS(HidInterfaceInfo iface, SafeFileHandle handle, HidCapsInfo caps)
        {
            if (caps.UsagePage != 0xFF13 || caps.Usage != 0x0001 || caps.OutputLength < 16 || caps.InputLength < 8) return null;
            byte[] req = ProtocolHelpers.BuildPaddedPacket(Math.Max(62, caps.OutputLength),
                0x06, 0x00, 0x02, 0x00, 0x9A, 0x00, 0x00, 0x68, 0x4A, 0x8E, 0x0A, 0x00, 0x00, 0x00, 0xBB, 0x02);
            int? level = ProtocolHelpers.ExchangeHid(handle, req, caps.InputLength, "HyperX Flight S", ParseCloudFlightSReply, out _);
            if (!level.HasValue) return null;

            string model = iface.Pid.Equals("1718", StringComparison.OrdinalIgnoreCase) ? "Cloud II Wireless (Kingston)" : "Cloud Flight S";
            return new BatteryReading(
                id: $"hyperx:flights:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                name: model,
                brand: "HyperX",
                protocolName: "HyperX Classic HID",
                kind: DeviceKind.Headset,
                percent: level.Value,
                isCharging: false,
                isEstimated: false,
                statusText: "已读取",
                linkText: "2.4 GHz");
        }

        public static int? ParseCloudAlphaReply(byte[] frame, int count, byte command)
        {
            if (frame == null || count < 4 || frame[0] != 0x21 || frame[1] != 0xBB || frame[2] != command) return null;
            return frame[3];
        }

        public static int? ParseCloudFlightReply(byte[] frame, int count, out bool charging)
        {
            charging = false;
            if (frame == null || (count != 15 && count != 20)) return null;
            int mv = (frame[3] << 8) | frame[4];
            if (mv <= 0) return null;
            charging = mv > 0x100B;
            return ProtocolHelpers.InterpolateVoltage(mv, CloudFlightCurve);
        }

        public static int? ParseCloudFlightSReply(byte[] frame, int count)
        {
            if (frame == null || count < 8 || frame[0] == 0x0A || frame[2] != 0xBB || frame[3] != 0x02) return null;
            return frame[7] >= 1 && frame[7] <= 100 ? frame[7] : null;
        }
    }
}
