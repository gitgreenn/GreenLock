using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GreenLock.Application.Shell;
using GreenLock.Core;
using GreenLock.Core.Secrets;
using GreenLock.Format;
using GreenLock.Storage;
using GreenLock.UI.Common;

namespace GreenLock.UI.ViewModels;

public sealed class EncryptViewModel : ViewModelBase
{
    private readonly Action<RecentOperationItem> _logOperation;
    private string _password = string.Empty;
    private string _confirmPassword = string.Empty;
    private bool _isPrivacyMode = true;
    private bool _replaceSource = false;
    private bool _isBusy;
    private double _progressValue;
    private string _statusMessage = "Ready to encrypt files or folders.";
    private CancellationTokenSource? _cts;

    public ObservableCollection<SelectedBatchItem> Items { get; } = new();

    public string Password
    {
        get => _password;
        set
        {
            if (SetProperty(ref _password, value))
            {
                OnPropertyChanged(nameof(PasswordStrengthText));
                OnPropertyChanged(nameof(PasswordStrengthColor));
            }
        }
    }

    public string ConfirmPassword
    {
        get => _confirmPassword;
        set => SetProperty(ref _confirmPassword, value);
    }

    public bool IsPrivacyMode
    {
        get => _isPrivacyMode;
        set => SetProperty(ref _isPrivacyMode, value);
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

    public string PasswordStrengthText
    {
        get
        {
            if (string.IsNullOrEmpty(_password)) return "No password entered";
            if (_password.Length < 8) return "Weak (Minimum 8 chars recommended)";
            bool hasUpper = _password.Any(char.IsUpper);
            bool hasLower = _password.Any(char.IsLower);
            bool hasDigit = _password.Any(char.IsDigit);
            bool hasSpecial = _password.Any(c => !char.IsLetterOrDigit(c));
            int score = (hasUpper ? 1 : 0) + (hasLower ? 1 : 0) + (hasDigit ? 1 : 0) + (hasSpecial ? 1 : 0) + (_password.Length >= 14 ? 1 : 0);
            return score switch
            {
                >= 4 => "Strong (Argon2id High Security)",
                3 => "Good",
                _ => "Moderate"
            };
        }
    }

    public string PasswordStrengthColor
    {
        get
        {
            if (string.IsNullOrEmpty(_password)) return "#7F8C8D";
            if (_password.Length < 8) return "#E74C3C";
            return PasswordStrengthText.StartsWith("Strong") ? "#2ECC71" : "#F39C12";
        }
    }

    public ICommand AddFilesCommand { get; }
    public ICommand AddFolderCommand { get; }
    public ICommand RemoveItemCommand { get; }
    public ICommand ClearAllCommand { get; }
    public ICommand StartEncryptCommand { get; }
    public ICommand CancelCommand { get; }

    public EncryptViewModel(Action<RecentOperationItem> logOperation)
    {
        _logOperation = logOperation;

        AddFilesCommand = new RelayCommand(ExecuteAddFiles);
        AddFolderCommand = new RelayCommand(ExecuteAddFolder);
        RemoveItemCommand = new RelayCommand(ExecuteRemoveItem);
        ClearAllCommand = new RelayCommand(() => Items.Clear());
        StartEncryptCommand = new RelayCommand(async () => await ExecuteEncryptAsync(), () => !IsBusy && Items.Count > 0);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
    }

    public void AddPath(string path)
    {
        if (File.Exists(path))
        {
            var fi = new FileInfo(path);
            Items.Add(new SelectedBatchItem
            {
                FullPath = path,
                Name = fi.Name,
                IsDirectory = false,
                SizeBytes = fi.Length
            });
        }
        else if (Directory.Exists(path))
        {
            var di = new DirectoryInfo(path);
            Items.Add(new SelectedBatchItem
            {
                FullPath = path,
                Name = di.Name,
                IsDirectory = true,
                SizeBytes = 0
            });
        }
    }

    private void ExecuteAddFiles()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Multiselect = true,
            Title = "Select Files to Encrypt"
        };
        if (dialog.ShowDialog() == true)
        {
            foreach (var file in dialog.FileNames)
            {
                AddPath(file);
            }
        }
    }

    private void ExecuteAddFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select Folder to Encrypt"
        };
        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.FolderName))
        {
            AddPath(dialog.FolderName);
        }
    }

    private void ExecuteRemoveItem(object? parameter)
    {
        if (parameter is SelectedBatchItem item)
        {
            Items.Remove(item);
        }
    }

    private async Task ExecuteEncryptAsync()
    {
        if (string.IsNullOrEmpty(_password))
        {
            StatusMessage = "Please enter an encryption password.";
            return;
        }

        if (_password != _confirmPassword)
        {
            StatusMessage = "Passwords do not match.";
            return;
        }

        IsBusy = true;
        ProgressValue = 0;
        _cts = new CancellationTokenSource();

        using var secret = PasswordSecret.FromChars(_password);
        var privacy = IsPrivacyMode ? FilenamePrivacyMode.Privacy : FilenamePrivacyMode.Standard;
        var folderEngine = new ProtectedFolderEngine();
        var fileWriter = new GlkFileWriter();

        int total = Items.Count;
        int completed = 0;

        try
        {
            foreach (var item in Items.ToList())
            {
                _cts.Token.ThrowIfCancellationRequested();
                StatusMessage = $"Encrypting: {item.Name}...";

                if (item.IsDirectory)
                {
                    var folderLockService = new FolderLockService();
                    var progress = new Progress<string>(msg =>
                    {
                        StatusMessage = msg;
                    });

                    string lockedFolder = await folderLockService.LockFolderAsync(
                        item.FullPath,
                        secret,
                        encryptIndividualFiles: true,
                        progress: progress,
                        cancellationToken: _cts.Token);

                    _logOperation(new RecentOperationItem(item.Name, "Lock Folder", DateTime.Now, true, $"Locked folder door and encrypted files"));
                }
                else
                {
                    string destGlk = item.FullPath + ".glk";
                    string tempDest = destGlk + ".tmp";

                    try
                    {
                        await using (var src = File.OpenRead(item.FullPath))
                        await using (var dst = File.Create(tempDest))
                        {
                            await fileWriter.WriteAsync(src, dst, secret, cancellationToken: _cts.Token);
                        }

                        File.Move(tempDest, destGlk, overwrite: true);

                        if (ReplaceSource)
                        {
                            SecureWipeService.WipeFile(item.FullPath);
                        }

                        _logOperation(new RecentOperationItem(item.Name, "Encrypt File", DateTime.Now, true, $"Encrypted to {Path.GetFileName(destGlk)}"));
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

                completed++;
                ProgressValue = (double)completed / total * 100.0;
            }

            StatusMessage = $"Successfully encrypted {completed} item(s)!";
            Items.Clear();
            Password = string.Empty;
            ConfirmPassword = string.Empty;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Encryption operation cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Encryption error: {ex.Message}";
            _logOperation(new RecentOperationItem("Batch Encryption", "Encrypt", DateTime.Now, false, ex.Message));
        }
        finally
        {
            Password = string.Empty;
            ConfirmPassword = string.Empty;
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }
}
