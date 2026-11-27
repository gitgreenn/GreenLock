using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using GreenLock.Core.Secrets;
using GreenLock.Storage.History;
using GreenLock.UI.Common;

namespace GreenLock.UI.ViewModels;

public sealed class HistoryViewModel : ViewModelBase
{
    private readonly Action<RecentOperationItem> _logOperation;
    private readonly EncryptedVersionHistoryManager _historyManager = new();
    private string _vaultPath = string.Empty;
    private string _password = string.Empty;
    private EncryptedGenerationInfo? _selectedGeneration;
    private string _statusMessage = "Select a protected folder to view version history.";
    private bool _isBusy;

    public string VaultPath
    {
        get => _vaultPath;
        set => SetProperty(ref _vaultPath, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public EncryptedGenerationInfo? SelectedGeneration
    {
        get => _selectedGeneration;
        set => SetProperty(ref _selectedGeneration, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    public ObservableCollection<EncryptedGenerationInfo> Generations { get; } = new();

    public ICommand BrowseVaultCommand { get; }
    public ICommand LoadHistoryCommand { get; }
    public ICommand RollbackCommand { get; }

    public HistoryViewModel(Action<RecentOperationItem> logOperation)
    {
        _logOperation = logOperation;

        BrowseVaultCommand = new RelayCommand(ExecuteBrowseVault);
        LoadHistoryCommand = new RelayCommand(async () => await ExecuteLoadHistoryAsync(), () => !IsBusy);
        RollbackCommand = new RelayCommand(async () => await ExecuteRollbackAsync(), () => !IsBusy && SelectedGeneration != null && !SelectedGeneration.IsCurrent);
    }

    private void ExecuteBrowseVault()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select Protected Folder Vault"
        };
        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.FolderName))
        {
            VaultPath = dialog.FolderName;
        }
    }

    private async Task ExecuteLoadHistoryAsync()
    {
        if (string.IsNullOrWhiteSpace(VaultPath) || !Directory.Exists(VaultPath))
        {
            StatusMessage = "Please select a valid protected folder vault.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Password))
        {
            StatusMessage = "Please enter the password.";
            return;
        }

        IsBusy = true;
        StatusMessage = "Authenticating and querying historical generations...";
        Generations.Clear();

        using var secret = PasswordSecret.FromChars(Password);
        try
        {
            var list = await _historyManager.ListAsync(VaultPath, secret);
            foreach (var gen in list)
            {
                Generations.Add(gen);
            }

            StatusMessage = $"Loaded {Generations.Count} generation(s).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load history: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExecuteRollbackAsync()
    {
        if (SelectedGeneration == null) return;

        IsBusy = true;
        StatusMessage = $"Rolling back to Generation {SelectedGeneration.GenerationNumber} ({SelectedGeneration.GenerationId:N})...";

        using var secret = PasswordSecret.FromChars(Password);
        try
        {
            var result = await _historyManager.RestoreAsync(VaultPath, SelectedGeneration.GenerationId, secret);
            if (!result.Succeeded)
            {
                StatusMessage = $"Rollback failed: {result.Error?.UserMessageKey}";
                _logOperation(new RecentOperationItem(Path.GetFileName(VaultPath), "Rollback", DateTime.Now, false, result.Error?.UserMessageKey ?? "Error"));
                return;
            }

            StatusMessage = $"Vault successfully rolled back to Generation {SelectedGeneration.GenerationNumber}!";
            _logOperation(new RecentOperationItem(Path.GetFileName(VaultPath), "Rollback", DateTime.Now, true, $"Restored Generation {SelectedGeneration.GenerationNumber}"));

            // Reload history to reflect the new active generation
            await ExecuteLoadHistoryAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Rollback error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
