using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace GreenLock.Application.Shell;

/// <summary>
/// Registers and unregisters Windows File Explorer cascading context menus and file associations in HKCU.
/// Requires zero administrator privileges.
/// </summary>
public static class ShellIntegrationService
{
    private const string AppProgIdFile = "GreenLock.EncryptedFile";
    private const string AppProgIdFolder = "GreenLock.EncryptedFolder";
    public const string FolderLockClsid = FolderLockService.FolderLockClsid;

    public static bool IsContextMenuRegistered()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return false;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\*\shell\GreenLock");
            return key != null;
        }
        catch
        {
            return false;
        }
    }

    public static void Register(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);

        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        string fullExePath = Path.GetFullPath(exePath);

        // 1. Cascading context menu for all files: Green Lock -> [Encrypt with Green Lock, Decrypt with Green Lock]
        RegisterCascadingMenu(@"Software\Classes\*\shell\GreenLock", @"*\ContextMenus\GreenLock", fullExePath);

        // 2. Cascading context menu for directories: Green Lock -> [Encrypt with Green Lock, Decrypt with Green Lock]
        RegisterCascadingMenu(@"Software\Classes\Directory\shell\GreenLock", @"Directory\ContextMenus\GreenLock", fullExePath);

        // 3. Cascading context menu for directory background: Green Lock -> [Encrypt with Green Lock, Decrypt with Green Lock]
        RegisterCascadingMenu(@"Software\Classes\Directory\Background\shell\GreenLock", @"Directory\Background\ContextMenus\GreenLock", fullExePath, isBackground: true);

        // 4. File association for .glk files (double-click opens directly in Green Lock)
        using (var extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.glk"))
        {
            extKey.SetValue("", AppProgIdFile);
        }
        string appDir = Path.GetDirectoryName(fullExePath) ?? "";
        string fileIconPath = Path.Combine(appDir, "file.ico");
        string fileIconSetting = File.Exists(fileIconPath) ? $"\"{fileIconPath}\"" : $"\"{fullExePath}\",0";

        using (var progKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{AppProgIdFile}"))
        {
            progKey.SetValue("", "Green Lock Encrypted File");
            using var iconKey = progKey.CreateSubKey("DefaultIcon");
            iconKey.SetValue("", fileIconSetting);
            using var cmdKey = progKey.CreateSubKey(@"shell\open\command");
            cmdKey.SetValue("", $"\"{fullExePath}\" \"%1\"");
        }

        // 5. File association for .glkfolder vaults
        using (var extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.glkfolder"))
        {
            extKey.SetValue("", AppProgIdFolder);
        }
        using (var progKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{AppProgIdFolder}"))
        {
            progKey.SetValue("", "Green Lock Encrypted Folder Vault");
            using var iconKey = progKey.CreateSubKey("DefaultIcon");
            iconKey.SetValue("", fileIconSetting);
            using var cmdKey = progKey.CreateSubKey(@"shell\open\command");
            cmdKey.SetValue("", $"\"{fullExePath}\" \"%1\"");
        }

        // 6. Enable classic context menu on Windows 11 so Green Lock appears in the default right-click popup
        try
        {
            using var w11Key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32");
            w11Key.SetValue("", "");
        }
        catch { }

        // Clean up any legacy CLSID folder junction
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\CLSID\{FolderLockClsid}", throwOnMissingSubKey: false); } catch { }

        // 7. Add CLI directory to User PATH so 'gl' command is available in any terminal window
        try
        {
            string baseDir = Path.GetDirectoryName(fullExePath) ?? "";
            if (File.Exists(Path.Combine(baseDir, "gl.exe")))
            {
                AddCliToUserPath(baseDir);
            }
            else
            {
                string cliDir = Path.GetFullPath(Path.Combine(baseDir, "..", "cli"));
                if (Directory.Exists(cliDir))
                {
                    AddCliToUserPath(cliDir);
                }
                else
                {
                    string localCliDir = Path.Combine(baseDir, "cli");
                    if (Directory.Exists(localCliDir))
                    {
                        AddCliToUserPath(localCliDir);
                    }
                }
            }
        }
        catch { }

        NotifyShell();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void RegisterCascadingMenu(string rootKeyPath, string contextMenuKeyPath, string fullExePath, bool isBackground = false)
    {
        string param = isBackground ? "\"%V\"" : "\"%1\"";

        try { Registry.CurrentUser.DeleteSubKeyTree(rootKeyPath + @"\command", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(rootKeyPath + @"\shell", throwOnMissingSubKey: false); } catch { }

        // 1. Anchor Key
        using (var key = Registry.CurrentUser.CreateSubKey(rootKeyPath))
        {
            key.SetValue("", "Green Lock");
            key.SetValue("MUIVerb", "Green Lock");
            key.SetValue("Icon", $"\"{fullExePath}\"");
            key.SetValue("ExtendedSubCommandsKey", contextMenuKeyPath);
            try { key.DeleteValue("SubCommands", throwOnMissingValue: false); } catch { }
        }

        // 2. Subcommands Container Key
        string containerPath = $@"Software\Classes\{contextMenuKeyPath}\shell";
        try { Registry.CurrentUser.DeleteSubKeyTree(containerPath, throwOnMissingSubKey: false); } catch { }

        using var container = Registry.CurrentUser.CreateSubKey(containerPath);

        // Sub-item 1: Encrypt
        using (var encKey = container.CreateSubKey("01_Encrypt"))
        {
            encKey.SetValue("", "Encrypt with Green Lock");
            encKey.SetValue("MUIVerb", "Encrypt with Green Lock");
            encKey.SetValue("Icon", $"\"{fullExePath}\"");
            using var encCmd = encKey.CreateSubKey("command");
            encCmd.SetValue("", $"\"{fullExePath}\" --encrypt {param}");
        }

        // Sub-item 2: Decrypt
        using (var decKey = container.CreateSubKey("02_Decrypt"))
        {
            decKey.SetValue("", "Decrypt with Green Lock");
            decKey.SetValue("MUIVerb", "Decrypt with Green Lock");
            decKey.SetValue("Icon", $"\"{fullExePath}\"");
            using var decCmd = decKey.CreateSubKey("command");
            decCmd.SetValue("", $"\"{fullExePath}\" --decrypt {param}");
        }
    }

    public static void Unregister()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\*\shell\GreenLock", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\*\ContextMenus\GreenLock", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Directory\shell\GreenLock", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Directory\ContextMenus\GreenLock", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Directory\Background\shell\GreenLock", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Directory\Background\ContextMenus\GreenLock", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\.glk", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{AppProgIdFile}", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\.glkfolder", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{AppProgIdFolder}", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\CLSID\{FolderLockClsid}", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", throwOnMissingSubKey: false); } catch { }

        // Remove CLI directory from User PATH
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                string baseDir = Path.GetDirectoryName(exePath) ?? "";
                RemoveCliFromUserPath(baseDir);
                RemoveCliFromUserPath(Path.GetFullPath(Path.Combine(baseDir, "..", "cli")));
                RemoveCliFromUserPath(Path.Combine(baseDir, "cli"));
            }
        }
        catch { }

        NotifyShell();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static void AddCliToUserPath(string cliDir)
    {
        try
        {
            using var envKey = Registry.CurrentUser.OpenSubKey("Environment", writable: true);
            if (envKey == null) return;

            string currentPath = (string?)envKey.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) ?? "";
            var paths = currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

            if (!paths.Any(p => string.Equals(p, cliDir, StringComparison.OrdinalIgnoreCase)))
            {
                paths.Add(cliDir);
                string newPath = string.Join(';', paths);
                envKey.SetValue("Path", newPath, RegistryValueKind.ExpandString);
                NotifyEnvironmentChange();
            }

            ConfigurePowerShellAlias(cliDir);
        }
        catch { }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ConfigurePowerShellAlias(string cliDir)
    {
        try
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var profilePaths = new[]
            {
                Path.Combine(docs, "WindowsPowerShell", "Microsoft.PowerShell_profile.ps1"),
                Path.Combine(docs, "PowerShell", "Microsoft.PowerShell_profile.ps1"),
                Path.Combine(userProfile, "Documents", "WindowsPowerShell", "Microsoft.PowerShell_profile.ps1"),
                Path.Combine(userProfile, "Documents", "PowerShell", "Microsoft.PowerShell_profile.ps1"),
                Path.Combine(userProfile, "OneDrive", "Documents", "WindowsPowerShell", "Microsoft.PowerShell_profile.ps1"),
                Path.Combine(userProfile, "OneDrive", "Documents", "PowerShell", "Microsoft.PowerShell_profile.ps1")
            }.Distinct();

            string glExe = Path.Combine(cliDir, "gl.exe");
            string glkExe = Path.Combine(cliDir, "glk.exe");
            string aliasSnippet =
                Environment.NewLine + "# Green Lock CLI Integration" + Environment.NewLine +
                "if (Test-Path Alias:gl) { Remove-Item Alias:gl -Force -ErrorAction SilentlyContinue }" + Environment.NewLine +
                $"Set-Alias -Name gl -Value \"{glExe}\" -Option AllScope -Force -ErrorAction SilentlyContinue" + Environment.NewLine +
                $"Set-Alias -Name glk -Value \"{glkExe}\" -Option AllScope -Force -ErrorAction SilentlyContinue" + Environment.NewLine;

            foreach (string prof in profilePaths)
            {
                string? dir = Path.GetDirectoryName(prof);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch { }
                }

                if (File.Exists(prof))
                {
                    string content = File.ReadAllText(prof);
                    if (!content.Contains("Set-Alias -Name gl"))
                    {
                        File.AppendAllText(prof, aliasSnippet);
                    }
                }
                else
                {
                    File.WriteAllText(prof, aliasSnippet);
                }
            }
        }
        catch { }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static void RemoveCliFromUserPath(string cliDir)
    {
        try
        {
            using var envKey = Registry.CurrentUser.OpenSubKey("Environment", writable: true);
            if (envKey == null) return;

            string currentPath = (string?)envKey.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) ?? "";
            var paths = currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

            if (paths.RemoveAll(p => string.Equals(p, cliDir, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                string newPath = string.Join(';', paths);
                envKey.SetValue("Path", newPath, RegistryValueKind.ExpandString);
                NotifyEnvironmentChange();
            }
        }
        catch { }
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint Msg,
        UIntPtr wParam,
        string lParam,
        uint fuFlags,
        uint uTimeout,
        out UIntPtr lpdwResult);

    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xffff);

    private static void NotifyEnvironmentChange()
    {
        try
        {
            SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, UIntPtr.Zero, "Environment", SMTO_ABORTIFHUNG, 2000, out _);
        }
        catch { }
    }

    public static void NotifyShell()
    {
        try
        {
            // SHCNE_ASSOCCHANGED (0x08000000), SHCNF_IDLIST (0x0000)
            SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
