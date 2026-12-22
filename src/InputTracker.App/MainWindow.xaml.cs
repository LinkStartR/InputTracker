using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using InputTracker.Storage;
using InputTracker.Input;

namespace InputTracker;

public partial class MainWindow : Window
{
    private readonly CollectionController _collection;
    private readonly WindowClosePolicy _closePolicy = new();
    private readonly DashboardViewModel? _dashboard;
    private readonly AppStorageCoordinator? _deviceCoordinator;
    private readonly DeviceAliasEditor _keyboard;
    private readonly DeviceAliasEditor _mouse;
    private readonly KeyboardLayoutModel _keyboardLayout = KeyboardLayoutModel.CreateDefault();
    private readonly DispatcherTimer _dashboardRefreshTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _dashboardRefreshInProgress;
    private bool _dashboardRefreshPending;
    private bool _refreshStopped;

    internal MainWindow(
        CollectionController collection,
        DirectoryProbeResult directory,
        DashboardViewModel? dashboard = null,
        StartupShortcutManager? startup = null,
        AppStorageDataToolsController? dataTools = null,
        AppStorageCoordinator? gamepadCoordinator = null,
        IInputCaptureControl? capture = null,
        StorageService? storage = null,
        PortableSettingsStore? settings = null)
    {
        InitializeComponent();
        _collection = collection;
        _dashboard = dashboard;
        _deviceCoordinator = gamepadCoordinator;
        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        ViewDateRangePicker.SetRange(today, today, today);
        ViewDateRangePicker.FirstRecordedDate = () => storage?.FirstRecordedDate(TimeZoneInfo.Local.Id);
        DataToolsPage.DeletionDateRangePicker.FirstRecordedDate = ViewDateRangePicker.FirstRecordedDate;

        _keyboard = KeyboardPage.Configure(dashboard, RefreshDashboardAsync, SetAliasSaving);
        _mouse = MousePage.Configure(dashboard, RefreshDashboardAsync, SetAliasSaving);
        SetAliasSaving(false);
        GamepadPage.Configure(gamepadCoordinator, capture, storage, settings, ViewRange);
        OverviewPage.ConnectFilters(KeyboardPage, MousePage, GamepadPage);
        DataToolsPage.Configure(this, directory, dataTools, dashboard);
        SettingsPage.Configure(startup, directory);
        if (dashboard is null)
        {
            DashboardRefreshStatusText.Text = string.Empty;
            RefreshDashboardButton.IsEnabled = false;
        }
        KeyboardPage.Render(KeyboardHeatmapPresentation.Create(_keyboardLayout, []), "暂无记录");
        Render(_collection.Current);

        _collection.Changed += Collection_Changed;
        _dashboardRefreshTimer.Tick += DashboardRefreshTimer_Tick;
        IsVisibleChanged += MainWindow_IsVisibleChanged;
        Closed += MainWindow_Closed;
        Loaded += MainWindow_Loaded;
    }

    public event EventHandler? MinimizeToTrayRequested;
    public event EventHandler? ExitRequested;
    internal event EventHandler<OfflineRestoreRequestedEventArgs>? OfflineRestoreRequested
    {
        add => DataToolsPage.OfflineRestoreRequested += value;
        remove => DataToolsPage.OfflineRestoreRequested -= value;
    }

    private AppDateRangeSelection ViewRange =>
        new(ViewDateRangePicker.InclusiveStartDate, ViewDateRangePicker.InclusiveEndDate);

    internal void PrepareForExplicitExit()
    {
        _closePolicy.RequestExplicitExit();
        StopRefreshing();
    }

    internal void PrepareForSessionEnding() => _closePolicy.RequestSessionEnding();

