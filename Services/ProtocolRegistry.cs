using System;
using System.Collections.Generic;
using System.Linq;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Protocols;

namespace VoltDock.Services
{
    public static class ProtocolRegistry
    {
        public static readonly IBatteryProtocol[] All =
        {
            new LogitechHidppProtocol(),
            new AtkCompxProtocol(),
            new CompXKeyboardProtocol(),
            new RazerProtocol(),
            new SteelSeriesProtocol(),
            new AsusRogProtocol(),
            new CorsairProtocol(),
            new RapooProtocol(),
            new MchoseProtocol(),
            new HyperXProtocol(),
            new SonyProtocol(),
            new CherryProtocol(),
            new EdifierHecateProtocol(),
            new AudezeRaceProtocol(),
            new SinowealthMouseProtocol(),
            new BekenMouseProtocol(),
            new BloodyMouseProtocol(),
            new DarmosharkProtocol(),
            new YjxMouseProtocol(),
            new DomesticKeyboardProtocol(),
            new KeychronAkkoProtocol(),
            new RongYuanProtocol(),
            new FlydigiProtocol(),
            new GameSirProtocol(),
            new BetopProtocol(),
            new EightBitDoProtocol(),
            new NintendoSwitchProtocol(),
            new XboxControllerProtocol(),
            new BluetoothPnpProtocol(),
            new StandardHidBatteryProtocol(),
            new SystemBatteryProtocol()
        };

        public static BatteryReading[] PollAll(bool includeSystemBattery)
        {
            var context = new ScanContext(HidNative.Discover(), includeSystemBattery);
            var combined = new List<BatteryReading>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (IBatteryProtocol protocol in All)
            {
                var batch = new List<BatteryReading>();
                try
                {
                    protocol.Scan(context, batch);
                }
                catch (Exception ex)
                {
                    DiagnosticsLog.Add($"[{protocol.Id}] unhandled error: {ex.GetType().Name}");
                }

                foreach (BatteryReading item in batch)
                {
                    if (!string.IsNullOrEmpty(item.Id) && seenIds.Add(item.Id))
                    {
                        combined.Add(item);
                    }
                }
            }

            return combined.ToArray();
        }

        public static BatteryReading[] SelectSummary(BatteryReading[] available, IReadOnlyList<string> pinnedIds, int limit)
        {
            int cap = Math.Clamp(limit, 1, 4);
            var selected = new List<BatteryReading>(cap);

            foreach (string pinned in pinnedIds)
            {
                if (selected.Count >= cap) break;
                if (string.IsNullOrWhiteSpace(pinned)) continue;

                BatteryReading? match = Array.Find(available, r =>
                    r.Percent.HasValue && string.Equals(r.Id, pinned, StringComparison.OrdinalIgnoreCase));
                if (match != null && !selected.Contains(match))
                {
                    selected.Add(match);
                }
            }

            foreach (BatteryReading item in available)
            {
                if (selected.Count >= cap) break;
                if (item.Percent.HasValue && !string.IsNullOrWhiteSpace(item.Id) && !selected.Contains(item))
                {
                    selected.Add(item);
                }
            }

            return selected.ToArray();
        }

        public static BatteryReading[] CreateDemoReadings()
        {
            return new[]
            {
                new BatteryReading("demo:atk-f1", "ATK 烈空 F1 Ultimate", "ATK", "ATK / CompX", DeviceKind.Mouse, 86, false, false, "已读取", "2.4 GHz"),
                new BatteryReading("demo:logitech-g915x", "G915 X LIGHTSPEED TKL", "Logitech", "HID++ 2.0", DeviceKind.Keyboard, 72, false, false, "已读取", "LIGHTSPEED"),
                new BatteryReading("demo:hyperx-cloud3s", "Cloud III S Wireless", "HyperX", "HyperX HID", DeviceKind.Headset, 18, false, false, "低电量提醒", "2.4 GHz"),
                new BatteryReading("demo:sony-dualsense", "DualSense 无线手柄", "Sony", "DualSense HID", DeviceKind.Gamepad, 94, true, true, "充电中", "Bluetooth")
            };
        }
    }
}
