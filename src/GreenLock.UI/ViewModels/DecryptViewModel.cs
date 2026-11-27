using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GreenLock.Application.Shell;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using GreenLock.Storage;
using GreenLock.UI.Common;

namespace GreenLock.UI.ViewModels;

public sealed class DecryptViewModel : ViewModelBase
{
    private readonly Action<RecentOperationItem> _logOperation;
    private string _sourcePath = string.Empty;
    private string _destinationPath = string.Empty;
    private string _password = string.Empty;
    private bool _replaceSource;
    private bool _isBusy;
    private double _progressValue;
    private string _statusMessage = "Select an encrypted .glk file or .glkfolder vault.";
    private CancellationTokenSource? _cts;

    public string SourcePath
    {
        get => _sourcePath;
        set
        {
            if (SetProperty(ref _sourcePath, value))
            {
                AutoSetDestination();
            }
        }
    }

    public string DestinationPath
    {
        get => _destinationPath;
        set => SetProperty(ref _destinationPath, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public bool ReplaceSource
    {
        get => _replaceSource;
        set => SetProperty(ref _replaceSource, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public double ProgressValue
    {
        get => _progressValue;
        set => SetProperty(ref _progressValue, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public ICommand BrowseSourceFileCommand { get; }
    public ICommand BrowseSourceFolderCommand { get; }
    public ICommand BrowseDestinationCommand { get; }
    public ICommand StartDecryptCommand { get; }
    public ICommand CancelCommand { get; }

    public DecryptViewModel(Action<RecentOperationItem> logOperation)
    {
        _logOperation = logOperation;

        BrowseSourceFileCommand = new RelayCommand(ExecuteBrowseFile);
        BrowseSourceFolderCommand = new RelayCommand(ExecuteBrowseFolder);
        BrowseDestinationCommand = new RelayCommand(ExecuteBrowseDestination);
        StartDecryptCommand = new RelayCommand(async () => await ExecuteDecryptAsync(), () => !IsBusy && !string.IsNullOrWhiteSpace(SourcePath));
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
    }

    private void AutoSetDestination()
    {
        if (string.IsNullOrWhiteSpace(_sourcePath))
        {
            DestinationPath = string.Empty;
            return;
        }

        if (_sourcePath.EndsWith(".glkfolder", StringComparison.OrdinalIgnoreCase))
        {
            DestinationPath = _sourcePath[..^10];
        }
        else if (_sourcePath.EndsWith(".glk", StringComparison.OrdinalIgnoreCase))
        {
            DestinationPath = _sourcePath[..^4];
        }
        else
        {
            DestinationPath = _sourcePath + "_decrypted";
        }
    }

    private void ExecuteBrowseFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Green Lock Files (*.glk)|*.glk|All Files (*.*)|*.*",
            Title = "Select Encrypted .glk File"
        };
        if (dialog.ShowDialog() == true)
        {
            SourcePath = dialog.FileName;
        }
    }

    private void ExecuteBrowseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select Encrypted .glkfolder Vault"
        };
        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.FolderName))
        {
            SourcePath = dialog.FolderName;
        }
    }

    private void ExecuteBrowseDestination()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select Destination Folder"
        };
        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.FolderName))
        {
            DestinationPath = dialog.FolderName;
        }
    }

    private async Task ExecuteDecryptAsync()
    {
        if (string.IsNullOrWhiteSpace(Password))
        {
            StatusMessage = "Please enter the decryption password.";
            return;
        }

        IsBusy = true;
        ProgressValue = 0;
        _cts = new CancellationTokenSource();

        using var secret = PasswordSecret.FromChars(Password);

        try
        {
            StatusMessage = "Decrypting and verifying authentication tags...";

            if (Directory.Exists(SourcePath))
            {
                if (FolderLockService.IsLockedFolder(SourcePath) || File.Exists(Path.Combine(SourcePath, FolderLockService.DoorLockFileName)))
                {
                    var folderLockService = new FolderLockService();
                    var progress = new Progress<string>(msg =>
                    {
                        StatusMessage = msg;
                    });

                    string restored = await folderLockService.DecryptAllFilesAsync(SourcePath, secret, progress, _cts.Token);
                    StatusMessage = "Folder unlocked and all files restored to plaintext!";
                    _logOperation(new RecentOperationItem(Path.GetFileName(restored), "Decrypt Folder", DateTime.Now, true, $"Restored files in {restored}"));
                }
                else
                {
                    // Protected Folder Decryption
                    var engine = new ProtectedFolderEngine();
                    var progress = new Progress<FolderProgressInfo>(p =>
                    {
                        ProgressValue = p.TotalItems > 0 ? (double)p.ItemsCompleted / p.TotalItems * 100.0 : 0;
                        StatusMessage = $"Restoring: [{p.ItemsCompleted}/{p.TotalItems}] {p.CurrentItem}";
                    });

                    await engine.DecryptFolderAsync(SourcePath, DestinationPath, secret, progress, _cts.Token);

                    if (ReplaceSource)
                    {
                        Directory.Delete(SourcePath, recursive: true);
                    }

                    StatusMessage = "Protected folder decrypted and restored successfully!";
                    _logOperation(new RecentOperationItem(Path.GetFileName(SourcePath), "Decrypt Folder", DateTime.Now, true, $"Restored to {DestinationPath}"));
                }
            }
            else if (File.Exists(SourcePath))
            {
                // Single File Decryption
                var reader = new GlkFileReader();
                string tempDest = DestinationPath + ".tmp";

                try
                {
                    await using (var src = File.OpenRead(SourcePath))
                    await using (var dst = File.Create(tempDest))
                    {
                        await reader.ReadAndDecryptAsync(src, dst, secret, cancellationToken: _cts.Token);
                    }

                    File.Move(tempDest, DestinationPath, overwrite: true);

                    if (ReplaceSource)
                    {
                        File.Delete(SourcePath);
                    }

                    StatusMessage = "File decrypted and authenticated successfully!";
                    _logOperation(new RecentOperationItem(Path.GetFileName(SourcePath), "Decrypt File", DateTime.Now, true, $"Restored to {DestinationPath}"));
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
            else
            {
                StatusMessage = "Source encrypted file or folder was not found.";
            }

            ProgressValue = 100;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Decryption operation cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Decryption failed: {ex.Message}";
            _logOperation(new RecentOperationItem(Path.GetFileName(SourcePath), "Decrypt", DateTime.Now, false, ex.Message));
        }
        finally
        {
            Password = string.Empty;
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }
}
