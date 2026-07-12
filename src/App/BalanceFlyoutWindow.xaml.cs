using System.Numerics;
using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Auralis.App.Interop;
using Auralis.App.Models;
using Auralis.App.ViewModels;
using WinRT.Interop;

namespace Auralis.App;

public sealed partial class BalanceFlyoutWindow : Window
{
    private const int FlyoutWidth = 372;
    private const int HomeHeight = 420;
    private const int DevicesHeight = 456;
    private const int SettingsHeight = 500;
    private static readonly TimeSpan OpenDuration = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan CloseDuration = TimeSpan.FromMilliseconds(140);
    private readonly AppWindow _appWindow;
    private readonly nint _windowHandle;
    private FlyoutState _state = FlyoutState.Hidden;
    private FlyoutPage _page = FlyoutPage.Home;
    private WindowActivationState _activationState = WindowActivationState.Deactivated;
    private int _transitionVersion;
    private bool _allowClose;

    public BalanceFlyoutWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        var root = (FrameworkElement)Content;
        root.RequestedTheme = ElementTheme.Dark;
        root.DataContext = viewModel;
        viewModel.PropertyChanged += ViewModel_PropertyChanged;
        ElementCompositionPreview.SetIsTranslationEnabled(ContentRoot, true);
        _windowHandle = WindowNative.GetWindowHandle(this);
        var id = Win32Interop.GetWindowIdFromWindow(_windowHandle);
        _appWindow = AppWindow.GetFromWindowId(id);
        _appWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Auralis.ico"));
        _appWindow.IsShownInSwitchers = false;
        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }

        try { SystemBackdrop = new DesktopAcrylicBackdrop(); }
        catch (Exception) { /* The themed layer fill remains the supported fallback. */ }

        NativeMethods.UseRoundedWindowCorners(_windowHandle);
        _appWindow.Closing += OnClosing;
        Activated += OnActivated;
    }

    public MainViewModel ViewModel { get; }
    public event EventHandler? OpenEqualizerRequested;

    public void ShowFlyout()
    {
        SynchronizeBalanceControls();
        int version = ++_transitionVersion;
        if (_state is FlyoutState.Visible or FlyoutState.Showing)
        {
            Activate();
            return;
        }

        MoveToCurrentWorkArea();
        _state = FlyoutState.Showing;
        _appWindow.Show();
        NativeMethods.UseRoundedWindowCorners(_windowHandle);
        Activate();
        AnimateWindow(new Vector3(0, 24, 0), Vector3.Zero, 0, 1, OpenDuration, version, FlyoutState.Visible);
    }

    public void ToggleFlyout()
    {
        ++_transitionVersion; // Cancels a pending focus-loss dismissal before deciding.
        if (_state is FlyoutState.Visible or FlyoutState.Showing) HideFlyout();
        else ShowFlyout();
    }

    public void ShowSettings()
    {
        NavigateTo(FlyoutPage.Settings);
        ShowFlyout();
    }

    public void HideFlyout()
    {
        if (_state is FlyoutState.Hidden or FlyoutState.Hiding) return;
        int version = ++_transitionVersion;
        _state = FlyoutState.Hiding;
        AnimateWindow(Vector3.Zero, new Vector3(0, -18, 0), 1, 0, CloseDuration, version, FlyoutState.Hidden);
    }

    public void ForceClose()
    {
        ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        _allowClose = true;
        Close();
    }

    private void MoveToCurrentWorkArea()
    {
        NativeMethods.GetCursorPosition(out Windows.Graphics.PointInt32 pointer);
        DisplayArea area = DisplayArea.GetFromPoint(pointer, DisplayAreaFallback.Nearest);
        Windows.Graphics.RectInt32 work = area.WorkArea;
        int height = HeightForPage(_page);
        _appWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            work.X + work.Width - FlyoutWidth - 12,
            work.Y + work.Height - height - 12,
            FlyoutWidth,
            height));
    }

    private async void AnimateWindow(Vector3 from, Vector3 to, float opacityFrom, float opacityTo,
                                     TimeSpan duration, int version, FlyoutState completedState)
    {
        Microsoft.UI.Composition.Visual visual = ElementCompositionPreview.GetElementVisual(ContentRoot);
        Compositor compositor = visual.Compositor;
        visual.StopAnimation("Translation");
        visual.StopAnimation("Opacity");
        visual.Properties.InsertVector3("Translation", from);
        visual.Opacity = opacityFrom;

        Vector3KeyFrameAnimation translation = compositor.CreateVector3KeyFrameAnimation();
        translation.Duration = duration;
        translation.InsertKeyFrame(1, to, compositor.CreateCubicBezierEasingFunction(
            new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1.0f)));
        ScalarKeyFrameAnimation opacity = compositor.CreateScalarKeyFrameAnimation();
        opacity.Duration = duration;
        opacity.InsertKeyFrame(1, opacityTo);
        visual.StartAnimation("Translation", translation);
        visual.StartAnimation("Opacity", opacity);

        await Task.Delay(duration);
        if (version != _transitionVersion) return;
        visual.StopAnimation("Translation");
        visual.StopAnimation("Opacity");
        visual.Properties.InsertVector3("Translation", to);
        visual.Opacity = opacityTo;
        _state = completedState;
        if (completedState == FlyoutState.Hidden) _appWindow.Hide();
    }

    private void NavigateTo(FlyoutPage page)
    {
        _page = page;
        HomePage.Visibility = page == FlyoutPage.Home ? Visibility.Visible : Visibility.Collapsed;
        DevicesPage.Visibility = page == FlyoutPage.Devices ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = page == FlyoutPage.Settings ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Visibility = page == FlyoutPage.Home ? Visibility.Collapsed : Visibility.Visible;
        SettingsButton.Visibility = page == FlyoutPage.Settings ? Visibility.Collapsed : Visibility.Visible;
        FooterRow.Height = new GridLength(page == FlyoutPage.Settings ? 0 : 49);
        PageTitle.Text = page switch
        {
            FlyoutPage.Devices => "Sound output",
            FlyoutPage.Settings => "Settings",
            _ => "Auralis"
        };
        if (_state != FlyoutState.Hidden)
        {
            MoveToCurrentWorkArea();
            PageTransitionStoryboard.Stop();
            PageTransitionStoryboard.Begin();
        }
    }

    private static int HeightForPage(FlyoutPage page) => page switch
    {
        FlyoutPage.Devices => DevicesHeight,
        FlyoutPage.Settings => SettingsHeight,
        _ => HomeHeight
    };

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowClose) return;
        args.Cancel = true;
        HideFlyout();
    }

    private async void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        _activationState = args.WindowActivationState;
        if (_state is FlyoutState.Hidden or FlyoutState.Hiding ||
            args.WindowActivationState != WindowActivationState.Deactivated) return;

        int observedVersion = _transitionVersion;
        await Task.Delay(90);
        if (observedVersion == _transitionVersion &&
            _activationState == WindowActivationState.Deactivated)
            HideFlyout();
    }

    private async void BalanceSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        UpdatePresetButtons(e.NewValue);
        if (ViewModel.IsInitialized && BalanceSlider.IsEnabled &&
            Math.Abs(e.NewValue - ViewModel.BalanceValue) >= 1)
            await ViewModel.RequestBalanceAsync((int)Math.Round(e.NewValue));
    }

    private void UpdatePresetButtons(double value)
    {
        LeftPresetButton.IsChecked = Math.Abs(value + 100) < 0.5;
        CenterPresetButton.IsChecked = Math.Abs(value) < 0.5;
        RightPresetButton.IsChecked = Math.Abs(value - 100) < 0.5;
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(MainViewModel.Balance) or nameof(MainViewModel.BalanceValue))) return;
        if (!DispatcherQueue.HasThreadAccess)
        {
            DispatcherQueue.TryEnqueue(SynchronizeBalanceControls);
            return;
        }
        SynchronizeBalanceControls();
    }

    private void SynchronizeBalanceControls()
    {
        double value = ViewModel.BalanceValue;
        if (Math.Abs(BalanceSlider.Value - value) >= 0.5) BalanceSlider.Value = value;
        UpdatePresetButtons(value);
    }

    private async void BalanceSlider_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
        await ViewModel.RequestBalanceAsync(0, true);
    }

    private void Output_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ViewModel.CanAcceptEndpointSelection && sender is ListView list &&
            list.SelectedItem is AudioEndpoint endpoint && endpoint != ViewModel.SelectedEndpoint)
            ViewModel.SelectedEndpoint = endpoint;
        if (sender is ListView && ViewModel.SelectedEndpoint is not null) NavigateTo(FlyoutPage.Home);
    }

    private void Output_Click(object sender, RoutedEventArgs e) => NavigateTo(FlyoutPage.Devices);
    private void Settings_Click(object sender, RoutedEventArgs e) => NavigateTo(FlyoutPage.Settings);
    private void Back_Click(object sender, RoutedEventArgs e) => NavigateTo(FlyoutPage.Home);
    private void ConfigureApo_Click(object sender, RoutedEventArgs e) => ViewModel.OpenDeviceSelector();
    private void OpenEqualizer_Click(object sender, RoutedEventArgs e) =>
        OpenEqualizerRequested?.Invoke(this, EventArgs.Empty);
    private static void SetAnimatedIconState(object sender, string state)
    {
        if (sender is Button { Content: AnimatedIcon icon }) AnimatedIcon.SetState(icon, state);
    }
    private void IconButton_PointerEntered(object sender, PointerRoutedEventArgs e) =>
        SetAnimatedIconState(sender, "PointerOver");
    private void IconButton_PointerExited(object sender, PointerRoutedEventArgs e) =>
        SetAnimatedIconState(sender, "Normal");
    private void IconButton_PointerPressed(object sender, PointerRoutedEventArgs e) =>
        SetAnimatedIconState(sender, "Pressed");
    private void IconButton_PointerReleased(object sender, PointerRoutedEventArgs e) =>
        SetAnimatedIconState(sender, "PointerOver");
    private async void Mono_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton toggle)
            await ViewModel.SetMonoEnabledAsync(toggle.IsChecked == true);
    }
    private async void ProcessingEnabled_Toggled(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsInitialized && sender is ToggleSwitch toggle)
            await ViewModel.SetProcessingEnabledAsync(toggle.IsOn);
    }
    private async void Left_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RequestBalanceAsync(-100, true);
        UpdatePresetButtons(-100);
    }
    private async void Center_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RequestBalanceAsync(0, true);
        UpdatePresetButtons(0);
    }
    private async void Right_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RequestBalanceAsync(100, true);
        UpdatePresetButtons(100);
    }
    private async void Reset_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.RequestBalanceAsync(0, true);

    private enum FlyoutState { Hidden, Showing, Visible, Hiding }
    private enum FlyoutPage { Home, Devices, Settings }
}
