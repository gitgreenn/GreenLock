using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using GreenLock.Application.Sessions;
using GreenLock.Core.Secrets;
using GreenLock.UI.Common;

namespace GreenLock.UI.ViewModels;

public sealed class SessionsViewModel : ViewModelBase, IDisposable
{
    private readonly Action<RecentOperationItem> _logOperation;
    private readonly ProtectedSessionManager _sessionManager;
    private string _vaultPath = string.Empty;
    private string _password = string.Empty;
    private bool _hasActiveSession;
    private Guid? _activeSessionId;
    private string _workingDirectory = string.Empty;
    private string _sessionStateText = "No active session";
    private string _pendingChangesText = "None";
    private string _activeLocksText = "0 locks";
    private string _statusMessage = "Select a protected folder to open an authorized working session.";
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

    public bool HasActiveSession
    {
        get => _hasActiveSession;
        set => SetProperty(ref _hasActiveSession, value);
    }

    public string WorkingDirectory
    {
        get => _workingDirectory;
        set => SetProperty(ref _workingDirectory, value);
    }

    public string SessionStateText
    {
        get => _sessionStateText;
        set => SetProperty(ref _sessionStateText, value);
    }

    public string PendingChangesText
    {
        get => _pendingChangesText;
        set => SetProperty(ref _pendingChangesText, value);
    }

    public string ActiveLocksText
    {
        get => _activeLocksText;
        set => SetProperty(ref _activeLocksText, value);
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

    public ICommand BrowseVaultCommand { get; }
    public ICommand OpenSessionCommand { get; }
    public ICommand SaveChangesCommand { get; }
    public ICommand DiscardChangesCommand { get; }
    public ICommand OpenWorkspaceCommand { get; }
    public ICommand RefreshStatusCommand { get; }

    public SessionsViewModel(Action<RecentOperationItem> logOperation)
    {
        _logOperation = logOperation;
        _sessionManager = new ProtectedSessionManager();

        BrowseVaultCommand = new RelayCommand(ExecuteBrowseVault);
        OpenSessionCommand = new RelayCommand(async () => await ExecuteOpenSessionAsync(), () => !HasActiveSession && !IsBusy);
        SaveChangesCommand = new RelayCommand(async () => await ExecuteCloseSessionAsync(SessionCloseMode.SaveAndEncrypt), () => HasActiveSession && !IsBusy);
        DiscardChangesCommand = new RelayCommand(async () => await ExecuteCloseSessionAsync(SessionCloseMode.Discard), () => HasActiveSession && !IsBusy);
        OpenWorkspaceCommand = new RelayCommand(ExecuteOpenWorkspace, () => HasActiveSession && Directory.Exists(WorkingDirectory));
        RefreshStatusCommand = new RelayCommand(async () => await ExecuteRefreshStatusAsync(), () => HasActiveSession && !IsBusy);
    }

    private void ExecuteBrowseVault()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select Protected Folder (.glkfolder)"
        };
        if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.FolderName))
        {
            VaultPath = dialog.FolderName;
        }
    }

    private async Task ExecuteOpenSessionAsync()
    {
        if (string.IsNullOrWhiteSpace(VaultPath) || !Directory.Exists(VaultPath))
        {
            StatusMessage = "Please select a valid protected folder directory.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Password))
        {
            StatusMessage = "Please enter the password.";
            return;
        }

        IsBusy = true;
        StatusMessage = "Authenticating and decrypting isolated workspace...";

        using var secret = PasswordSecret.FromChars(Password);
        try
        {
            var result = await _sessionManager.OpenAsync(VaultPath, secret);
            if (!result.Succeeded || !result.SessionId.HasValue)
            {
                StatusMessage = $"Failed to open session: {result.Error?.UserMessageKey}";
                _logOperation(new RecentOperationItem(Path.GetFileName(VaultPath), "Open Session", DateTime.Now, false, result.Error?.UserMessageKey ?? "Unknown error"));
                return;
            }

            _activeSessionId = result.SessionId.Value;
            WorkingDirectory = result.WorkingDirectory!;
            HasActiveSession = true;
            SessionStateText = "Active (Working Copy Ready)";
            StatusMessage = "Session active. Files are ready for editing in external applications.";

            _logOperation(new RecentOperationItem(Path.GetFileName(VaultPath), "Open Session", DateTime.Now, true, $"Session {_activeSessionId:N}"));
            await ExecuteRefreshStatusAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Session open failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExecuteCloseSessionAsync(SessionCloseMode mode)
    {
        if (!_activeSessionId.HasValue) return;

        IsBusy = true;
        StatusMessage = mode == SessionCloseMode.SaveAndEncrypt
            ? "Checking for open application handles and committing changes..."
            : "Discarding changes and restoring exact baseline...";

        try
        {
            var result = await _sessionManager.RequestCloseAsync(_activeSessionId.Value, mode);
            if (!result.Succeeded)
            {
                SessionStateText = $"Locked: {result.State}";
                StatusMessage = $"Cannot close: {result.Error?.UserMessageKey}";
                return;
            }

            HasActiveSession = false;
            _activeSessionId = null;
            WorkingDirectory = string.Empty;
            SessionStateText = "Closed";
            PendingChangesText = "None";
            ActiveLocksText = "0 locks";

            if (mode == SessionCloseMode.SaveAndEncrypt)
            {
                StatusMessage = $"Session closed successfully. Changes committed: {result.ChangesCommitted}.";
                _logOperation(new RecentOperationItem(Path.GetFileName(VaultPath), "Save Session", DateTime.Now, true, $"Committed: {result.ChangesCommitted}"));
            }
            else
            {
                StatusMessage = "Session closed. Working changes discarded; original baseline preserved.";
                _logOperation(new RecentOperationItem(Path.GetFileName(VaultPath), "Discard Session", DateTime.Now, true, "Exact baseline restored"));
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Close error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ExecuteRefreshStatusAsync()
    {
        if (!_activeSessionId.HasValue) return;

        try
        {
            var status = await _sessionManager.GetStatusAsync(_activeSessionId.Value);
            SessionStateText = status.State.ToString();
            PendingChangesText = status.HasPendingChanges ? "Uncommitted changes detected" : "No changes";
            ActiveLocksText = status.ActiveHandleCount > 0 ? $"{status.ActiveHandleCount} file(s) currently open in applications" : "No active file locks";
        }
        catch
        {
            // Best effort status refresh
        }
    }

    private void ExecuteOpenWorkspace()
    {
        if (Directory.Exists(WorkingDirectory))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = WorkingDirectory,
                UseShellExecute = true
            });
        }
    }

    public void Dispose()
    {
        _sessionManager.Dispose();
    }
}