    internal void ShowDataToolExitBlocked()
    {
        DataToolsPage.ShowExitBlocked();
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    internal void PrepareForOfflineRestore()
    {
        StopRefreshing();
        DataToolsPage.PrepareForOfflineRestore();
        KeyboardPage.IsEnabled = false;
        MousePage.IsEnabled = false;
        GamepadPage.IsEnabled = false;
        RefreshDashboardButton.IsEnabled = false;
        ViewRangeControls.IsEnabled = false;
        PauseButton.IsEnabled = false;
        ResumeButton.IsEnabled = false;
    }

    internal void ShowOfflineRestoreStatus(AppOfflineRestoreStatus status) =>
        DataToolsPage.ShowOfflineRestoreStatus(status);

    private void Collection_Changed(object? sender, CollectionSnapshot snapshot) => Render(snapshot);

    private void Render(CollectionSnapshot snapshot)
    {
        StatusDot.SetResourceReference(Border.BackgroundProperty,
            snapshot.Mode == CollectionMode.Collecting ? "RecordingBrush" : "SecondaryTextBrush");
        StatusLabel.Text = snapshot.Label;
        ResumeButton.Content = snapshot.ResumeLabel;
        ResumeButton.ToolTip = snapshot.CanRestart ? "重启 InputTracker 并继续记录" : null;
        PrivacyPage.Render(snapshot);
        PauseButton.IsEnabled = snapshot.CanPause;
        ResumeButton.IsEnabled = snapshot.CanResume || snapshot.CanRestart;
        PauseButton.Visibility = snapshot.CanPause ? Visibility.Visible : Visibility.Collapsed;
        ResumeButton.Visibility = snapshot.CanResume || snapshot.CanRestart ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void PauseButton_Click(object sender, RoutedEventArgs e) =>
        await ExecuteControlAsync("暂停记录", _collection.PauseAsync);

    private async void ResumeButton_Click(object sender, RoutedEventArgs e) =>
        await ExecuteControlAsync("继续记录", _collection.ResumeAsync);

    private void TitleMinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void TitleMaximizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void TitleCloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void ExitButton_Click(object sender, RoutedEventArgs e)
    {
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_closePolicy.ShouldHideInsteadOfClose())
        {
            return;
        }

        e.Cancel = true;
        MinimizeToTrayRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            MinimizeToTrayRequested?.Invoke(this, EventArgs.Empty);
        }

        bool maximized = WindowState == WindowState.Maximized;
        TitleMaximizeIcon.Data = Geometry.Parse(maximized
            ? "M 2 0 H 10 V 8 H 8 M 0 2 H 8 V 10 H 0 Z"
            : "M 0 0 H 10 V 10 H 0 Z");
        TitleMaximizeButton.ToolTip = maximized ? "还原" : "最大化";
    }

