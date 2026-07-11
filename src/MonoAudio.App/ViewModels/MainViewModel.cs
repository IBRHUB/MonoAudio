using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MonoAudio.App.Models;
using MonoAudio.App.Services;
using MonoAudio.Core;

namespace MonoAudio.App.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly AudioEndpointService _endpoints;
    private readonly EqualizerApoService _equalizerApo;
    private readonly SettingsService _settingsService;
    private readonly CancellationTokenSource _lifetime = new();
    private AppSettings _settings = new();
    private AudioEndpoint? _selectedEndpoint;
    private string? _activeEndpointId;
    private bool _initialized;
    private bool _refreshing;
    private DateTime _ignoreSelectionUntilUtc;
    private int _balance;
    private int _applyVersion;
    private bool _canControl;
    private string _engineStatus = "Checking Equalizer APO…";
    private string _statusMessage = "Loading outputs…";

    public MainViewModel(AudioEndpointService endpoints, EqualizerApoService equalizerApo,
                         SettingsService settingsService)
    {
        _endpoints = endpoints;
        _equalizerApo = equalizerApo;
        _settingsService = settingsService;
        _endpoints.EndpointsChanged += OnEndpointsChanged;
    }

    public ObservableCollection<AudioEndpoint> Endpoints { get; } = [];
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool IsInitialized => _initialized;
    public bool CanAcceptEndpointSelection =>
        _initialized && !_refreshing && DateTime.UtcNow >= _ignoreSelectionUntilUtc;

    public AudioEndpoint? SelectedEndpoint
    {
        get => _selectedEndpoint;
        set
        {
            if (!SetField(ref _selectedEndpoint, value)) return;
            LoadBalance();
            RaiseEndpointProperties();
            if (_refreshing) return;
            _settings.SelectedEndpointId = value?.Id;
            _ = SaveAsync();
            if (_initialized) _ = ActivateSelectedEndpointAsync();
        }
    }

    public bool LaunchAtStartup
    {
        get => _settings.LaunchAtStartup;
        set
        {
            if (_settings.LaunchAtStartup == value) return;
            try
            {
                StartupService.SetEnabled(value);
                _settings.LaunchAtStartup = value;
                OnPropertyChanged();
                _ = SaveAsync();
            }
            catch (UnauthorizedAccessException exception) { StatusMessage = exception.Message; }
        }
    }

    public int Balance
    {
        get => _balance;
        private set
        {
            if (!SetField(ref _balance, value)) return;
            OnPropertyChanged(nameof(BalanceLabel));
            OnPropertyChanged(nameof(BalanceValue));
        }
    }

    public double BalanceValue => Balance;
    public string BalanceLabel => Balance switch
    {
        0 => "Center",
        < 0 => $"Left {-Balance}%",
        _ => $"Right {Balance}%"
    };
    public bool CanControl { get => _canControl; private set => SetField(ref _canControl, value); }
    public string EndpointName => SelectedEndpoint?.FriendlyName ?? "No output selected";
    public string EndpointDetails => SelectedEndpoint is null ? "No active render output" :
        SelectedEndpoint.FormatSummary + (SelectedEndpoint.IsDefaultMultimedia ? " · Default" : string.Empty);
    public string EngineStatus { get => _engineStatus; private set => SetField(ref _engineStatus, value); }
    public string StatusMessage { get => _statusMessage; private set => SetField(ref _statusMessage, value); }

    public async Task InitializeAsync()
    {
        _settings = await _settingsService.LoadAsync(_lifetime.Token);
        OnPropertyChanged(nameof(LaunchAtStartup));
        await RefreshEndpointsAsync();
        _initialized = true;
    }

    public async Task RequestBalanceAsync(int value, bool immediate = false)
    {
        value = Math.Clamp(Math.Abs(value) <= 2 ? 0 : value, -100, 100);
        Balance = value;
        SaveBalance();
        int version = Interlocked.Increment(ref _applyVersion);
        if (!immediate) await Task.Delay(35, _lifetime.Token);
        if (version != _applyVersion || !CanControl || SelectedEndpoint is null) return;
        try
        {
            _equalizerApo.Apply(SelectedEndpoint.Id, value);
            StatusMessage = BalanceLabel;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            CanControl = false;
            StatusMessage = exception.Message;
        }
    }

    public void OpenDeviceSelector()
    {
        try { _equalizerApo.OpenDeviceSelector(); }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        { StatusMessage = exception.Message; }
    }

    public Task ResetAppliedStateForExitAsync()
    {
        Interlocked.Increment(ref _applyVersion);
        if (_activeEndpointId is not null)
        {
            try { _equalizerApo.Reset(_activeEndpointId); }
            catch (Exception) { }
        }
        CanControl = false;
        StatusMessage = "Balance restored to center";
        return Task.CompletedTask;
    }

    private async void OnEndpointsChanged(object? sender, EventArgs args)
    {
        try { await RefreshEndpointsAsync(); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
    }

    private async Task RefreshEndpointsAsync()
    {
        IReadOnlyList<AudioEndpoint> values;
        try { values = await _endpoints.GetActiveRenderEndpointsAsync(_lifetime.Token); }
        catch (COMException exception) { StatusMessage = $"Audio endpoint error (0x{exception.HResult:X8})"; return; }

        _refreshing = true;
        _ignoreSelectionUntilUtc = DateTime.UtcNow.AddMilliseconds(400);
        try
        {
            Endpoints.Clear();
            foreach (AudioEndpoint endpoint in values) Endpoints.Add(endpoint);
            SelectConfiguredEndpoint();
        }
        finally { _refreshing = false; }
        await ActivateSelectedEndpointAsync();
    }

    private async Task ActivateSelectedEndpointAsync()
    {
        CanControl = false;
        if (SelectedEndpoint is null)
        {
            EngineStatus = "No output selected";
            StatusMessage = "Choose the final output device";
            return;
        }
        if (_activeEndpointId is not null &&
            !string.Equals(_activeEndpointId, SelectedEndpoint.Id, StringComparison.OrdinalIgnoreCase))
        {
            try { _equalizerApo.Reset(_activeEndpointId); }
            catch (Exception) { }
        }

        EqualizerApoStatus status = _equalizerApo.GetStatus(SelectedEndpoint.Id);
        EngineStatus = status.Message;
        if (!status.IsReady)
        {
            _activeEndpointId = null;
            StatusMessage = "Configure Equalizer APO for this output";
            return;
        }
        try
        {
            _equalizerApo.Apply(SelectedEndpoint.Id, Balance);
            _activeEndpointId = SelectedEndpoint.Id;
            CanControl = true;
            StatusMessage = "Ready";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            EngineStatus = "Equalizer APO configuration error";
            StatusMessage = exception.Message;
        }
        await Task.CompletedTask;
    }

    private void SelectConfiguredEndpoint()
    {
        AudioEndpoint? target = Endpoints.FirstOrDefault(endpoint => endpoint.Id == _settings.SelectedEndpointId)
            ?? Endpoints.FirstOrDefault(endpoint => _equalizerApo.GetStatus(endpoint.Id).IsReady)
            ?? Endpoints.FirstOrDefault(endpoint => endpoint.IsDefaultMultimedia);
        SelectedEndpoint = target ?? Endpoints.FirstOrDefault();
    }

    private void LoadBalance()
    {
        Balance = SelectedEndpoint is not null &&
                  _settings.EndpointPreferences.TryGetValue(SelectedEndpoint.Id, out EndpointPreferences? preference)
            ? Math.Clamp(preference.Balance, -100, 100) : 0;
    }

    private void SaveBalance()
    {
        if (SelectedEndpoint is null) return;
        _settings.EndpointPreferences[SelectedEndpoint.Id] = new() { Balance = Balance };
        _ = SaveAsync();
    }

    private async Task SaveAsync()
    {
        try { await _settingsService.SaveAsync(_settings, _lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { StatusMessage = exception.Message; }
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
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public void Dispose()
    {
        _endpoints.EndpointsChanged -= OnEndpointsChanged;
        if (_activeEndpointId is not null)
        {
            try { _equalizerApo.Reset(_activeEndpointId); }
            catch (Exception) { }
        }
        _lifetime.Cancel();
        _endpoints.Dispose();
        _lifetime.Dispose();
    }
}
