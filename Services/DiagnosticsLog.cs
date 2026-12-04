using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;
using VoltDock.Native;

namespace VoltDock.Services
{
    public static class DiagnosticsLog
    {
        [ThreadStatic]
        private static List<string>? _lines;

        public static bool IsRecording => _lines != null;

        public static void BeginSession(string header)
        {
            _lines = new List<string> { header, $"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}" };
        }

        public static void Add(string message)
        {
            _lines?.Add(message);
        }

        public static bool WriteWithLog(SafeFileHandle handle, byte[] request, string stage, int timeoutMs = 220)
        {
            int written = HidNative.Transfer(handle, request, write: true, timeoutMs);
            Add($"{stage}: write {written}/{request.Length}");
            return written == request.Length;
        }

        public static List<string> EndSession()
        {
            var result = _lines ?? new List<string>();
            _lines = null;
            return result;
        }

        public static string FormatVidPidSet(IEnumerable<string?> identifiers)
        {
            var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var rx = new Regex(@"vid_([0-9a-f]{4})&pid_([0-9a-f]{4})", RegexOptions.IgnoreCase);
            foreach (string? raw in identifiers)
            {
                if (string.IsNullOrEmpty(raw))
                {
                    continue;
                }
                Match m = rx.Match(raw);
                if (m.Success)
                {
                    set.Add($"{m.Groups[1].Value}:{m.Groups[2].Value}".ToUpperInvariant());
                }
            }
            return set.Count == 0 ? "(none)" : string.Join(", ", set);
        }

        public static string RunAndWriteReport(string? outputPath = null)
        {
            string targetPath = outputPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VoltDock-Diagnostics.txt");
            BeginSession("VoltDock 2.0.0 - Peripheral Battery Diagnostics");
            try
            {
                var snapshot = new ScanContext(HidNative.Discover(), includeSystemBattery: true);
                Add($"HID interface count: {snapshot.HidInterfaces.Count}");
                Add($"HID VID:PIDs: {FormatVidPidSet(snapshot.HidPaths)}");
                Add($"USB VID:PIDs: {FormatVidPidSet(PnpNative.PresentNodes("USB").Select(PnpNative.InstanceId))}");
                Add($"Protocols registered: {ProtocolRegistry.All.Length}");

                foreach (IBatteryProtocol protocol in ProtocolRegistry.All)
                {
                    var found = new List<BatteryReading>();
                    Add(string.Empty);
                    Add($"[{protocol.Id}] {protocol.DisplayName} ({protocol.Category})");
                    try
                    {
                        protocol.Scan(snapshot, found);
                    }
                    catch (Exception ex)
                    {
                        Add($"  Scan error: {ex.GetType().Name}: {ex.Message}");
                    }
                    int validCount = found.Count(r => r.Percent.HasValue);
                    Add($"  Result: {validCount} reading(s)");
                    foreach (BatteryReading r in found)
                    {
                        Add($"    - {r.Brand} | {r.Name} | {r.DisplayPercent} | {r.StatusText} | {r.LinkText} | kind={r.Kind}");
                    }
                }

                List<string> lines = EndSession();
                File.WriteAllLines(targetPath, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                return targetPath;
            }
            catch
            {
                EndSession();
                throw;
            }
        }
    }
}
