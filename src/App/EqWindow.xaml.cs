using System.ComponentModel;
using System.Collections.ObjectModel;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Auralis.App.ViewModels;
using Auralis.Core;
using WinRT.Interop;

namespace Auralis.App;

public sealed partial class EqWindow : Window
{
    private readonly AppWindow _appWindow;
    private readonly nint _windowHandle;
    private readonly Action _closed;
    private CancellationTokenSource? _editorDebounce;
    private bool _synchronizingEditor;
    private bool _committingEditor;
    public ObservableCollection<EqFilterEditorItem> EditorFilters { get; } = [];

    public EqWindow(MainViewModel viewModel, Action closed)
    {
        ViewModel = viewModel;
        _closed = closed;
        InitializeComponent();
        ((FrameworkElement)Content).RequestedTheme = ElementTheme.Dark;
        ContentRoot.DataContext = viewModel;
        FilterList.ItemsSource = EditorFilters;
        _windowHandle = WindowNative.GetWindowHandle(this);
        _appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(_windowHandle));
        _appWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Auralis.ico"));
        _appWindow.Resize(new Windows.Graphics.SizeInt32(920, 820));
        _appWindow.Closing += OnClosing;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        RefreshGraph(false);
        SynchronizeEditor();
        try { SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop(); } catch (Exception) { }
    }

    public MainViewModel ViewModel { get; }
    public void ShowWindow() { _appWindow.Show(); Activate(); }
    public void ForceClose() => Close();

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        _editorDebounce?.Cancel();
        _editorDebounce?.Dispose();
        _closed();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.EqProfileContent) or nameof(MainViewModel.EndpointName))
        {
            RefreshGraph(e.PropertyName == nameof(MainViewModel.EqProfileContent));
            if (e.PropertyName == nameof(MainViewModel.EqProfileContent) && !_committingEditor)
                SynchronizeEditor();
        }
    }

    private void RefreshGraph(bool animate)
    {
        EqualizerApoProfile? profile = null;
        if (ViewModel.EqProfileContent is { Length: > 0 } content)
            try { profile = EqualizerApoProfile.Parse(content); } catch (FormatException) { }
        ResponseGraph.SetProfile(profile, animate);
    }

    private void SynchronizeEditor()
    {
        _synchronizingEditor = true;
        EditorFilters.Clear();
        if (ViewModel.EqProfileContent is { Length: > 0 } content)
        {
            try
            {
                EqualizerApoProfile profile = EqualizerApoProfile.Parse(content);
                PreampNumberBox.Value = profile.PreampDb;
                foreach (ParametricEqFilter filter in profile.Filters)
                    EditorFilters.Add(new(filter.Type, filter.FrequencyHz, filter.GainDb, filter.Q));
            }
            catch (FormatException) { PreampNumberBox.Value = 0; }
        }
        else
        {
            PreampNumberBox.Value = 0;
        }
        _synchronizingEditor = false;
        EditorStatus.Text = ViewModel.HasEqProfile ? "Ready" : "Import or write a profile";
        EditorStatus.Foreground = (Brush)Application.Current.Resources["MonoSecondaryTextBrush"];
    }

    private void EditorValue_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (double.IsFinite(args.NewValue))
        {
            double rounded = Math.Round(args.NewValue, 3, MidpointRounding.AwayFromZero);
            if (Math.Abs(args.NewValue - rounded) > 0.000000000001)
            {
                sender.Value = rounded;
                return;
            }
        }
        ScheduleEditorUpdate();
    }

    private void EditorSelection_Changed(object sender, SelectionChangedEventArgs e) =>
        ScheduleEditorUpdate();

    private void AddFilter_Click(object sender, RoutedEventArgs e)
    {
        EditorFilters.Add(new("PK", 1000, 0, 1));
        ScheduleEditorUpdate();
    }

    private void RemoveFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: EqFilterEditorItem filter })
        {
            EditorFilters.Remove(filter);
            ScheduleEditorUpdate();
        }
    }

    private async void ScheduleEditorUpdate()
    {
        if (_synchronizingEditor || !ViewModel.IsInitialized) return;
        _editorDebounce?.Cancel();
        _editorDebounce?.Dispose();
        var debounce = new CancellationTokenSource();
        _editorDebounce = debounce;
        try { await Task.Delay(220, debounce.Token); }
        catch (OperationCanceledException) { return; }
        if (!ReferenceEquals(_editorDebounce, debounce)) return;

        try
        {
            if (!double.IsFinite(PreampNumberBox.Value) || EditorFilters.Count == 0 ||
                EditorFilters.Any(filter => !filter.IsValid))
            {
                EditorStatus.Text = EditorFilters.Count == 0 ? "Add at least one filter" : "Complete every value";
                EditorStatus.Foreground = (Brush)Application.Current.Resources["ApoDisabledIconBrush"];
                return;
            }
            var profile = new EqualizerApoProfile(
                PreampNumberBox.Value,
                EditorFilters.Select(filter => new ParametricEqFilter(
                    filter.Type, filter.FrequencyHz, filter.GainDb, filter.Q)).ToArray());
            ResponseGraph.SetProfile(profile, true);
            EditorStatus.Text = "Saving";
            EditorStatus.Foreground = (Brush)Application.Current.Resources["MonoSecondaryTextBrush"];
            _committingEditor = true;
            try { await ViewModel.UpdateEqProfileAsync(profile.Render()); }
            finally { _committingEditor = false; }
            EditorStatus.Text = "Saved";
            EditorStatus.Foreground = (Brush)Application.Current.Resources["MonoAccentBrush"];
        }
        catch (FormatException exception)
        {
            EditorStatus.Text = exception.Message;
            EditorStatus.Foreground = (Brush)Application.Current.Resources["ApoDisabledIconBrush"];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            EditorStatus.Text = exception.Message;
            EditorStatus.Foreground = (Brush)Application.Current.Resources["ApoDisabledIconBrush"];
        }
    }

    private async void Profile_Toggled(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsInitialized && sender is ToggleSwitch toggle && toggle.IsEnabled &&
            toggle.IsOn != ViewModel.IsEqProfileEnabled)
            await ViewModel.SetEqProfileEnabledAsync(toggle.IsOn);
    }

    private async void Remove_Click(object sender, RoutedEventArgs e) => await ViewModel.RemoveEqProfileAsync();

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(".txt");
        InitializeWithWindow.Initialize(picker, _windowHandle);
        Windows.Storage.StorageFile? file = await picker.PickSingleFileAsync();
        if (file is null) return;
        try
        {
            string content = await Windows.Storage.FileIO.ReadTextAsync(file);
            await ViewModel.ImportEqProfileAsync(file.Name, content);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { ViewModel.ReportError(exception.Message); }
    }
}

public sealed class EqFilterEditorItem
{
    public EqFilterEditorItem(string type, double frequencyHz, double gainDb, double q) =>
        (Type, FrequencyHz, GainDb, Q) = (type, frequencyHz, gainDb, q);

    public string Type { get; set; }
    public double FrequencyHz { get; set; }
    public double GainDb { get; set; }
    public double Q { get; set; }
    public bool IsValid => !string.IsNullOrWhiteSpace(Type) &&
        double.IsFinite(FrequencyHz) && FrequencyHz is > 0 and <= 100000 &&
        double.IsFinite(GainDb) && GainDb is >= -100 and <= 100 &&
        double.IsFinite(Q) && Q is > 0 and <= 1000;
}
