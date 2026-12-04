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
    public sealed class MchoseProtocol : IBatteryProtocol
    {
        public string Id => "mchose";
        public string DisplayName => "MCHOSE 迈从无线鼠标";
        public string Category => "无线鼠标";
        public string CoverageSummary => "M7 Ultra、L7 Pro、A7 / A7 V2 Ultra、K7 Ultra 及通用 Realtek 方案 (VID 5253 / 3837)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var interfaces = context.HidInterfaces
                .Where(i => i.MatchesVid("5253") || i.MatchesVid("3837"))
                .ToArray();

            DiagnosticsLog.Add($"MCHOSE: candidate HID interfaces={interfaces.Length}");

            foreach (HidInterfaceInfo iface in interfaces)
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: false);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                if (caps.UsagePage != 0xFF01 || caps.FeatureLength < 14)
                {
                    continue;
                }

                byte[] reportIds = { 0x11, 0x12 };
                foreach (byte reportId in reportIds)
                {
                    byte[] req = new byte[caps.FeatureLength];
                    req[0] = reportId;
                    req[1] = 0xF9;
                    for (int i = 2; i < req.Length; i++)
                    {
                        req[i] = 0xFF;
                    }

                    if (!HidNative.HidD_SetFeature(handle, req, req.Length))
                    {
                        continue;
                    }

                    Thread.Sleep(60);
                    byte[] resp = new byte[caps.FeatureLength];
                    resp[0] = reportId;
                    if (!HidNative.HidD_GetFeature(handle, resp, resp.Length))
                    {
                        continue;
                    }

                    bool isM7Wired = iface.Pid.Equals("0031", StringComparison.OrdinalIgnoreCase);
                    int? level = ParseResponse(resp, reportId, strictM7: isM7Wired);
                    if (!level.HasValue)
                    {
                        continue;
                    }

                    int off = HeaderOffset(resp, reportId);
                    int modelCode = (resp[off + 2] ^ 0xFF) | ((resp[off + 3] ^ 0xFF) << 8);
                    bool charging = (resp[off + 10] ^ 0xFF) == 1;

                    string? usbName = HidNative.ReadProductName(iface.Path);
                    string modelName = iface.Pid.ToLowerInvariant() switch
                    {
                        "1001" => "K7 Ultra",
                        "100b" => "A7 V2 Ultra",
                        "1021" => "A7",
                        _ => modelCode switch
                        {
                            49 => "M7 Ultra",
                            176 => "L7 Pro",
                            _ => ProtocolHelpers.CleanProductName(usbName, "MCHOSE 无线鼠标")
                        }
                    };

                    context.Claim(iface.Path);
                    ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                        id: $"mchose:{modelName}:{ProtocolHelpers.DeviceUniqueKey(iface)}",
                        name: modelName,
                        brand: "MCHOSE",
                        protocolName: "MCHOSE Realtek",
                        kind: DeviceKind.Mouse,
                        percent: level.Value,
                        isCharging: charging,
                        isEstimated: false,
                        statusText: charging ? "充电中" : "已读取",
                        linkText: isM7Wired ? "USB 有线" : "2.4 GHz"));
                    break;
                }
            }
        }

        private static int HeaderOffset(byte[] reply, byte reportId)
        {
            if (reply.Length >= 14
                && reply[0] == reportId
                && reply[1] == 0xF9
                && (((reply[2] ^ 0xFF) == 83 && (reply[3] ^ 0xFF) == 82)
                    || ((reply[2] ^ 0xFF) == 55 && (reply[3] ^ 0xFF) == 56)))
            {
                return 2;
            }
            return -1;
        }

        public static int? ParseResponse(byte[] reply, byte reportId, bool strictM7 = false)
        {
            int off = HeaderOffset(reply, reportId);
            if (off < 0)
            {
                return null;
            }
            if (reply[off + 2] == 0xFF && reply[off + 3] == 0xFF)
            {
                return null;
            }
            if (strictM7 && ((reply[off + 2] ^ 0xFF) != 49 || reply[off + 3] != 0xFF))
            {
                return null;
            }
            if ((reply[off + 10] ^ 0xFF) > 1)
            {
                return null;
            }
            int percent = reply[off + 9] ^ 0xFF;
            return percent <= 100 ? percent : null;
        }
    }
}
