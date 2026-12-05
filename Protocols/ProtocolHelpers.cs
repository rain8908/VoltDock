using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;

namespace VoltDock.Protocols
{
    internal static class ProtocolHelpers
    {
        internal static byte[] BuildPaddedPacket(int size, params byte[] header)
        {
            byte[] packet = new byte[size];
            Array.Copy(header, packet, Math.Min(size, header.Length));
            return packet;
        }

        internal static int? ExchangeHid(
            SafeFileHandle handle,
            byte[] request,
            int inputLength,
            string label,
            Func<byte[], int, int?> parser,
            out byte[]? reply,
            int timeoutMs = 450)
        {
            reply = null;
            if (!DiagnosticsLog.WriteWithLog(handle, request, label))
            {
                return null;
            }
            return ReceiveHid(handle, inputLength, timeoutMs, label, parser, out reply);
        }

        internal static int? ReceiveHid(
            SafeFileHandle handle,
            int inputLength,
            int timeoutMs,
            string label,
            Func<byte[], int, int?> parser,
            out byte[]? reply)
        {
            byte[] buf = new byte[inputLength];
            var sw = Stopwatch.StartNew();
            int unmatched = 0;

            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                int remaining = Math.Max(1, timeoutMs - (int)sw.ElapsedMilliseconds);
                int read = HidNative.Transfer(handle, buf, write: false, remaining);
                if (read <= 0)
                {
                    break;
                }
                int? parsed = parser(buf, read);
                if (parsed.HasValue)
                {
                    reply = buf;
                    return parsed;
                }
                unmatched++;
            }

            DiagnosticsLog.Add($"{label}: no valid reply (unmatched={unmatched})");
            reply = null;
            return null;
        }

        internal static void DrainInput(SafeFileHandle handle, int inputLength, int maxFrames = 8)
        {
            if (inputLength <= 0) return;
            byte[] discard = new byte[inputLength];
            for (int i = 0; i < maxFrames; i++)
            {
                if (HidNative.Transfer(handle, discard, write: false, 15) <= 0)
                {
                    break;
                }
            }
        }

        internal static T? ExchangeFeature<T>(
            SafeFileHandle handle,
            byte[]? request,
            byte replyReportId,
            int featureLength,
            Func<byte[], T?> parser,
            int waitMs = 45,
            int attempts = 5) where T : struct
        {
            if (featureLength <= 0) return null;
            if (request != null && !HidNative.HidD_SetFeature(handle, request, request.Length))
            {
                return null;
            }

            byte[] reply = new byte[featureLength];
            for (int i = 0; i < Math.Max(1, attempts); i++)
            {
                if (waitMs > 0) Thread.Sleep(waitMs);
                Array.Clear(reply, 0, reply.Length);
                reply[0] = replyReportId;
                if (!HidNative.HidD_GetFeature(handle, reply, reply.Length))
                {
                    continue;
                }
                T? parsed = parser(reply);
                if (parsed.HasValue)
                {
                    return parsed;
                }
            }
            return null;
        }

        internal static T? ExchangeFeatureToInput<T>(
            SafeFileHandle handle,
            byte[] request,
            int inputLength,
            Func<byte[], int, T?> parser,
            int timeoutMs = 600) where T : struct
        {
            if (inputLength <= 0) return null;
            DrainInput(handle, inputLength);
            if (!HidNative.HidD_SetFeature(handle, request, request.Length))
            {
                return null;
            }
            return ReceiveTyped(handle, inputLength, timeoutMs, parser);
        }