    private async Task ExecuteControlAsync(string operation, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception error)
        {
            _collection.HandleCaptureControlException(operation, error);
        }
    }

    private async void ViewDateRangePicker_RangeChanged(object? sender, EventArgs e)
    {
        if (IsLoaded) await RefreshDashboardAsync();
    }

    private void NavigationList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, NavigationList) || ViewRangeControls is null) return;
        UpdateViewRangeVisibility();
    }

    private void UpdateViewRangeVisibility()
    {
        string? page = (NavigationList.SelectedItem as TabItem)?.Tag?.ToString();
        bool showViewRange = page is "Overview" or "KeyboardHeatmap" or "MouseButtons" or "GamepadStats" or "DataTools";
        ViewRangeControls.Visibility = showViewRange ? Visibility.Visible : Visibility.Collapsed;
        ViewRangeSpacer.Visibility = showViewRange ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateViewRangeVisibility();
        await RefreshDashboardAsync();
        if (_dashboard is null)
            GamepadPage.Refresh(ViewRange);
        else if (IsVisible && !_refreshStopped)
            _dashboardRefreshTimer.Start();
    }

    private void StopRefreshing()
    {
        _refreshStopped = true;
        _dashboardRefreshPending = false;
        _dashboardRefreshTimer.Stop();
        GamepadPage.StopCalibration();
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        StopRefreshing();
        _dashboardRefreshTimer.Tick -= DashboardRefreshTimer_Tick;
        IsVisibleChanged -= MainWindow_IsVisibleChanged;
        _collection.Changed -= Collection_Changed;
    }

    private async void MainWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_dashboard is null || !IsLoaded || _refreshStopped) return;
        if (!IsVisible)
        {
            _dashboardRefreshTimer.Stop();
            return;
        }

        await RefreshDashboardAsync();
        if (IsVisible && !_refreshStopped) _dashboardRefreshTimer.Start();
    }

    private async void DashboardRefreshTimer_Tick(object? sender, EventArgs e)
    {
        if (!_dashboardRefreshInProgress) await RefreshDashboardAsync();
    }

    private async void RefreshDashboardButton_Click(object sender, RoutedEventArgs e) =>
        await RefreshDashboardAsync();

    private void SetAliasSaving(bool saving)
    {
        _keyboard.SetSaving(saving);
        _mouse.SetSaving(saving);
    }

    private async Task RefreshDashboardAsync()
    {
        if (_dashboard is null || !IsLoaded || _refreshStopped) return;
        if (_dashboardRefreshInProgress)
        {
            _dashboardRefreshPending = true;
            return;
        }

        _dashboardRefreshInProgress = true;
        try
        {
            do
            {
                _dashboardRefreshPending = false;

                _dashboard.AnchorDate = DateOnly.FromDateTime(DateTime.Today);
                _dashboard.TimeZoneId = TimeZoneInfo.Local.Id;
                _dashboard.CustomStartDate = ViewDateRangePicker.InclusiveStartDate;
                _dashboard.CustomEndDate = ViewDateRangePicker.InclusiveEndDate;
                _dashboard.SelectedKeyboardDeviceId = _keyboard.SelectedId;
                _dashboard.SelectedMouseDeviceId = _mouse.SelectedId;
                await _dashboard.RefreshAsync();
                if (_refreshStopped || !IsLoaded) return;
                // A selection made during the read must survive until the next query.
                if (_dashboardRefreshPending) continue;
                RenderDashboard(_dashboard);
                DashboardRefreshStatusText.Text = $"更新于 {DateTime.Now:HH:mm:ss}";
                GamepadPage.Refresh(ViewRange);
            }
            while (_dashboardRefreshPending && IsLoaded);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            if (_refreshStopped) return;
            KeyboardPage.Render(KeyboardHeatmapPresentation.Create(_keyboardLayout, []), "读取失败，请刷新");
            MousePage.ShowReadFailure();
            OverviewPage.ShowReadFailure();
            DashboardRefreshStatusText.Text = "刷新失败";
        }
        finally
        {
            _dashboardRefreshInProgress = false;
        }
    }

    private void RenderDashboard(DashboardViewModel dashboard)
    {
        DeviceChoice[] keyboards = DeviceChoice.For(dashboard.Devices, StorageDeviceKind.Keyboard);
        DeviceChoice[] mice = DeviceChoice.For(dashboard.Devices, StorageDeviceKind.Mouse);
        IReadOnlySet<Guid> online = _deviceCoordinator?.OnlineKeyboardAndMouseIds() ?? new HashSet<Guid>();
        _keyboard.UpdateDevices(DeviceChoice.ForStatistics("全部键盘", keyboards, online), dashboard.SelectedKeyboardDeviceId);
        _mouse.UpdateDevices(DeviceChoice.ForStatistics("全部鼠标", mice, online), dashboard.SelectedMouseDeviceId);
        DataToolsPage.UpdateDevices(keyboards, mice, DeviceChoice.For(dashboard.Devices, StorageDeviceKind.Gamepad));

        KeyboardHeatmapPresentation heatmap = KeyboardHeatmapPresentation.Create(_keyboardLayout, dashboard.Heatmap);
        MouseButtonCounts buttons = dashboard.MouseButtons;
        double seconds = dashboard.TotalHoldDurationMicroseconds / 1_000_000d;
        string held = seconds >= 3600 ? $"{seconds / 3600:N1} 小时"
            : seconds >= 60 ? $"{seconds / 60:N1} 分钟" : $"{seconds:N1} 秒";
        KeyboardPage.Render(heatmap, $"{dashboard.TotalPressCount:N0} 次  ·  按住 {held}");
        MousePage.Render(buttons);
        OverviewPage.Render(dashboard.TotalPressCount, dashboard.TotalHoldDurationMicroseconds, heatmap, buttons);
    }
}
