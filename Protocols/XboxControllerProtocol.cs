using System.Collections.Generic;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    public sealed class XboxControllerProtocol : IBatteryProtocol
    {
        public string Id => "xbox-xinput";
        public string DisplayName => "Xbox 无线手柄 (XInput)";
        public string Category => "游戏手柄";
        public string CoverageSummary => "Xbox Wireless / Series / Elite 手柄（原生 xinput1_4.dll 四槽位电池检测）";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            for (uint slot = 0; slot < 4; slot++)
            {
                if (!XInputNative.TryGetBatteryInfo(slot, out XInputNative.XInputBatteryInformation info))
                {
                    continue;
                }

                if (info.BatteryType == XInputNative.BatteryTypeDisconnected || info.BatteryType == XInputNative.BatteryTypeWired)
                {
                    continue;
                }

                int? percent = MapBatteryLevel(info.BatteryLevel);
                if (!percent.HasValue)
                {
                    continue;
                }

                string batteryChem = info.BatteryType switch
                {
                    XInputNative.BatteryTypeAlkaline => "碱性电池",
                    XInputNative.BatteryTypeNimh => "可充电电池",
                    _ => "无线电池"
                };

                DiagnosticsLog.Add($"Xbox XInput slot {slot + 1}: {percent.Value}% ({batteryChem})");
                output.Add(new BatteryReading(
                    id: $"xbox:xinput:slot{slot + 1}",
                    name: slot == 0 ? "Xbox 无线手柄" : $"Xbox 无线手柄 #{slot + 1}",
                    brand: "Xbox",
                    protocolName: "XInput",
                    kind: DeviceKind.Gamepad,
                    percent: percent.Value,
                    isCharging: false,
                    isEstimated: true,
                    statusText: $"{batteryChem} · 估算",
                    linkText: "无线 / 蓝牙"));
            }
        }

        public static int? MapBatteryLevel(byte xinputLevel)
        {
            return xinputLevel switch
            {
                XInputNative.BatteryLevelEmpty => 5,
                XInputNative.BatteryLevelLow => 30,
                XInputNative.BatteryLevelMedium => 65,
                XInputNative.BatteryLevelFull => 100,
                _ => null
            };
        }
    }
}
