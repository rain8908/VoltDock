using System;
using System.Collections.Generic;
using System.Linq;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    public sealed class StandardHidBatteryProtocol : IBatteryProtocol
    {
        public string Id => "standard-hid";
        public string DisplayName => "标准 USB HID 电池 / UPS";
        public string Category => "通用外设";
        public string CoverageSummary => "标准 HID Battery Strength (0x06:0x20)、HID Battery System (0x85:0x66) 与 APC/CyberPower/山特 USB UPS";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (HidInterfaceInfo iface in context.HidInterfaces.OrderBy(i => i.Path, StringComparer.OrdinalIgnoreCase))
            {
                if (context.IsClaimed(iface.Path))
                {
                    continue;
                }

                string? instanceId = PnpNative.InstanceId(iface.DevNode);
                if (instanceId == null || !instanceId.StartsWith("HID\\VID_", StringComparison.OrdinalIgnoreCase) || !PnpNative.IsUsbBacked(iface.DevNode))
                {
                    continue;
                }

                string id = "hid:" + (PnpNative.ContainerId(iface.DevNode) ?? instanceId).ToLowerInvariant();
                if (seen.Contains(id))
                {
                    continue;
                }

                int? level = HidNative.ReadStandardBattery(iface.Path, out DeviceKind kind);
                if (!level.HasValue)
                {
                    continue;
                }

                seen.Add(id);
                string name = HidNative.ReadProductName(iface.Path) ?? PnpNative.DeviceName(iface.DevNode) ?? "USB 外设";
                bool isUps = name.IndexOf("UPS", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("APC", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("CyberPower", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("SANTAK", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("EATON", StringComparison.OrdinalIgnoreCase) >= 0;
                if (kind == DeviceKind.Generic && !isUps)
                {
                    kind = BluetoothPnpProtocol.InferDeviceKind(name);
                }

                DiagnosticsLog.Add($"Standard HID: {name} => {level.Value}% (ups={isUps})");
                output.Add(new BatteryReading(
                    id: id,
                    name: name,
                    brand: isUps ? "USB UPS" : "标准 HID",
                    protocolName: isUps ? "HID Power UPS" : "Standard HID",
                    kind: kind,
                    percent: level.Value,
                    isCharging: false,
                    isEstimated: false,
                    statusText: "已读取",
                    linkText: isUps ? "USB UPS" : "USB HID"));
            }
        }
    }
}
