using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using GreenLock.Application.Shell;

namespace GreenLock.UI;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Global exception handling to prevent silent freezing or unhandled crashes
        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            LogCrash("AppDomain.UnhandledException", args.ExceptionObject as Exception);
        };

        DispatcherUnhandledException += (s, args) =>
        {
            LogCrash("DispatcherUnhandledException", args.Exception);
            args.Handled = true;
            MessageBox.Show($"Green Lock encountered an unexpected error:\n\n{args.Exception.Message}\n\nA crash log was written to %LOCALAPPDATA%\\GreenLock\\crash.log",
                "Green Lock Error", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        TaskScheduler.UnobservedTaskException += (s, args) =>
        {
            LogCrash("TaskScheduler.UnobservedTaskException", args.Exception);
            args.SetObserved();
        };

        string currentExe = Environment.ProcessPath ?? "";

        // Check for explicit shell registration command line switches
        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i].Equals("--register-shell", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(currentExe) && File.Exists(currentExe))
                {
                    ShellIntegrationService.Register(currentExe);
                }
                Shutdown(0);
                return;
            }
            if (e.Args[i].Equals("--unregister-shell", StringComparison.OrdinalIgnoreCase))
            {
                ShellIntegrationService.Unregister();
                Shutdown(0);
                return;
            }
        }

        // Fast argument parsing
        QuickActionMode mode = QuickActionMode.Auto;
        string? targetArg = null;

        for (int i = 0; i < e.Args.Length; i++)
        {
            string arg = e.Args[i];
            if (arg.Equals("--encrypt", StringComparison.OrdinalIgnoreCase))
            {
                mode = QuickActionMode.Encrypt;
            }
            else if (arg.Equals("--decrypt", StringComparison.OrdinalIgnoreCase))
            {
                mode = QuickActionMode.Decrypt;
            }
            else if (!arg.StartsWith('-') && string.IsNullOrEmpty(targetArg))
            {
                targetArg = arg.Trim('\"').TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
        }

        if (string.IsNullOrEmpty(targetArg))
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (File.Exists(Path.Combine(baseDir, FolderLockService.DoorLockFileName)))
            {
                targetArg = baseDir;
            }
        }

        if (!string.IsNullOrEmpty(targetArg) && (File.Exists(targetArg) || Directory.Exists(targetArg)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var quickWindow = new QuickActionWindow(targetArg, mode);
            quickWindow.Show();
        }
        else
        {
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            var mainWindow = new MainWindow();
            MainWindow = mainWindow;
            mainWindow.Show();
        }
    }

    private static void LogCrash(string source, Exception? ex)
    {
        try
        {
            string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GreenLock");
            Directory.CreateDirectory(logDir);
            string logFile = Path.Combine(logDir, "crash.log");
            string entry = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss UTC}] [{source}] {ex?.ToString() ?? "Unknown exception"}{Environment.NewLine}{Environment.NewLine}";
            File.AppendAllText(logFile, entry);
        }
        catch { }
    }
}
