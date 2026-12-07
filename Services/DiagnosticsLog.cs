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
            string targetPath = outputPath ?? Path.Combine(AppPreferences.DefaultLogsDirectory, "VoltDock-Diagnostics.txt");
            string? targetDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }
            BeginSession($"VoltDock {UpdateChecker.GetCurrentVersionString()} - Peripheral Battery Diagnostics");
            try
            {
                var snapshot = new ScanContext(HidNative.Discover(), includeSystemBattery: true);
                Add($"HID interface count: {snapshot.HidInterfaces.Count}");
                Add($"HID VID:PIDs: {FormatVidPidSet(snapshot.HidPaths)}");
                Add($"USB VID:PIDs: {FormatVidPidSet(PnpNative.PresentNodes("USB").Select(PnpNative.InstanceId))}");
                Add($"Protocols registered: {ProtocolRegistry.All.Length}");
                DumpTaskbarLayout();
                DumpHidInventory(snapshot);
                DumpBluetoothInventory();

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

        private static void DumpTaskbarLayout()
        {
            Add(string.Empty);
            Add("[Taskbar Layout] (read-only Win32 + UIA geometry)");
            try
            {
                var primary = System.Windows.Forms.Screen.PrimaryScreen;
                if (primary == null)
                {
                    Add("  (no primary screen)");
                    return;
                }

                IntPtr taskbarHwnd = WindowNative.FindWindow("Shell_TrayWnd", null);
                double dpi = WindowNative.GetDpiScale(taskbarHwnd);
                Add($"  Screen: Bounds={primary.Bounds} WorkingArea={primary.WorkingArea} DPI={dpi:0.00}x");

                if (taskbarHwnd == IntPtr.Zero)
                {
                    Add("  Shell_TrayWnd: (not found)");
                    return;
                }

                var sampleSize = new System.Drawing.Size((int)Math.Round(90 * dpi), (int)Math.Round(30 * dpi));
                TaskbarBandSnapshot? band = TaskbarDockLocator.CaptureBand(primary.Bounds, sampleSize);
                if (band == null)
                {
                    Add("  CaptureBand: (null)");
                    return;
                }

                int marginPx = Math.Max(4, (int)Math.Round(7 * dpi));
                TaskbarBandSnapshot inspected = TaskbarDockLocator.InspectFreeSlot(band, sampleSize, marginPx);
                Add($"  Band={band.BandBounds} ExpandedTray={band.TrayBounds} SampleDock={inspected.DockPosition?.ToString() ?? "(fallback-float)"}");

                foreach (ChildWindowInfo child in WindowNative.EnumVisibleChildren(taskbarHwnd))
                {
                    Add($"  child: parent='{child.ParentClassName}' cls='{child.ClassName}' rect=[{child.Bounds.Left},{child.Bounds.Top}..{child.Bounds.Right},{child.Bounds.Bottom}] ({child.Bounds.Width}x{child.Bounds.Height})");
                }
            }
            catch (Exception ex)
            {
                Add($"  Taskbar inspect error: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static void DumpHidInventory(ScanContext snapshot)
        {
            Add(string.Empty);
            Add("[HID Inventory] (read-only descriptors)");
            if (snapshot.HidInterfaces.Count == 0)
            {
                Add("  (none)");
                return;
            }

            var miRx = new Regex(@"&(mi_[0-9a-f]{2}|col[0-9a-f]{2})", RegexOptions.IgnoreCase);
            foreach (HidInterfaceInfo iface in snapshot.HidInterfaces
                .OrderBy(i => i.Vid, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Pid, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Path, StringComparer.OrdinalIgnoreCase))
            {
                string vidPid = string.IsNullOrEmpty(iface.Vid)
                    ? "NON-USB"
                    : $"{iface.Vid.ToUpperInvariant()}:{iface.Pid.ToUpperInvariant()}";

                var tags = miRx.Matches(iface.Path).Select(m => m.Groups[1].Value.ToLowerInvariant()).ToList();
                string slot = tags.Count > 0 ? string.Join("/", tags) : "root";

                using SafeFileHandle handle = HidNative.Open(iface.Path, overlapped: false, metadataOnly: true);
                if (handle.IsInvalid || !HidNative.TryGetCaps(handle, out HidCapsInfo caps))
                {
                    Add($"  [{vidPid}] {slot} | (caps unavailable)");
                    continue;
                }

                string mfg = HidNative.ReadManufacturerName(iface.Path) ?? string.Empty;
                string prod = HidNative.ReadProductName(iface.Path) ?? string.Empty;
                string idSuffix = string.Empty;

                if (caps.UsagePage >= 0xFF00 || caps.UsagePage == 0x0006 || caps.UsagePage == 0x0084 || caps.UsagePage == 0x0085)
                {
                    string inIds = FormatReportIdList(HidNative.ListReportIds(handle, 0));
                    string outIds = FormatReportIdList(HidNative.ListReportIds(handle, 1));
                    string featIds = FormatReportIdList(HidNative.ListReportIds(handle, 2));
                    if (inIds.Length > 0 || outIds.Length > 0 || featIds.Length > 0)
                    {
                        idSuffix = $" | IDs: in=[{inIds}] out=[{outIds}] feat=[{featIds}]";
                    }
                }

                Add($"  [{vidPid}] {slot} | mfg='{mfg}' prod='{prod}' | UP=0x{caps.UsagePage:X4}:0x{caps.Usage:X4} in={caps.InputLength} out={caps.OutputLength} feat={caps.FeatureLength}{idSuffix}");
            }
        }

        private static void DumpBluetoothInventory()
        {
            Add(string.Empty);
            Add("[Bluetooth PnP Inventory] (read-only present nodes)");
            var grouped = new Dictionary<string, List<uint>>(StringComparer.OrdinalIgnoreCase);
            foreach (string bus in new[] { "BTHENUM", "BTHLE", "BTHLEDEVICE" })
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

            if (grouped.Count == 0)
            {
                Add("  (none)");
                return;
            }

            foreach (var entry in grouped.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
            {
                string? primaryName = null;
                string? fallbackName = null;
                int? battery = null;
                bool anyConnected = false;
                bool anyDisconnected = false;

                foreach (uint node in entry.Value)
                {
                    string? inst = PnpNative.InstanceId(node);
                    string? devName = PnpNative.DeviceName(node);
                    if (!string.IsNullOrEmpty(devName))
                    {
                        fallbackName ??= devName;
                        if (inst != null && (inst.StartsWith("BTHENUM\\DEV_", StringComparison.OrdinalIgnoreCase)
                            || inst.StartsWith("BTHLE\\DEV_", StringComparison.OrdinalIgnoreCase)))
                        {
                            primaryName = devName;
                        }
                    }

                    bool? conn = PnpNative.ReadConnected(node);
                    if (conn == true) anyConnected = true;
                    if (conn == false) anyDisconnected = true;

                    int? pct = PnpNative.ReadBatteryPercent(node);
                    if (pct.HasValue && (!battery.HasValue || conn == true))
                    {
                        battery = pct;
                    }
                }

                string name = primaryName ?? fallbackName ?? "(unnamed)";
                string battText = battery.HasValue ? $"{battery.Value}%" : "none";
                string connText = anyConnected ? "connected" : (anyDisconnected ? "disconnected" : "unknown");
                DeviceKind kind = Protocols.BluetoothPnpProtocol.InferDeviceKind(name);
                Add($"  '{name}' | state={connText} | battery={battText} | kind={kind} | nodes={entry.Value.Count}");
            }
        }

        private static string FormatReportIdList(byte[] ids)
        {
            if (ids.Length == 0)
            {
                return string.Empty;
            }
            return string.Join(",", ids.Select(id => $"0x{id:X2}"));
        }
    }
}
