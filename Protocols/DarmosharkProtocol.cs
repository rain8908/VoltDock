using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    /// <summary>
    /// Darmoshark, Waizowl & Delux wireless mice:
    /// - Darmoshark M3 / M3S / N3 Telink (248A:FF10/FF12/FF18/FF30/FF31, 0x008C:0x0001, Feature 0x51 21B)
    /// - Darmoshark N5 & Waizowl OGM 8K Nordic (1915:0723/0728/073C, 0xFF0A:0x0001, 0xA1-summed 64B frames)
    /// - Delux M800 Pro (248A:5B2F/5B2E, 0xFF00:0x0001, Feature 0x0C 33B)
    /// </summary>
    public sealed class DarmosharkProtocol : IBatteryProtocol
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

        private static readonly HashSet<string> TelinkPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ff10", "ff12", "ff18", "ff30", "ff31"
        };

        private static readonly HashSet<string> TelinkReceiverPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ff30", "ff31"
        };

        private static readonly HashSet<string> NordicPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "0723", "0728", "073c"
        };

        private static readonly HashSet<string> DeluxM800Pids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "5b2f", "5b2e"
        };

        private static int _deluxSeq;

        public string Id => "darmoshark";
        public string DisplayName => "达摩鲨 / 唯佐 / 多彩 M800 鼠标";
        public string Category => "无线鼠标";
        public string CoverageSummary => "达摩鲨 Darmoshark M3 / M3S / N3 / N5、唯佐 Waizowl OGM 8K、多彩 Delux M800 Pro (VID 248A / 1915)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            ScanTelink(context, output);
            ScanNordic(context, output);
            ScanDeluxM800(context, output);
        }

        private static void ScanTelink(ScanContext context, List<BatteryReading> output)
        {
            foreach (HidInterfaceInfo iface in context.HidInterfaces.Where(i => i.MatchesVid("248a") && TelinkPids.Contains(i.Pid)))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: false);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }
                if (caps.UsagePage != 0x008C || caps.Usage != 0x0001 || caps.FeatureLength < 12)
                {
                    continue;
                }

                int fLen = Math.Max(21, caps.FeatureLength);
                if (TelinkReceiverPids.Contains(iface.Pid))
                {
                    byte[] initReq = ProtocolHelpers.BuildPaddedPacket(fLen, 0x51, 0x03);
                    HidNative.HidD_SetFeature(handle, initReq, initReq.Length);
                    Thread.Sleep(80);
                    byte[] dummy = new byte[fLen];
                    dummy[0] = 0x51;
                    HidNative.HidD_GetFeature(handle, dummy, dummy.Length);
                }

                int? level = null;
                byte[] queryReq = ProtocolHelpers.BuildPaddedPacket(fLen, 0x51, 0x06);
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    level = ProtocolHelpers.ExchangeFeature(
                        handle,
                        queryReq,
                        replyReportId: 0x51,
                        featureLength: fLen,
                        ParseTelinkReply,
                        waitMs: 80,
                        attempts: 1);
                    if (level.HasValue) break;
                }

                if (!level.HasValue)
                {
                    continue;
                }

                bool wired = !TelinkReceiverPids.Contains(iface.Pid);
                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "达摩鲨 Darmoshark M3");
                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"darmoshark:telink:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: "达摩鲨 Darmoshark",
                    protocolName: "Darmoshark Telink",
                    kind: DeviceKind.Mouse,
                    percent: level.Value,
                    isCharging: false,
                    isEstimated: false,
                    statusText: "已读取",
                    linkText: wired ? "USB / 2.4G" : "2.4 GHz"));
            }
        }

        private static void ScanNordic(ScanContext context, List<BatteryReading> output)
        {
            foreach (HidInterfaceInfo iface in context.HidInterfaces.Where(i => i.MatchesVid("1915") && NordicPids.Contains(i.Pid)))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }
                if (caps.UsagePage != 0xFF0A || caps.Usage != 0x0001 || caps.InputLength < 64 || caps.OutputLength < 65)
                {
                    continue;
                }

                bool wired = iface.Pid.Equals("073c", StringComparison.OrdinalIgnoreCase);
                byte[] req = BuildNordicRequest(wired, caps.OutputLength);
                ProtocolHelpers.DrainInput(handle, caps.InputLength, 4);
                if (!DiagnosticsLog.WriteWithLog(handle, req, $"Darmoshark/Waizowl {iface.Pid}"))
                {
                    continue;
                }

                int? level = ProtocolHelpers.ReceiveTyped(handle, caps.InputLength, timeoutMs: 650, ParseNordicReply);
                if (!level.HasValue)
                {
                    continue;
                }

                bool isWaizowl = iface.Pid.Equals("0728", StringComparison.OrdinalIgnoreCase);
                string brand = isWaizowl ? "唯佐 Waizowl" : "达摩鲨 Darmoshark";
                string fallback = isWaizowl ? "唯佐 OGM 8K" : "达摩鲨 N5";
                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), fallback);

                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"darmoshark:nordic:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: brand,
                    protocolName: "Nordic 0xA1 HID",
                    kind: DeviceKind.Mouse,
                    percent: level.Value,
                    isCharging: false,
                    isEstimated: false,
                    statusText: "已读取",
                    linkText: wired ? "USB 有线" : "2.4 GHz"));
            }
        }

        private static void ScanDeluxM800(ScanContext context, List<BatteryReading> output)
        {
            foreach (HidInterfaceInfo iface in context.HidInterfaces.Where(i => i.MatchesVid("248a") && DeluxM800Pids.Contains(i.Pid)))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: false);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }
                if (caps.UsagePage != 0xFF00 || caps.Usage != 0x0001 || caps.FeatureLength < 20)
                {
                    continue;
                }

                byte seq = (byte)(Interlocked.Increment(ref _deluxSeq) & 0xFF);
                int fLen = Math.Max(33, caps.FeatureLength);
                byte[] req = ProtocolHelpers.BuildPaddedPacket(fLen, 0x0C, 0x01, 0x20, 0x00, seq);

                BatteryInfo? info = ProtocolHelpers.ExchangeFeature(
                    handle,
                    req,
                    replyReportId: 0x0C,
                    featureLength: fLen,
                    ParseDeluxM800Reply,
                    waitMs: 50,
                    attempts: 4);
                if (!info.HasValue)
                {
                    continue;
                }

                bool wired = iface.Pid.Equals("5b2e", StringComparison.OrdinalIgnoreCase);
                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(iface.Path), "多彩 Delux M800 Pro");

                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"delux:m800:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: name,
                    brand: "多彩 Delux",
                    protocolName: "Delux Feature HID",
                    kind: DeviceKind.Mouse,
                    percent: info.Value.Percent,
                    isCharging: info.Value.IsCharging,
                    isEstimated: false,
                    statusText: info.Value.IsCharging ? "充电中" : "已读取",
                    linkText: wired ? "USB 有线" : "2.4 GHz"));
            }
        }

        public static byte[] BuildNordicRequest(bool wired, int outputLength = 65)
        {
            byte[] req = new byte[Math.Max(65, outputLength)];
            req[0] = 0x00;
            req[1] = wired ? (byte)0x01 : (byte)0x41;
            req[2] = 0x00;
            req[3] = 0x81;
            req[4] = 0x01;
            req[64] = wired ? (byte)0x1E : (byte)0xDE;
            return req;
        }

        public static int? ParseTelinkReply(byte[] frame)
        {
            if (frame == null || frame.Length < 12 || frame[0] != 0x51 || frame[1] != 0x06 || frame[2] != 0x01)
            {
                return null;
            }
            return frame[11] >= 1 && frame[11] <= 100 ? frame[11] : null;
        }

        public static int? ParseNordicReply(byte[] frame, int count)
        {
            if (frame == null || count < 64)
            {
                return null;
            }

            int off = (count >= 65 && frame[0] == 0x00 && (frame[1] & 0x3F) == 0x01) ? 1 : 0;
            if (count < off + 64 || (frame[off] & 0x3F) != 0x01 || frame[off + 3] != 0x01)
            {
                return null;
            }

            int sum = 0;
            for (int i = 0; i < 64; i++)
            {
                sum += frame[off + i];
            }
            if ((sum & 0xFF) != 0xA1)
            {
                return null;
            }

            int level = (frame[off + 6] == 0x15 && frame[off + 7] == 0x19) ? frame[off + 11] : frame[off + 6];
            return level >= 1 && level <= 100 ? level : null;
        }

        public static BatteryInfo? ParseDeluxM800Reply(byte[] frame)
        {
            if (frame == null || frame.Length < 20 || frame[0] != 0x0C || frame[2] != 0x20)
            {
                return null;
            }
            int level = frame[18];
            if (level < 1 || level > 100)
            {
                return null;
            }
            return new BatteryInfo(level, isCharging: frame[19] == 0x01);
        }
    }
}
