using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using MonoAudio.App.ViewModels;
using WinRT.Interop;

namespace MonoAudio.App;

public sealed partial class SettingsWindow : Window
{
    private readonly AppWindow _appWindow;
    private bool _allowClose;

    public SettingsWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ((FrameworkElement)Content).DataContext = viewModel;
        var id = Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this));
        _appWindow = AppWindow.GetFromWindowId(id);
        _appWindow.Resize(new Windows.Graphics.SizeInt32(560, 520));
        _appWindow.Closing += OnClosing;
    }

    public MainViewModel ViewModel { get; }
    public void ShowWindow() { _appWindow.Show(); Activate(); }
    public void ForceClose() { _allowClose = true; Close(); }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowClose) return;
        args.Cancel = true;
        _appWindow.Hide();
    }

    private void DeviceSelector_Click(object sender, RoutedEventArgs e) => ViewModel.OpenDeviceSelector();
    private async void Reset_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.RequestBalanceAsync(0, true);
}
