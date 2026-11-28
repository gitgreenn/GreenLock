using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace GreenLock.Installer;

public static class InstallEngine
{
    public static async Task ExecuteInstallAsync(
        Action<double, string> reportProgress,
        bool launchWhenDone = true,
        bool createShortcuts = true,
        bool registerContextMenus = true)
    {
        string targetDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "GreenLock");

        Directory.CreateDirectory(targetDir);

        // 1. Extract embedded payload.zip
        reportProgress(15, "Unpacking Green Lock application binaries...");
        await Task.Run(() =>
        {
            var assembly = Assembly.GetExecutingAssembly();
            using Stream? stream = assembly.GetManifestResourceStream("payload.zip");
            if (stream == null)
            {
                // Fallback to check if named with namespace
                string? resName = Array.Find(assembly.GetManifestResourceNames(), n => n.EndsWith("payload.zip"));
                if (resName != null)
                {
                    using Stream? stream2 = assembly.GetManifestResourceStream(resName);
                    if (stream2 != null)
                    {
                        using var archive = new ZipArchive(stream2);
                        archive.ExtractToDirectory(targetDir, overwriteFiles: true);
                        return;
                    }
                }
                throw new InvalidOperationException("Embedded installer payload was not found.");
            }
            using var zipArchive = new ZipArchive(stream);
            zipArchive.ExtractToDirectory(targetDir, overwriteFiles: true);
        });

        // 2. Add to User PATH
        reportProgress(45, "Configuring global terminal environment (User PATH)...");
        await Task.Run(() =>
        {
            try
            {
                using var envKey = Registry.CurrentUser.OpenSubKey("Environment", writable: true);
                if (envKey != null)
                {
                    string existingPath = (envKey.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string) ?? "";
                    var parts = existingPath.Split(';', StringSplitOptions.RemoveEmptyEntries);
                    bool alreadyPresent = false;
                    foreach (var part in parts)
                    {
                        if (part.Trim().Equals(targetDir, StringComparison.OrdinalIgnoreCase))
                        {
                            alreadyPresent = true;
                            break;
                        }
                    }

                    if (!alreadyPresent)
                    {
                        string newPath = string.IsNullOrEmpty(existingPath) ? targetDir : $"{existingPath};{targetDir}";
                        envKey.SetValue("Path", newPath, RegistryValueKind.ExpandString);
                    }
                }
            }
            catch { }
        });

