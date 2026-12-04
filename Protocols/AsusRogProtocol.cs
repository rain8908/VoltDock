using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    public sealed class AsusRogProtocol : IBatteryProtocol
    {
        private readonly struct RogDevice
        {
            internal readonly string Name;
            internal readonly DeviceKind Kind;
            internal readonly bool UseReport3;
            internal readonly bool IsOmni;

            internal RogDevice(string name, DeviceKind kind, bool useReport3, bool isOmni = false)
            {
                Name = name;
                Kind = kind;
                UseReport3 = useReport3;
                IsOmni = isOmni;
            }
        }

        private static readonly Dictionary<string, RogDevice> KnownPids = new Dictionary<string, RogDevice>(StringComparer.OrdinalIgnoreCase)
        {
            ["1ad0"] = new RogDevice("ROG Harpe II", DeviceKind.Mouse, useReport3: true),
            ["1c69"] = new RogDevice("ROG Harpe II Ace", DeviceKind.Mouse, useReport3: false),
            ["1aa6"] = new RogDevice("ROG Harpe Ace Aim Lab", DeviceKind.Mouse, useReport3: false),
            ["1aa8"] = new RogDevice("ROG Harpe Ace Aim Lab", DeviceKind.Mouse, useReport3: true),
            ["1a68"] = new RogDevice("Keris Wireless AimPoint", DeviceKind.Mouse, useReport3: false),
            ["1a6a"] = new RogDevice("Keris Wireless AimPoint", DeviceKind.Mouse, useReport3: false),
            ["1a72"] = new RogDevice("Gladius III Wireless AimPoint", DeviceKind.Mouse, useReport3: false),
            ["1b1a"] = new RogDevice("Keris II Ace", DeviceKind.Mouse, useReport3: false),
            ["1c0e"] = new RogDevice("Keris II Origin", DeviceKind.Mouse, useReport3: false),
            ["1a18"] = new RogDevice("ROG Chakram X", DeviceKind.Mouse, useReport3: false),
            ["1a1a"] = new RogDevice("ROG Chakram X", DeviceKind.Mouse, useReport3: false),
            ["1ace"] = new RogDevice("ROG OMNI 接收器", DeviceKind.Mouse, useReport3: true, isOmni: true),
            ["1a83"] = new RogDevice("ROG Azoth", DeviceKind.Keyboard, useReport3: false),
            ["1a85"] = new RogDevice("ROG Azoth", DeviceKind.Keyboard, useReport3: false),
        };

        public string Id => "asus-rog";
        public string DisplayName => "ASUS ROG 玩家国度";
        public string Category => "键鼠";
        public string CoverageSummary => "Harpe II / Ace / Extreme、Keris / II Ace / Origin、Gladius III、Chakram X、OMNI、Azoth";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces.Where(i => i.MatchesVid("0b05") && KnownPids.ContainsKey(i.Pid)).ToArray();
            DiagnosticsLog.Add($"ASUS ROG: matching HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                RogDevice dev = KnownPids[iface.Pid];
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.InputLength < 11 || caps.OutputLength < 64)
                {
                    continue;
                }

                bool channelOk;
                if (dev.IsOmni)
                {
                    channelOk = caps.UsagePage == 0xFF01 && caps.Usage == 3 && iface.Path.Contains("&mi_02", StringComparison.OrdinalIgnoreCase);
                }
                else if (dev.UseReport3)
                {
                    channelOk = iface.Path.Contains("&mi_02&col03", StringComparison.OrdinalIgnoreCase)
                        || (caps.UsagePage >= 0xFF00 && iface.Path.Contains("&mi_02", StringComparison.OrdinalIgnoreCase));
                }
                else
                {
                    channelOk = caps.UsagePage >= 0xFF00 && iface.Path.Contains("&mi_00", StringComparison.OrdinalIgnoreCase);
                }

                if (!channelOk)
                {
                    continue;
                }

                byte reportId = dev.UseReport3 ? (byte)3 : (byte)0;
                byte[] req = ProtocolHelpers.BuildPaddedPacket(caps.OutputLength, reportId, 0x12, 0x07);
                int? level = ProtocolHelpers.ExchangeHid(handle, req, caps.InputLength, $"ROG {dev.Name}", (d, c) => ParseRogBattery(d, c, reportId), out byte[]? reply);
                if (!level.HasValue || reply == null)
                {
                    continue;
                }

                string? productStr = HidNative.ReadProductName(iface.Path);
                string finalName = dev.Name;
                if (iface.Pid is "1ad0" or "1c69" && productStr != null && productStr.IndexOf("EXTREME", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    finalName = "ROG Harpe II Extreme";
                }
                else if (dev.IsOmni && !string.IsNullOrWhiteSpace(productStr))
                {
                    finalName = ProtocolHelpers.CleanProductName(productStr, dev.Name);
                }

                bool charging = reply[10] == 1;
                string link = dev.UseReport3 ? "2.4 GHz" : "USB / 2.4 GHz";

                context.Claim(iface.Path);
                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"rog:{iface.Pid}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                    name: finalName,
                    brand: "ASUS ROG",
                    protocolName: "ROG HID",
                    kind: dev.Kind,
                    percent: level.Value,
                    isCharging: charging,
                    isEstimated: false,
                    statusText: charging ? "充电中" : "已读取",
                    linkText: link));
            }
        }

        public static int? ParseRogBattery(byte[] reply, int count, byte expectedReportId)
        {
            if (count < 11 || reply[0] != expectedReportId || reply[1] != 0x12 || reply[2] != 0x07)
            {
                return null;
            }
            if (reply[5] > 100 || (reply[5] == 0 && reply[10] != 1))
            {
                return null;
            }
            return reply[5];
        }
    }
}
