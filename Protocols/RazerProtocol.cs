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
    /// Razer Wireless 91-byte Feature Report protocol (VID 1532).
    /// Supports 25+ known mice/keyboards plus automatic generic probing (tx 0x1F / 0x3F / 0xFF) for any Razer wireless HID device.
    /// </summary>
    public sealed class RazerProtocol : IBatteryProtocol
    {
        private readonly struct RazerModel
        {
            internal readonly string Name;
            internal readonly DeviceKind Kind;
            internal readonly bool Wired;
            internal readonly byte TransactionId;
            internal readonly string PreferredMi;

            internal RazerModel(string name, DeviceKind kind, bool wired, byte txId, string preferredMi)
            {
                Name = name;
                Kind = kind;
                Wired = wired;
                TransactionId = txId;
                PreferredMi = preferredMi;
            }
        }

        private static readonly Dictionary<string, RazerModel> KnownPids = new Dictionary<string, RazerModel>(StringComparer.OrdinalIgnoreCase)
        {
            ["00e5"] = new RazerModel("Viper V4 Pro", DeviceKind.Mouse, true, 0x1F, "&mi_03"),
            ["00e6"] = new RazerModel("Viper V4 Pro", DeviceKind.Mouse, false, 0x1F, "&mi_03"),
            ["00bf"] = new RazerModel("DeathAdder V4 Pro", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["00c0"] = new RazerModel("Viper V3 Pro", DeviceKind.Mouse, true, 0x1F, "&mi_00"),
            ["00c1"] = new RazerModel("Viper V3 Pro", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["00c2"] = new RazerModel("Viper V3 Pro", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["00b6"] = new RazerModel("DeathAdder V3 Pro", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["00b7"] = new RazerModel("DeathAdder V3 Pro", DeviceKind.Mouse, true, 0x1F, "&mi_00"),
            ["00b8"] = new RazerModel("DeathAdder V3 HyperSpeed", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["00a5"] = new RazerModel("Viper V2 Pro", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["00a6"] = new RazerModel("Viper V2 Pro", DeviceKind.Mouse, true, 0x1F, "&mi_00"),
            ["00aa"] = new RazerModel("Basilisk V3 Pro", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["00ab"] = new RazerModel("Basilisk V3 Pro", DeviceKind.Mouse, true, 0x1F, "&mi_00"),
            ["00af"] = new RazerModel("Cobra Pro", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["00b3"] = new RazerModel("Naga V2 HyperSpeed", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["00b4"] = new RazerModel("Naga V2 Pro", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["0094"] = new RazerModel("Orochi V2", DeviceKind.Mouse, false, 0x1F, "&mi_00"),
            ["008f"] = new RazerModel("Naga Pro", DeviceKind.Mouse, false, 0x1F, "&mi_02"),
            ["0090"] = new RazerModel("Naga Pro", DeviceKind.Mouse, true, 0x1F, "&mi_02"),
            ["007c"] = new RazerModel("DeathAdder V2 Pro", DeviceKind.Mouse, false, 0x3F, "&mi_02"),
            ["007a"] = new RazerModel("Viper Ultimate", DeviceKind.Mouse, true, 0x3F, "&mi_02"),
            ["007b"] = new RazerModel("Viper Ultimate", DeviceKind.Mouse, false, 0x3F, "&mi_02"),
            ["0088"] = new RazerModel("Basilisk Ultimate", DeviceKind.Mouse, false, 0x3F, "&mi_02"),
            ["0072"] = new RazerModel("Mamba Wireless", DeviceKind.Mouse, false, 0x3F, "&mi_02"),
            // Wireless Keyboards
            ["024e"] = new RazerModel("BlackWidow V3 Pro", DeviceKind.Keyboard, false, 0x1F, "&mi_00"),
            ["0258"] = new RazerModel("BlackWidow V3 Mini HyperSpeed", DeviceKind.Keyboard, false, 0x1F, "&mi_00"),
            ["0271"] = new RazerModel("DeathStalker V2 Pro", DeviceKind.Keyboard, false, 0x1F, "&mi_00"),
            ["0296"] = new RazerModel("DeathStalker V2 Pro TKL", DeviceKind.Keyboard, false, 0x1F, "&mi_00"),
        };

        public string Id => "razer";
        public string DisplayName => "Razer 雷蛇无线外设";
        public string Category => "键鼠";
        public string CoverageSummary => "毒蝰 V2/V3/V4 Pro、炼狱蝰蛇 V2/V3/V4 Pro、巴塞利斯蛇、八岐大蛇、黑寡妇无线及通用 91B 协议";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var razerInterfaces = context.HidInterfaces.Where(i => i.MatchesVid("1532")).ToArray();
            DiagnosticsLog.Add($"Razer: HID interfaces={razerInterfaces.Length}");
            var handledContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (HidInterfaceInfo iface in razerInterfaces)
            {
                string container = ProtocolHelpers.DeviceUniqueKey(iface);
                if (handledContainers.Contains(container))
                {
                    continue;
                }

                bool hasModel = KnownPids.TryGetValue(iface.Pid, out RazerModel model);

                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: false);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps) || caps.FeatureLength != 91)
                {
                    continue;
                }

                if (hasModel)
                {
                    bool miMatch = iface.Path.Contains(model.PreferredMi, StringComparison.OrdinalIgnoreCase)
                        || (iface.Pid.Equals("00bf", StringComparison.OrdinalIgnoreCase) && iface.Path.Contains("&mi_03", StringComparison.OrdinalIgnoreCase) && caps.UsagePage >= 0xFF00);
                    if (!miMatch)
                    {
                        continue;
                    }
                }
                else
                {
                    // Generic Razer fallback: only probe MI_00 / MI_02 / MI_03 with 91-byte Feature Report
                    if (!iface.Path.Contains("&mi_00", StringComparison.OrdinalIgnoreCase)
                        && !iface.Path.Contains("&mi_02", StringComparison.OrdinalIgnoreCase)
                        && !iface.Path.Contains("&mi_03", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                byte[] txCandidates = hasModel ? new[] { model.TransactionId } : new byte[] { 0x1F, 0x3F, 0xFF };
                int? rawBattery = null;
                byte matchedTx = 0x1F;

                foreach (byte tx in txCandidates)
                {
                    rawBattery = QueryFeature(handle, command: 0x80, transaction: tx);
                    if (rawBattery.HasValue)
                    {
                        matchedTx = tx;
                        break;
                    }
                }

                if (!rawBattery.HasValue)
                {
                    continue;
                }

                int? chargingRaw = QueryFeature(handle, command: 0x84, transaction: matchedTx);
                bool charging = chargingRaw == 1;
                int percent = (rawBattery.Value * 100 + 127) / 255;

                string? usbName = HidNative.ReadProductName(iface.Path);
                string displayName = hasModel ? model.Name : ProtocolHelpers.CleanProductName(usbName, "Razer 无线外设");
                DeviceKind kind = hasModel ? model.Kind : InferKind(displayName);
                bool wired = hasModel && model.Wired;

                context.Claim(iface.Path);
                handledContainers.Add(container);

                ProtocolHelpers.AddOrPreferWired(output, new BatteryReading(
                    id: $"razer:{iface.Pid}:{container}",
                    name: displayName,
                    brand: "Razer",
                    protocolName: "Razer HID 91B",
                    kind: kind,
                    percent: percent,
                    isCharging: charging,
                    isEstimated: false,
                    statusText: charging ? "充电中" : "已读取",
                    linkText: wired ? "USB 有线" : "2.4 GHz"));
            }
        }

        private static DeviceKind InferKind(string name)
        {
            string lower = name.ToLowerInvariant();
            if (lower.Contains("blackwidow") || lower.Contains("deathstalker") || lower.Contains("keyboard"))
                return DeviceKind.Keyboard;
            if (lower.Contains("blackshark") || lower.Contains("barracuda") || lower.Contains("kraken") || lower.Contains("headset"))
                return DeviceKind.Headset;
            return DeviceKind.Mouse;
        }

        public static byte ComputeCrc(byte[] frame)
        {
            byte crc = 0;
            for (int i = 3; i <= 88; i++)
            {
                crc ^= frame[i];
            }
            return crc;
        }

        public static byte[] BuildRequest(byte command, byte transaction = 0x1F)
        {
            byte[] frame = new byte[91];
            frame[2] = transaction;
            frame[6] = 0x02;
            frame[7] = 0x07;
            frame[8] = command;
            frame[89] = ComputeCrc(frame);
            return frame;
        }

        public static int? ParseResponse(byte[] frame, byte command, byte transaction = 0x1F)
        {
            if (frame.Length != 91
                || frame[0] != 0x00
                || frame[1] != 0x02
                || frame[2] != transaction
                || frame[6] < 0x02
                || frame[7] != 0x07
                || frame[8] != command
                || frame[89] != ComputeCrc(frame))
            {
                return null;
            }
            return frame[10];
        }

        internal static int? QueryFeature(SafeFileHandle handle, byte command, byte transaction = 0x1F)
        {
            byte[] req = BuildRequest(command, transaction);
            if (!HidNative.HidD_SetFeature(handle, req, req.Length))
            {
                return null;
            }

            byte[] resp = new byte[91];
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Thread.Sleep(attempt == 0 ? 12 : 32);
                resp[0] = 0;
                if (!HidNative.HidD_GetFeature(handle, resp, resp.Length))
                {
                    return null;
                }
                if (resp[1] >= 3 && resp[7] == 0x07 && resp[8] == command)
                {
                    return null;
                }
                int? val = ParseResponse(resp, command, transaction);
                if (val.HasValue)
                {
                    return val;
                }
            }
            return null;
        }
    }
}
