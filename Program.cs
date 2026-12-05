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

            bool demoMode = args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
            UiTheme? overrideTheme = ParseThemeArg(args);
            AppLanguage? overrideLang = ParseLangArg(args);
            Localizer.SetLanguage(overrideLang ?? AppLanguage.Auto);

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
