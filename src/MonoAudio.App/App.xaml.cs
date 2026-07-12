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
    private readonly Mutex _appMutex = new(false, @"Local\MonoAudio.App");
    private MainViewModel? _viewModel;
    private BalanceFlyoutWindow? _flyout;
    private EqWindow? _eqWindow;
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
        if (args.Arguments.Contains("--uninstall-cleanup", StringComparison.OrdinalIgnoreCase))
        {
            RunUninstallCleanup();
            return;
        }
        _mainInstance = AppInstance.FindOrRegisterForKey("MonoAudio.Main");
        Log($"AppInstance current={_mainInstance.IsCurrent}");
        if (!_mainInstance.IsCurrent)
        {
            await _mainInstance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
            _appMutex.Dispose();
            Exit();
            return;
        }

        _viewModel = new MainViewModel(new AudioEndpointService(_dispatcher), new EqualizerApoService(), new SettingsService());
        // Keep a real HWND alive before the first await; a tray-first WinUI app otherwise
        // has no window owner and the application can terminate during asynchronous startup.
        _flyout = CreateFlyout(_viewModel);
        Log("Flyout created");
        await _viewModel.InitializeAsync();
        Log("ViewModel initialized");
        _tray = new TrayIconService(_dispatcher);
        Log($"Tray available={_tray.IsAvailable}");
        _tray.CommandInvoked += OnTrayCommand;
        _viewModel.PropertyChanged += (_, _) =>
            _tray.Update(_viewModel.EndpointName, _viewModel.Balance,
                         _viewModel.IsProcessingEnabled, _viewModel.IsMonoEnabled);
        _tray.Update(_viewModel.EndpointName, _viewModel.Balance,
                     _viewModel.IsProcessingEnabled, _viewModel.IsMonoEnabled);

        _mainInstance.Activated += (_, _) => _dispatcher.TryEnqueue(ShowFlyout);
        if (!args.Arguments.Contains("--background", StringComparison.OrdinalIgnoreCase)) ShowFlyout();
        Log("Startup complete");
    }

    private static void Log(string message) =>
        File.AppendAllText(StartupLog, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");

    private void ShowFlyout() => _flyout?.ShowFlyout();

    private BalanceFlyoutWindow CreateFlyout(MainViewModel viewModel)
    {
        var window = new BalanceFlyoutWindow(viewModel);
        window.OpenEqualizerRequested += (_, _) => ShowEqualizer();
        return window;
    }

    private void ShowEqualizer()
    {
        if (_viewModel is null) return;
        _eqWindow ??= new EqWindow(_viewModel, () => _eqWindow = null);
        _eqWindow.ShowWindow();
        _flyout?.HideFlyout();
    }

    private void ShowSettings()
    {
        _flyout?.ShowSettings();
    }

    private async void OnTrayCommand(object? sender, TrayCommand command)
    {
        if (_viewModel is null) return;
        switch (command)
        {
            case TrayCommand.Open: _flyout?.ToggleFlyout(); break;
            case TrayCommand.Settings: ShowSettings(); break;
            case TrayCommand.CenterBalance: await _viewModel.RequestBalanceAsync(0, true); break;
            case TrayCommand.ToggleProcessing:
                await _viewModel.SetProcessingEnabledAsync(!_viewModel.IsProcessingEnabled);
                break;
            case TrayCommand.Exit:
                await _viewModel.ResetAppliedStateForExitAsync();
                _flyout?.ForceClose();
                _eqWindow?.ForceClose();
                _tray?.Dispose();
                _viewModel.Dispose();
                _appMutex.Dispose();
                Exit();
                break;
        }
    }

    private void RunUninstallCleanup()
    {
        int exitCode = 0;
        try { new EqualizerApoService().CleanupManagedConfiguration(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log($"Uninstall Equalizer APO cleanup failed: {exception}");
            exitCode = 1;
        }

        try { StartupService.SetEnabled(false); }
        catch (Exception exception) when (exception is UnauthorizedAccessException or
                                           System.Security.SecurityException or IOException)
        {
            Log($"Uninstall startup cleanup failed: {exception}");
            exitCode = 1;
        }

        _appMutex.Dispose();
        Environment.Exit(exitCode);
    }
}
