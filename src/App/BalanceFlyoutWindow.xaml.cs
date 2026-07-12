using System.Numerics;
using System.ComponentModel;
using System.Diagnostics;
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
    private const int AdvancedHomeHeight = 592;
    private const int DevicesHeight = 456;
    private const int SettingsHeight = 445;
    private static readonly TimeSpan OpenDuration = TimeSpan.FromMilliseconds(380);
    private static readonly TimeSpan CloseDuration = TimeSpan.FromMilliseconds(300);
    private readonly AppWindow _appWindow;
    private readonly nint _windowHandle;
    private FlyoutState _state = FlyoutState.Hidden;
    private FlyoutPage _page = FlyoutPage.Home;
    private WindowActivationState _activationState = WindowActivationState.Deactivated;
    private int _transitionVersion;
    private bool _allowClose;
    private bool _advancedExpanded;
    private int _resizeVersion;
    private Windows.Graphics.RectInt32 _restingBounds;
    private bool _restoringEndpointSelection;

    public BalanceFlyoutWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        var root = (FrameworkElement)Content;
        root.RequestedTheme = ElementTheme.Dark;
        root.DataContext = viewModel;
        viewModel.PropertyChanged += ViewModel_PropertyChanged;
        ElementCompositionPreview.SetIsTranslationEnabled(ContentRoot, true);
        ElementCompositionPreview.SetIsTranslationEnabled(AdvancedPanel, true);
        _windowHandle = WindowNative.GetWindowHandle(this);
        var id = Win32Interop.GetWindowIdFromWindow(_windowHandle);
        _appWindow = AppWindow.GetFromWindowId(id);
        _appWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Auralis.ico"));
        _appWindow.IsShownInSwitchers = false;
        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(true, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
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
        SynchronizeAdvancedControls(false);
        int version = ++_transitionVersion;
        if (_state is FlyoutState.Visible or FlyoutState.Showing)
        {
            Activate();
            return;
        }

        MoveToCurrentWorkArea();
        _state = FlyoutState.Showing;
        int hiddenOffset = _restingBounds.Height + 12;
        _appWindow.Move(new Windows.Graphics.PointInt32(
            _restingBounds.X, _restingBounds.Y + hiddenOffset));
        _appWindow.Show();
        NativeMethods.UseRoundedWindowCorners(_windowHandle);
        Activate();
        AnimateWindow(hiddenOffset, 0, OpenDuration, version, FlyoutState.Visible);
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
        AnimateWindow(0, _restingBounds.Height + 12,
                      CloseDuration, version, FlyoutState.Hidden);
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
        _restingBounds = new Windows.Graphics.RectInt32(
            work.X + work.Width - FlyoutWidth - 12,
            work.Y + work.Height - height - 12,
            FlyoutWidth,
            height);
        _appWindow.MoveAndResize(_restingBounds);
    }

    private async void AnimateWindow(int startOffset, int endOffset, TimeSpan duration,
                                     int version, FlyoutState completedState)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < duration)
        {
            if (version != _transitionVersion) return;
            double progress = Math.Clamp(stopwatch.Elapsed.TotalMilliseconds /
                                         duration.TotalMilliseconds, 0, 1);
            double eased = progress * progress * (3 - 2 * progress);
            int offset = (int)Math.Round(startOffset + (endOffset - startOffset) * eased);
            _appWindow.Move(new Windows.Graphics.PointInt32(
                _restingBounds.X, _restingBounds.Y + offset));
            await Task.Delay(8);
        }
        if (version != _transitionVersion) return;
        _appWindow.Move(new Windows.Graphics.PointInt32(
            _restingBounds.X, _restingBounds.Y + endOffset));
        _state = completedState;
        if (completedState == FlyoutState.Hidden)
        {
            _appWindow.Hide();
            _appWindow.Move(new Windows.Graphics.PointInt32(_restingBounds.X, _restingBounds.Y));
        }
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

    private int HeightForPage(FlyoutPage page) => page switch
    {
        FlyoutPage.Devices => DevicesHeight,
        FlyoutPage.Settings => SettingsHeight,
        _ => _advancedExpanded ? AdvancedHomeHeight : HomeHeight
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
        if (!DispatcherQueue.HasThreadAccess)
        {
            DispatcherQueue.TryEnqueue(() => ViewModel_PropertyChanged(sender, e));
            return;
        }
        if (e.PropertyName is nameof(MainViewModel.Balance) or nameof(MainViewModel.BalanceValue))
            SynchronizeBalanceControls();
        else if (e.PropertyName == nameof(MainViewModel.IsAdvancedEnabled))
            SynchronizeAdvancedControls(true);
        else if (e.PropertyName is nameof(MainViewModel.LeftLevelValue) or nameof(MainViewModel.RightLevelValue))
            SynchronizeChannelLevelControls();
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

    private async void Advanced_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton toggle)
            await ViewModel.SetAdvancedEnabledAsync(toggle.IsChecked == true);
    }

    private async void RightLevelSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (ViewModel.IsInitialized && RightLevelSlider.IsEnabled &&
            Math.Abs(e.NewValue - ViewModel.RightLevelValue) >= 1)
            await ViewModel.RequestRightLevelAsync((int)Math.Round(e.NewValue));
    }

    private async void LeftLevelSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (ViewModel.IsInitialized && LeftLevelSlider.IsEnabled &&
            Math.Abs(e.NewValue - ViewModel.LeftLevelValue) >= 1)
            await ViewModel.RequestLeftLevelAsync((int)Math.Round(e.NewValue));
    }

    private async void RightLevelSlider_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
        await ViewModel.RequestRightLevelAsync(100);
    }

    private async void LeftLevelSlider_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
        await ViewModel.RequestLeftLevelAsync(100);
    }

    private void SynchronizeChannelLevelControls()
    {
        if (Math.Abs(RightLevelSlider.Value - ViewModel.RightLevelValue) >= 0.5)
            RightLevelSlider.Value = ViewModel.RightLevelValue;
        if (Math.Abs(LeftLevelSlider.Value - ViewModel.LeftLevelValue) >= 0.5)
            LeftLevelSlider.Value = ViewModel.LeftLevelValue;
    }

    private void SynchronizeAdvancedControls(bool animate)
    {
        bool expanded = ViewModel.IsAdvancedEnabled;
        AdvancedButton.IsChecked = expanded;
        SynchronizeChannelLevelControls();
        if (_advancedExpanded == expanded)
        {
            AdvancedPanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            AdvancedPanel.Opacity = expanded ? 1 : 0;
            return;
        }
        _advancedExpanded = expanded;
        if (animate && _page == FlyoutPage.Home && _state is FlyoutState.Visible or FlyoutState.Showing)
            _ = AnimateAdvancedStateAsync(expanded);
        else
        {
            AdvancedPanel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            AdvancedPanel.Opacity = expanded ? 1 : 0;
        }
    }

    private async Task AnimateAdvancedStateAsync(bool expanded)
    {
        int version = ++_resizeVersion;
        if (expanded) AdvancedPanel.Visibility = Visibility.Visible;
        Microsoft.UI.Composition.Visual panelVisual = ElementCompositionPreview.GetElementVisual(AdvancedPanel);
        Compositor compositor = panelVisual.Compositor;
        panelVisual.StopAnimation("Translation");
        panelVisual.StopAnimation("Opacity");
        panelVisual.Properties.InsertVector3("Translation", new Vector3(0, expanded ? -10 : 0, 0));
        panelVisual.Opacity = expanded ? 0 : 1;
        var translation = compositor.CreateVector3KeyFrameAnimation();
        translation.Duration = TimeSpan.FromMilliseconds(210);
        translation.InsertKeyFrame(1, new Vector3(0, expanded ? 0 : -8, 0));
        var opacity = compositor.CreateScalarKeyFrameAnimation();
        opacity.Duration = TimeSpan.FromMilliseconds(expanded ? 180 : 120);
        opacity.InsertKeyFrame(1, expanded ? 1 : 0);
        panelVisual.StartAnimation("Translation", translation);
        panelVisual.StartAnimation("Opacity", opacity);

        NativeMethods.GetCursorPosition(out Windows.Graphics.PointInt32 pointer);
        Windows.Graphics.RectInt32 work = DisplayArea.GetFromPoint(pointer, DisplayAreaFallback.Nearest).WorkArea;
        int from = expanded ? HomeHeight : AdvancedHomeHeight;
        int to = expanded ? AdvancedHomeHeight : HomeHeight;
        const int frames = 14;
        for (int frame = 1; frame <= frames; frame++)
        {
            if (version != _resizeVersion) return;
            double progress = frame / (double)frames;
            double eased = 1 - Math.Pow(1 - progress, 3);
            int height = (int)Math.Round(from + (to - from) * eased);
            _appWindow.MoveAndResize(new Windows.Graphics.RectInt32(
                work.X + work.Width - FlyoutWidth - 12,
                work.Y + work.Height - height - 12,
                FlyoutWidth, height));
            await Task.Delay(15);
        }
        _restingBounds = new Windows.Graphics.RectInt32(
            work.X + work.Width - FlyoutWidth - 12,
            work.Y + work.Height - to - 12,
            FlyoutWidth, to);
        if (version == _resizeVersion && !expanded)
            AdvancedPanel.Visibility = Visibility.Collapsed;
    }

    private void Output_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_restoringEndpointSelection) return;
        if (!ViewModel.CanAcceptEndpointSelection || sender is not ListView list ||
            list.SelectedItem is not AudioEndpoint endpoint) return;
        if (!endpoint.IsEqualizerApoEnabled)
        {
            _restoringEndpointSelection = true;
            try { list.SelectedItem = ViewModel.SelectedEndpoint; }
            finally { _restoringEndpointSelection = false; }
            ViewModel.OpenDeviceSelector();
            return;
        }
        if (endpoint != ViewModel.SelectedEndpoint)
            ViewModel.SelectedEndpoint = endpoint;
        NavigateTo(FlyoutPage.Home);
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
    private async void Processing_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsInitialized && sender is ToggleButton toggle)
            await ViewModel.SetProcessingEnabledAsync(toggle.IsChecked == true);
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
