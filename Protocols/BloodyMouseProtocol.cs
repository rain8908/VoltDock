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
    /// A4Tech Bloody (双飞燕血手幽灵) wireless mice (VID 1956: R73 Pro / SG5 Pro etc.).
    /// Sends two unnumbered 8-byte feature reports on 0xFF02:0x0001 and reads Report ID 0x06 on 0xFF01:0x0001.
    /// </summary>
    public sealed class BloodyMouseProtocol : IBatteryProtocol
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

        public string Id => "bloody-mouse";
        public string DisplayName => "Bloody 血手幽灵无线鼠标";
        public string Category => "无线鼠标";
        public string CoverageSummary => "双飞燕血手幽灵 R73 Pro / SG5 Pro 等双通道无线鼠标 (VID 1956, 0xFF02 -> 0xFF01)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var groups = context.HidInterfaces
                .Where(i => i.MatchesVid("1956"))
                .GroupBy(ProtocolHelpers.DeviceUniqueKey, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            DiagnosticsLog.Add($"Bloody: VID 1956 device groups={groups.Length}");

            foreach (var group in groups)
            {
                HidInterfaceInfo? cmdIface = null;
                HidCapsInfo cmdCaps = default;
                HidInterfaceInfo? statusIface = null;
                HidCapsInfo statusCaps = default;

                foreach (HidInterfaceInfo iface in group)
                {
                    using SafeFileHandle probe = HidNative.Open(iface.Path, overlapped: false, metadataOnly: true);
                    if (probe.IsInvalid || !HidNative.TryGetCaps(probe, out HidCapsInfo caps))
                    {
                        continue;
                    }
                    if (caps.UsagePage == 0xFF02 && caps.Usage == 0x0001 && caps.FeatureLength >= 9)
                    {
                        cmdIface = iface;
                        cmdCaps = caps;
                    }
                    else if (caps.UsagePage == 0xFF01 && caps.Usage == 0x0001 && caps.InputLength >= 4)
                    {
                        statusIface = iface;
                        statusCaps = caps;
                    }
                }

                if (cmdIface == null || statusIface == null)
                {
                    continue;
                }

                // Open status channel FIRST so Windows queues incoming reply frames.
                using SafeFileHandle statusHandle = HidNative.Open(statusIface.Path, overlapped: true);
                using SafeFileHandle cmdHandle = HidNative.Open(cmdIface.Path, overlapped: false);
                if (statusHandle.IsInvalid || cmdHandle.IsInvalid)
                {
                    continue;
                }

                ProtocolHelpers.DrainInput(statusHandle, statusCaps.InputLength, 6);

                byte[] req1 = ProtocolHelpers.BuildPaddedPacket(cmdCaps.FeatureLength, 0x00, 0x80, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x7F);
                byte[] req2 = ProtocolHelpers.BuildPaddedPacket(cmdCaps.FeatureLength, 0x00, 0x80, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x80);

                BatteryInfo? result = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (!HidNative.HidD_SetFeature(cmdHandle, req1, req1.Length)
                        || !HidNative.HidD_SetFeature(cmdHandle, req2, req2.Length))
                    {
                        break;
                    }

                    result = ProtocolHelpers.ReceiveTyped(
                        statusHandle,
                        statusCaps.InputLength,
                        timeoutMs: 700,
                        ParseStatusFrame);
                    if (result.HasValue)
                    {
                        break;
                    }
                }

                if (!result.HasValue || result.Value.IsOffline)
                {
                    continue;
                }

                string name = ProtocolHelpers.CleanProductName(HidNative.ReadProductName(statusIface.Path), "血手幽灵无线鼠标");
                foreach (HidInterfaceInfo iface in group) context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"bloody:{group.Key}",
                    name: name,
                    brand: "血手幽灵 Bloody",
                    protocolName: "Bloody HID",
                    kind: DeviceKind.Mouse,
                    percent: result.Value.Percent,
                    isCharging: result.Value.IsCharging,
                    isEstimated: false,
                    statusText: result.Value.IsCharging ? "充电中" : "已读取",
                    linkText: "2.4 GHz"));
            }
        }

        public static BatteryInfo? ParseStatusFrame(byte[] frame, int count)
        {
            if (frame == null || count < 4 || frame[0] != 0x06 || frame[1] != 0x56)
            {
                return null;
            }
            if (frame[2] == 0xFF)
            {
                return new BatteryInfo(0, isCharging: false, isOffline: true);
            }
            if (frame[2] < 1 || frame[2] > 100)
            {
                return null;
            }
            bool charging = frame[3] == 0x01 && frame[2] < 100;
            return new BatteryInfo(frame[2], charging);
        }
    }
}
