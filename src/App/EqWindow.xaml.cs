using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Auralis.App.ViewModels;
using Auralis.Core;
using WinRT.Interop;

namespace Auralis.App;

public sealed partial class EqWindow : Window
{
    private readonly AppWindow _appWindow;
    private readonly nint _windowHandle;
    private readonly Action _closed;

    public EqWindow(MainViewModel viewModel, Action closed)
    {
        ViewModel = viewModel;
        _closed = closed;
        InitializeComponent();
        ((FrameworkElement)Content).RequestedTheme = ElementTheme.Dark;
        ContentRoot.DataContext = viewModel;
        _windowHandle = WindowNative.GetWindowHandle(this);
        _appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(_windowHandle));
        _appWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Auralis.ico"));
        _appWindow.Resize(new Windows.Graphics.SizeInt32(920, 650));
        _appWindow.Closing += OnClosing;
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        RefreshGraph(false);
        try { SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop(); } catch (Exception) { }
    }

    public MainViewModel ViewModel { get; }
    public void ShowWindow() { _appWindow.Show(); Activate(); }
    public void ForceClose() => Close();

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        _closed();
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.EqProfileContent) or nameof(MainViewModel.EndpointName))
            RefreshGraph(e.PropertyName == nameof(MainViewModel.EqProfileContent));
    }

    private void RefreshGraph(bool animate)
    {
        EqualizerApoProfile? profile = null;
        if (ViewModel.EqProfileContent is { Length: > 0 } content)
            try { profile = EqualizerApoProfile.Parse(content); } catch (FormatException) { }
        ResponseGraph.SetProfile(profile, animate);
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
