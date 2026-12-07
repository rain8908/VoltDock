using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using VoltDock.Native;

namespace VoltDock.Services
{
    public enum SetupLaunchMode
    {
        NormalApp,
        Install,
        Uninstall
    }

    public enum InstallLayout
    {
        SingleFile,
        AppDir
    }

    public sealed class InstallOptions
    {
        public string InstallDir { get; set; } = InstallerEngine.GetDefaultInstallDir();
        public InstallLayout Layout { get; set; } = InstallLayout.SingleFile;
        public bool CreateDesktopShortcut { get; set; } = true;
        public bool CreateStartMenuShortcut { get; set; } = true;
        public bool LaunchAtLogin { get; set; } = true;
    }

    public enum ExistingInstallKind
    {
        ModernSetup,
        InnoSetup,
        Msi,
        StartupEntry
    }

    public sealed class ExistingInstallationInfo
    {
        public string InstallDir { get; init; } = string.Empty;
        public string Version { get; init; } = string.Empty;
        public ExistingInstallKind Kind { get; init; }
        public string UninstallString { get; init; } = string.Empty;
        public string ProductCode { get; init; } = string.Empty;
        public bool IsPerMachine { get; init; }
        public bool FromModernSetup => Kind == ExistingInstallKind.ModernSetup;
        internal string RegistryVersion { get; init; } = string.Empty;
        internal string BinaryPath { get; init; } = string.Empty;
        internal DateTime BinaryLastWriteUtc { get; init; }
    }

    public sealed class InstallerResult
    {
        public bool Success { get; init; }
        public string InstalledExePath { get; init; } = string.Empty;
        public string? ErrorMessage { get; init; }
        public string? WarningMessage { get; init; }
        public bool NeedsSelfDeleteOnExit { get; init; }
        public bool DeferredUninstallRegRemoval { get; init; }
        public string? SelfDeleteExePath { get; init; }
        public string? SelfDeleteAppSubDir { get; init; }
        public string? SelfDeleteDirPath { get; init; }
    }

    public static class InstallerEngine
    {
        public const string UninstallSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VoltDock";
        private const string UninstallRootSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        private const string UninstallWow64RootSubKey = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";
        private const string LegacyInnoGuidFragment = "8F4E2C1B-5A9D-4E73-9C12-6D3B8A4F1E02";
        private const string LegacyMsiSubKey = @"Software\VoltDock\MsiInstaller";
        private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "VoltDock";
        private const string LegacyPrefsSubKey = @"Software\VoltDock";
        public const string TargetExeName = "VoltDock.exe";

        private const uint MoveFileDelayUntilReboot = 0x00000004;
        private static readonly SemaphoreSlim OperationGate = new(1, 1);
        private static readonly string[] DevAdjacentWhitelist =
        {
            "VoltDock.dll",
            "VoltDock.deps.json",
            "VoltDock.runtimeconfig.json",
            "VoltDock.pdb"
        };

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileExW(string lpExistingFileName, string? lpNewFileName, uint dwFlags);

        public static SetupLaunchMode DetectLaunchMode(
            string[] args,
            string? processPath,
            Func<string?, bool>? hasEmbeddedOverlayProbe = null)
        {
            if (args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase)))
            {
                return SetupLaunchMode.Uninstall;
            }

            if (args.Any(a => string.Equals(a, "--setup", StringComparison.OrdinalIgnoreCase)
                || string.Equals(a, "--install", StringComparison.OrdinalIgnoreCase)))
            {
                return SetupLaunchMode.Install;
            }

            if (args.Any(a => string.Equals(a, "--portable", StringComparison.OrdinalIgnoreCase)
                || string.Equals(a, "--no-install", StringComparison.OrdinalIgnoreCase)))
            {
                return SetupLaunchMode.NormalApp;
            }

            if (!string.IsNullOrWhiteSpace(processPath))
            {
                string fileName = Path.GetFileName(processPath);
                string stem = Path.GetFileNameWithoutExtension(processPath);
                if (stem.Contains("portable", StringComparison.OrdinalIgnoreCase)
                    || stem.Contains("standalone", StringComparison.OrdinalIgnoreCase))
                {
                    return SetupLaunchMode.NormalApp;
                }

                if (stem.Contains("setup", StringComparison.OrdinalIgnoreCase)
                    || stem.Contains("installer", StringComparison.OrdinalIgnoreCase)
                    || stem.Contains("安装", StringComparison.Ordinal))
                {
                    return SetupLaunchMode.Install;
                }

                // Content-based fallback for renamed installer downloads (e.g. "VoltDock (1).exe").
                // Never trigger on installed "VoltDock.exe" so Single-File deployments always launch the app.
                if (!string.Equals(fileName, TargetExeName, StringComparison.OrdinalIgnoreCase))
                {
                    bool hasOverlay = hasEmbeddedOverlayProbe != null
                        ? hasEmbeddedOverlayProbe(processPath)
                        : SingleFileBundleExtractor.HasEmbeddedAppDirOverlay(processPath);
                    if (hasOverlay)
                    {
                        return SetupLaunchMode.Install;
                    }
                }
            }

