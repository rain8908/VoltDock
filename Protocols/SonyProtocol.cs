using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    /// <summary>
    /// Sony wireless headsets & PlayStation controllers (VID 054C):
    /// - INZONE H5 (0EBF, HID UsagePage 0xFF04)
    /// - INZONE H9 (0E53, USB Serial COM port 115200 via native Win32 API)
    /// - DualSense (0CE6), DualSense Edge (0DF2), DualShock 4 v1/v2 (05C4, 09CC) over USB & Bluetooth HID
    /// </summary>
    public sealed class SonyProtocol : IBatteryProtocol
    {
        private static int _h5Transaction = Environment.TickCount;

        private static readonly byte[][] InzoneH9Queries =
        {
            new byte[] { 1, 0, 252, 8, 150, 195, 33, 1, 1, 1, 0, 125 },
            new byte[] { 1, 0, 252, 8, 150, 195, 65, 2, 1, 1, 0, 158 },
            new byte[] { 1, 0, 252, 8, 150, 195, 65, 4, 1, 1, 0, 160 }
        };

        private static readonly byte[] InzoneH9Signature = { 4, 255, 11, 0, 150, 195, 20, 4 };

        private static readonly Dictionary<string, (string Name, bool IsDualSense)> ControllerPids = new Dictionary<string, (string, bool)>(StringComparer.OrdinalIgnoreCase)
        {
            ["0ce6"] = ("DualSense", true),
            ["0df2"] = ("DualSense Edge", true),
            ["05c4"] = ("DualShock 4", false),
            ["09cc"] = ("DualShock 4 (v2)", false)
        };

        public string Id => "sony";
        public string DisplayName => "Sony INZONE / PULSE 3D / PlayStation";
        public string Category => "耳机 / 手柄";
        public string CoverageSummary => "INZONE H5 / H9 / H9 II / Buds、PULSE 3D / Gold、DualSense / Edge / DualShock 4 (USB & 蓝牙)";

        private static readonly Dictionary<string, (int? Capacity, bool Charging, bool Connected)> Pulse3DCache =
            new Dictionary<string, (int?, bool, bool)>(StringComparer.OrdinalIgnoreCase);

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            ScanInzoneHid(context, output);
            ScanInzoneH9Serial(output);
            ScanPulse3D(context, output);
            ScanPlayStationControllers(context, output);
        }

        private static void ScanInzoneHid(ScanContext context, List<BatteryReading> output)
        {
            foreach (HidInterfaceInfo iface in context.HidInterfaces.Where(i =>
                i.Matches("054c", "0ebf") || i.Matches("054c", "0fa8") || i.Matches("054c", "0ec2")))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }
                if (caps.UsagePage != 0xFF04 || caps.InputLength < 16 || caps.OutputLength < 14)
                {
                    continue;
                }

                bool isBuds = iface.Pid.Equals("0ec2", StringComparison.OrdinalIgnoreCase);
                bool isH9II = iface.Pid.Equals("0fa8", StringComparison.OrdinalIgnoreCase);

                ushort tx = (ushort)Interlocked.Increment(ref _h5Transaction);
                byte[] req = BuildInzoneH5Request(tx, Math.Max(64, caps.OutputLength));
                if (HidNative.Transfer(handle, req, write: true, 450) != req.Length)
                {
                    continue;
                }

                if (isBuds)
                {
                    var buds = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, 1450, (d, c) => ParseInzoneBudsResponse(d, c, tx));
                    if (buds.HasValue)
                    {
                        int? minEarbud = (buds.Value.Left, buds.Value.Right) switch
                        {
                            (int l, int r) => Math.Min(l, r),
                            (int l, null) => l,
                            (null, int r) => r,
                            _ => null
                        };
                        if (minEarbud.HasValue)
                        {
                            var parts = new List<string>(3);
                            if (buds.Value.Left.HasValue) parts.Add($"左 {buds.Value.Left.Value}%");
                            if (buds.Value.Right.HasValue) parts.Add($"右 {buds.Value.Right.Value}%");
                            if (buds.Value.Case.HasValue) parts.Add($"盒 {buds.Value.Case.Value}%");
                            context.Claim(iface.Path);
                            output.Add(new BatteryReading(
                                id: $"sony:inzone-buds:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                                name: "INZONE Buds",
                                brand: "Sony",
                                protocolName: "Sony INZONE HID",
                                kind: DeviceKind.Headset,
                                percent: minEarbud.Value,
                                isCharging: false,
                                isEstimated: false,
                                statusText: string.Join(" / ", parts),
                                linkText: "2.4 GHz"));
                            return;
                        }
                    }
                    continue;
                }

                int? level = ProtocolHelpers.ReceiveHid(handle, caps.InputLength, 1450, isH9II ? "Sony INZONE H9 II" : "Sony INZONE H5",
                    (d, c) => ParseInzoneH5Response(d, c, tx), out byte[]? reply);
                if (level.HasValue)
                {
                    bool charging = reply != null && reply.Length > 13 && reply[13] != 0;
                    context.Claim(iface.Path);
                    output.Add(new BatteryReading(
                        id: $"sony:{(isH9II ? "inzone-h9ii" : "inzone-h5")}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                        name: isH9II ? "INZONE H9 II" : "INZONE H5",
                        brand: "Sony",
                        protocolName: "Sony INZONE HID",
                        kind: DeviceKind.Headset,
                        percent: level.Value,
                        isCharging: charging,
                        isEstimated: false,
                        statusText: charging ? "充电中" : "已连接",
                        linkText: "2.4 GHz"));
                    return;
                }
            }
        }

        private static void ScanPulse3D(ScanContext context, List<BatteryReading> output)
        {
            foreach (HidInterfaceInfo iface in context.HidInterfaces.Where(i =>
                i.Matches("054c", "0d5e") || i.Matches("12ba", "0035") || i.Matches("12ba", "0050")))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps)) continue;
                if (caps.UsagePage != 0xFF01 || caps.Usage != 0x0020 || caps.InputLength < 8) continue;

                Pulse3DCache.TryGetValue(iface.Path, out var state);

                byte[] report = new byte[Math.Max(8, caps.InputLength)];
                report[0] = 0xB0;
                if (HidNative.HidD_GetInputReport(handle, report, report.Length))
                {
                    state = MergePulse3DReport(state, report, report.Length);
                }

                byte[] queued = new byte[caps.InputLength];
                if (HidNative.Transfer(handle, queued, write: false, 60) >= 8)
                {
                    state = MergePulse3DReport(state, queued, queued.Length);
                }

                Pulse3DCache[iface.Path] = state;
                if (!state.Connected || !state.Capacity.HasValue || state.Capacity.Value < 1) continue;

                string fallback = iface.Matches("054c", "0d5e") ? "Sony PULSE 3D" : "Sony Gold / Platinum 无线耳机";
                context.Claim(iface.Path);
                output.Add(new BatteryReading(
                    id: $"sony:pulse3d:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), fallback),
                    brand: "Sony",
                    protocolName: "Sony PULSE HID",
                    kind: DeviceKind.Headset,
                    percent: state.Capacity.Value,
                    isCharging: state.Charging,
                    isEstimated: false,
                    statusText: state.Charging ? "充电中" : "已读取",
                    linkText: "2.4 GHz"));
            }
        }

        private static void ScanInzoneH9Serial(List<BatteryReading> output)
        {
            foreach (uint node in PnpNative.PresentNodes("USB"))
            {
                string? instanceId = PnpNative.InstanceId(node);
                if (instanceId == null || !instanceId.StartsWith("USB\\VID_054C&PID_0E53", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Match match = Regex.Match(PnpNative.DeviceName(node) ?? "", @"\bCOM[0-9]+\b", RegexOptions.IgnoreCase);
                if (!match.Success)
                {
                    continue;
                }

                using Win32SerialPort? port = Win32SerialPort.TryOpen(match.Value, 115200, readTimeoutMs: 100, writeTimeoutMs: 250);
                if (port == null)
                {
                    DiagnosticsLog.Add($"Sony INZONE H9: cannot open {match.Value} (busy or access denied)");
                    continue;
                }
                DiagnosticsLog.Add($"Sony INZONE H9: opened {match.Value}, sending status query...");

                for (int i = 0; i < InzoneH9Queries.Length - 1; i++)
                {
                    port.Write(InzoneH9Queries[i]);
                    Thread.Sleep(250);
                    port.DiscardInput();
                }

                if (!port.Write(InzoneH9Queries[^1]))
                {
                    continue;
                }

                var stream = new List<byte>();
                byte[] chunk = new byte[64];
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 1100 && stream.Count < 1024)
                {
                    int read = port.Read(chunk, chunk.Length);
                    if (read > 0)
                    {
                        for (int i = 0; i < read; i++) stream.Add(chunk[i]);
                        int? level = ParseInzoneH9Stream(stream, out bool charging);
                        if (level.HasValue)
                        {
                            output.Add(new BatteryReading(
                                id: $"sony:inzone-h9:{PnpNative.ContainerId(node) ?? instanceId}",
                                name: "INZONE H9",
                                brand: "Sony",
                                protocolName: "Sony INZONE Serial",
                                kind: DeviceKind.Headset,
                                percent: level.Value,
                                isCharging: charging,
                                isEstimated: false,
                                statusText: charging ? "充电中" : "已读取",
                                linkText: "2.4 GHz"));
                            return;
                        }
                    }
                }
                DiagnosticsLog.Add($"Sony INZONE H9: {match.Value} timed out with {stream.Count} byte(s) received (headset may be powered off)");
            }
        }

        private static void ScanPlayStationControllers(ScanContext context, List<BatteryReading> output)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (HidInterfaceInfo iface in context.HidInterfaces.Where(i => i.MatchesVid("054c") && ControllerPids.ContainsKey(i.Pid)))
            {
                string key = ProtocolHelpers.DeviceUniqueKey(iface);
                if (seen.Contains(key)) continue;

                var info = ControllerPids[iface.Pid];
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.InputLength < 64)
                {
                    continue;
                }

                // DualSense over Bluetooth sends extended Report ID 0x31 after feature 0x05 is queried
                bool isUsb = PnpNative.IsUsbBacked(iface.DevNode);
                if (info.IsDualSense && !isUsb && caps.FeatureLength >= 41)
                {
                    byte[] calFeat = new byte[caps.FeatureLength];
                    calFeat[0] = 0x05;
                    HidNative.HidD_GetFeature(handle, calFeat, calFeat.Length);
                }

                byte[] buf = new byte[caps.InputLength];
                int read = HidNative.Transfer(handle, buf, write: false, 260);
                if (read <= 0)
                {
                    continue;
                }

                int? level = info.IsDualSense
                    ? ParseDualSenseReport(buf, read, out bool charging, out bool full)
                    : ParseDualShock4Report(buf, read, out charging, out full);

                if (!level.HasValue)
                {
                    continue;
                }

                seen.Add(key);
                context.Claim(iface.Path);

                string status = full ? "已充满" : (charging ? "充电中" : "已读取");
                output.Add(new BatteryReading(
                    id: $"sony:pad:{iface.Pid}:{key}",
                    name: info.Name,
                    brand: "Sony",
                    protocolName: info.IsDualSense ? "DualSense HID" : "DualShock 4 HID",
                    kind: DeviceKind.Gamepad,
                    percent: level.Value,
                    isCharging: charging,
                    isEstimated: true,
                    statusText: status,
                    linkText: isUsb ? "USB 有线" : "Bluetooth"));
            }
        }

        public static byte[] BuildInzoneH5Request(ushort transaction, int length)
        {
            byte[] packet = new byte[length];
            byte[] header =
            {
                2, 12, 1, 0, 252, 8, 150, 195, 65, 4, 1,
                (byte)transaction, (byte)(transaction >> 8), 0
            };
            int sum = 0;
            for (int i = 6; i < 13; i++) sum += header[i];
            header[13] = (byte)sum;
            Buffer.BlockCopy(header, 0, packet, 0, header.Length);
            return packet;
        }

        public static int? ParseInzoneH5Response(byte[] report, int count, ushort transaction)
        {
            if (count < 16 || count > report.Length
                || report[0] != 2 || report[1] < 14 || report[1] > count - 2
                || report[4] + 3 != report[1]
                || report[2] != 4 || report[3] != 0xFF || report[5] != 0
                || report[6] != 150 || report[7] != 195 || report[8] != 20 || report[9] != 4 || report[10] != 16
                || (report[11] | (report[12] << 8)) != transaction)
            {
                return null;
            }

            int checksumPos = 1 + report[1];
            int sum = 0;
            for (int i = 5; i < checksumPos; i++) sum += report[i];
            if ((byte)sum != report[checksumPos] || report[14] > 100)
            {
                return null;
            }
            return report[14];
        }

        public static int? ParseInzoneH9Stream(IList<byte> buffer, out bool charging)
        {
            charging = false;
            for (int i = 0; i <= buffer.Count - 14; i++)
            {
                bool matched = true;
                for (int j = 0; j < InzoneH9Signature.Length; j++)
                {
                    if (buffer[i + j] != InzoneH9Signature[j])
                    {
                        matched = false;
                        break;
                    }
                }
                if (matched && buffer[i + 12] <= 100)
                {
                    charging = buffer[i + 11] == 1;
                    return buffer[i + 12];
                }
            }
            return null;
        }

        public static int? ParseDualSenseReport(byte[] report, int count, out bool charging, out bool full)
        {
            charging = false;
            full = false;
            int offset;
            if (report[0] == 0x01 && count >= 54)
            {
                offset = 53; // USB input report 0x01
            }
            else if (report[0] == 0x31 && count >= 55)
            {
                offset = 54; // Bluetooth extended input report 0x31
            }
            else
            {
                return null;
            }

            byte raw = report[offset];
            int steps = raw & 0x0F;
            int state = (raw >> 4) & 0x0F;
            charging = state == 0x01;
            full = state == 0x02;
            if (full) return 100;
            return Math.Min(100, steps * 10 + 5);
        }

        public static int? ParseDualShock4Report(byte[] report, int count, out bool charging, out bool full)
        {
            charging = false;
            full = false;
            int offset;
            if (report[0] == 0x01 && count >= 31)
            {
                offset = 30; // USB input report 0x01
            }
            else if (report[0] == 0x11 && count >= 33)
            {
                offset = 32; // Bluetooth extended input report 0x11
            }
            else
            {
                return null;
            }

            byte raw = report[offset];
            int steps = raw & 0x0F;
            bool cable = (raw & 0x10) != 0;
            full = cable && steps >= 11;
            charging = cable && !full;
            if (full) return 100;
            return Math.Min(100, steps * 10);
        }

        public static (int? Left, int? Right, int? Case)? ParseInzoneBudsResponse(byte[] report, int count, ushort transaction)
        {
            if (report == null || count < 20 || report[0] != 0x02 || report[9] != 0x04 || report[10] != 0x10)
            {
                return null;
            }
            if ((report[11] | (report[12] << 8)) != transaction)
            {
                return null;
            }

            int sum = 0;
            for (int i = 5; i < 19; i++) sum += report[i];
            if ((byte)sum != report[19])
            {
                return null;
            }

            int? left = report[14] <= 100 ? report[14] : null;
            int? right = report[16] <= 100 ? report[16] : null;
            int? box = report[18] <= 100 ? report[18] : null;
            return (left, right, box);
        }

        public static (int? Capacity, bool Charging, bool Connected) MergePulse3DReport(
            (int? Capacity, bool Charging, bool Connected) prev, byte[] frame, int count)
        {
            if (frame == null || count < 8 || frame[0] != 0xB0) return prev;
            bool connected = (frame[4] & 0x08) != 0;
            if (frame[3] == 0x80)
            {
                return (prev.Capacity, true, connected);
            }
            if (frame[3] > 100)
            {
                return prev;
            }
            return (frame[3], false, connected);
        }
    }
}
