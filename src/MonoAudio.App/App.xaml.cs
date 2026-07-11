using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using MonoAudio.App.Services;
using MonoAudio.App.ViewModels;
using MonoAudio.Core;

namespace MonoAudio.App;

public partial class App : Application
{
    private static readonly string StartupLog = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Mono Audio", "startup.log");
    private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcher =
        Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
    private MainViewModel? _viewModel;
    private BalanceFlyoutWindow? _flyout;
    private SettingsWindow? _settings;
    private TrayIconService? _tray;
    private AppInstance? _mainInstance;

    public App()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StartupLog)!);
        File.WriteAllText(StartupLog, $"{DateTimeOffset.Now:O} App constructed{Environment.NewLine}");
        UnhandledException += (_, args) =>
            File.AppendAllText(StartupLog, $"UNHANDLED {args.Exception}{Environment.NewLine}");
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        Log("OnLaunched");
        _mainInstance = AppInstance.FindOrRegisterForKey("MonoAudio.Main");
        Log($"AppInstance current={_mainInstance.IsCurrent}");
        if (!_mainInstance.IsCurrent)
        {
            await _mainInstance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
            Exit();
            return;
        }

        _viewModel = new MainViewModel(new AudioEndpointService(), new EqualizerApoService(), new SettingsService());
        // Keep a real HWND alive before the first await; a tray-first WinUI app otherwise
        // has no window owner and the application can terminate during asynchronous startup.
        _flyout = CreateFlyout(_viewModel);
        Log("Flyout created");
        await _viewModel.InitializeAsync();
        Log("ViewModel initialized");
        _tray = new TrayIconService();
        Log($"Tray available={_tray.IsAvailable}");
        _tray.CommandInvoked += OnTrayCommand;
        _viewModel.PropertyChanged += (_, _) =>
            _tray.Update(_viewModel.EndpointName, _viewModel.Balance);
        _tray.Update(_viewModel.EndpointName, _viewModel.Balance);

        _mainInstance.Activated += (_, _) => _dispatcher.TryEnqueue(ShowFlyout);
        if (!args.Arguments.Contains("--background", StringComparison.OrdinalIgnoreCase)) ShowFlyout();
        Log("Startup complete");
    }

    private static void Log(string message) =>
        File.AppendAllText(StartupLog, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");

    private void ShowFlyout()
    {
        if (_viewModel is null) return;
        _flyout?.ToggleFlyout();
    }

    private BalanceFlyoutWindow CreateFlyout(MainViewModel viewModel)
    {
        var window = new BalanceFlyoutWindow(viewModel);
        window.SettingsRequested += (_, _) => ShowSettings();
        return window;
    }

    private void ShowSettings()
    {
        if (_viewModel is null) return;
        _settings ??= new SettingsWindow(_viewModel);
        _settings.ShowWindow();
    }

    private async void OnTrayCommand(object? sender, TrayCommand command)
    {
        if (_viewModel is null) return;
        switch (command)
        {
            case TrayCommand.Open: ShowFlyout(); break;
            case TrayCommand.Settings: ShowSettings(); break;
            case TrayCommand.CenterBalance: await _viewModel.RequestBalanceAsync(0, true); break;
            case TrayCommand.Exit:
                await _viewModel.ResetAppliedStateForExitAsync();
                _flyout?.ForceClose();
                _settings?.ForceClose();
                _tray?.Dispose();
                _viewModel.Dispose();
                Exit();
                break;
        }
    }
}
