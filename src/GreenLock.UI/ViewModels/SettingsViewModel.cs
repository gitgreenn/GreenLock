using System;
using System.IO;
using System.Windows.Input;
using GreenLock.Application.Shell;
using GreenLock.UI.Common;

namespace GreenLock.UI.ViewModels;

public sealed class SettingsViewModel : ViewModelBase
{
    private bool _autoCommitOnSessionEnd = true;
    private bool _historyEnabled = true;
    private int _historyRetentionCount = 1;
    private bool _isContextMenuRegistered;
    private string _statusMessage = "Configuration is active.";

    public bool AutoCommitOnSessionEnd
    {
        get => _autoCommitOnSessionEnd;
        set
        {
            if (SetProperty(ref _autoCommitOnSessionEnd, value))
            {
                StatusMessage = "Session commit policy updated.";
            }
        }
    }

    public bool HistoryEnabled
    {
        get => _historyEnabled;
        set
        {
            if (SetProperty(ref _historyEnabled, value))
            {
                StatusMessage = "Version history setting updated.";
            }
        }
    }

    public int HistoryRetentionCount
    {
        get => _historyRetentionCount;
        set
        {
            if (SetProperty(ref _historyRetentionCount, value))
            {
                StatusMessage = $"History retention updated to {value} previous version(s).";
            }
        }
    }

    public bool IsContextMenuRegistered
    {
        get => _isContextMenuRegistered;
        set
        {
            if (SetProperty(ref _isContextMenuRegistered, value))
            {
                OnPropertyChanged(nameof(ContextMenuStatusText));
            }
        }
    }

    public string ContextMenuStatusText => _isContextMenuRegistered ? "Active" : "Deactive";

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public ICommand ClearRecentOperationsCommand { get; }
    public ICommand RegisterContextMenuCommand { get; }
    public ICommand UnregisterContextMenuCommand { get; }

    public SettingsViewModel(Action clearRecentLog)
    {
        _isContextMenuRegistered = ShellIntegrationService.IsContextMenuRegistered();

        ClearRecentOperationsCommand = new RelayCommand(() =>
        {
            clearRecentLog();
            StatusMessage = "Recent operation history cleared.";
        });

        RegisterContextMenuCommand = new RelayCommand(() =>
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath))
            {
                exePath = Path.Combine(AppContext.BaseDirectory, "GreenLock.UI.exe");
            }
            ShellIntegrationService.Register(exePath);
            IsContextMenuRegistered = true;
            StatusMessage = "Windows Explorer integration is Active.";
        });

        UnregisterContextMenuCommand = new RelayCommand(() =>
        {
            ShellIntegrationService.Unregister();
            IsContextMenuRegistered = false;
            StatusMessage = "Windows Explorer integration is Deactive.";
        });
    }
}
