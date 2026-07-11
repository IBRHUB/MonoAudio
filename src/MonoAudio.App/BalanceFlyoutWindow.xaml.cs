using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoAudio.App.Models;
using MonoAudio.App.ViewModels;
using WinRT.Interop;

namespace MonoAudio.App;

public sealed partial class BalanceFlyoutWindow : Window
{
    private const int Width = 380;
    private const int Height = 330;
    private readonly AppWindow _appWindow;
    private bool _allowClose;
    private bool _visible;

    public BalanceFlyoutWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ((FrameworkElement)Content).DataContext = viewModel;
        var id = Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this));
        _appWindow = AppWindow.GetFromWindowId(id);
        _appWindow.IsShownInSwitchers = false;
        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }
        _appWindow.Closing += OnClosing;
        Activated += OnActivated;
    }

    public MainViewModel ViewModel { get; }
    public event EventHandler? SettingsRequested;

    public void ShowFlyout()
    {
        DisplayArea area = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary);
        var work = area.WorkArea;
        _appWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            work.X + work.Width - Width - 12, work.Y + work.Height - Height - 12, Width, Height));
        _visible = true;
        _appWindow.Show();
        Activate();
    }

    public void ToggleFlyout() { if (_visible) HideFlyout(); else ShowFlyout(); }
    public void HideFlyout() { _visible = false; _appWindow.Hide(); }
    public void ForceClose() { _allowClose = true; Close(); }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowClose) return;
        args.Cancel = true;
        HideFlyout();
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (_visible && args.WindowActivationState == WindowActivationState.Deactivated)
            DispatcherQueue.TryEnqueue(HideFlyout);
    }

    private async void BalanceSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (ViewModel.IsInitialized && BalanceSlider.IsEnabled &&
            Math.Abs(e.NewValue - ViewModel.BalanceValue) >= 1)
            await ViewModel.RequestBalanceAsync((int)Math.Round(e.NewValue));
    }

    private async void BalanceSlider_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
        await ViewModel.RequestBalanceAsync(0, true);
    }

    private void Output_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ViewModel.CanAcceptEndpointSelection && sender is ComboBox combo &&
            combo.SelectedItem is AudioEndpoint endpoint && endpoint != ViewModel.SelectedEndpoint)
            ViewModel.SelectedEndpoint = endpoint;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        HideFlyout();
        SettingsRequested?.Invoke(this, EventArgs.Empty);
    }
}
