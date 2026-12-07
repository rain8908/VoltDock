using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Services;
using WinForms = System.Windows.Forms;

namespace VoltDock
{
    internal static class Program
    {
        private static int _handlingCrash;

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Any(a => string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase)
                || string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase)
                || string.Equals(a, "/?", StringComparison.Ordinal)))
            {
                PrintHelp();
                return 0;
            }

            if (args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
            {
                int failed = SelfTestRunner.Run(out List<string> failures);
                if (failed == 0)
                {
                    Console.WriteLine("VoltDock self-test PASSED (all protocol, docking, theme, and summary checks succeeded).");
                    return 0;
                }
                foreach (string line in failures)
                {
                    Console.Error.WriteLine(line);
                }
                return failed;
            }

            if (args.Contains("--diagnose", StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    string path = DiagnosticsLog.RunAndWriteReport();
                    Console.WriteLine($"Diagnostics written to: {path}");
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Diagnostics failed: {ex.Message}");
                    return 1;
                }
            }

            AppLanguage? overrideLang = ParseLangArg(args);
            Localizer.SetLanguage(overrideLang ?? AppLanguage.Auto);

            SetupLaunchMode setupMode = InstallerEngine.DetectLaunchMode(args, Environment.ProcessPath);
            if (setupMode != SetupLaunchMode.NormalApp)
            {
                return RunSetupOrUninstall(setupMode, args);
            }

            bool demoMode = args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
            UiTheme? overrideTheme = ParseThemeArg(args);

            using var singleInstance = new Mutex(initiallyOwned: true, @"Local\VoltDock_SingleInstance", out bool isFirst);
            if (!isFirst && !demoMode)
            {
                // Prefer activating the running instance's Control Center directly; fall back to dialog only if IPC fails
                if (InstanceSignal.TrySignalActivate())
                {
                    return 0;
                }
                WinForms.MessageBox.Show(Localizer.T("app.already_running"), Localizer.T("app.title"));
                return 0;
            }

            WinForms.Application.SetHighDpiMode(WinForms.HighDpiMode.PerMonitorV2);
            WinForms.Application.EnableVisualStyles();
            WinForms.Application.SetCompatibleTextRenderingDefault(false);

            var wpfApp = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };

            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(wpfApp.Dispatcher));

            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception ex)
                {
                    WriteCrashLog(ex);
                }
            };

            wpfApp.DispatcherUnhandledException += (_, e) =>
            {
                e.Handled = true;
                string? logPath = WriteCrashLog(e.Exception);
                if (Interlocked.Exchange(ref _handlingCrash, 1) == 0)
                {
                    try
                    {
                        string msg = string.IsNullOrWhiteSpace(logPath)
                            ? Localizer.Tf("app.crash_msg_nolog_fmt", e.Exception.Message)
                            : Localizer.Tf("app.crash_msg_fmt", e.Exception.Message, logPath);
                        WinForms.MessageBox.Show(msg, "VoltDock", WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Error);
                    }
                    catch
                    {
                        // Ignore UI dialog errors while crashing
                    }
                    try
                    {
                        wpfApp.Shutdown(1);
                    }
                    catch
                    {
                        Environment.Exit(1);
                    }
                }
            };

            using var controller = new VoltDockApplication(wpfApp, demoMode, overrideTheme, overrideLang);
            wpfApp.Startup += (_, _) => controller.Start();
            wpfApp.Run();
            return 0;
        }

        private static void PrintHelp()
        {
            Console.WriteLine(
                "VoltDock CLI options:\n" +
                "  --setup | --install        Launch installer wizard (or silent with --quiet / /S)\n" +
                "  --uninstall                Launch uninstaller (or silent with --quiet / /S)\n" +
                "  --portable | --no-install  Run directly as portable app even from setup binary\n" +
                "  --quiet | /S               Silent install/uninstall\n" +
                "  --dir <path>               Custom install/uninstall folder (also --dir=<path>)\n" +
                "  --layout <appdir|singlefile>  Deployment layout for silent install\n" +
                "  --desktop <true|false>     Create desktop shortcut (default: true)\n" +
                "  --startmenu <true|false>   Create Start Menu shortcut (default: true)\n" +
                "  --autostart <true|false>   Launch at Windows sign-in (default: true)\n" +
                "  --purge-data               Also remove %LocalAppData%\\VoltDock on uninstall\n" +
                "  --theme <Obsidian|Studio>  Override UI theme\n" +
                "  --lang <auto|zh-cn|zh-tw|en|ja>  Override UI language\n" +
                "  --demo                     Launch with simulated peripheral devices\n" +
                "  --diagnose                 Write hardware/taskbar diagnostics to %LocalAppData%\\VoltDock\\logs\n" +
                "  --self-test                Run built-in verification suite");
        }

        internal static string? WriteCrashLog(Exception ex)
        {
            string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n";
            string[] candidates =
            {
                Path.Combine(AppPreferences.DefaultLogsDirectory, "VoltDock-Crash.log"),
                Path.Combine(Path.GetTempPath(), "VoltDock-Crash.log")
            };

            foreach (string path in candidates)
            {
                try
                {
                    string? dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrWhiteSpace(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    File.AppendAllText(path, entry);
                    return path;
                }
                catch
                {
                    // Try next writable fallback location
                }
            }

            return null;
        }

        private static int RunSetupOrUninstall(SetupLaunchMode mode, string[] args)
        {
            bool quiet = args.Contains("--quiet", StringComparer.OrdinalIgnoreCase)
                || args.Contains("/S", StringComparer.OrdinalIgnoreCase);
            string? dirArg = ParseStringArg(args, "--dir");
            bool purgeData = args.Contains("--purge-data", StringComparer.OrdinalIgnoreCase);

            if (quiet)
            {
                if (mode == SetupLaunchMode.Uninstall)
                {
                    string uninstallDir = !string.IsNullOrWhiteSpace(dirArg)
                        ? dirArg
                        : InstallerEngine.ResolveInstalledDirForUninstall(Environment.ProcessPath);
                    InstallerResult res = InstallerEngine.UninstallAsync(uninstallDir, purgeData).GetAwaiter().GetResult();
                    bool finalized = FinalizeSelfDeleteIfNeeded(res, quiet: true);
                    return res.Success && finalized ? 0 : 1;
                }
                else
                {
                    if (!TryParseBoolArg(args, "--desktop", defaultValue: true, out bool createDesktop, out string? badDesktop))
                    {
                        Console.Error.WriteLine($"Invalid boolean value for --desktop: '{badDesktop}'");
                        return 2;
                    }
                    if (!TryParseBoolArg(args, "--startmenu", defaultValue: true, out bool createStartMenu, out string? badStart))
                    {
                        Console.Error.WriteLine($"Invalid boolean value for --startmenu: '{badStart}'");
                        return 2;
                    }
                    if (!TryParseBoolArg(args, "--autostart", defaultValue: true, out bool launchAtLogin, out string? badAuto))
                    {
                        Console.Error.WriteLine($"Invalid boolean value for --autostart: '{badAuto}'");
                        return 2;
                    }

                    string? layoutArg = ParseStringArg(args, "--layout");
                    InstallLayout layout = string.Equals(layoutArg, "singlefile", StringComparison.OrdinalIgnoreCase)
                        ? InstallLayout.SingleFile
                        : (string.Equals(layoutArg, "appdir", StringComparison.OrdinalIgnoreCase)
                            ? InstallLayout.AppDir
                            : InstallerEngine.DetectDefaultInstallLayout(Environment.ProcessPath));
                    var opts = new InstallOptions
                    {
                        InstallDir = !string.IsNullOrWhiteSpace(dirArg) ? dirArg : InstallerEngine.GetDefaultInstallDir(),
                        Layout = layout,
                        CreateDesktopShortcut = createDesktop,
                        CreateStartMenuShortcut = createStartMenu,
                        LaunchAtLogin = launchAtLogin
                    };
                    InstallerResult res = InstallerEngine.InstallAsync(opts).GetAwaiter().GetResult();
                    if (!res.Success && !string.IsNullOrWhiteSpace(res.ErrorMessage))
                    {
                        Console.Error.WriteLine(res.ErrorMessage);
                    }
                    return res.Success ? 0 : 1;
                }
            }

            using var setupMutex = new Mutex(initiallyOwned: true, @"Local\VoltDock_SetupInstance", out bool isFirstSetup);
            if (!isFirstSetup)
            {
                return 0;
            }

            WinForms.Application.SetHighDpiMode(WinForms.HighDpiMode.PerMonitorV2);
            WinForms.Application.EnableVisualStyles();
            WinForms.Application.SetCompatibleTextRenderingDefault(false);

            var wpfApp = new Application
            {
                ShutdownMode = ShutdownMode.OnLastWindowClose
            };
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(wpfApp.Dispatcher));

            var win = new UI.SetupWindow(uninstallMode: mode == SetupLaunchMode.Uninstall, initialDirOverride: dirArg);
            wpfApp.Run(win);

            InstallerResult? finalResult = win.Result;
            if (mode == SetupLaunchMode.Install && win.LaunchAppRequested && finalResult is { Success: true } && !string.IsNullOrWhiteSpace(finalResult.InstalledExePath))
            {
                InstallerEngine.LaunchInstalledApp(finalResult.InstalledExePath);
            }
            else if (mode == SetupLaunchMode.Uninstall && finalResult != null)
            {
                FinalizeSelfDeleteIfNeeded(finalResult, quiet: false);
            }

            return finalResult == null || finalResult.Success ? 0 : 1;
        }

        private static bool FinalizeSelfDeleteIfNeeded(InstallerResult res, bool quiet)
        {
            if (!res.Success
                || !res.NeedsSelfDeleteOnExit
                || string.IsNullOrWhiteSpace(res.SelfDeleteExePath)
                || string.IsNullOrWhiteSpace(res.SelfDeleteDirPath))
            {
                return true;
            }

            bool scheduled = InstallerEngine.ScheduleSelfDelete(res.SelfDeleteExePath, res.SelfDeleteDirPath, res.SelfDeleteAppSubDir);
            if (scheduled)
            {
                if (res.DeferredUninstallRegRemoval)
                {
                    InstallerEngine.RemoveUninstallRegistration();
                }
                return true;
            }

            // Self-delete failed (e.g., cmd.exe disabled by policy and MoveFileExW unavailable):
            // Keep Uninstall registration intact so user keeps a GUI uninstall entry, and tell user the exact path.
            string msg = Localizer.Tf("setup.warn_manual_delete_fmt", res.SelfDeleteDirPath);
            DiagnosticsLog.Add($"[Uninstall] Self-delete could not be scheduled for {res.SelfDeleteDirPath}");
            if (quiet)
            {
                Console.Error.WriteLine(msg);
            }
            else
            {
                try
                {
                    WinForms.MessageBox.Show(msg, "VoltDock", WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Warning);
                }
                catch { }
            }
            return false;
        }

        internal static string? ParseStringArg(string[] args, string prefix)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string raw = args[i];
                if (raw.StartsWith(prefix + "=", StringComparison.OrdinalIgnoreCase))
                {
                    return raw.Substring(prefix.Length + 1).Trim('"');
                }
                if (string.Equals(raw, prefix, StringComparison.OrdinalIgnoreCase)
                    && i + 1 < args.Length
                    && !args[i + 1].StartsWith("-", StringComparison.Ordinal))
                {
                    return args[i + 1].Trim('"');
                }
            }
            return null;
        }

        internal static bool TryParseBoolArg(string[] args, string prefix, bool defaultValue, out bool value, out string? invalidRaw)
        {
            value = defaultValue;
            invalidRaw = null;
            string? raw = ParseStringArg(args, prefix);
            if (raw == null)
            {
                return true;
            }

            string normalized = raw.Trim().ToLowerInvariant();
            if (normalized is "1" or "true" or "yes" or "on")
            {
                value = true;
                return true;
            }
            if (normalized is "0" or "false" or "no" or "off")
            {
                value = false;
                return true;
            }

            invalidRaw = raw;
            return false;
        }

        private static UiTheme? ParseThemeArg(string[] args)
        {
            string? raw = ParseStringArg(args, "--theme");
            if (!string.IsNullOrWhiteSpace(raw)
                && Enum.TryParse(raw, ignoreCase: true, out UiTheme parsed)
                && Enum.IsDefined(typeof(UiTheme), parsed))
            {
                return parsed;
            }
            return null;
        }

        private static AppLanguage? ParseLangArg(string[] args)
        {
            string? raw = ParseStringArg(args, "--lang");
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }
            string v = raw.Trim().ToLowerInvariant();
            return v switch
            {
                "zh-cn" or "zhcn" => AppLanguage.ZhCn,
                "zh-tw" or "zhtw" => AppLanguage.ZhTw,
                "en" or "en-us" => AppLanguage.En,
                "ja" or "jp" or "ja-jp" => AppLanguage.Ja,
                "auto" => AppLanguage.Auto,
                _ => null
            };
        }
    }
}
