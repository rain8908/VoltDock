using System;
using System.Collections.Generic;
using System.Diagnostics;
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
