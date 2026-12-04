using System;
using System.Collections.Generic;
using System.Windows.Forms;
using VoltDock.Models;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    public sealed class SystemBatteryProtocol : IBatteryProtocol
    {
        public string Id => "system-battery";
        public string DisplayName => "本机系统电池 (可选)";
        public string Category => "本机电源";
        public string CoverageSummary => "笔记本 / 平板 / UPS 系统内置电池电量与充电状态（可在设置中开启）";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            if (!context.IncludeSystemBattery)
            {
                return;
            }

            PowerStatus ps = SystemInformation.PowerStatus;
            if ((ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0
                || ps.BatteryChargeStatus == BatteryChargeStatus.Unknown
                || ps.BatteryLifePercent < 0f
                || ps.BatteryLifePercent > 1.01f)
            {
                return;
            }

            int percent = (int)Math.Round(Math.Clamp(ps.BatteryLifePercent, 0f, 1f) * 100f);
            bool charging = (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0;
            bool acOnline = ps.PowerLineStatus == PowerLineStatus.Online;

            string status = charging
                ? "充电中"
                : acOnline
                    ? (percent >= 99 ? "已充满" : "接通电源")
                    : "使用电池";

            DiagnosticsLog.Add($"System Battery: {percent}% ({status})");
            output.Add(new BatteryReading(
                id: "system:laptop-battery",
                name: Environment.MachineName + " 电池",
                brand: "本机电源",
                protocolName: "Windows Power",
                kind: DeviceKind.Laptop,
                percent: percent,
                isCharging: charging,
                isEstimated: false,
                statusText: status,
                linkText: acOnline ? "AC 电源" : "内置电池"));
        }
    }
}
