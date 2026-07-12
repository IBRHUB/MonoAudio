using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Auralis.App.Models;
using Auralis.App.Services;
using Auralis.Core;

namespace Auralis.App.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly AudioEndpointService _endpoints;
    private readonly EqualizerApoService _equalizerApo;
    private readonly SettingsService _settingsService;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly SemaphoreSlim _audioStateGate = new(1, 1);
    private CancellationTokenSource? _deviceRefreshCancellation;
    private AppSettings _settings = new();
    private AudioEndpoint? _selectedEndpoint;
    private string? _activeEndpointId;
    private bool _initialized;
    private bool _refreshing;
    private DateTime _ignoreSelectionUntilUtc;
    private int _balance;
    private int _leftLevelPercent = 100;
    private int _rightLevelPercent = 100;
    private int _applyVersion;
    private int _activationVersion;
    private bool _canControl;
    private bool _hasError;
    private string _engineStatus = "Checking Equalizer APO…";
    private string _errorMessage = string.Empty;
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
            Interlocked.Increment(ref _applyVersion);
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
            catch (UnauthorizedAccessException exception) { SetError(exception.Message); }
        }
    }

    public bool IsProcessingEnabled => _settings.IsProcessingEnabled;
    public string ProcessingStateLabel => IsProcessingEnabled ? "Enabled" : "Disabled";
    public bool IsMonoEnabled => _settings.IsMonoEnabled;
    public bool IsAdvancedEnabled => _settings.IsAdvancedEnabled;
    public bool HasEqProfile => CurrentPreferences?.EqProfileContent is { Length: > 0 };
    public bool IsEqProfileEnabled => HasEqProfile && CurrentPreferences?.IsEqProfileEnabled == true;
    public string EqProfileName => CurrentPreferences?.EqProfileName ?? "No EQ profile imported";
    public string EqProfileSummary => CurrentPreferences?.EqProfileSummary ?? "Import a Squiglink Equalizer APO file";
    public string? EqProfileContent => CurrentPreferences?.EqProfileContent;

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
    public double LeftLevelValue => _leftLevelPercent;
    public double RightLevelValue => _rightLevelPercent;
    public string LeftLevelLabel => $"{_leftLevelPercent}%";
    public string RightLevelLabel => $"{_rightLevelPercent}%";
    public string BalanceLabel => Balance switch
    {
        0 => "Center",
        < 0 => $"Left {-Balance}%",
        _ => $"Right {Balance}%"
    };
    public bool CanControl { get => _canControl; private set => SetField(ref _canControl, value); }
    public bool HasError { get => _hasError; private set => SetField(ref _hasError, value); }
    public string ErrorMessage { get => _errorMessage; private set => SetField(ref _errorMessage, value); }
    public string EndpointName => SelectedEndpoint?.FriendlyName ?? "No output selected";
    public string EndpointDetails => SelectedEndpoint is null ? "No active render output" :
        SelectedEndpoint.FormatSummary + (SelectedEndpoint.IsDefaultMultimedia ? " · Default" : string.Empty);
    public string EngineStatus { get => _engineStatus; private set => SetField(ref _engineStatus, value); }
    public string StatusMessage { get => _statusMessage; private set => SetField(ref _statusMessage, value); }

    public async Task InitializeAsync()
    {
        _settings = await _settingsService.LoadAsync(_lifetime.Token);
        OnPropertyChanged(nameof(LaunchAtStartup));
        OnPropertyChanged(nameof(IsProcessingEnabled));
        OnPropertyChanged(nameof(ProcessingStateLabel));
        OnPropertyChanged(nameof(IsMonoEnabled));
        OnPropertyChanged(nameof(IsAdvancedEnabled));
        RaiseEqProfileProperties();
        await RefreshEndpointsAsync();
        _initialized = true;
    }

    public async Task SetProcessingEnabledAsync(bool enabled)
    {
        if (_settings.IsProcessingEnabled == enabled) return;

        Interlocked.Increment(ref _applyVersion);
        Interlocked.Increment(ref _activationVersion);
        try { await _audioStateGate.WaitAsync(_lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
        try
        {
            _settings.IsProcessingEnabled = enabled;
            if (!enabled)
            {
                if (_activeEndpointId is not null)
                {
                    try { _equalizerApo.Reset(_activeEndpointId); }
                    catch (Exception) { }
                }
                _activeEndpointId = null;
                CanControl = false;
                EngineStatus = "Audio processing is turned off";
                StatusMessage = "Disabled";
            }
            else
            {
                StatusMessage = "Enabling audio processing…";
            }
            ClearError();
            OnPropertyChanged(nameof(IsProcessingEnabled));
            OnPropertyChanged(nameof(ProcessingStateLabel));
        }
        finally { _audioStateGate.Release(); }

        await SaveAsync();
        if (enabled) await ActivateSelectedEndpointAsync();
    }

    public async Task RequestBalanceAsync(int value, bool immediate = false)
    {
        int requestedValue = value;
        value = Math.Clamp(value, -100, 100);
        int magnitude = Math.Abs(value);
        value = magnitude <= 5 ? 0 : magnitude >= 97 ? Math.Sign(value) * 100 : value;
        bool refreshSnappedThumb = requestedValue != value && Balance == value;
        Balance = value;
        if (refreshSnappedThumb)
        {
            OnPropertyChanged(nameof(BalanceLabel));
            OnPropertyChanged(nameof(BalanceValue));
        }
        SaveBalance();
        int version = Interlocked.Increment(ref _applyVersion);
        try
        {
            if (!immediate) await Task.Delay(35, _lifetime.Token);
            await _audioStateGate.WaitAsync(_lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
        try
        {
            if (version != _applyVersion || !CanControl || SelectedEndpoint is null) return;
            try
            {
                ApplySelectedState(value, IsMonoEnabled);
                ClearError();
                StatusMessage = IsMonoEnabled ? "Mono audio" : BalanceLabel;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                CanControl = false;
                SetError(exception.Message);
            }
        }
        finally { _audioStateGate.Release(); }
    }

    public async Task SetMonoEnabledAsync(bool enabled)
    {
        if (_settings.IsMonoEnabled == enabled) return;
        int version = Interlocked.Increment(ref _applyVersion);
        try { await _audioStateGate.WaitAsync(_lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
        bool changed = false;
        try
        {
            if (version != _applyVersion || !CanControl || SelectedEndpoint is null)
            {
                OnPropertyChanged(nameof(IsMonoEnabled));
                return;
            }
            try
            {
                ApplySelectedState(Balance, enabled);
                _settings.IsMonoEnabled = enabled;
                changed = true;
                ClearError();
                StatusMessage = enabled ? "Mono audio" : BalanceLabel;
                OnPropertyChanged(nameof(IsMonoEnabled));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                OnPropertyChanged(nameof(IsMonoEnabled));
                SetError(exception.Message);
            }
        }
        finally { _audioStateGate.Release(); }
        if (changed) await SaveAsync();
    }

    public async Task SetAdvancedEnabledAsync(bool enabled)
    {
        if (_settings.IsAdvancedEnabled == enabled) return;
        _settings.IsAdvancedEnabled = enabled;
        OnPropertyChanged(nameof(IsAdvancedEnabled));
        await ApplyCurrentPreferencesAsync();
        await SaveAsync();
    }

    public Task RequestLeftLevelAsync(int value) => RequestChannelLevelAsync(value, true);
    public Task RequestRightLevelAsync(int value) => RequestChannelLevelAsync(value, false);

    private async Task RequestChannelLevelAsync(int value, bool isLeft)
    {
        value = Math.Clamp(value, 0, 200);
        if (Math.Abs(value - 100) <= 1) value = 100;
        if (isLeft)
        {
            if (_leftLevelPercent == value) return;
            _leftLevelPercent = value;
            OnPropertyChanged(nameof(LeftLevelValue));
            OnPropertyChanged(nameof(LeftLevelLabel));
            GetOrCreateCurrentPreferences().LeftLevelPercent = value;
        }
        else
        {
            if (_rightLevelPercent == value) return;
            _rightLevelPercent = value;
            OnPropertyChanged(nameof(RightLevelValue));
            OnPropertyChanged(nameof(RightLevelLabel));
            GetOrCreateCurrentPreferences().RightLevelPercent = value;
        }
        await ApplyCurrentPreferencesAsync();
        _ = SaveAsync();
    }

    private async Task ApplyCurrentPreferencesAsync()
    {
        int version = Interlocked.Increment(ref _applyVersion);
        try
        {
            await Task.Delay(30, _lifetime.Token);
            await _audioStateGate.WaitAsync(_lifetime.Token);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
        try
        {
            if (version != _applyVersion || !CanControl || SelectedEndpoint is null) return;
            ApplySelectedState(Balance, IsMonoEnabled);
            ClearError();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        { SetError(exception.Message); }
        finally { _audioStateGate.Release(); }
    }

    public async Task ImportEqProfileAsync(string fileName, string content)
    {
        EqualizerApoProfile profile;
        try { profile = EqualizerApoProfile.Parse(content); }
        catch (FormatException exception)
        {
            SetError(exception.Message);
            return;
        }
        if (SelectedEndpoint is null)
        {
            SetError("Choose an output before importing an EQ profile");
            return;
        }

        try { await _audioStateGate.WaitAsync(_lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
        try
        {
            EndpointPreferences preference = GetOrCreateCurrentPreferences();
            preference.EqProfileName = Path.GetFileNameWithoutExtension(fileName);
            preference.EqProfileSummary = profile.Summary;
            preference.EqProfileContent = profile.Render();
            preference.IsEqProfileEnabled = true;
            RaiseEqProfileProperties();
            if (CanControl)
                ApplySelectedState(Balance, IsMonoEnabled);
            ClearError();
            StatusMessage = $"EQ profile imported · {profile.Filters.Count} filters";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        { SetError(exception.Message); }
        finally { _audioStateGate.Release(); }
        await SaveAsync();
    }

    public async Task UpdateEqProfileAsync(string content)
    {
        EqualizerApoProfile profile = EqualizerApoProfile.Parse(content);
        if (SelectedEndpoint is null)
            throw new InvalidOperationException("Choose an output before editing the EQ profile");

        await _audioStateGate.WaitAsync(_lifetime.Token);
        try
        {
            EndpointPreferences preference = GetOrCreateCurrentPreferences();
            bool wasEmpty = string.IsNullOrWhiteSpace(preference.EqProfileContent);
            preference.EqProfileName ??= "Custom profile";
            preference.EqProfileSummary = profile.Summary;
            preference.EqProfileContent = profile.Render();
            if (wasEmpty) preference.IsEqProfileEnabled = true;
            RaiseEqProfileProperties();
            if (CanControl)
                ApplySelectedState(Balance, IsMonoEnabled);
            ClearError();
            StatusMessage = "EQ profile updated";
        }
        finally { _audioStateGate.Release(); }
        await SaveAsync();
    }

    public async Task SetEqProfileEnabledAsync(bool enabled)
    {
        EndpointPreferences? preference = CurrentPreferences;
        if (preference?.EqProfileContent is not { Length: > 0 } ||
            preference.IsEqProfileEnabled == enabled) return;
        try { await _audioStateGate.WaitAsync(_lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
        try
        {
            preference.IsEqProfileEnabled = enabled;
            if (CanControl)
                ApplySelectedState(Balance, IsMonoEnabled);
            ClearError();
            StatusMessage = enabled ? "EQ profile enabled" : "EQ profile disabled";
            RaiseEqProfileProperties();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            preference.IsEqProfileEnabled = !enabled;
            RaiseEqProfileProperties();
            SetError(exception.Message);
        }
        finally { _audioStateGate.Release(); }
        await SaveAsync();
    }

    public async Task RemoveEqProfileAsync()
    {
        EndpointPreferences? preference = CurrentPreferences;
        if (preference?.EqProfileContent is not { Length: > 0 }) return;
        try { await _audioStateGate.WaitAsync(_lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
        try
        {
            preference.IsEqProfileEnabled = false;
            preference.EqProfileName = null;
            preference.EqProfileSummary = null;
            preference.EqProfileContent = null;
            if (CanControl)
                ApplySelectedState(Balance, IsMonoEnabled);
            ClearError();
            StatusMessage = "EQ profile removed";
            RaiseEqProfileProperties();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        { SetError(exception.Message); }
        finally { _audioStateGate.Release(); }
        await SaveAsync();
    }

    public void OpenDeviceSelector()
    {
        try
        {
            _equalizerApo.OpenDeviceSelector();
            ClearError();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        { SetError(exception.Message); }
    }

    public void ReportError(string message) => SetError(message);

    public async Task ResetAppliedStateForExitAsync()
    {
        Interlocked.Increment(ref _applyVersion);
        Interlocked.Increment(ref _activationVersion);
        await _audioStateGate.WaitAsync();
        try
        {
            if (_activeEndpointId is not null)
            {
                try { _equalizerApo.Reset(_activeEndpointId); }
                catch (Exception) { }
            }
            CanControl = false;
            StatusMessage = "Balance restored to center";
        }
        finally { _audioStateGate.Release(); }
    }

    private async void OnEndpointsChanged(object? sender, EventArgs args)
    {
        _deviceRefreshCancellation?.Cancel();
        var debounce = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _deviceRefreshCancellation = debounce;
        try
        {
            await Task.Delay(180, debounce.Token);
            await RefreshEndpointsAsync();
        }
        catch (OperationCanceledException) when (debounce.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_deviceRefreshCancellation, debounce))
                _deviceRefreshCancellation = null;
            debounce.Dispose();
        }
    }

    private async Task RefreshEndpointsAsync()
    {
        await _refreshGate.WaitAsync(_lifetime.Token);
        try
        {
            IReadOnlyList<AudioEndpoint> values;
            try
            {
                values = await _endpoints.GetActiveRenderEndpointsAsync(_lifetime.Token);
                values = values.Select(endpoint => endpoint with
                {
                    IsEqualizerApoEnabled = _equalizerApo.GetStatus(endpoint.Id).IsReady
                }).ToArray();
            }
            catch (COMException exception)
            {
                SetError($"Audio endpoint error (0x{exception.HResult:X8})");
                return;
            }

            if (values.Count == 0 && _endpoints.InitializationError is { } initializationError)
            {
                EngineStatus = "Audio system unavailable";
                SetError(initializationError);
            }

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
        finally { _refreshGate.Release(); }
    }

    private async Task ActivateSelectedEndpointAsync()
    {
        int activationVersion = Interlocked.Increment(ref _activationVersion);
        CanControl = false;
        try { await _audioStateGate.WaitAsync(_lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { return; }
        try
        {
            if (activationVersion != _activationVersion) return;
            if (!IsProcessingEnabled)
            {
                EngineStatus = "Audio processing is turned off";
                StatusMessage = "Disabled";
                return;
            }
            if (SelectedEndpoint is null)
            {
                EngineStatus = "No output selected";
                StatusMessage = "Choose the final output device";
                return;
            }
            AudioEndpoint endpoint = SelectedEndpoint;
            if (_activeEndpointId is not null &&
                !string.Equals(_activeEndpointId, endpoint.Id, StringComparison.OrdinalIgnoreCase))
            {
                try { _equalizerApo.Reset(_activeEndpointId); }
                catch (Exception) { }
            }

            if (activationVersion != _activationVersion) return;
            EqualizerApoStatus status = _equalizerApo.GetStatus(endpoint.Id);
            EngineStatus = status.Message;
            if (!status.IsReady)
            {
                _activeEndpointId = null;
                StatusMessage = "Configure Equalizer APO for this output";
                return;
            }
            try
            {
                if (activationVersion != _activationVersion) return;
                ApplySelectedState(Balance, IsMonoEnabled);
                _activeEndpointId = endpoint.Id;
                CanControl = true;
                ClearError();
                StatusMessage = IsMonoEnabled ? "Mono audio" : "Ready";
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                EngineStatus = "Equalizer APO configuration error";
                SetError(exception.Message);
            }
        }
        finally { _audioStateGate.Release(); }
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
        EndpointPreferences? preference = CurrentPreferences;
        Balance = preference is null ? 0 : Math.Clamp(preference.Balance, -100, 100);
        _leftLevelPercent = preference is null ? 100 : Math.Clamp(preference.LeftLevelPercent, 0, 200);
        _rightLevelPercent = preference is null ? 100 : Math.Clamp(preference.RightLevelPercent, 0, 200);
        OnPropertyChanged(nameof(LeftLevelValue));
        OnPropertyChanged(nameof(RightLevelValue));
        OnPropertyChanged(nameof(LeftLevelLabel));
        OnPropertyChanged(nameof(RightLevelLabel));
        RaiseEqProfileProperties();
    }

    private void SaveBalance()
    {
        if (SelectedEndpoint is null) return;
        GetOrCreateCurrentPreferences().Balance = Balance;
        _ = SaveAsync();
    }

    private EndpointPreferences? CurrentPreferences => SelectedEndpoint is not null &&
        _settings.EndpointPreferences.TryGetValue(SelectedEndpoint.Id, out EndpointPreferences? preference)
            ? preference : null;

    private EndpointPreferences GetOrCreateCurrentPreferences()
    {
        if (SelectedEndpoint is null) throw new InvalidOperationException("No output is selected");
        if (!_settings.EndpointPreferences.TryGetValue(SelectedEndpoint.Id, out EndpointPreferences? preference))
        {
            preference = new EndpointPreferences
            {
                Balance = Balance,
                LeftLevelPercent = _leftLevelPercent,
                RightLevelPercent = _rightLevelPercent
            };
            _settings.EndpointPreferences[SelectedEndpoint.Id] = preference;
        }
        return preference;
    }

    private void ApplySelectedState(int balance, bool monoEnabled)
    {
        if (SelectedEndpoint is null) throw new InvalidOperationException("No output is selected");
        EndpointPreferences? preference = CurrentPreferences;
        _equalizerApo.Apply(SelectedEndpoint.Id, balance, monoEnabled,
                            preference?.EqProfileContent, preference?.IsEqProfileEnabled == true,
                            IsAdvancedEnabled, preference?.LeftLevelPercent ?? 100,
                            preference?.RightLevelPercent ?? 100);
    }

    private void RaiseEqProfileProperties()
    {
        OnPropertyChanged(nameof(HasEqProfile));
        OnPropertyChanged(nameof(IsEqProfileEnabled));
        OnPropertyChanged(nameof(EqProfileName));
        OnPropertyChanged(nameof(EqProfileSummary));
        OnPropertyChanged(nameof(EqProfileContent));
    }

    private async Task SaveAsync()
    {
        try { await _settingsService.SaveAsync(_settings, _lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { SetError(exception.Message); }
    }

    private void SetError(string message)
    {
        ErrorMessage = message;
        HasError = true;
        StatusMessage = message;
    }

    private void ClearError()
    {
        HasError = false;
        ErrorMessage = string.Empty;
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
        _deviceRefreshCancellation?.Cancel();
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
