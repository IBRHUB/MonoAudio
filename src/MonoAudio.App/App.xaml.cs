using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using MonoAudio.App.Services;
using MonoAudio.App.ViewModels;

namespace MonoAudio.App;

public partial class App : Application
{
    private MainWindow? _window;
    private MainViewModel? _viewModel;
    private TrayIconService? _trayIcon;
    private AppInstance? _mainInstance;

    public App()
    {
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        _mainInstance = AppInstance.FindOrRegisterForKey("MonoAudio.Main");
        if (!_mainInstance.IsCurrent)
        {
            await _mainInstance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
            Exit();
            return;
        }
        _mainInstance.Activated += (_, _) =>
        {
            var window = _window;
            if (window is not null) window.DispatcherQueue.TryEnqueue(window.ShowWindow);
        };

        var settings = new SettingsService();
        var endpoints = new AudioEndpointService();
        var router = new AudioRouterService();
        var viewModel = new MainViewModel(endpoints, router, settings);
        _viewModel = viewModel;
        _window = new MainWindow(viewModel);
        _trayIcon = new TrayIconService();
        _trayIcon.CommandInvoked += OnTrayCommand;
        _window.SetTrayAvailable(_trayIcon.IsAvailable);
        viewModel.PropertyChanged += (_, _) =>
            _trayIcon.Update(viewModel.EndpointName, viewModel.MonoEnabled, viewModel.FollowDefaultOutput);
        _window.Closed += (_, _) =>
        {
            _trayIcon?.Dispose();
            _trayIcon = null;
        };
        _window.Activate();
        await viewModel.InitializeAsync();
        _trayIcon.Update(viewModel.EndpointName, viewModel.MonoEnabled, viewModel.FollowDefaultOutput);
    }

    private async void OnTrayCommand(object? sender, TrayCommand command)
    {
        if (_window is null || _viewModel is null) return;
        try
        {
            switch (command)
            {
                case TrayCommand.Open:
                case TrayCommand.Settings:
                    _window.ShowWindow();
                    break;
                case TrayCommand.ToggleMono:
                    await _viewModel.RequestMonoAsync(!_viewModel.MonoEnabled);
                    break;
                case TrayCommand.CenterBalance:
                    await _viewModel.RequestBalanceAsync(0);
                    break;
                case TrayCommand.Exit:
                    await _viewModel.ResetAppliedStateForExitAsync();
                    _window.ForceClose();
                    break;
            }
        }
        catch (OperationCanceledException) { }
    }
}
