using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
        public bool NeedsSelfDeleteOnExit { get; init; }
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

        public static SetupLaunchMode DetectLaunchMode(string[] args, string? processPath)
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

            if (!string.IsNullOrWhiteSpace(processPath))
            {
                string stem = Path.GetFileNameWithoutExtension(processPath);
                if (!stem.Contains("portable", StringComparison.OrdinalIgnoreCase)
                    && !stem.Contains("standalone", StringComparison.OrdinalIgnoreCase)
                    && (stem.Contains("setup", StringComparison.OrdinalIgnoreCase)
                        || stem.Contains("installer", StringComparison.OrdinalIgnoreCase)
                        || stem.Contains("安装", StringComparison.Ordinal)))
                {
                    return SetupLaunchMode.Install;
                }
            }

            return SetupLaunchMode.NormalApp;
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
            if (existing != null && !string.IsNullOrWhiteSpace(existing.InstallDir))
            {
                return existing.InstallDir;
            }

            string normalized = NormalizeLegacyInstallDir(processPath);
            return string.IsNullOrWhiteSpace(normalized) ? GetDefaultInstallDir() : normalized;
        }

        public static InstallLayout DetectDefaultInstallLayout(string? processPath)
        {
            return SingleFileBundleExtractor.HasEmbeddedAppDirOverlay(processPath)
                ? InstallLayout.AppDir
                : InstallLayout.SingleFile;
        }

        public static Task<InstallerResult> InstallAsync(
            InstallOptions options,
            Action<int, string>? onProgress = null)
        {
            return Task.Run(() => InstallCore(
                options,
                sourceExeOverride: null,
                desktopDirOverride: null,
                startMenuDirOverride: null,
                writeRegistry: true,
                stopOtherProcesses: true,
                onProgress));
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
            try
            {
                if (string.IsNullOrWhiteSpace(options.InstallDir))
                {
                    return new InstallerResult { Success = false, ErrorMessage = Localizer.T("setup.err_invalid_dir") };
                }

                string targetDir = Path.GetFullPath(options.InstallDir.Trim()).TrimEnd('\\');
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
                            MigrateLegacyInstallation(legacy);
                        }
                    }
                }

                onProgress?.Invoke(35, Localizer.T(useAppDir ? "setup.step_extract_appdir" : "setup.step_copy_files"));
                Directory.CreateDirectory(targetDir);

                if (useAppDir)
                {
                    // Clean up prior root single-file/flat files if user switched from SingleFile or flat Inno -> AppDir
                    string oldRootExe = Path.Combine(targetDir, TargetExeName);
                    if (!string.Equals(Path.GetFullPath(sourceExe), Path.GetFullPath(oldRootExe), StringComparison.OrdinalIgnoreCase))
                    {
                        TryDeleteFile(oldRootExe);
                        TryDeleteFile(Path.Combine(targetDir, "VoltDock.dll"));
                        TryDeleteFile(Path.Combine(targetDir, "VoltDock.deps.json"));
                        TryDeleteFile(Path.Combine(targetDir, "VoltDock.runtimeconfig.json"));
                    }

                    // Extract fresh app\ subfolder directly from our own .NET 10 single-file bundle + host/CLR overlay
                    TryDeleteDirectoryRecursive(appSubDir);
                    SingleFileBundleExtractor.ExtractToAppDir(sourceExe, appSubDir, pct =>
                    {
                        int mapped = 35 + (int)Math.Round(pct * 0.40);
                        onProgress?.Invoke(mapped, Localizer.Tf("setup.step_extract_appdir_pct", pct));
                    });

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
                    // Clean up prior app\ subfolder & root shortcut if user switched from AppDir -> SingleFile
                    TryDeleteFile(rootShortcutLnk);
                    TryDeleteDirectoryRecursive(appSubDir);

                    bool sameFile = string.Equals(Path.GetFullPath(sourceExe), Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase);
                    if (!sameFile)
                    {
                        CopyBinaryWithRetry(sourceExe, targetExe);

                        // If running from a non-single-file development build, also mirror adjacent runtime files
                        string sourceDir = Path.GetDirectoryName(sourceExe) ?? string.Empty;
                        string depsFile = Path.Combine(sourceDir, "VoltDock.deps.json");
                        if (File.Exists(depsFile))
                        {
                            foreach (string srcFile in Directory.EnumerateFiles(sourceDir))
                            {
                                string fileName = Path.GetFileName(srcFile);
                                if (string.Equals(fileName, Path.GetFileName(sourceExe), StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }
                                string destFile = Path.Combine(targetDir, fileName);
                                File.Copy(srcFile, destFile, overwrite: true);
                            }
                        }
                    }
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
                return new InstallerResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        }

        public static Task<InstallerResult> UninstallAsync(
            string installDir,
            bool purgeUserData,
            Action<int, string>? onProgress = null)
        {
            return Task.Run(() => UninstallCore(
                installDir,
                purgeUserData,
                desktopDirOverride: null,
                startMenuDirOverride: null,
                dataDirOverride: null,
                touchRegistry: true,
                stopOtherProcesses: true,
                onProgress));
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
                    catch
                    {
                        // Ignore registry read failures
                    }
                }

                foreach (string lnk in shortcutPaths)
                {
                    TryDeleteFile(lnk);
                }

                onProgress?.Invoke(65, Localizer.T("setup.step_remove_reg"));
                if (touchRegistry)
                {
                    try
                    {
                        using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(RunSubKey, writable: true);
                        runKey?.DeleteValue(RunValueName, throwOnMissingValue: false);
                    }
                    catch { }

                    try
                    {
                        Registry.CurrentUser.DeleteSubKeyTree(UninstallSubKey, throwOnMissingSubKey: false);
                    }
                    catch { }
                }

                if (purgeUserData)
                {
                    onProgress?.Invoke(80, Localizer.T("setup.step_remove_data"));
                    string dataDir = dataDirOverride ?? AppPreferences.DefaultDataDirectory;
                    TryDeleteDirectoryRecursive(dataDir);
                    if (touchRegistry)
                    {
                        try { Registry.CurrentUser.DeleteSubKeyTree(LegacyPrefsSubKey, throwOnMissingSubKey: false); } catch { }
                    }
                }

                onProgress?.Invoke(92, Localizer.T("setup.step_remove_files"));
                string? currentExe = Environment.ProcessPath;
                bool isSelfRoot = !string.IsNullOrWhiteSpace(currentExe)
                    && string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(rootExe), StringComparison.OrdinalIgnoreCase);
                bool isSelfAppDir = !string.IsNullOrWhiteSpace(currentExe)
                    && string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(appExe), StringComparison.OrdinalIgnoreCase);

                if (isSelfAppDir)
                {
                    TryDeleteFile(rootExe);
                    onProgress?.Invoke(100, Localizer.T("setup.step_uninstall_done"));
                    return new InstallerResult
                    {
                        Success = true,
                        InstalledExePath = appExe,
                        NeedsSelfDeleteOnExit = true,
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
                        SelfDeleteExePath = rootExe,
                        SelfDeleteDirPath = targetDir
                    };
                }

                TryDeleteFile(rootExe);
                TryDeleteDirectoryRecursive(appSubDir);
                TryDeleteDirectoryIfEmpty(targetDir);

                onProgress?.Invoke(100, Localizer.T("setup.step_uninstall_done"));
                return new InstallerResult
                {
                    Success = true,
                    InstalledExePath = File.Exists(appExe) ? appExe : rootExe
                };
            }
            catch (Exception ex)
            {
                return new InstallerResult
                {
                    Success = false,
                    ErrorMessage = ex.Message
                };
            }
        }

        public static void ScheduleSelfDelete(string exePath, string installDir, string? appSubDir = null)
        {
            try
            {
                string safeExe = exePath.Replace("\"", string.Empty);
                string safeDir = installDir.TrimEnd('\\').Replace("\"", string.Empty);
                string cmd;
                if (!string.IsNullOrWhiteSpace(appSubDir))
                {
                    string safeApp = appSubDir.TrimEnd('\\').Replace("\"", string.Empty);
                    // Retry up to 8 seconds until app\VoltDock.exe unlocks, delete app\ subtree, and remove installDir ONLY if empty.
                    cmd = $"/d /c \"for /L %i in (1,1,8) do (rmdir /s /q \"{safeApp}\" >nul 2>&1 & if not exist \"{safeApp}\" (rmdir \"{safeDir}\" >nul 2>&1 & exit /b 0) & ping -n 2 127.0.0.1 >nul)\"";
                }
                else
                {
                    // Retry up to 6 seconds until process exits, delete VoltDock.exe, and remove installDir ONLY if empty (rmdir without /s).
                    cmd = $"/d /c \"for /L %i in (1,1,6) do (del /f /q \"{safeExe}\" >nul 2>&1 & if not exist \"{safeExe}\" (rmdir \"{safeDir}\" >nul 2>&1 & exit /b 0) & ping -n 2 127.0.0.1 >nul)\"";
                }
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmd,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch
            {
                // Ignore cleanup launch failures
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
            catch
            {
                // Ignore launch errors
            }
        }

        private static void MigrateLegacyInstallation(ExistingInstallationInfo existing)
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
            }
            catch
            {
                // Never block new installation if user cancels elevation or legacy uninstaller is already missing
            }
        }

        private static void StopOtherVoltDockProcesses()
        {
            int selfPid = Environment.ProcessId;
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
                    if (p.Id == selfPid)
                    {
                        continue;
                    }

                    if (p.CloseMainWindow() && p.WaitForExit(1800))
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
