using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using VoltDock.Models;
using VoltDock.Services;
using WinForms = System.Windows.Forms;

namespace VoltDock
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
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

            wpfApp.DispatcherUnhandledException += (_, e) =>
            {
                try
                {
                    string logPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VoltDock-Crash.log");
                    System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Exception}\r\n\r\n");
                }
                catch
                {
                    // Ignore logging failures
                }
            };

            using var controller = new VoltDockApplication(wpfApp, demoMode, overrideTheme, overrideLang);
            wpfApp.Startup += (_, _) => controller.Start();
            wpfApp.Run();
            return 0;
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
                    if (res.Success && res.NeedsSelfDeleteOnExit && !string.IsNullOrWhiteSpace(res.SelfDeleteExePath) && !string.IsNullOrWhiteSpace(res.SelfDeleteDirPath))
                    {
                        InstallerEngine.ScheduleSelfDelete(res.SelfDeleteExePath, res.SelfDeleteDirPath, res.SelfDeleteAppSubDir);
                    }
                    return res.Success ? 0 : 1;
                }
                else
                {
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
                        CreateDesktopShortcut = ParseBoolArg(args, "--desktop", defaultValue: true),
                        CreateStartMenuShortcut = ParseBoolArg(args, "--startmenu", defaultValue: true),
                        LaunchAtLogin = ParseBoolArg(args, "--autostart", defaultValue: true)
                    };
                    InstallerResult res = InstallerEngine.InstallAsync(opts).GetAwaiter().GetResult();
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
            else if (mode == SetupLaunchMode.Uninstall && finalResult is { Success: true, NeedsSelfDeleteOnExit: true }
                && !string.IsNullOrWhiteSpace(finalResult.SelfDeleteExePath)
                && !string.IsNullOrWhiteSpace(finalResult.SelfDeleteDirPath))
            {
                InstallerEngine.ScheduleSelfDelete(finalResult.SelfDeleteExePath, finalResult.SelfDeleteDirPath, finalResult.SelfDeleteAppSubDir);
            }

            return finalResult == null || finalResult.Success ? 0 : 1;
        }

        private static string? ParseStringArg(string[] args, string prefix)
        {
            foreach (string raw in args)
            {
                if (raw.StartsWith(prefix + "=", StringComparison.OrdinalIgnoreCase))
                {
                    return raw.Substring(prefix.Length + 1).Trim('"');
                }
            }
            return null;
        }

        private static bool ParseBoolArg(string[] args, string prefix, bool defaultValue)
        {
            string? val = ParseStringArg(args, prefix);
            if (string.IsNullOrWhiteSpace(val))
            {
                return defaultValue;
            }
            return val is "1" or "true" or "yes" or "on" or "TRUE" or "True";
        }

        private static UiTheme? ParseThemeArg(string[] args)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--theme", StringComparison.OrdinalIgnoreCase)
                    && Enum.TryParse(args[i + 1], ignoreCase: true, out UiTheme parsed)
                    && Enum.IsDefined(typeof(UiTheme), parsed))
                {
                    return parsed;
                }
            }
            return null;
        }

        private static AppLanguage? ParseLangArg(string[] args)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--lang", StringComparison.OrdinalIgnoreCase))
                {
                    string v = args[i + 1].Trim().ToLowerInvariant();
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
            return null;
        }
    }
}
