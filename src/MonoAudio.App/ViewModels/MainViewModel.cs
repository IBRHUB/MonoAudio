using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MonoAudio.App.Models;
using MonoAudio.App.Services;

namespace MonoAudio.App.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly AudioEndpointService _endpointService;
    private readonly AudioRouterService _routerService;
    private readonly SettingsService _settingsService;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _routerLock = new(1, 1);
    private AppSettings _settings = new();
    private AudioEndpoint? _virtualEndpoint;
    private bool _initialized;
    private bool _routerRunning;
    private AudioEndpoint? _selectedEndpoint;
    private bool _monoEnabled;
    private int _balance;
    private bool _isBusy;
    private string _statusMessage = "Loading audio outputs…";

    public MainViewModel(AudioEndpointService endpointService, AudioRouterService routerService,
                         SettingsService settingsService)
    {
        _endpointService = endpointService;
        _routerService = routerService;
        _settingsService = settingsService;
        _endpointService.EndpointsChanged += OnEndpointsChanged;
    }

    public ObservableCollection<AudioEndpoint> Endpoints { get; } = [];
    public event PropertyChangedEventHandler? PropertyChanged;

    public AudioEndpoint? SelectedEndpoint
    {
        get => _selectedEndpoint;
        set
        {
            if (SetField(ref _selectedEndpoint, value))
            {
                _settings.SelectedEndpointId = value?.Id;
                LoadEndpointPreferences();
                RaiseEndpointProperties();
                _ = SaveAsync();
                if (_initialized) _ = EnsureRouterAsync();
            }
        }
    }

    public bool FollowDefaultOutput
    {
        get => _settings.FollowDefaultOutput;
        set
        {
            if (_settings.FollowDefaultOutput == value) return;
            _settings.FollowDefaultOutput = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanSelectEndpoint));
            SelectConfiguredEndpoint();
            _ = SaveAsync();
        }
    }

    public bool StartMinimized
    {
        get => _settings.StartMinimized;
        set { if (_settings.StartMinimized != value) { _settings.StartMinimized = value; OnPropertyChanged(); _ = SaveAsync(); } }
    }

    public bool CloseExits
    {
        get => _settings.CloseExits;
        set { if (_settings.CloseExits != value) { _settings.CloseExits = value; OnPropertyChanged(); _ = SaveAsync(); } }
    }

    public bool MonoEnabled
    {
        get => _monoEnabled;
        private set => SetField(ref _monoEnabled, value);
    }

    public int Balance
    {
        get => _balance;
        private set
        {
            if (SetField(ref _balance, value))
            {
                OnPropertyChanged(nameof(BalanceLabel));
                OnPropertyChanged(nameof(BalanceValue));
            }
        }
    }

    public double BalanceValue => Balance;
    public string BalanceLabel => Balance switch
    {
        0 => "Center",
        < 0 => $"Left {-Balance}%",
        _ => $"Right {Balance}%"
    };
    public bool CanControl => !_isBusy && _routerRunning && SelectedEndpoint is not null;
    public bool CanSelectEndpoint => !FollowDefaultOutput;
    public string EndpointName => SelectedEndpoint?.FriendlyName ?? "No active output";
    public string EndpointDetails => SelectedEndpoint is null
        ? (_endpointService.InitializationError ?? "No active render endpoint")
        : SelectedEndpoint.FormatSummary +
          (SelectedEndpoint.IsDefaultMultimedia ? " · Windows default" : string.Empty);
    public string StatusMessage { get => _statusMessage; private set => SetField(ref _statusMessage, value); }

    public async Task InitializeAsync()
    {
        _settings = await _settingsService.LoadAsync(_lifetime.Token);
        OnPropertyChanged(nameof(FollowDefaultOutput));
        OnPropertyChanged(nameof(StartMinimized));
        OnPropertyChanged(nameof(CloseExits));
        await RefreshEndpointsAsync();
        _initialized = true;
    }

    public async Task RequestMonoAsync(bool enabled)
    {
        var endpoint = SelectedEndpoint;
        if (endpoint is null || !CanControl)
        {
            StatusMessage = endpoint?.SupportSummary ?? "No output selected";
            OnPropertyChanged(nameof(MonoEnabled));
            return;
        }
        _routerService.SetParameters(enabled, Balance);
        MonoEnabled = enabled;
        SaveEndpointPreferences();
        StatusMessage = enabled ? "Mono is on" : "Stereo is preserved";
        await Task.CompletedTask;
    }

    public async Task RequestBalanceAsync(int value)
    {
        value = Math.Clamp(Math.Abs(value) <= 2 ? 0 : value, -100, 100);
        var endpoint = SelectedEndpoint;
        if (endpoint is null || !CanControl)
        {
            StatusMessage = endpoint?.SupportSummary ?? "No output selected";
            OnPropertyChanged(nameof(BalanceValue));
            return;
        }
        Balance = value;
        _routerService.SetParameters(MonoEnabled, Balance);
        SaveEndpointPreferences();
        StatusMessage = BalanceLabel;
        await Task.CompletedTask;
    }

    public async Task ResetAppliedStateForExitAsync()
    {
        var endpoint = SelectedEndpoint;
        _routerService.SetParameters(false, 0);
        _routerService.Stop();
        _routerRunning = false;
        MonoEnabled = false;
        Balance = 0;
        StatusMessage = "Stereo and center restored";
        await Task.CompletedTask;
    }

    private async void OnEndpointsChanged(object? sender, EventArgs args)
    {
        try { await RefreshEndpointsAsync(); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) { StatusMessage = exception.Message; }
    }

    private async Task RefreshEndpointsAsync()
    {
        try
        {
            var endpoints = await _endpointService.GetActiveRenderEndpointsAsync(_lifetime.Token);
            _virtualEndpoint = endpoints.FirstOrDefault(endpoint => endpoint.IsMonoAudioVirtual) ??
                               endpoints.FirstOrDefault(endpoint => endpoint.IsRouterSource);
            Endpoints.Clear();
            foreach (var endpoint in endpoints.Where(endpoint => !endpoint.IsRouterSource))
                Endpoints.Add(endpoint);
            SelectConfiguredEndpoint();
            await EnsureRouterAsync();
        }
        catch (COMException exception) { StatusMessage = $"Endpoint error (0x{exception.HResult:X8})"; }
    }

    private async Task EnsureRouterAsync()
    {
        await _routerLock.WaitAsync(_lifetime.Token);
        try
        {
            _routerRunning = false;
            OnPropertyChanged(nameof(CanControl));
            if (_virtualEndpoint is null)
            {
                _routerService.Stop();
                StatusMessage = "Install the Mono Audio virtual output or a compatible test cable";
                return;
            }
            if (SelectedEndpoint is null)
            {
                _routerService.Stop();
                StatusMessage = "Choose a physical output";
                return;
            }
            StatusMessage = "Starting audio router…";
            var status = await _routerService.StartAsync(_virtualEndpoint.Id, SelectedEndpoint.Id, _lifetime.Token);
            _routerRunning = status.IsRunning;
            OnPropertyChanged(nameof(CanControl));
            if (_routerRunning)
            {
                _routerService.SetParameters(MonoEnabled, Balance);
                StatusMessage = $"Routing at {status.SampleRate / 1000.0:0.#} kHz";
            }
            else
            {
                StatusMessage = $"Router failed (0x{status.LastError:X8})";
            }
        }
        finally { _routerLock.Release(); }
    }

    private void SelectConfiguredEndpoint()
    {
        AudioEndpoint? target = FollowDefaultOutput
            ? Endpoints.FirstOrDefault(endpoint => endpoint.IsDefaultMultimedia)
            : Endpoints.FirstOrDefault(endpoint => endpoint.Id == _settings.SelectedEndpointId);
        SelectedEndpoint = target ?? Endpoints.FirstOrDefault();
    }

    private void LoadEndpointPreferences()
    {
        if (SelectedEndpoint is null ||
            !_settings.EndpointPreferences.TryGetValue(SelectedEndpoint.Id, out var preferences))
        {
            MonoEnabled = false; Balance = 0; return;
        }
        MonoEnabled = preferences.MonoEnabled;
        Balance = Math.Clamp(preferences.Balance, -100, 100);
    }

    private void SaveEndpointPreferences()
    {
        if (SelectedEndpoint is null) return;
        _settings.EndpointPreferences[SelectedEndpoint.Id] = new EndpointPreferences
        {
            MonoEnabled = MonoEnabled,
            Balance = Balance
        };
        _ = SaveAsync();
    }

    private async Task SaveAsync()
    {
        try { await _settingsService.SaveAsync(_settings, _lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (IOException exception) { StatusMessage = $"Settings were not saved: {exception.Message}"; }
        catch (UnauthorizedAccessException exception) { StatusMessage = $"Settings access denied: {exception.Message}"; }
    }

    private void SetBusy(bool value)
    {
        _isBusy = value;
        OnPropertyChanged(nameof(CanControl));
    }

    private void RaiseEndpointProperties()
    {
        OnPropertyChanged(nameof(EndpointName));
        OnPropertyChanged(nameof(EndpointDetails));
        OnPropertyChanged(nameof(CanControl));
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; OnPropertyChanged(propertyName); return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public void Dispose()
    {
        _endpointService.EndpointsChanged -= OnEndpointsChanged;
        _lifetime.Cancel();
        _endpointService.Dispose();
        _routerService.Dispose();
        _lifetime.Dispose();
        _routerLock.Dispose();
    }
}