        // 3. Configure PowerShell Profile
        reportProgress(60, "Configuring PowerShell CLI aliases ('gl' and 'glk')...");
        await Task.Run(() =>
        {
            try
            {
                string glExe = Path.Combine(targetDir, "gl.exe");
                string glkExe = Path.Combine(targetDir, "glk.exe");

                string psScript = "$prof=$PROFILE; if ($prof) { " +
                                  "$d=Split-Path $prof; if (!(Test-Path $d)){New-Item -ItemType Directory -Path $d -Force|Out-Null}; " +
                                  "$cmd=[System.Environment]::NewLine + '# Green Lock CLI Integration' + [System.Environment]::NewLine + " +
                                  "'if (Test-Path Alias:gl){Remove-Item Alias:gl -Force -ErrorAction SilentlyContinue}; ' + " +
                                  "'Set-Alias -Name gl -Value \"'" + glExe + "'\" -Option AllScope -Force -ErrorAction SilentlyContinue; ' + " +
                                  "'Set-Alias -Name glk -Value \"'" + glkExe + "'\" -Option AllScope -Force -ErrorAction SilentlyContinue;'; " +
                                  "if (Test-Path $prof) { $t = Get-Content $prof -Raw; if ($t -notmatch 'Set-Alias -Name gl') { Add-Content -Path $prof -Value $cmd } } " +
                                  "else { Set-Content -Path $prof -Value $cmd } }";

                var psi = new ProcessStartInfo("powershell", $"-NoProfile -ExecutionPolicy Bypass -Command \"{psScript}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(4000);
            }
            catch { }
        });

        // 4. Windows Explorer Context Menus & File Association
        if (registerContextMenus)
        {
            reportProgress(75, "Registering Windows context menus and file associations...");
            await Task.Run(() =>
            {
                string mainExe = Path.Combine(targetDir, "GreenLock.exe");
                string fileIcon = Path.Combine(targetDir, "file.ico");

                try
                {
                    // Call GreenLock.exe --register-shell
                    if (File.Exists(mainExe))
                    {
                        var psi = new ProcessStartInfo(mainExe, "--register-shell")
                        {
                            CreateNoWindow = true,
                            UseShellExecute = false
                        };
                        using var p = Process.Start(psi);
                        p?.WaitForExit(3000);
                    }

                    // Direct registry fallback to ensure rock-solid integration
                    RegisterMenu(@"Software\Classes\*\shell\GreenLock", @"*\ContextMenus\GreenLock", mainExe);
                    RegisterMenu(@"Software\Classes\Directory\shell\GreenLock", @"Directory\ContextMenus\GreenLock", mainExe);
                    RegisterMenu(@"Software\Classes\Directory\Background\shell\GreenLock", @"Directory\Background\ContextMenus\GreenLock", mainExe);

                    // .glk association
                    using (var extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.glk"))
                    {
                        extKey.SetValue("", "GreenLock.EncryptedFile");
                    }
                    using (var progKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\GreenLock.EncryptedFile"))
                    {
                        progKey.SetValue("", "Green Lock Encrypted File");
                        using var iconKey = progKey.CreateSubKey("DefaultIcon");
                        iconKey.SetValue("", File.Exists(fileIcon) ? $"\"{fileIcon}\"" : $"\"{mainExe}\",0");
                        using var cmdKey = progKey.CreateSubKey(@"shell\open\command");
                        cmdKey.SetValue("", $"\"{mainExe}\" \"%1\"");
                    }
                }
                catch { }
            });
        }

        // 5. Desktop & Start Menu Shortcuts
        if (createShortcuts)
        {
            reportProgress(88, "Creating Desktop and Start Menu shortcuts...");
            await Task.Run(() =>
            {
                try
                {
                    string mainExe = Path.Combine(targetDir, "GreenLock.exe");
                    string vbsPath = Path.Combine(Path.GetTempPath(), "gl_shortcut.vbs");
                    string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    string programsPath = Environment.GetFolderPath(Environment.SpecialFolder.Programs);

                    string script =
                        $"Set ws = CreateObject(\"WScript.Shell\")\n" +
                        $"Set s1 = ws.CreateShortcut(\"{desktopPath}\\Green Lock.lnk\")\n" +
                        $"s1.TargetPath = \"{mainExe}\"\n" +
                        $"s1.WorkingDirectory = \"{targetDir}\"\n" +
                        $"s1.Save\n" +
                        $"Set s2 = ws.CreateShortcut(\"{programsPath}\\Green Lock.lnk\")\n" +
                        $"s2.TargetPath = \"{mainExe}\"\n" +
                        $"s2.WorkingDirectory = \"{targetDir}\"\n" +
                        $"s2.Save\n";

                    File.WriteAllText(vbsPath, script);
                    var psi = new ProcessStartInfo("wscript", $"\"{vbsPath}\"")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using var p = Process.Start(psi);
                    p?.WaitForExit(3000);
                    try { File.Delete(vbsPath); } catch { }
                }
                catch { }
            });
        }

        // 6. Windows Add or Remove Programs registration
        reportProgress(95, "Registering in Windows Installed Apps...");
        await Task.Run(() =>
        {
            try
            {
                string mainExe = Path.Combine(targetDir, "GreenLock.exe");
                string uninstallBat = Path.Combine(targetDir, "Uninstall.bat");
                using var uninstKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\GreenLock");
                uninstKey.SetValue("DisplayName", "Green Lock");
                uninstKey.SetValue("DisplayVersion", "2.4.0");
                uninstKey.SetValue("Publisher", "Green Lock Security");
                uninstKey.SetValue("InstallLocation", targetDir);
                uninstKey.SetValue("DisplayIcon", mainExe);
                uninstKey.SetValue("UninstallString", $"cmd.exe /c \"call \"\"{uninstallBat}\"\"\"");
                uninstKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                uninstKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            catch { }
        });

        reportProgress(100, "Setup complete!");

        // 7. Launch if requested
        if (launchWhenDone)
        {
            string mainExe = Path.Combine(targetDir, "GreenLock.exe");
            if (File.Exists(mainExe))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(mainExe) { WorkingDirectory = targetDir, UseShellExecute = true });
                }
                catch { }
            }
        }
    }

    private static void RegisterMenu(string shellPath, string contextMenuSubKey, string exePath)
    {
        try
        {
            using var shellKey = Registry.CurrentUser.CreateSubKey(shellPath);
            shellKey.SetValue("", "Green Lock");
            shellKey.SetValue("Icon", $"\"{exePath}\"");
            shellKey.SetValue("ExtendedSubCommandsKey", contextMenuSubKey);

            using var encKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{contextMenuSubKey}\shell\01_Encrypt");
            encKey.SetValue("", "Encrypt with Green Lock");
            encKey.SetValue("Icon", $"\"{exePath}\"");
            using var encCmd = encKey.CreateSubKey("command");
            encCmd.SetValue("", $"\"{exePath}\" --encrypt \"%1\"");

            using var decKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{contextMenuSubKey}\shell\02_Decrypt");
            decKey.SetValue("", "Decrypt with Green Lock");
            decKey.SetValue("Icon", $"\"{exePath}\"");
            using var decCmd = decKey.CreateSubKey("command");
            decCmd.SetValue("", $"\"{exePath}\" --decrypt \"%1\"");
        }
        catch { }
    }
}
