using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using MonoAudio.App.ViewModels;
using Windows.System;
using WinRT.Interop;

namespace MonoAudio.App;

public sealed partial class MainWindow : Window
{
    private readonly AppWindow _appWindow;
    private bool _trayAvailable;
    private bool _allowClose;
    public MainViewModel ViewModel { get; }

    public MainWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Root.DataContext = viewModel;
        var windowId = Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this));
        _appWindow = AppWindow.GetFromWindowId(windowId);
        _appWindow.Resize(new Windows.Graphics.SizeInt32(360, 440));
        _appWindow.Closing += AppWindow_Closing;
        Closed += (_, _) => ViewModel.Dispose();
    }

    public void SetTrayAvailable(bool available) => _trayAvailable = available;

    public void ShowWindow()
    {
        _appWindow.Show();
        Activate();
    }

    public void HideWindow()
    {
        if (_trayAvailable) _appWindow.Hide();
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    private async void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowClose) return;
        args.Cancel = true;
        if (ViewModel.CloseExits || !_trayAvailable)
        {
            await ViewModel.ResetAppliedStateForExitAsync();
            ForceClose();
        }
        else
        {
            sender.Hide();
        }
    }

    private async void MonoToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle && toggle.IsEnabled)
            await ViewModel.RequestMonoAsync(toggle.IsOn);
    }

    private async void BalanceSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (BalanceSlider.IsEnabled && Math.Abs(e.NewValue - ViewModel.BalanceValue) >= 1)
            await ViewModel.RequestBalanceAsync((int)Math.Round(e.NewValue));
    }

    private async void BalanceSlider_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
        await ViewModel.RequestBalanceAsync(0);
    }

    private async void BalanceSlider_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Home)
        {
            e.Handled = true;
            await ViewModel.RequestBalanceAsync(0);
        }
    }

    private async void ResetBalance_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.RequestBalanceAsync(0);

    private void Root_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape) HideWindow();
    }
}
