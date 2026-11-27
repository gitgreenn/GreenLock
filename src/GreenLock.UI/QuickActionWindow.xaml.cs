using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using GreenLock.Application.Sessions;
using GreenLock.Application.Shell;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using GreenLock.Storage;

namespace GreenLock.UI;

public enum QuickActionMode
{
    Auto,
    Encrypt,
    Decrypt
}

public partial class QuickActionWindow : Window
{
    private readonly string _targetPath;
    private readonly bool _isFolder;
    private readonly bool _isEncrypted;
    private readonly QuickActionMode _mode;

    private SingleFileSession? _singleSession;
    private readonly SingleFileSessionManager _singleManager = new();
    private readonly FolderLockService _folderLockService = new();

    public QuickActionWindow(string targetPath, QuickActionMode mode = QuickActionMode.Auto)
    {
        InitializeComponent();

        _mode = mode;
        _targetPath = Path.GetFullPath(targetPath.Trim('\"').TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        _isFolder = Directory.Exists(_targetPath);

        if (_isFolder)
        {
            _isEncrypted = FolderLockService.IsLockedFolder(_targetPath);
        }
        else
        {
            _isEncrypted = _targetPath.EndsWith(".glk", StringComparison.OrdinalIgnoreCase);
        }

        Loaded += OnWindowLoaded;
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        string displayName = Path.GetFileName(_targetPath);
        if (string.IsNullOrEmpty(displayName))
        {
            displayName = _targetPath;
        }

        bool showDecrypt = _mode switch
        {
            QuickActionMode.Decrypt => true,
            QuickActionMode.Encrypt => false,
            _ => _isEncrypted
        };

        if (showDecrypt)
        {
            UnlockPanel.Visibility = Visibility.Visible;
            UnlockTargetText.Text = displayName;
            UnlockBtn.Content = (_mode == QuickActionMode.Decrypt)
                ? (_isFolder ? "Decrypt All" : "Decrypt")
                : (_isFolder ? "Unlock All" : "Unlock");
            UnlockPasswordBox.Focus();
        }
        else
        {
            EncryptPanel.Visibility = Visibility.Visible;
            EncryptTargetText.Text = displayName;
            EncryptBtn.Content = _isFolder ? "Encrypt All" : "Encrypt";
            EncryptPasswordBox.Focus();
        }
    }

    private void OnEncryptKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (sender == EncryptPasswordBox && string.IsNullOrEmpty(EncryptConfirmPasswordBox.Password))
            {
                EncryptConfirmPasswordBox.Focus();
            }
            else
            {
                OnExecuteEncryptClick(sender, e);
            }
        }
    }

    private void OnUnlockKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnExecuteUnlockClick(sender, e);
        }
    }

    private async void OnExecuteEncryptClick(object sender, RoutedEventArgs e)
    {
        string p1 = EncryptPasswordBox.Password;
        string p2 = EncryptConfirmPasswordBox.Password;

        if (string.IsNullOrEmpty(p1))
        {
            ShowEncryptStatus("Please enter a password.");
            return;
        }

        if (p1 != p2)
        {
            ShowEncryptStatus("Passwords do not match.");
            return;
        }

        EncryptBtn.IsEnabled = false;
        ShowEncryptStatus("Encrypting...", isError: false);

        using var secret = PasswordSecret.FromChars(p1);
        string target = _targetPath;
        bool isFolder = _isFolder;

        try
        {
            await Task.Run(async () =>
            {
                if (isFolder)
                {
                    await _folderLockService.LockFolderAsync(target, secret, encryptIndividualFiles: true);
                }
                else
                {
                    if (target.EndsWith(".glk", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("File is already encrypted.");
                    }

                    string destGlk = target + ".glk";
                    string tempDest = destGlk + ".tmp";
                    var writer = new GlkFileWriter();

                    try
                    {
                        await using (var src = File.OpenRead(target))
                        await using (var dst = File.Create(tempDest))
                        {
                            await writer.WriteAsync(src, dst, secret);
                        }

                        File.Move(tempDest, destGlk, overwrite: true);
                        SecureWipeService.WipeFile(target);
                    }
                    catch
                    {
                        if (File.Exists(tempDest))
                        {
                            try { File.Delete(tempDest); } catch { }
                        }
                        throw;
                    }
                }
            });

            // Close popup window immediately on success
            Close();
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            ShowEncryptStatus($"Error: {ex.Message}");
            EncryptBtn.IsEnabled = true;
        }
    }

    private async void OnExecuteUnlockClick(object sender, RoutedEventArgs e)
    {
        string password = UnlockPasswordBox.Password;
        if (string.IsNullOrEmpty(password))
        {
            ShowUnlockStatus("Please enter the password.");
            return;
        }

        UnlockBtn.IsEnabled = false;
        ShowUnlockStatus("Verifying...", isError: false);

        var secret = PasswordSecret.FromChars(password);
        string target = _targetPath;
        bool isFolder = _isFolder;
        QuickActionMode mode = _mode;

        try
        {
            if (isFolder)
            {
                await Task.Run(async () =>
                {
                    await _folderLockService.DecryptAllFilesAsync(target, secret);
                });
                secret.Dispose();

                // Close popup window immediately on success
                Close();
                System.Windows.Application.Current.Shutdown();
            }
            else
            {
                if (mode == QuickActionMode.Decrypt)
                {
                    // Permanent Decrypt of .glk back to plaintext
                    await Task.Run(async () =>
                    {
                        string restoredPath;
                        if (target.EndsWith(".glk", StringComparison.OrdinalIgnoreCase))
                        {
                            restoredPath = target[..^4];
                        }
                        else
                        {
                            restoredPath = target + ".decrypted";
                        }

                        string tempRestored = restoredPath + ".tmp";
                        var reader = new GlkFileReader();

                        try
                        {
                            await using (var src = File.OpenRead(target))
                            await using (var dst = File.Create(tempRestored))
                            {
                                await reader.ReadAndDecryptAsync(src, dst, secret);
                            }

                            File.Move(tempRestored, restoredPath, overwrite: true);
                            File.Delete(target);
                        }
                        catch
                        {
                            if (File.Exists(tempRestored))
                            {
                                try { File.Delete(tempRestored); } catch { }
                            }
                            throw;
                        }
                    });

                    secret.Dispose();

                    // Close popup window immediately on success
                    Close();
                    System.Windows.Application.Current.Shutdown();
                }
                else
                {
                    // Single File Edit Session (Auto / Double-click)
                    _singleSession = await Task.Run(async () =>
                    {
                        return await _singleManager.OpenAsync(target, secret);
                    });
                    secret.Dispose();

                    // Launch file in associated default application
                    Process? proc = null;
                    try
                    {
                        proc = Process.Start(new ProcessStartInfo(_singleSession.WorkingFilePath) { UseShellExecute = true });
                    }
                    catch { }

                    // CLOSE POPUP WINDOW IMMEDIATELY
                    // File handle monitoring and auto re-encryption continue in background
                    Hide();
                    Close();

                    _ = Task.Run(async () =>
                    {
                        await MonitorAndAutoReEncryptAsync(_singleSession, _singleManager, proc);
                    });
                }
            }
        }
        catch (Exception ex)
        {
            secret.Dispose();
            ShowUnlockStatus($"Authentication failed: {ex.Message}");
            UnlockBtn.IsEnabled = true;
        }
    }

    private static async Task MonitorAndAutoReEncryptAsync(SingleFileSession session, SingleFileSessionManager manager, Process? proc = null)
    {
        using var fsw = new FileSystemWatcher(session.WorkspaceDirectory, Path.GetFileName(session.WorkingFilePath))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true
        };

        DateTime lastChangeDetectedUtc = DateTime.MinValue;
        bool changeDetected = false;

        fsw.Changed += (_, _) =>
        {
            lastChangeDetectedUtc = DateTime.UtcNow;
            changeDetected = true;
        };

        try
        {
            // Give application 2.5 seconds to launch
            await Task.Delay(2500);

            bool hadLock = false;
            DateTime sessionStartUtc = DateTime.UtcNow;

            while (true)
            {
                bool isLocked = await manager.IsFileLockedAsync(session);

                if (isLocked)
                {
                    hadLock = true;
                }
                else if (hadLock)
                {
                    // Application had handle lock and now closed it (Word, Excel, locking editors)
                    await Task.Delay(500);
                    await manager.CommitAsync(session);
                    session.Dispose();
                    manager.Dispose();
                    break;
                }
                else
                {
                    // Process exited
                    if (proc != null && proc.HasExited)
                    {
                        await Task.Delay(500);
                        await manager.CommitAsync(session);
                        session.Dispose();
                        manager.Dispose();
                        break;
                    }

                    // Non-locking editor (Notepad, VS Code, viewers)
                    if (changeDetected && (DateTime.UtcNow - lastChangeDetectedUtc).TotalSeconds >= 3.0)
                    {
                        if (manager.HasBeenModified(session))
                        {
                            await manager.CommitAsync(session);
                            if (proc == null || proc.HasExited)
                            {
                                session.Dispose();
                                manager.Dispose();
                                break;
                            }
                        }
                    }

                    // Inactivity timeout if no locks were ever acquired and no process is attached
                    if (!hadLock && (DateTime.UtcNow - sessionStartUtc).TotalMinutes >= 10.0)
                    {
                        await manager.CommitAsync(session);
                        session.Dispose();
                        manager.Dispose();
                        break;
                    }
                }

                await Task.Delay(1000);
            }
        }
        catch
        {
            try
            {
                session.Dispose();
                manager.Dispose();
            }
            catch { }
        }
        finally
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                System.Windows.Application.Current.Shutdown();
            });
        }
    }

    private void ShowEncryptStatus(string message, bool isError = true)
    {
        EncryptStatusText.Foreground = (System.Windows.Media.Brush)FindResource(isError ? "DangerBrush" : "PrimaryGreenBrush");
        EncryptStatusText.Text = message;
        EncryptStatusText.Visibility = Visibility.Visible;
    }

    private void ShowUnlockStatus(string message, bool isError = true)
    {
        UnlockStatusText.Foreground = (System.Windows.Media.Brush)FindResource(isError ? "DangerBrush" : "PrimaryGreenBrush");
        UnlockStatusText.Text = message;
        UnlockStatusText.Visibility = Visibility.Visible;
    }

    private void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            DragMove();
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Close();
        if (_singleSession == null)
        {
            System.Windows.Application.Current.Shutdown();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_singleSession == null)
        {
            System.Windows.Application.Current.Shutdown();
        }
        base.OnClosed(e);
    }
}