        internal static T? ReceiveTyped<T>(
            SafeFileHandle handle,
            int inputLength,
            int timeoutMs,
            Func<byte[], int, T?> parser) where T : struct
        {
            if (inputLength <= 0) return null;
            byte[] buf = new byte[inputLength];
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                int remaining = Math.Max(1, timeoutMs - (int)sw.ElapsedMilliseconds);
                int read = HidNative.Transfer(handle, buf, write: false, Math.Min(remaining, 140));
                if (read <= 0)
                {
                    continue;
                }
                T? parsed = parser(buf, read);
                if (parsed.HasValue)
                {
                    return parsed;
                }
            }
            return null;
        }

        internal static int InterpolateVoltage(int millivolts, (int Mv, int Pct)[] curveDesc)
        {
            if (curveDesc.Length == 0) return 0;
            if (millivolts >= curveDesc[0].Mv) return curveDesc[0].Pct;
            if (millivolts <= curveDesc[^1].Mv) return curveDesc[^1].Pct;
            for (int i = 0; i < curveDesc.Length - 1; i++)
            {
                var hi = curveDesc[i];
                var lo = curveDesc[i + 1];
                if (millivolts <= hi.Mv && millivolts >= lo.Mv)
                {
                    double ratio = (double)(millivolts - lo.Mv) / Math.Max(1, hi.Mv - lo.Mv);
                    return Math.Clamp((int)Math.Round(lo.Pct + ratio * (hi.Pct - lo.Pct)), 0, 100);
                }
            }
            return 0;
        }

        internal static void AddOrPreferWired(List<BatteryReading> output, BatteryReading reading)
        {
            int idx = output.FindIndex(item => string.Equals(item.Id, reading.Id, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
            {
                output.Add(reading);
            }
            else if (reading.LinkText == "USB 有线")
            {
                output[idx] = reading;
            }
        }

        internal static string DeviceUniqueKey(HidInterfaceInfo iface)
        {
            return PnpNative.ContainerId(iface.DevNode) ?? iface.Path;
        }

        internal static string CleanProductName(string? rawName, string fallback)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return fallback;
            }
            string cleaned = rawName.Trim();
            if (cleaned.Length == 0
                || cleaned.Equals("USB Receiver", StringComparison.OrdinalIgnoreCase)
                || cleaned.Equals("2.4G Wireless Receiver", StringComparison.OrdinalIgnoreCase)
                || cleaned.Equals("HID-compliant mouse", StringComparison.OrdinalIgnoreCase)
                || cleaned.Equals("HID-compliant device", StringComparison.OrdinalIgnoreCase))
            {
                return fallback;
            }
            return cleaned;
        }

        // ---- Shared CompX 17-byte HID frame helpers (Report ID 0x08) ----

        internal static byte[] BuildCompXFrame(byte command)
        {
            byte[] frame = new byte[17];
            frame[0] = 0x08;
            frame[1] = command;
            frame[16] = ComputeCompXChecksum(frame);
            return frame;
        }

        internal static byte ComputeCompXChecksum(byte[] frame)
        {
            int sum = 0x55;
            for (int i = 0; i < 16; i++)
            {
                sum -= frame[i];
            }
            return (byte)sum;
        }

        internal static bool IsCompXReply(byte[] data, int count, byte command)
        {
            return count == 17
                && data[0] == 0x08
                && data[1] == command
                && data[16] == ComputeCompXChecksum(data);
        }

        internal static int? DecodeCompXBattery(byte[]? reply, out bool charging)
        {
            charging = false;
            if (reply == null || !IsCompXReply(reply, reply.Length, 0x04))
            {
                return null;
            }
            if (reply[6] > 100 || reply[7] > 1)
            {
                return null;
            }
            if (reply[6] == 0 && reply[7] == 0 && reply[8] == 0 && reply[9] == 0)
            {
                return null;
            }
            charging = reply[7] == 1;
            return reply[6];
        }

        internal static byte[]? ExchangeCompX(SafeFileHandle handle, byte[] request, bool interruptFirst = true)
        {
            return SendCompX(handle, request, controlTransfer: !interruptFirst)
                ?? SendCompX(handle, request, controlTransfer: interruptFirst);
        }

        private static byte[]? SendCompX(SafeFileHandle handle, byte[] request, bool controlTransfer)
        {
            bool sent = controlTransfer
                ? HidNative.HidD_SetOutputReport(handle, request, request.Length)
                : HidNative.Transfer(handle, request, write: true, 180) == request.Length;

            DiagnosticsLog.Add($"CompX {(controlTransfer ? "control" : "interrupt")} write: {(sent ? "ok" : "fail")}");
            if (!sent)
            {
                return null;
            }

            var sw = Stopwatch.StartNew();
            byte[] buf = new byte[17];
            int unmatched = 0;
            while (sw.ElapsedMilliseconds < 250)
            {
                int remaining = Math.Max(1, 250 - (int)sw.ElapsedMilliseconds);
                int read = HidNative.Transfer(handle, buf, write: false, remaining);
                if (read <= 0)
                {
                    break;
                }
                if (IsCompXReply(buf, read, request[1]))
                {
                    return buf;
                }
                unmatched++;
            }

            DiagnosticsLog.Add($"CompX: no matching reply (unmatched={unmatched})");
            return null;
        }
    }
}
