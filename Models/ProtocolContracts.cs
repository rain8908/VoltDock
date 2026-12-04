using System;
using System.Collections.Generic;
using System.Linq;

namespace VoltDock.Models
{
    public sealed class HidInterfaceInfo
    {
        public string Path { get; }
        public uint DevNode { get; }
        public string Vid { get; }
        public string Pid { get; }

        public HidInterfaceInfo(string path, uint devNode)
        {
            Path = path;
            DevNode = devNode;
            (Vid, Pid) = ParseVidPid(path);
        }

        public bool Matches(string vid, string pid)
        {
            return string.Equals(Vid, vid, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Pid, pid, StringComparison.OrdinalIgnoreCase);
        }

        public bool MatchesVid(string vid)
        {
            return string.Equals(Vid, vid, StringComparison.OrdinalIgnoreCase);
        }

        public static (string Vid, string Pid) ParseVidPid(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return (string.Empty, string.Empty);
            }
            string lower = path.ToLowerInvariant();
            string vid = ExtractHex4(lower, "vid_");
            string pid = ExtractHex4(lower, "pid_");
            return (vid, pid);
        }

        private static string ExtractHex4(string text, string prefix)
        {
            int idx = text.IndexOf(prefix, StringComparison.Ordinal);
            if (idx < 0 || text.Length < idx + prefix.Length + 4)
            {
                return string.Empty;
            }
            return text.Substring(idx + prefix.Length, 4);
        }
    }

    public sealed class ScanContext
    {
        public IReadOnlyList<HidInterfaceInfo> HidInterfaces { get; }
        public IReadOnlyList<string> HidPaths { get; }
        public HashSet<string> ClaimedPaths { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool IncludeSystemBattery { get; }

        public ScanContext(List<HidInterfaceInfo> interfaces, bool includeSystemBattery)
        {
            HidInterfaces = interfaces;
            HidPaths = interfaces.Select(i => i.Path).ToList();
            IncludeSystemBattery = includeSystemBattery;
        }

        public void Claim(string path) => ClaimedPaths.Add(path);

        public bool IsClaimed(string path) => ClaimedPaths.Contains(path);
    }

    public interface IBatteryProtocol
    {
        string Id { get; }
        string DisplayName { get; }
        string Category { get; }
        string CoverageSummary { get; }
        void Scan(ScanContext context, List<BatteryReading> output);
    }
}
