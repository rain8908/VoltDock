using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    public sealed class LogitechHidppProtocol : IBatteryProtocol
    {
        private static readonly HashSet<string> ReceiverPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "c52b", "c532", "c539", "c53a", "c53d", "c53f", "c541", "c545", "c547", "c548", "c54d", "c54e"
        };

        private static readonly int[] MouseVoltageCurveMv =
        {
            3500, 3671, 3717, 3751, 3778, 3811, 3859, 3922, 3989, 4067, 4186
        };

        private static readonly int[] HeadsetVoltageCurveMv =
        {
            3399, 3543, 3579, 3611, 3640, 3674, 3712, 3757, 3820, 3937, 4030
        };

        private static byte _swId = 7;

        public string Id => "logitech-hidpp";
        public string DisplayName => "Logitech HID++ 2.0";
        public string Category => "键鼠 / 耳机";
        public string CoverageSummary => "Lightspeed / Bolt / Unifying 接收器及 USB 直连设备 (GPW / G915 X / MX Master / G733 等)";

        public void Scan(ScanContext context, List<BatteryReading> output)
        {
            var seenReceivers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (HidInterfaceInfo iface in context.HidInterfaces.Where(i => i.MatchesVid("046d")))
            {
                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    continue;
                }

                bool validLongChannel = caps.InputLength == 20 && caps.OutputLength == 20
                    && ((caps.UsagePage == 0xFF00 && caps.Usage == 0x0002)
                        || (caps.UsagePage == 0xFF43 && (caps.Usage == 0x0602 || caps.Usage == 0x0202)));

                if (!validLongChannel)
                {
                    continue;
                }

                string containerKey = ProtocolHelpers.DeviceUniqueKey(iface);
                if (seenReceivers.Contains(containerKey))
                {
                    continue;
                }

                bool isReceiver = ReceiverPids.Contains(iface.Pid);
                byte[] slots = isReceiver ? new byte[] { 1, 2, 3, 4, 5, 6 } : new byte[] { 0xFF, 1 };
                bool foundAny = false;

                foreach (byte slot in slots)
                {
                    string? name = ReadDeviceName(handle, slot);
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    BatteryReading? reading = ReadDeviceBattery(handle, slot, containerKey, name, isReceiver);
                    if (reading != null && (reading.Percent.HasValue || IsG915X(name)))
                    {
                        output.Add(reading);
                        foundAny = true;
                        DiagnosticsLog.Add($"Logitech HID++: {reading.Name} => {reading.DisplayPercent} ({reading.StatusText})");
                    }

                    if (!isReceiver && foundAny)
                    {
                        break;
                    }
                }

                if (foundAny)
                {
                    seenReceivers.Add(containerKey);
                    context.Claim(iface.Path);
                }
            }
        }

        public static bool IsG915X(string? name)
        {
            return !string.IsNullOrWhiteSpace(name)
                && name.Replace(" ", "").IndexOf("G915X", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string? ReadDeviceName(SafeFileHandle handle, byte deviceIndex)
        {
            byte featureIdx = FindFeatureIndex(handle, deviceIndex, 0x0005);
            if (featureIdx == 0)
            {
                return null;
            }

            byte[]? lenResp = SendHidpp(handle, deviceIndex, featureIdx, 0x00);
            if (lenResp == null || lenResp[4] == 0 || lenResp[4] > 96)
            {
                return null;
            }

            int totalLen = lenResp[4];
            var bytes = new List<byte>(totalLen);
            while (bytes.Count < totalLen)
            {
                byte[]? chunk = SendHidpp(handle, deviceIndex, featureIdx, 0x10, (byte)bytes.Count);
                if (chunk == null)
                {
                    return null;
                }
                int take = Math.Min(totalLen - bytes.Count, chunk[0] == 0x11 ? 16 : 3);
                if (take <= 0 || chunk.Length < 4 + take)
                {
                    return null;
                }
                bytes.AddRange(chunk.Skip(4).Take(take));
            }

            return Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\0').Trim();
        }

        private static BatteryReading ReadDeviceBattery(SafeFileHandle handle, byte deviceIndex, string receiverKey, string name, bool isReceiver)
        {
            int? percent = null;
            bool charging = false;
            bool estimated = false;

            // 1) Feature 0x1004: Unified Battery
            byte unified = FindFeatureIndex(handle, deviceIndex, 0x1004);
            if (unified != 0)
            {
                byte[]? capResp = SendHidpp(handle, deviceIndex, unified, 0x00);
                if (capResp != null && (capResp[5] & 0x02) != 0)
                {
                    byte[]? statusResp = SendHidpp(handle, deviceIndex, unified, 0x10);
                    if (statusResp != null && statusResp[4] <= 100)
                    {
                        percent = statusResp[4];
                        charging = statusResp[6] == 1 || statusResp[6] == 2;
                    }
                }
            }

            // 2) Feature 0x1000: Legacy Battery Level Status
            if (!percent.HasValue)
            {
                byte legacy = FindFeatureIndex(handle, deviceIndex, 0x1000);
                if (legacy != 0)
                {
                    byte[]? capResp = SendHidpp(handle, deviceIndex, legacy, 0x10);
                    if (capResp != null && capResp[4] >= 10 && (capResp[5] & 0x02) != 0)
                    {
                        byte[]? statusResp = SendHidpp(handle, deviceIndex, legacy, 0x00);
                        if (statusResp != null)
                        {
                            percent = DecodeLegacyPercent(statusResp[4], statusResp[6]);
                            charging = statusResp[6] == 1 || statusResp[6] == 2 || statusResp[6] == 4;
                        }
                    }
                }
            }

            DeviceKind kind = ResolveDeviceKind(handle, deviceIndex, name);

            // 3) Feature 0x1001 (Battery Voltage) or 0x1F20 (Headset ADC Measurement)
            if (!percent.HasValue)
            {
                ushort voltageFeature = kind == DeviceKind.Headset ? (ushort)0x1F20 : (ushort)0x1001;
                byte idx = FindFeatureIndex(handle, deviceIndex, voltageFeature);
                byte[]? voltResp = idx == 0 ? null : SendHidpp(handle, deviceIndex, idx, 0x00);
                if (voltResp != null)
                {
                    int mv = (voltResp[4] << 8) | voltResp[5];
                    bool isHeadset = kind == DeviceKind.Headset;
                    bool isFull = isHeadset ? voltResp[6] == 7 : (voltResp[6] & 0x87) == 0x81;
                    charging = isHeadset ? voltResp[6] == 3 : (voltResp[6] & 0x87) == 0x80;

                    if (isFull)
                    {
                        percent = 100;
                    }
                    else if (!charging && (isHeadset ? voltResp[6] == 1 : (voltResp[6] & 0x80) == 0))
                    {
                        percent = EstimateFromMillivolts(mv, isHeadset);
                        estimated = percent.HasValue;
                    }
                }
            }

            string displayName = IsG915X(name) && name.IndexOf("TKL", StringComparison.OrdinalIgnoreCase) >= 0
                ? "G915 X LIGHTSPEED TKL"
                : name;

            string status = charging
                ? "充电中"
                : percent.HasValue
                    ? (estimated ? "电量估算" : "已读取")
                    : "暂时读不到电量";

            return new BatteryReading(
                id: $"logitech:{receiverKey.ToLowerInvariant()}:{deviceIndex}",
                name: displayName,
                brand: "Logitech",
                protocolName: "HID++ 2.0",
                kind: kind,
                percent: percent,
                isCharging: charging,
                isEstimated: estimated,
                statusText: status,
                linkText: isReceiver ? "LIGHTSPEED / 接收器" : "USB");
        }

        private static DeviceKind ResolveDeviceKind(SafeFileHandle handle, byte deviceIndex, string name)
        {
            if (IsG915X(name)) return DeviceKind.Keyboard;
            string[] headsetHints = { "headset", "G533", "G633", "G635", "G733", "G933", "G935", "PRO X", "A50", "G435" };
            if (headsetHints.Any(h => name.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return DeviceKind.Headset;
            }

            byte nameFeat = FindFeatureIndex(handle, deviceIndex, 0x0005);
            byte[]? typeResp = nameFeat == 0 ? null : SendHidpp(handle, deviceIndex, nameFeat, 0x20);
            if (typeResp != null)
            {
                if (typeResp[4] == 0) return DeviceKind.Keyboard;
                if (typeResp[4] == 3) return DeviceKind.Mouse;
                if (typeResp[4] == 8) return DeviceKind.Headset;
            }

            if (name.IndexOf("keyboard", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("keys", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return DeviceKind.Keyboard;
            }
            if (name.IndexOf("mouse", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("superlight", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("master", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return DeviceKind.Mouse;
            }
            return DeviceKind.Generic;
        }

        public static int? EstimateFromMillivolts(int millivolts, bool isHeadset)
        {
            if (millivolts < 3250 || millivolts > 4500)
            {
                return null;
            }
            int[] curve = isHeadset ? HeadsetVoltageCurveMv : MouseVoltageCurveMv;
            for (int i = 1; i < curve.Length; i++)
            {
                if (millivolts <= curve[i])
                {
                    return (i - 1) * 10 + Math.Max(0, (millivolts - curve[i - 1]) * 10 / (curve[i] - curve[i - 1]));
                }
            }
            return 100;
        }

        public static int? DecodeLegacyPercent(byte capacity, byte status)
        {
            if (status == 3) return 100;
            if (status == 0 && capacity <= 100) return capacity;
            return null;
        }

        private static byte FindFeatureIndex(SafeFileHandle handle, byte deviceIndex, ushort featureId)
        {
            byte[]? resp = SendHidpp(handle, deviceIndex, 0x00, 0x00, (byte)(featureId >> 8), (byte)(featureId & 0xFF));
            return resp != null ? resp[4] : (byte)0;
        }

        private static byte[]? SendHidpp(SafeFileHandle handle, byte deviceIndex, byte featureIndex, byte functionNib, params byte[] payload)
        {
            _swId = _swId >= 14 ? (byte)7 : (byte)(_swId + 1);
            byte fnSw = (byte)(functionNib | _swId);
            byte[] request = new byte[20];
            request[0] = 0x11;
            request[1] = deviceIndex;
            request[2] = featureIndex;
            request[3] = fnSw;
            Buffer.BlockCopy(payload, 0, request, 4, Math.Min(payload.Length, 16));

            if (HidNative.Transfer(handle, request, write: true, 200) != request.Length)
            {
                return null;
            }

            var sw = Stopwatch.StartNew();
            byte[] response = new byte[20];
            while (sw.ElapsedMilliseconds < 280)
            {
                int remaining = Math.Max(1, 280 - (int)sw.ElapsedMilliseconds);
                int read = HidNative.Transfer(handle, response, write: false, remaining);
                if (read <= 0)
                {
                    return null;
                }
                int match = MatchHidppResponse(response, read, deviceIndex, featureIndex, fnSw);
                if (match > 0) return response;
                if (match < 0) return null;
            }
            return null;
        }

        public static int MatchHidppResponse(byte[] report, int count, byte deviceIndex, byte featureIndex, byte fnSw)
        {
            if (count < 7 || report[1] != deviceIndex || (report[0] != 0x10 && (report[0] != 0x11 || count < 20)))
            {
                return 0;
            }
            if ((report[2] == 0xFF || report[2] == 0x8F) && report[3] == featureIndex && report[4] == fnSw)
            {
                return -1;
            }
            return (report[2] == featureIndex && report[3] == fnSw) ? 1 : 0;
        }
    }
}
