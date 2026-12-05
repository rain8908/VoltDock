using System;
using System.Collections.Generic;
using System.Linq;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    public sealed class BluetoothPnpProtocol : IBatteryProtocol
    {
        private static readonly string[] KeyboardKeywords =
        {
            "keyboard", "kbd", "varmilo", "minilo", "keychron", "nuphy", "hhkb", "mx keys", "k380", "k580", "k860",
            "anne pro", "akko", "monsgeek", "leopold", "filco", "lofree", "iqunix", "magic keyboard",
            "aula", "ajazz", "ganss", "wobkey", "rainy75", "royal kludge", "ausdom", "hola",
            "狼蛛", "黑爵", "洛斐", "高斯", "阿斯盾", "键盘"
        };

        private static readonly string[] MouseKeywords =
        {
            "mouse", "mx master", "mx anywhere", "mx vertical", "mx ergo", "g304", "g305", "g604", "pro x",
            "viper", "deathadder", "basilisk", "orochi", "pulsar", "atk", "vxe", "vgn", "lamzu", "magic mouse", "trackpad",
            "wlmouse", "darmoshark", "mchose", "attack shark", "delux", "dareu", "zaopin", "bloody", "waizowl", "md190",
            "万灵", "达摩鲨", "迈从", "攻击鲨", "多彩", "达尔优", "血手幽灵", "鼠标"
        };

        private static readonly string[] HeadsetKeywords =
        {
            "headset", "headphone", "earbud", "airpods", "buds", "pods", "wh-1000", "wf-1000", "linkbuds",
            "sennheiser", "momentum", "bose", "quietcomfort", "beats", "jbl", "sony", "marshall", "edifier", "hecate",
            "xiberia", "audeze", "huawei freebuds", "xiaomi buds", "inzone", "arctis", "cloud", "pulse 3d",
            "西伯利亚", "漫步者", "耳机"
        };

        private static readonly string[] GamepadKeywords =
        {
            "controller", "gamepad", "xbox", "dualsense", "dualshock", "pro controller", "8bitdo", "joy-con",
            "flydigi", "gamesir", "betop", "beitong", "vader", "apex", "cyclone", "kunpeng",
            "飞智", "北通", "盖世小鸡", "八位堂", "手柄"
        };

        public string Id => "windows-bluetooth";
        public string DisplayName => "Windows 蓝牙电量 (PnP)";
        public string Category => "蓝牙外设";
        public string CoverageSummary => "所有向 Windows 上报 DEVPKEY_Bluetooth_Battery 的蓝牙键鼠、耳机、手柄与手写笔";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var grouped = new Dictionary<string, List<uint>>(StringComparer.OrdinalIgnoreCase);
            string[] buses = { "BTHENUM", "BTHLE", "BTHLEDEVICE" };

            foreach (string bus in buses)
            {
                foreach (uint node in PnpNative.PresentNodes(bus))
                {
                    string? key = PnpNative.ContainerId(node) ?? PnpNative.InstanceId(node);
                    if (string.IsNullOrEmpty(key)) continue;
                    if (!grouped.TryGetValue(key, out List<uint>? list))
                    {
                        list = new List<uint>();
                        grouped[key] = list;
                    }
                    list.Add(node);
                }
            }

            foreach (var entry in grouped.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
            {
                string? batteryNodeName = null;
                string? primaryDevName = null;
                int? percent = null;
                bool anyConnected = false;
                bool anyDisconnected = false;

                foreach (uint node in entry.Value)
                {
                    string? instanceId = PnpNative.InstanceId(node);
                    if (instanceId != null
                        && (instanceId.StartsWith("BTHENUM\\DEV_", StringComparison.OrdinalIgnoreCase)
                            || instanceId.StartsWith("BTHLE\\DEV_", StringComparison.OrdinalIgnoreCase)))
                    {
                        primaryDevName = PnpNative.DeviceName(node) ?? primaryDevName;
                    }

                    bool? conn = PnpNative.ReadConnected(node);
                    if (conn == true) anyConnected = true;
                    if (conn == false) anyDisconnected = true;

                    int? batt = PnpNative.ReadBatteryPercent(node);
                    if (batt.HasValue && (!percent.HasValue || conn == true))
                    {
                        percent = batt;
                        batteryNodeName = PnpNative.DeviceName(node);
                    }
                }

                if (!percent.HasValue || (anyDisconnected && !anyConnected))
                {
                    continue;
                }

                string name = primaryDevName ?? batteryNodeName ?? "蓝牙设备";
                DeviceKind kind = InferDeviceKind(name);
                DiagnosticsLog.Add($"Bluetooth PnP: {name} => {percent.Value}% (connected={anyConnected}, kind={kind})");

                output.Add(new BatteryReading(
                    id: $"bluetooth:{entry.Key.ToLowerInvariant()}",
                    name: name,
                    brand: "Windows 蓝牙",
                    protocolName: "Bluetooth PnP",
                    kind: kind,
                    percent: percent.Value,
                    isCharging: false,
                    isEstimated: false,
                    statusText: anyConnected ? "已连接" : "Windows 报告值",
                    linkText: "Bluetooth",
                    fresh: anyConnected));
            }
        }

        public static DeviceKind InferDeviceKind(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return DeviceKind.Generic;
            }
            string lower = name.ToLowerInvariant();
            if (KeyboardKeywords.Any(k => lower.Contains(k))) return DeviceKind.Keyboard;
            if (MouseKeywords.Any(k => lower.Contains(k))) return DeviceKind.Mouse;
            if (HeadsetKeywords.Any(k => lower.Contains(k))) return DeviceKind.Headset;
            if (GamepadKeywords.Any(k => lower.Contains(k))) return DeviceKind.Gamepad;
            return DeviceKind.Generic;
        }
    }
}