            return SetupLaunchMode.NormalApp;
        }

        public static bool ValidateInstallDir(string? rawDir, out string? errorKey)
        {
            errorKey = null;
            if (string.IsNullOrWhiteSpace(rawDir))
            {
                errorKey = "setup.err_invalid_dir";
                return false;
            }

            string trimmed = rawDir.Trim();
            char[] invalidChars = Path.GetInvalidPathChars();
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (Array.IndexOf(invalidChars, c) >= 0 || c == '*' || c == '?' || c == '<' || c == '>' || c == '|' || c == '"')
                {
                    errorKey = "setup.err_dir_invalid_chars";
                    return false;
                }
            }

            if (!Path.IsPathFullyQualified(trimmed))
            {
                errorKey = "setup.err_dir_not_rooted";
                return false;
            }

            string full;
            try
            {
                full = Path.GetFullPath(trimmed).TrimEnd('\\', '/');
            }
            catch
            {
                errorKey = "setup.err_dir_invalid_chars";
                return false;
            }

            string? root = Path.GetPathRoot(full)?.TrimEnd('\\', '/');
            if (string.IsNullOrWhiteSpace(full) || string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            {
                errorKey = "setup.err_dir_root";
                return false;
            }

            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\', '/');
            if (!string.IsNullOrWhiteSpace(winDir)
                && (string.Equals(full, winDir, StringComparison.OrdinalIgnoreCase)
                    || full.StartsWith(winDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            {
                errorKey = "setup.err_dir_system";
                return false;
            }

            if (File.Exists(full))
            {
                errorKey = "setup.err_dir_is_file";
                return false;
            }

            return true;
        }

        public static string GetDefaultInstallDir()
        {
            string localPrograms = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "VoltDock");
            return localPrograms;
        }

        public static string NormalizeLegacyInstallDir(string? rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            string cleaned = rawPath.Trim().Trim('"').Trim();
            int commaIdx = cleaned.IndexOf(',');
            if (commaIdx > 0 && cleaned.EndsWith(",0", StringComparison.Ordinal))
            {
                cleaned = cleaned.Substring(0, commaIdx).Trim().Trim('"');
            }

            if (cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = Path.GetDirectoryName(cleaned) ?? string.Empty;
            }

            cleaned = cleaned.TrimEnd('\\', '/');
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                return string.Empty;
            }

            // If old appdir layout pointed to "<InstallRoot>\app", lift to "<InstallRoot>"
            string leaf = Path.GetFileName(cleaned);
            if (string.Equals(leaf, "app", StringComparison.OrdinalIgnoreCase))
            {
                string? parent = Path.GetDirectoryName(cleaned);
                if (!string.IsNullOrWhiteSpace(parent))
                {
                    cleaned = parent.TrimEnd('\\', '/');
                }
            }

            return cleaned;
        }

        public static ExistingInstallationInfo? DetectExistingInstallation()
        {
            try
            {
                var candidates = CollectRegistryInstallCandidates();
                string activeRunExe = ReadActiveRunExecutablePath();
                return SelectBestExistingInstallation(candidates, activeRunExe);
            }
            catch
            {
                // Ignore registry read failures
                return null;
            }
        }

        public static List<ExistingInstallationInfo> DetectAllLegacyInstallations()
        {
            var legacy = new List<ExistingInstallationInfo>();
            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var roots = new (RegistryKey Hive, string Path, bool PerMachine)[]
                {
                    (Registry.CurrentUser, UninstallRootSubKey, false),
                    (Registry.LocalMachine, UninstallRootSubKey, true),
                    (Registry.LocalMachine, UninstallWow64RootSubKey, true)
                };

                foreach (var (hive, rootPath, perMachine) in roots)
                {
                    foreach (ExistingInstallationInfo item in ScanUninstallRootAll(hive, rootPath, perMachine))
                    {
                        if (item.Kind != ExistingInstallKind.InnoSetup && item.Kind != ExistingInstallKind.Msi)
                        {
                            continue;
                        }

                        string dedup = !string.IsNullOrWhiteSpace(item.ProductCode)
                            ? $"msi:{item.ProductCode}"
                            : $"{item.Kind}:{item.IsPerMachine}:{item.UninstallString}";
                        if (seenKeys.Add(dedup))
                        {
                            legacy.Add(item);
                        }
                    }
                }
            }
            catch
            {
                // Ignore registry read failures
            }

            return legacy;
        }

        private static List<ExistingInstallationInfo> CollectRegistryInstallCandidates()
        {
            var candidates = new List<ExistingInstallationInfo>();

            // 1. Modern WPF Setup (HKCU)
            using (RegistryKey? modern = Registry.CurrentUser.OpenSubKey(UninstallSubKey))
            {
                if (modern != null)
                {
                    string loc = NormalizeLegacyInstallDir(modern.GetValue("InstallLocation") as string);
                    string regVer = NormalizeVersionString(modern.GetValue("DisplayVersion") as string);
                    if (!string.IsNullOrWhiteSpace(loc))
                    {
                        candidates.Add(new ExistingInstallationInfo
                        {
                            InstallDir = loc,
                            Version = regVer,
                            RegistryVersion = regVer,
                            Kind = ExistingInstallKind.ModernSetup,
                            UninstallString = modern.GetValue("UninstallString") as string ?? string.Empty,
                            IsPerMachine = false
                        });
                    }
                }
            }

            // 2. Scan Uninstall roots across HKCU, HKLM (64-bit), and HKLM (WOW6432Node) for Inno Setup / MSI / prior VoltDock installs
            var roots = new (RegistryKey Hive, string Path, bool PerMachine)[]
            {
                (Registry.CurrentUser, UninstallRootSubKey, false),
                (Registry.LocalMachine, UninstallRootSubKey, true),
                (Registry.LocalMachine, UninstallWow64RootSubKey, true)
            };

            foreach (var (hive, rootPath, perMachine) in roots)
            {
                candidates.AddRange(ScanUninstallRootAll(hive, rootPath, perMachine));
            }

            // 3. WiX MSI Remember Property (HKCU)
            using (RegistryKey? msi = Registry.CurrentUser.OpenSubKey(LegacyMsiSubKey))
            {
                if (msi != null)
                {
                    string loc = NormalizeLegacyInstallDir(msi.GetValue("InstallFolder") as string);
                    if (!string.IsNullOrWhiteSpace(loc))
                    {
                        candidates.Add(new ExistingInstallationInfo
                        {
                            InstallDir = loc,
                            Version = string.Empty,
                            RegistryVersion = string.Empty,
                            Kind = ExistingInstallKind.Msi,
                            IsPerMachine = false
                        });
                    }
                }
            }

            // 4. Fallback: Startup Run key
            string runExe = ReadActiveRunExecutablePath();
            if (!string.IsNullOrWhiteSpace(runExe))
            {
                string loc = NormalizeLegacyInstallDir(runExe);
                if (!string.IsNullOrWhiteSpace(loc))
                {
                    candidates.Add(new ExistingInstallationInfo
                    {
                        InstallDir = loc,
                        Version = string.Empty,
                        RegistryVersion = string.Empty,
                        Kind = ExistingInstallKind.StartupEntry,
                        IsPerMachine = false
                    });
                }
            }

            return candidates;
        }

        private static string ReadActiveRunExecutablePath()
        {
            try
            {
                using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunSubKey);
                if (run?.GetValue(RunValueName) is string runCmd && !string.IsNullOrWhiteSpace(runCmd))
                {
                    return ExtractExecutablePath(runCmd);
                }
            }
            catch
            {
                // Ignore Run key read failures
            }
            return string.Empty;
        }

        internal static ExistingInstallationInfo? SelectBestExistingInstallation(
            IEnumerable<ExistingInstallationInfo> rawCandidates,
            string? activeRunExePath = null,
            Func<string, (bool Exists, string Version, DateTime LastWriteUtc, string BinaryPath)>? diskProbe = null)
        {
            Func<string, (bool Exists, string Version, DateTime LastWriteUtc, string BinaryPath)> probe =
                diskProbe ?? (dir => ProbeInstalledBinaryOnDisk(dir, activeRunExePath));
            string normalizedRunDir = NormalizeLegacyInstallDir(activeRunExePath);
            var verified = new List<ExistingInstallationInfo>();

            foreach (ExistingInstallationInfo candidate in rawCandidates)
            {
                if (string.IsNullOrWhiteSpace(candidate.InstallDir))
                {
                    continue;
                }

                var disk = probe(candidate.InstallDir);
                if (!disk.Exists)
                {
                    // Skip orphaned/stale registry entries whose files were already uninstalled or deleted
                    continue;
                }

                string regVer = NormalizeVersionString(
                    !string.IsNullOrWhiteSpace(candidate.RegistryVersion) ? candidate.RegistryVersion : candidate.Version);
                string resolvedVer = !string.IsNullOrWhiteSpace(disk.Version) ? disk.Version : regVer;

                verified.Add(new ExistingInstallationInfo
                {
                    InstallDir = candidate.InstallDir,
                    Version = resolvedVer,
                    RegistryVersion = regVer,
                    Kind = candidate.Kind,
                    UninstallString = candidate.UninstallString,
                    ProductCode = candidate.ProductCode,
                    IsPerMachine = candidate.IsPerMachine,
                    BinaryPath = disk.BinaryPath,
                    BinaryLastWriteUtc = disk.LastWriteUtc
                });
            }

            if (verified.Count == 0)
            {
                return null;
            }

            // Pick the active on-disk installation:
            // 1. Newest actual binary on disk (tolerating 2-second timestamp jitter)
            // 2. Entry whose registry DisplayVersion actually matches the real on-disk version
            //    (avoids picking a stale HKCU ModernSetup entry when Inno/MSI later overwrote the same folder)
            // 3. Entry matching active HKCU\Run target
            // 4. Kind priority: ModernSetup > InnoSetup > Msi > StartupEntry
            DateTime newestWrite = verified.Max(v => v.BinaryLastWriteUtc);
            return verified
                .OrderByDescending(v => (newestWrite - v.BinaryLastWriteUtc).TotalSeconds <= 2.0 ? 1 : 0)
                .ThenByDescending(v => v.BinaryLastWriteUtc)
                .ThenByDescending(v => !string.IsNullOrWhiteSpace(v.RegistryVersion)
                    && string.Equals(v.RegistryVersion, v.Version, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenByDescending(v => !string.IsNullOrWhiteSpace(normalizedRunDir)
                    && string.Equals(v.InstallDir, normalizedRunDir, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenBy(v => v.Kind switch
                {
                    ExistingInstallKind.ModernSetup => 0,
                    ExistingInstallKind.InnoSetup => 1,
                    ExistingInstallKind.Msi => 2,
                    _ => 3
                })
                .First();
        }

        internal static (bool Exists, string Version, DateTime LastWriteUtc, string BinaryPath) ProbeInstalledBinaryOnDisk(
            string installDir,
            string? preferredExePath = null)
        {
            if (string.IsNullOrWhiteSpace(installDir))
            {
                return (false, string.Empty, DateTime.MinValue, string.Empty);
            }

            string appExe = Path.Combine(installDir, "app", TargetExeName);
            string rootExe = Path.Combine(installDir, TargetExeName);
            bool hasApp = File.Exists(appExe);
            bool hasRoot = File.Exists(rootExe);

            if (!hasApp && !hasRoot)
            {
                return (false, string.Empty, DateTime.MinValue, string.Empty);
            }

            static DateTime GetEffectiveDeployTimeUtc(string path)
            {
                DateTime write = File.GetLastWriteTimeUtc(path);
                DateTime create = File.GetCreationTimeUtc(path);
                return create > write ? create : write;
            }

            string chosenExe;
            DateTime chosenTime;
            if (hasApp && hasRoot)
            {
                if (!string.IsNullOrWhiteSpace(preferredExePath)
                    && string.Equals(Path.GetFullPath(preferredExePath), Path.GetFullPath(rootExe), StringComparison.OrdinalIgnoreCase))
                {
                    chosenExe = rootExe;
                    chosenTime = GetEffectiveDeployTimeUtc(rootExe);
                }
                else if (!string.IsNullOrWhiteSpace(preferredExePath)
                    && string.Equals(Path.GetFullPath(preferredExePath), Path.GetFullPath(appExe), StringComparison.OrdinalIgnoreCase))
                {
                    chosenExe = appExe;
                    chosenTime = GetEffectiveDeployTimeUtc(appExe);
                }
                else
                {
                    DateTime appTime = GetEffectiveDeployTimeUtc(appExe);
                    DateTime rootTime = GetEffectiveDeployTimeUtc(rootExe);
                    if (rootTime > appTime.AddSeconds(1))
                    {
                        chosenExe = rootExe;
                        chosenTime = rootTime;
                    }
                    else
                    {
                        chosenExe = appExe;
                        chosenTime = appTime;
                    }
                }
            }
            else if (hasApp)
            {
                chosenExe = appExe;
                chosenTime = GetEffectiveDeployTimeUtc(appExe);
            }
            else
            {
                chosenExe = rootExe;
                chosenTime = GetEffectiveDeployTimeUtc(rootExe);
            }

            string version = TryReadBinaryVersion(chosenExe);
            if (string.IsNullOrWhiteSpace(version))
            {
                string? dir = Path.GetDirectoryName(chosenExe);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    string siblingDll = Path.Combine(dir, "VoltDock.dll");
                    if (File.Exists(siblingDll))
                    {
                        version = TryReadBinaryVersion(siblingDll);
                    }
                }
            }

            return (true, version, chosenTime, chosenExe);
        }

        internal static string TryReadBinaryVersion(string filePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                {
                    return string.Empty;
                }

                FileVersionInfo info = FileVersionInfo.GetVersionInfo(filePath);
                string product = NormalizeVersionString(info.ProductVersion);
                if (!string.IsNullOrWhiteSpace(product))
                {
                    return product;
                }

                string fileVer = NormalizeVersionString(info.FileVersion);
                if (!string.IsNullOrWhiteSpace(fileVer))
                {
                    return fileVer;
                }
            }
            catch
            {
                // Ignore unreadable PE headers
            }

            return string.Empty;
        }

        internal static string NormalizeVersionString(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            string s = raw.Trim().TrimStart('v', 'V');
            int plusIdx = s.IndexOf('+');
            if (plusIdx >= 0)
            {
                s = s.Substring(0, plusIdx).Trim();
            }

            if (string.IsNullOrWhiteSpace(s))
            {
                return string.Empty;
            }

            string core = s;
            string pre = string.Empty;
            int dashIdx = s.IndexOf('-');
            if (dashIdx > 0)
            {
                core = s.Substring(0, dashIdx);
                pre = s.Substring(dashIdx);
            }

            if (Version.TryParse(core, out Version? parsed) && parsed != null)
            {
                if (parsed.Major == 0 && parsed.Minor == 0 && parsed.Build <= 0 && parsed.Revision <= 0)
                {
                    return string.Empty;
                }

                string formatted = parsed.Revision > 0
                    ? $"{parsed.Major}.{parsed.Minor}.{Math.Max(0, parsed.Build)}.{parsed.Revision}"
                    : $"{parsed.Major}.{parsed.Minor}.{Math.Max(0, parsed.Build)}";
                return formatted + pre;
            }

            return s;
        }

        private static List<ExistingInstallationInfo> ScanUninstallRootAll(RegistryKey hive, string rootSubKey, bool perMachine)
        {
            var results = new List<ExistingInstallationInfo>();
            using RegistryKey? root = hive.OpenSubKey(rootSubKey);
            if (root == null)
            {
                return results;
            }

            foreach (string subName in root.GetSubKeyNames())
            {
                if (!perMachine && string.Equals(subName, "VoltDock", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    using RegistryKey? sub = root.OpenSubKey(subName);
                    if (sub == null)
                    {
                        continue;
                    }

                    string displayName = sub.GetValue("DisplayName") as string ?? string.Empty;
                    bool nameMatches = displayName.StartsWith("VoltDock", StringComparison.OrdinalIgnoreCase);
                    bool guidMatches = subName.Contains(LegacyInnoGuidFragment, StringComparison.OrdinalIgnoreCase);
                    if (!nameMatches && !guidMatches)
                    {
                        continue;
                    }

                    string uninstStr = sub.GetValue("UninstallString") as string ?? string.Empty;
                    string loc = NormalizeLegacyInstallDir(sub.GetValue("InstallLocation") as string);
                    if (string.IsNullOrWhiteSpace(loc))
                    {
                        loc = NormalizeLegacyInstallDir(sub.GetValue("Inno Setup: App Path") as string);
                    }
                    if (string.IsNullOrWhiteSpace(loc))
                    {
                        loc = NormalizeLegacyInstallDir(sub.GetValue("DisplayIcon") as string);
                    }
                    if (string.IsNullOrWhiteSpace(loc) && !uninstStr.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
                    {
                        loc = NormalizeLegacyInstallDir(ExtractExecutablePath(uninstStr));
                    }

                    if (string.IsNullOrWhiteSpace(loc))
                    {
                        continue;
                    }

                    bool isInno = subName.EndsWith("_is1", StringComparison.OrdinalIgnoreCase)
                        || uninstStr.Contains("unins", StringComparison.OrdinalIgnoreCase);
                    bool isMsi = !isInno
                        && (uninstStr.Contains("msiexec", StringComparison.OrdinalIgnoreCase)
                            || Equals(sub.GetValue("WindowsInstaller"), 1));

                    string version = NormalizeVersionString(sub.GetValue("DisplayVersion") as string);
                    results.Add(new ExistingInstallationInfo
                    {
                        InstallDir = loc,
                        Version = version,
                        RegistryVersion = version,
                        Kind = isInno ? ExistingInstallKind.InnoSetup : (isMsi ? ExistingInstallKind.Msi : ExistingInstallKind.ModernSetup),
                        UninstallString = uninstStr,
                        ProductCode = isMsi && subName.StartsWith("{", StringComparison.Ordinal) ? subName : string.Empty,
                        IsPerMachine = perMachine
                    });
                }
                catch
                {
                    // Skip unreadable subkeys
                }
            }

            return results;
        }

        internal static string ExtractExecutablePath(string commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine))
            {
                return string.Empty;
            }

            string trimmed = commandLine.Trim();
            if (trimmed.StartsWith("\"", StringComparison.Ordinal))
            {
                int endQuote = trimmed.IndexOf('"', 1);
                return endQuote > 1 ? trimmed.Substring(1, endQuote - 1) : trimmed.Trim('"');
            }

            int exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx >= 0)
            {
                return trimmed.Substring(0, exeIdx + 4);
            }

            int spaceIdx = trimmed.IndexOf(' ');
            return spaceIdx > 0 ? trimmed.Substring(0, spaceIdx) : trimmed;
        }

        public static string ResolveInstalledDirForUninstall(string? processPath)
        {
            ExistingInstallationInfo? existing = DetectExistingInstallation();
            if (existing != null && !string.IsNullOrWhiteSpace(existing.InstallDir) && Directory.Exists(existing.InstallDir))
            {
                return existing.InstallDir;
            }

            string normalized = NormalizeLegacyInstallDir(processPath);
            if (!string.IsNullOrWhiteSpace(normalized) && Directory.Exists(normalized))
            {
                return normalized;
            }

            if (existing != null && !string.IsNullOrWhiteSpace(existing.InstallDir))
            {
                return existing.InstallDir;
            }

            return !string.IsNullOrWhiteSpace(normalized) ? normalized : GetDefaultInstallDir();
        }

        public static InstallLayout DetectDefaultInstallLayout(string? processPath)
        {
            return SingleFileBundleExtractor.HasEmbeddedAppDirOverlay(processPath)
                ? InstallLayout.AppDir
                : InstallLayout.SingleFile;
        }

        public static async Task<InstallerResult> InstallAsync(
            InstallOptions options,
            Action<int, string>? onProgress = null)
        {
            await OperationGate.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(() => InstallCore(
                    options,
                    sourceExeOverride: null,
                    desktopDirOverride: null,
                    startMenuDirOverride: null,
                    writeRegistry: true,
                    stopOtherProcesses: true,
                    onProgress)).ConfigureAwait(false);
            }
            finally
            {
                OperationGate.Release();
            }
        }

        internal static InstallerResult InstallCore(
            InstallOptions options,
            string? sourceExeOverride,
            string? desktopDirOverride,
            string? startMenuDirOverride,
            bool writeRegistry,
            bool stopOtherProcesses,
            Action<int, string>? onProgress)
        {
            string targetDir = string.Empty;
            try
            {
                if (!ValidateInstallDir(options.InstallDir, out string? dirErrKey))
                {
                    return new InstallerResult { Success = false, ErrorMessage = Localizer.T(dirErrKey ?? "setup.err_invalid_dir") };
                }

                targetDir = Path.GetFullPath(options.InstallDir.Trim()).TrimEnd('\\');
                string? sourceExe = sourceExeOverride ?? Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(sourceExe) || !File.Exists(sourceExe))
                {
                    return new InstallerResult { Success = false, ErrorMessage = Localizer.T("setup.err_source_missing") };
                }

                bool useAppDir = options.Layout == InstallLayout.AppDir
                    && SingleFileBundleExtractor.HasEmbeddedAppDirOverlay(sourceExe);
                string appSubDir = Path.Combine(targetDir, "app");
                string targetExe = useAppDir
                    ? Path.Combine(appSubDir, TargetExeName)
                    : Path.Combine(targetDir, TargetExeName);
                string workingDir = useAppDir ? appSubDir : targetDir;
                string rootShortcutLnk = Path.Combine(targetDir, "VoltDock.lnk");

                onProgress?.Invoke(15, Localizer.T("setup.step_stop_old"));
                if (stopOtherProcesses)
                {
                    StopOtherVoltDockProcesses();
                }

                if (writeRegistry)
                {
                    List<ExistingInstallationInfo> legacyInstalls = DetectAllLegacyInstallations();
                    if (legacyInstalls.Count > 0)
                    {
                        onProgress?.Invoke(26, Localizer.T("setup.step_migrate_old"));
                        foreach (ExistingInstallationInfo legacy in legacyInstalls)
                        {
                            MigrationOutcome mig = MigrateLegacyInstallation(legacy);
                            if (mig.UserCancelledUac)
                            {
                                return new InstallerResult
                                {
                                    Success = false,
                                    ErrorMessage = Localizer.T("setup.err_uac_cancelled")
                                };
                            }
                        }
                    }
                }

                onProgress?.Invoke(35, Localizer.T(useAppDir ? "setup.step_extract_appdir" : "setup.step_copy_files"));
                Directory.CreateDirectory(targetDir);

                if (useAppDir)
                {
                    // Transactional stage-then-swap: extract into app.new FIRST so any failure keeps existing install intact.
                    string stageDir = Path.Combine(targetDir, "app.new");
                    string backupDir = Path.Combine(targetDir, "app.old");
                    TryDeleteDirectoryRecursive(stageDir);
                    TryDeleteDirectoryRecursive(backupDir);

                    bool movedOld = false;
                    bool swappedNew = false;
                    try
                    {
                        SingleFileBundleExtractor.ExtractToAppDir(sourceExe, stageDir, pct =>
                        {
                            int mapped = 35 + (int)Math.Round(pct * 0.40);
                            onProgress?.Invoke(mapped, Localizer.Tf("setup.step_extract_appdir_pct", pct));
                        });

                        string stagedExe = Path.Combine(stageDir, TargetExeName);
                        if (!File.Exists(stagedExe) || new FileInfo(stagedExe).Length <= 0)
                        {
                            throw new InvalidDataException("Extracted AppDir payload is missing VoltDock.exe.");
                        }

                        if (Directory.Exists(appSubDir))
                        {
                            MoveDirectoryWithRetry(appSubDir, backupDir);
                            movedOld = true;
                        }

                        MoveDirectoryWithRetry(stageDir, appSubDir);
                        swappedNew = true;
                    }
                    catch
                    {
                        if (swappedNew && !Directory.Exists(stageDir) && Directory.Exists(appSubDir))
                        {
                            TryDeleteDirectoryRecursive(appSubDir);
                        }
                        if (movedOld && !Directory.Exists(appSubDir) && Directory.Exists(backupDir))
                        {
                            try { MoveDirectoryWithRetry(backupDir, appSubDir); } catch { }
                        }
                        TryDeleteDirectoryRecursive(stageDir);
                        throw;
                    }

                    // Only delete backup & prior root single-file/flat files AFTER the new app\ is live
                    TryDeleteDirectoryRecursive(backupDir);
                    string oldRootExe = Path.Combine(targetDir, TargetExeName);
                    if (!string.Equals(Path.GetFullPath(sourceExe), Path.GetFullPath(oldRootExe), StringComparison.OrdinalIgnoreCase))
                    {
                        TryDeleteFile(oldRootExe);
                        TryDeleteFile(Path.Combine(targetDir, "VoltDock.dll"));
                        TryDeleteFile(Path.Combine(targetDir, "VoltDock.deps.json"));
                        TryDeleteFile(Path.Combine(targetDir, "VoltDock.runtimeconfig.json"));
                    }

                    // Clean root shortcut pointing to app\VoltDock.exe
                    ShellLinkHelper.CreateShortcut(
                        rootShortcutLnk,
                        targetExe,
                        workingDirectory: appSubDir,
                        description: "VoltDock — Peripheral Battery Monitor",
                        iconPath: targetExe);
                }
                else
                {
                    bool sameFile = string.Equals(Path.GetFullPath(sourceExe), Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase);
                    string stagedExe = Path.Combine(targetDir, TargetExeName + ".new");
                    string backupExe = Path.Combine(targetDir, TargetExeName + ".bak");
                    string backupAppDir = Path.Combine(targetDir, "app.old");
                    TryDeleteFile(stagedExe);
                    TryDeleteFile(backupExe);
                    TryDeleteDirectoryRecursive(backupAppDir);

                    bool movedOldExe = false;
                    bool movedOldApp = false;
                    try
                    {
                        if (!sameFile)
                        {
                            CopyBinaryWithRetry(sourceExe, stagedExe);
                            if (!File.Exists(stagedExe) || new FileInfo(stagedExe).Length <= 0)
                            {
                                throw new IOException("Staged VoltDock executable is empty.");
                            }

                            if (File.Exists(targetExe))
                            {
                                MoveFileWithRetry(targetExe, backupExe);
                                movedOldExe = true;
                            }

                            MoveFileWithRetry(stagedExe, targetExe);

                            // If running from a non-single-file development build, mirror ONLY explicit whitelisted runtime files
                            string sourceDir = Path.GetDirectoryName(sourceExe) ?? string.Empty;
                            if (File.Exists(Path.Combine(sourceDir, "VoltDock.deps.json")))
                            {
                                foreach (string fileName in DevAdjacentWhitelist)
                                {
                                    string srcFile = Path.Combine(sourceDir, fileName);
                                    if (File.Exists(srcFile))
                                    {
                                        CopyBinaryWithRetry(srcFile, Path.Combine(targetDir, fileName));
                                    }
                                }
                            }
                        }

                        if (Directory.Exists(appSubDir))
                        {
                            MoveDirectoryWithRetry(appSubDir, backupAppDir);
                            movedOldApp = true;
                        }
                    }
                    catch
                    {
                        TryDeleteFile(stagedExe);
                        if (movedOldExe && File.Exists(backupExe))
                        {
                            try
                            {
                                TryDeleteFile(targetExe);
                                MoveFileWithRetry(backupExe, targetExe);
                            }
                            catch { }
                        }
                        if (movedOldApp && !Directory.Exists(appSubDir) && Directory.Exists(backupAppDir))
                        {
                            try { MoveDirectoryWithRetry(backupAppDir, appSubDir); } catch { }
                        }
                        throw;
                    }

                    // Clean backups & prior AppDir shortcut only after Single-File binary is live
                    TryDeleteFile(backupExe);
                    TryDeleteFile(rootShortcutLnk);
                    TryDeleteDirectoryRecursive(backupAppDir);
                }

                onProgress?.Invoke(78, Localizer.T("setup.step_shortcuts"));
                string desktopDir = desktopDirOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string startMenuDir = startMenuDirOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string desktopLnk = Path.Combine(desktopDir, "VoltDock.lnk");
                string startMenuLnk = Path.Combine(startMenuDir, "VoltDock.lnk");

                if (options.CreateDesktopShortcut)
                {
                    ShellLinkHelper.CreateShortcut(
                        desktopLnk,
                        targetExe,
                        workingDirectory: workingDir,
                        description: "VoltDock — Peripheral Battery Monitor",
                        iconPath: targetExe);
                }
                else
                {
                    TryDeleteFile(desktopLnk);
                }

                if (options.CreateStartMenuShortcut)
                {
                    ShellLinkHelper.CreateShortcut(
                        startMenuLnk,
                        targetExe,
                        workingDirectory: workingDir,
                        description: "VoltDock — Peripheral Battery Monitor",
                        iconPath: targetExe);
                }
                else
                {
                    TryDeleteFile(startMenuLnk);
                }

                onProgress?.Invoke(90, Localizer.T("setup.step_register"));
                if (writeRegistry)
                {
                    long totalBytes = useAppDir
                        ? ComputeDirectorySizeBytes(appSubDir)
                        : new FileInfo(targetExe).Length;
                    int sizeKb = Math.Max(1024, (int)(totalBytes / 1024L));
                    string version = UpdateChecker.GetCurrentVersionString();

                    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallSubKey))
                    {
                        key.SetValue("DisplayName", "VoltDock", RegistryValueKind.String);
                        key.SetValue("DisplayVersion", version, RegistryValueKind.String);
                        key.SetValue("Publisher", "rain8908", RegistryValueKind.String);
                        key.SetValue("DisplayIcon", $"{targetExe},0", RegistryValueKind.String);
                        key.SetValue("InstallLocation", targetDir, RegistryValueKind.String);
                        key.SetValue("InstallLayout", useAppDir ? "AppDir" : "SingleFile", RegistryValueKind.String);
                        key.SetValue("UninstallString", $"\"{targetExe}\" --uninstall", RegistryValueKind.String);
                        key.SetValue("QuietUninstallString", $"\"{targetExe}\" --uninstall --quiet", RegistryValueKind.String);
                        key.SetValue("URLInfoAbout", "https://github.com/rain8908/VoltDock", RegistryValueKind.String);
                        key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
                        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                        key.SetValue("DesktopShortcutPath", options.CreateDesktopShortcut ? desktopLnk : string.Empty, RegistryValueKind.String);
                        key.SetValue("StartMenuShortcutPath", options.CreateStartMenuShortcut ? startMenuLnk : string.Empty, RegistryValueKind.String);
                    }

                    using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(RunSubKey))
                    {
                        if (options.LaunchAtLogin)
                        {
                            runKey.SetValue(RunValueName, $"\"{targetExe}\"", RegistryValueKind.String);
                        }
                        else
                        {
                            runKey.DeleteValue(RunValueName, throwOnMissingValue: false);
                        }
                    }
                }

                onProgress?.Invoke(100, Localizer.T("setup.step_done"));
                return new InstallerResult
                {
                    Success = true,
                    InstalledExePath = targetExe
                };
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[InstallerEngine.InstallCore] {ex.GetType().Name}: {ex.Message}");
                return new InstallerResult
                {
                    Success = false,
                    ErrorMessage = FormatActionableInstallError(ex, targetDir)
                };
            }
        }

        private static string FormatActionableInstallError(Exception ex, string targetDir)
        {
            if (ex is UnauthorizedAccessException)
            {
                return Localizer.Tf("setup.err_access_denied_fmt", targetDir);
            }

            if (ex is InvalidDataException)
            {
                return Localizer.Tf("setup.err_corrupt_bundle_fmt", ex.Message);
            }

            if (ex is IOException ioEx)
            {
                int hr = ioEx.HResult & 0xFFFF;
                if (hr == 0x0070 || hr == 0x0027) // ERROR_DISK_FULL / ERROR_HANDLE_DISK_FULL
                {
                    return Localizer.Tf("setup.err_disk_full_fmt", targetDir);
                }
            }

            return ex.Message;
        }

        public static async Task<InstallerResult> UninstallAsync(
            string installDir,
            bool purgeUserData,
            Action<int, string>? onProgress = null)
        {
            await OperationGate.WaitAsync().ConfigureAwait(false);
            try
            {
                return await Task.Run(() => UninstallCore(
                    installDir,
                    purgeUserData,
                    desktopDirOverride: null,
                    startMenuDirOverride: null,
                    dataDirOverride: null,
                    touchRegistry: true,
                    stopOtherProcesses: true,
                    onProgress)).ConfigureAwait(false);
            }
            finally
            {
                OperationGate.Release();
            }
        }

        internal static InstallerResult UninstallCore(
            string installDir,
            bool purgeUserData,
            string? desktopDirOverride,
            string? startMenuDirOverride,
            string? dataDirOverride,
            bool touchRegistry,
            bool stopOtherProcesses,
            Action<int, string>? onProgress)
        {
            try
            {
                string targetDir = Path.GetFullPath(installDir.Trim()).TrimEnd('\\');
                bool dirExisted = Directory.Exists(targetDir);
                string rootExe = Path.Combine(targetDir, TargetExeName);
                string appSubDir = Path.Combine(targetDir, "app");
                string appExe = Path.Combine(appSubDir, TargetExeName);
                string rootLnk = Path.Combine(targetDir, "VoltDock.lnk");

                onProgress?.Invoke(20, Localizer.T("setup.step_stop_old"));
                if (stopOtherProcesses)
                {
                    StopOtherVoltDockProcesses();
                }

                onProgress?.Invoke(45, Localizer.T("setup.step_remove_shortcuts"));
                var shortcutPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string desktopDir = desktopDirOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string startMenuDir = startMenuDirOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                shortcutPaths.Add(Path.Combine(desktopDir, "VoltDock.lnk"));
                shortcutPaths.Add(Path.Combine(startMenuDir, "VoltDock.lnk"));
                shortcutPaths.Add(rootLnk);

                if (touchRegistry)
                {
                    try
                    {
                        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(UninstallSubKey);
                        if (key != null)
                        {
                            if (key.GetValue("DesktopShortcutPath") is string d && !string.IsNullOrWhiteSpace(d)) shortcutPaths.Add(d);
                            if (key.GetValue("StartMenuShortcutPath") is string s && !string.IsNullOrWhiteSpace(s)) shortcutPaths.Add(s);
                        }
                    }
                    catch (Exception ex)
                    {
                        DiagnosticsLog.Add($"[UninstallCore] Read uninstall shortcuts failed: {ex.Message}");
                    }
                }

                foreach (string lnk in shortcutPaths)
                {
                    TryDeleteFile(lnk);
                }

                if (purgeUserData)
                {
                    onProgress?.Invoke(65, Localizer.T("setup.step_remove_data"));
                    string dataDir = dataDirOverride ?? AppPreferences.DefaultDataDirectory;
                    TryDeleteDirectoryRecursive(dataDir);
                    if (touchRegistry)
                    {
                        try { Registry.CurrentUser.DeleteSubKeyTree(LegacyPrefsSubKey, throwOnMissingSubKey: false); } catch { }
                    }
                }

                // Always remove auto-start Run entry so the app will not restart on next sign-in
                if (touchRegistry)
                {
                    try
                    {
                        using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(RunSubKey, writable: true);
                        runKey?.DeleteValue(RunValueName, throwOnMissingValue: false);
                    }
                    catch (Exception ex)
                    {
                        DiagnosticsLog.Add($"[UninstallCore] Remove Run value failed: {ex.Message}");
                    }
                }

                onProgress?.Invoke(82, Localizer.T("setup.step_remove_files"));
                string? currentExe = Environment.ProcessPath;
                bool isSelfRoot = !string.IsNullOrWhiteSpace(currentExe)
                    && string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(rootExe), StringComparison.OrdinalIgnoreCase);
                bool isSelfAppDir = !string.IsNullOrWhiteSpace(currentExe)
                    && string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(appExe), StringComparison.OrdinalIgnoreCase);

                if (isSelfAppDir)
                {
                    TryDeleteFile(rootExe);
                    onProgress?.Invoke(100, Localizer.T("setup.step_uninstall_done"));
                    // Defer deleting Uninstall registry key until Program.cs confirms ScheduleSelfDelete succeeded
                    return new InstallerResult
                    {
                        Success = true,
                        InstalledExePath = appExe,
                        NeedsSelfDeleteOnExit = true,
                        DeferredUninstallRegRemoval = touchRegistry,
                        SelfDeleteExePath = appExe,
                        SelfDeleteAppSubDir = appSubDir,
                        SelfDeleteDirPath = targetDir
                    };
                }

                if (isSelfRoot)
                {
                    TryDeleteDirectoryRecursive(appSubDir);
                    onProgress?.Invoke(100, Localizer.T("setup.step_uninstall_done"));
                    return new InstallerResult
                    {
                        Success = true,
                        InstalledExePath = rootExe,
                        NeedsSelfDeleteOnExit = true,
                        DeferredUninstallRegRemoval = touchRegistry,
                        SelfDeleteExePath = rootExe,
                        SelfDeleteDirPath = targetDir
                    };
                }

                // Non-self uninstall: remove files FIRST, then remove Uninstall registry key only if binaries are gone
                TryDeleteFile(rootExe);
                TryDeleteDirectoryRecursive(appSubDir);
                TryDeleteDirectoryIfEmpty(targetDir);

                bool binariesStillPresent = File.Exists(rootExe) || File.Exists(appExe);
                if (binariesStillPresent)
                {
                    return new InstallerResult
                    {
                        Success = false,
                        InstalledExePath = File.Exists(appExe) ? appExe : rootExe,
                        ErrorMessage = Localizer.Tf("setup.err_uninstall_locked_fmt", targetDir)
                    };
                }

                onProgress?.Invoke(92, Localizer.T("setup.step_remove_reg"));
                if (touchRegistry)
                {
                    RemoveUninstallRegistration();
                }

                onProgress?.Invoke(100, Localizer.T("setup.step_uninstall_done"));
                return new InstallerResult
                {
                    Success = true,
                    InstalledExePath = File.Exists(appExe) ? appExe : rootExe,
                    WarningMessage = !dirExisted ? Localizer.T("setup.warn_dir_missing") : null
                };
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[InstallerEngine.UninstallCore] {ex.GetType().Name}: {ex.Message}");
                return new InstallerResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        }

        public static void RemoveUninstallRegistration()
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallSubKey, throwOnMissingSubKey: false);
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[InstallerEngine.RemoveUninstallRegistration] {ex.Message}");
            }
        }

        internal static string EscapeBatchQuotedPath(string path)
        {
            // Inside double quotes in a .cmd file, &, |, ^, <, > are treated literally by cmd.exe;
            // only double quotes and '%' variable expansion need sanitization.
            return path.Replace("\"", string.Empty).Replace("%", "%%");
        }

        public static bool ScheduleSelfDelete(string exePath, string installDir, string? appSubDir = null)
        {
            string? tempScript = null;
            try
            {
                string safeExe = EscapeBatchQuotedPath(exePath);
                string safeDir = EscapeBatchQuotedPath(installDir.TrimEnd('\\'));
                var sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine("chcp 65001 >nul");

                if (!string.IsNullOrWhiteSpace(appSubDir))
                {
                    string safeApp = EscapeBatchQuotedPath(appSubDir.TrimEnd('\\'));
                    sb.AppendLine("for /L %%i in (1,1,10) do (");
                    sb.AppendLine($"  rmdir /s /q \"{safeApp}\" >nul 2>&1");
                    sb.AppendLine($"  if not exist \"{safeApp}\" (");
                    sb.AppendLine($"    rmdir \"{safeDir}\" >nul 2>&1");
                    sb.AppendLine("    goto :done");
                    sb.AppendLine("  )");
                    sb.AppendLine("  ping -n 2 127.0.0.1 >nul");
                    sb.AppendLine(")");
                }
                else
                {
                    sb.AppendLine("for /L %%i in (1,1,8) do (");
                    sb.AppendLine($"  del /f /q \"{safeExe}\" >nul 2>&1");
                    sb.AppendLine($"  if not exist \"{safeExe}\" (");
                    sb.AppendLine($"    rmdir \"{safeDir}\" >nul 2>&1");
                    sb.AppendLine("    goto :done");
                    sb.AppendLine("  )");
                    sb.AppendLine("  ping -n 2 127.0.0.1 >nul");
                    sb.AppendLine(")");
                }

                sb.AppendLine(":done");
                sb.AppendLine("del /f /q \"%~f0\" >nul 2>&1");

                tempScript = Path.Combine(Path.GetTempPath(), $"VoltDock-cleanup-{Guid.NewGuid():N}.cmd");
                File.WriteAllText(tempScript, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                psi.ArgumentList.Add("/d");
                psi.ArgumentList.Add("/c");
                psi.ArgumentList.Add(tempScript);

                Process? proc = Process.Start(psi);
                if (proc != null)
                {
                    proc.Dispose();
                    return true;
                }
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[ScheduleSelfDelete] cmd launcher failed: {ex.Message}");
            }

            if (!string.IsNullOrEmpty(tempScript))
            {
                TryDeleteFile(tempScript);
            }

            // Fallback when cmd.exe is blocked by policy/AV: schedule delete-on-reboot via MoveFileExW
            return TryQueueDeleteOnReboot(exePath, installDir, appSubDir);
        }

        private static bool TryQueueDeleteOnReboot(string exePath, string installDir, string? appSubDir)
        {
            try
            {
                bool queuedAny = false;
                if (!string.IsNullOrWhiteSpace(appSubDir) && Directory.Exists(appSubDir))
                {
                    foreach (string file in Directory.EnumerateFiles(appSubDir, "*", SearchOption.AllDirectories))
                    {
                        if (MoveFileExW(file, null, MoveFileDelayUntilReboot))
                        {
                            queuedAny = true;
                        }
                    }
                    foreach (string sub in Directory.EnumerateDirectories(appSubDir, "*", SearchOption.AllDirectories)
                        .OrderByDescending(d => d.Length))
                    {
                        MoveFileExW(sub, null, MoveFileDelayUntilReboot);
                    }
                    MoveFileExW(appSubDir, null, MoveFileDelayUntilReboot);
                }
                else if (File.Exists(exePath))
                {
                    queuedAny = MoveFileExW(exePath, null, MoveFileDelayUntilReboot);
                }

                if (queuedAny)
                {
                    MoveFileExW(installDir.TrimEnd('\\'), null, MoveFileDelayUntilReboot);
                }
                return queuedAny;
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[ScheduleSelfDelete] MoveFileExW fallback failed: {ex.Message}");
                return false;
            }
        }

        private static long ComputeDirectorySizeBytes(string dirPath)
        {
            long total = 0;
            try
            {
                foreach (string file in Directory.EnumerateFiles(dirPath, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(file).Length; } catch { }
                }
            }
            catch { }
            return total;
        }

        public static void LaunchInstalledApp(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[LaunchInstalledApp] {ex.Message}");
            }
        }

        private readonly struct MigrationOutcome
        {
            public bool Succeeded { get; init; }
            public bool UserCancelledUac { get; init; }
        }

        private static MigrationOutcome MigrateLegacyInstallation(ExistingInstallationInfo existing)
        {
            try
            {
                if (existing.Kind == ExistingInstallKind.InnoSetup)
                {
                    string uninsExe = ExtractExecutablePath(existing.UninstallString);
                    if (!string.IsNullOrWhiteSpace(uninsExe) && File.Exists(uninsExe))
                    {
                        var psi = new ProcessStartInfo
                        {
                            FileName = uninsExe,
                            Arguments = "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES",
                            UseShellExecute = existing.IsPerMachine,
                            Verb = existing.IsPerMachine ? "runas" : string.Empty,
                            CreateNoWindow = !existing.IsPerMachine,
                            WindowStyle = ProcessWindowStyle.Hidden
                        };
                        using Process? proc = Process.Start(psi);
                        proc?.WaitForExit(15000);

                        // Inno uninstaller spawns a temporary child to delete unins000.exe; wait briefly for files to clear
                        for (int i = 0; i < 30 && File.Exists(uninsExe); i++)
                        {
                            Thread.Sleep(100);
                        }
                        Thread.Sleep(200);
                    }
                }
                else if (existing.Kind == ExistingInstallKind.Msi && !string.IsNullOrWhiteSpace(existing.ProductCode))
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "msiexec.exe",
                        Arguments = $"/x {existing.ProductCode} /qn /norestart",
                        UseShellExecute = existing.IsPerMachine,
                        Verb = existing.IsPerMachine ? "runas" : string.Empty,
                        CreateNoWindow = !existing.IsPerMachine,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    using Process? proc = Process.Start(psi);
                    proc?.WaitForExit(20000);
                }
                return new MigrationOutcome { Succeeded = true };
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED (user declined UAC)
            {
                DiagnosticsLog.Add($"[MigrateLegacyInstallation] User cancelled elevation for {existing.Kind}");
                return new MigrationOutcome { Succeeded = false, UserCancelledUac = true };
            }
            catch (Exception ex)
            {
                DiagnosticsLog.Add($"[MigrateLegacyInstallation] {existing.Kind} migration error: {ex.Message}");
                return new MigrationOutcome { Succeeded = false };
            }
        }

        private static void StopOtherVoltDockProcesses()
        {
            int selfPid = Environment.ProcessId;

            // 1. Prefer graceful shutdown via named event so running VoltDock flushes settings & disposes tray icon cleanly
            if (InstanceSignal.TrySignalGracefulExit())
            {
                for (int i = 0; i < 50; i++)
                {
                    if (!HasOtherRunningVoltDockProcess(selfPid))
                    {
                        return;
                    }
                    Thread.Sleep(100);
                }
            }

            // 2. Fallback: polite CloseMainWindow -> Kill only for verified VoltDock processes
            Process[] procs;
            try
            {
                procs = Process.GetProcessesByName("VoltDock");
            }
            catch
            {
                return;
            }

            foreach (Process p in procs)
            {
                try
                {
                    if (p.Id == selfPid || p.HasExited)
                    {
                        continue;
                    }

                    // Skip unrelated processes if MainModule is readable and does not end with VoltDock.exe
                    try
                    {
                        string? mainFile = p.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(mainFile)
                            && !string.Equals(Path.GetFileName(mainFile), TargetExeName, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                    }
                    catch
                    {
                        // Elevated or already-exiting process may disallow MainModule query; proceed safely
                    }

                    if (p.CloseMainWindow() && p.WaitForExit(2000))
                    {
                        continue;
                    }

                    if (!p.HasExited)
                    {
                        p.Kill(entireProcessTree: false);
                        p.WaitForExit(2000);
                    }
                }
                catch
                {
                    // Ignore inaccessible or already exited process
                }
                finally
                {
                    p.Dispose();
                }
            }
        }

        private static bool HasOtherRunningVoltDockProcess(int selfPid)
        {
            try
            {
                Process[] procs = Process.GetProcessesByName("VoltDock");
                bool anyOther = false;
                foreach (Process p in procs)
                {
                    try
                    {
                        if (p.Id != selfPid && !p.HasExited)
                        {
                            anyOther = true;
                        }
                    }
                    catch { }
                    finally
                    {
                        p.Dispose();
                    }
                }
                return anyOther;
            }
            catch
            {
                return false;
            }
        }

        private static void MoveFileWithRetry(string sourcePath, string destPath)
        {
            Exception? lastError = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    File.Move(sourcePath, destPath, overwrite: true);
                    return;
                }
                catch (IOException ex)
                {
                    lastError = ex;
                    Thread.Sleep(200);
                }
                catch (UnauthorizedAccessException ex)
                {
                    lastError = ex;
                    Thread.Sleep(200);
                }
            }

            throw lastError ?? new IOException($"Unable to move {sourcePath} to {destPath}");
        }

        private static void MoveDirectoryWithRetry(string sourceDir, string destDir)
        {
            Exception? lastError = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    Directory.Move(sourceDir, destDir);
                    return;
                }
                catch (IOException ex)
                {
                    lastError = ex;
                    Thread.Sleep(200);
                }
                catch (UnauthorizedAccessException ex)
                {
                    lastError = ex;
                    Thread.Sleep(200);
                }
            }

            throw lastError ?? new IOException($"Unable to move directory {sourceDir} to {destDir}");
        }

        private static void CopyBinaryWithRetry(string sourcePath, string destPath)
        {
            Exception? lastError = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    File.Copy(sourcePath, destPath, overwrite: true);
                    return;
                }
                catch (IOException ex)
                {
                    lastError = ex;
                    Thread.Sleep(250);
                }
                catch (UnauthorizedAccessException ex)
                {
                    lastError = ex;
                    Thread.Sleep(250);
                }
            }

            throw lastError ?? new IOException($"Unable to write {destPath}");
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Ignore delete errors
            }
        }

        private static void TryDeleteDirectoryRecursive(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch
            {
                // Ignore delete errors
            }
        }

        private static void TryDeleteDirectoryIfEmpty(string path)
        {
            try
            {
                if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                {
                    Directory.Delete(path, recursive: false);
                }
            }
            catch
            {
                // Keep directory if user placed other files in it
            }
        }
    }
}
