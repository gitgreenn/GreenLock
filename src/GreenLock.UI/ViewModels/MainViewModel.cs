using System;
using System.Collections.ObjectModel;
using System.Windows.Input;
using GreenLock.UI.Common;

namespace GreenLock.UI.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private object _currentView;
    private string _activeTab = "Home";

    public ObservableCollection<RecentOperationItem> RecentOperations { get; } = new();

    public EncryptViewModel EncryptVM { get; }
    public DecryptViewModel DecryptVM { get; }
    public SettingsViewModel SettingsVM { get; }

    public object CurrentView
    {
        get => _currentView;
        set => SetProperty(ref _currentView, value);
    }

    public string ActiveTab
    {
        get => _activeTab;
        set => SetProperty(ref _activeTab, value);
    }

    public ICommand NavigateCommand { get; }

    public MainViewModel()
    {
        Action<RecentOperationItem> logger = item =>
        {
            App.Current.Dispatcher.Invoke(() =>
            {
                RecentOperations.Insert(0, item);
                if (RecentOperations.Count > 50)
                {
                    RecentOperations.RemoveAt(RecentOperations.Count - 1);
                }
            });
        };

        EncryptVM = new EncryptViewModel(logger);
        DecryptVM = new DecryptViewModel(logger);
        SettingsVM = new SettingsViewModel(() => RecentOperations.Clear());

        _currentView = this; // Home view
        NavigateCommand = new RelayCommand(ExecuteNavigate);
    }

    private void ExecuteNavigate(object? parameter)
    {
        if (parameter is not string target) return;

        ActiveTab = target;
        CurrentView = target switch
        {
            "Home" => this,
            "Encrypt" => EncryptVM,
            "Decrypt" => DecryptVM,
            "Settings" => SettingsVM,
            _ => this
        };
    }
}
