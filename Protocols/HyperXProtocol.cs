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
        private static readonly HashSet<string> Cloud2CorePids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "0995", "0795" };
        private static readonly HashSet<string> Cloud3Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "05b7", "0c9d" };
        private static readonly HashSet<string> StatusProtocolPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "08be", "0ab5", "0f98", "0d97" };

        public string Id => "hyperx";
        public string DisplayName => "HyperX 极度未知外设";
        public string Category => "耳机 / 鼠标";
        public string CoverageSummary => "Cloud II / II Core / III / III S / Alpha 2 Wireless、Pulsefire Haste 2 系列";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("03f0")).ToArray();
            DiagnosticsLog.Add($"HyperX: VID 03F0 HID interfaces={interfaces.Length}");

            ScanCloud3S(context, interfaces, output);

            foreach (HidInterfaceInfo iface in interfaces)
            {
                if (Cloud3SPids.Contains(iface.Pid)) continue;

                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                BatteryReading? reading = null;
                if (Cloud2OldPids.Contains(iface.Pid) || Cloud2CorePids.Contains(iface.Pid) || Cloud3Pids.Contains(iface.Pid))
                {
                    reading = ReadCloudFamily(iface, handle, caps);
                }
                else if (StatusProtocolPids.Contains(iface.Pid))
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
            bool isOld = Cloud2OldPids.Contains(iface.Pid);
            bool isCore = Cloud2CorePids.Contains(iface.Pid);

            if (isOld)
            {
                if (caps.UsagePage != 0xFF90 || caps.Usage != 0x0303 || caps.InputLength < 8 || caps.OutputLength < 52)
                    return null;
            }
            else if (isCore)
            {
                if (caps.InputLength < 5 || caps.OutputLength < 62 || caps.UsagePage < 0xFF00 || !iface.Path.Contains("&mi_03", StringComparison.OrdinalIgnoreCase))
                    return null;
            }
            else
            {
                if (caps.InputLength < 5 || caps.OutputLength < 62 || caps.UsagePage != 0xFF13 || caps.Usage != 1)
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

            string model = isOld ? "Cloud II Wireless" : (isCore ? "Cloud II Core Wireless" : "Cloud III Wireless");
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
    }
}
