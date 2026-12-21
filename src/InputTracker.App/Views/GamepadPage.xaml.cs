using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using InputTracker.Storage;
using InputTracker.Input;

namespace InputTracker;

public partial class GamepadPage : System.Windows.Controls.UserControl
{
    private AppStorageCoordinator? _gamepadCoordinator;
    private IInputCaptureControl? _capture;
    private StorageService? _storage;
    private PortableSettingsStore? _settings;
    private readonly DispatcherTimer _gamepadCalibrationRefreshTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private bool _updatingGamepadUi;
    private bool _userSelectedGamepadThisRun;
    private bool _gamepadAutomaticCalibrationTickInFlight;
    private bool _gamepadCalibrationUiClosed;
    private GamepadBrand? _pendingGamepadBrand;
    private RuntimeDeviceId? _gamepadCalibrationRuntimeId;
    private Guid? _gamepadPreferenceDeviceId;
    private AppDateRangeSelection _range;

    public GamepadPage()
    {
        InitializeComponent();
        GamepadRenamePopup.Opening += (_, _) => PrepareRename();
        GamepadRenamePopup.SaveRequested += (_, _) => Rename(GamepadRenamePopup.Alias);
        GamepadRenamePopup.ResetRequested += (_, _) => Rename(null);
        GamepadHeatmapItems.ItemsSource = GamepadLayoutModel.CreateXboxLayout();
        RenderMovement([]);
    }

    internal void Configure(AppStorageCoordinator? gamepadCoordinator, IInputCaptureControl? capture,
        StorageService? storage, PortableSettingsStore? settings, AppDateRangeSelection range)
    {
        _range = range;
        _gamepadCoordinator = gamepadCoordinator;
        _capture = capture;
        _storage = storage;
        _settings = settings;
        GamepadBrandSelector.ItemsSource = new[] { "Xbox", "其他品牌 / 第三方" };
        GamepadBrandSelector.SelectedIndex = -1;
        GamepadLayoutSelector.ItemsSource = new[] { "Xbox 布局" };
        GamepadLayoutSelector.SelectedIndex = -1;
        RestoreRememberedGamepadPreferences(
            settings?.Load().GamepadDeviceId ?? FindRememberedGamepadDeviceId());
        GamepadDetectDevicesButton.Click += GamepadDetectDevicesButton_Click;
        GamepadCheckButtonsButton.Click += GamepadCheckButtonsButton_Click;
        GamepadSkipButton.Click += GamepadSkipButton_Click;
        GamepadManualCalibrationButton.Click += GamepadManualCalibrationButton_Click;
        GamepadEnableStatsButton.Click += GamepadEnableStatsButton_Click;
        GamepadStatsSelector.SelectionChanged += (_, _) =>
        {
            if (_updatingGamepadUi) return;
            GamepadRenamePopup.Close();
            RefreshGamepadUi();
        };
        GamepadDeviceSelector.SelectionChanged += GamepadDeviceSelector_SelectionChanged;
        GamepadBrandSelector.SelectionChanged += GamepadBrandSelector_SelectionChanged;
        GamepadLayoutSelector.SelectionChanged += (_, _) => RefreshGamepadUi();
        _gamepadCalibrationRefreshTimer.Tick += GamepadAutomaticCalibrationRefreshTimer_Tick;
        bool gamepadReady = _gamepadCoordinator is not null && _capture is not null && _storage is not null && _settings is not null;
        GamepadDetectDevicesButton.IsEnabled = gamepadReady;
        GamepadBrandSelector.IsEnabled = gamepadReady;
        GamepadLayoutSelector.IsEnabled = gamepadReady;
    }

    internal void Refresh(AppDateRangeSelection range)
    {
        _range = range;
        RefreshGamepadUi();
    }

    internal void StopCalibration()
    {
        _gamepadCalibrationRefreshTimer.Stop();
        _gamepadCalibrationRefreshTimer.Tick -= GamepadAutomaticCalibrationRefreshTimer_Tick;
        _gamepadCalibrationUiClosed = true;
        if (_gamepadCoordinator?.IsGamepadCalibrating == true)
            _gamepadCoordinator.CancelGamepadCalibration();
        _gamepadCalibrationRuntimeId = null;
    }

    private async void GamepadDetectDevicesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_settings is null || _capture is null || _gamepadCoordinator is null) return;
        try
        {
            PortableSettings settings = _settings.Load();
            if (!settings.GamepadConsentGranted)
            {
                bool consent = new GamepadConfirmationWindow(
                    "允许检测手柄按键吗？",
                    "检测按键和摇杆布局，开启统计前会再次询问。\n\n设备标识、配置和统计只保存在本机数据文件中。不保存摇杆轨迹或扳机行程。",
                    "同意并继续",
                    "暂不授权") { Owner = Window.GetWindow(this) }.ShowDialog() == true;
                if (!consent) return;
                _settings.SetGamepadConsent(true);
            }

            _gamepadCoordinator.SetGamepadCaptureEnabled(true);
            await _capture.SetGamepadCaptureEnabledAsync(true);
            GamepadStatusText.Text = "按一下手柄按键，松开后等待识别。";
            RefreshGamepadUi();
        }
        catch (Exception error)
        {
            GamepadStatusText.Text = UserFacingError.Describe(error, "未能检测手柄，请检查连接。");
        }
    }

    private void GamepadCheckButtonsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_gamepadCoordinator is null || SelectedGamepad is not { } device) return;
        try
        {
            if (_gamepadCoordinator.IsGamepadAutomaticCalibration)
            {
                if (_gamepadCoordinator.IsGamepadTriggerAwaitingRestingConfirmation)
                {
                    if (!_gamepadCoordinator.ConfirmGamepadTriggerRestingPoint())
                    {
                        GamepadStatusText.Text = "还没有检测到扳机。请按下再松开扳机，然后确认。";
                        return;
                    }
                    RefreshGamepadUi(automaticCalibrationProgressOnly: true);
                    return;
                }

                if (_gamepadCoordinator.CurrentCalibrationTarget is null)
                {
                    bool confirmation = new GamepadConfirmationWindow(
                        "保存手柄校准？",
                        $"已识别 {_gamepadCoordinator.GamepadCalibrationBindings.Count} 个按键。请核对 Xbox 布局，保存后对新记录生效。",
                        "保存校准",
                        "返回检查") { Owner = Window.GetWindow(this) }.ShowDialog() == true;
                    if (!confirmation) return;
                    _gamepadCalibrationRefreshTimer.Stop();
                    _gamepadCoordinator.SaveGamepadCalibration(device.RuntimeId);
                    _gamepadCalibrationRuntimeId = null;
                    if (device.PersistentDeviceId is Guid selectedDeviceId)
                        _settings?.SetGamepadConfiguration(enabled: false, deviceId: selectedDeviceId);
                    SaveSelectedGamepadBrand(device);
                    GamepadStatusText.Text = "校准已保存，统计仍处于关闭状态。";
                    RefreshGamepadUi();
                    return;
                }

                bool cancel = new GamepadConfirmationWindow(
                    "取消自动检测",
                    "取消后将丢弃本次未保存的更改，原有校准设置不变。",
                    "取消检测",
                    "继续检测") { Owner = Window.GetWindow(this) }.ShowDialog() == true;
                if (cancel)
                {
                    _gamepadCalibrationRefreshTimer.Stop();
                    _gamepadCoordinator.CancelGamepadCalibration();
                    _gamepadCalibrationRuntimeId = null;
                    GamepadStatusText.Text = "已取消检测，原有校准设置不变。";
                    RefreshGamepadUi();
                }
                return;
            }

            if (_gamepadCoordinator.IsGamepadCalibrating)
            {
                if (_gamepadCoordinator.IsGamepadTriggerAwaitingRestingConfirmation)
                {
                    if (!_gamepadCoordinator.ConfirmGamepadTriggerRestingPoint())
                    {
                        GamepadStatusText.Text = "还没有检测到扳机。请按下再松开扳机，然后确认。";
                        return;
                    }
                    GamepadStatusText.Text = "松开值已记录；请将当前扳机完全按下，再确认识别结果。";
                    RefreshGamepadUi();
                    return;
                }
                if (_gamepadCoordinator.HasGamepadCalibrationCandidate)
                {
                    _gamepadCoordinator.AcceptGamepadCalibrationCandidate();
                    GamepadStatusText.Text = "已确认，请校准下一个按键。";
                    RefreshGamepadUi();
                    return;
                }
                if (_gamepadCoordinator.CurrentCalibrationTarget is not null)
                {
                    GamepadStatusText.Text = "请按提示操作。如果手柄没有这个键，请点击“此键不支持”。";
                    return;
                }
                bool confirmation = new GamepadConfirmationWindow(
                    "保存手柄校准？",
                    $"已识别 {_gamepadCoordinator.GamepadCalibrationBindings.Count} 个按键。请核对 Xbox 布局，保存后对新记录生效。",
                    "保存校准",
                    "返回检查") { Owner = Window.GetWindow(this) }.ShowDialog() == true;
                if (!confirmation) return;
                _gamepadCoordinator.SaveGamepadCalibration(device.RuntimeId);
                _gamepadCalibrationRuntimeId = null;
                if (device.PersistentDeviceId is Guid selectedDeviceId)
                    _settings?.SetGamepadConfiguration(enabled: false, deviceId: selectedDeviceId);
                SaveSelectedGamepadBrand(device);
                GamepadStatusText.Text = "校准已保存。点击“启用统计”开始记录。";
            }
            else
            {
                StorageGamepadConfiguration? previous = _gamepadCoordinator.GetGamepadConfiguration(device.RuntimeId);
                if (_gamepadCoordinator.HasEnabledGamepad || previous?.Enabled == true)
                    throw new InvalidOperationException("请先停用当前统计，再重新检测手柄按键。");
                bool triggersOnly = sender == CalibrateTriggersButton;
                bool start = new GamepadConfirmationWindow(
                    triggersOnly ? "只校准 LT / RT" : "自动检测手柄按键",
                    triggersOnly ? "先松开两个扳机，再按提示依次按下并松开。保存后替换两个扳机的设置，其他按键不变。"
                        : "按提示逐个按下并松开按键。没有的键可以跳过。\n\n校准期间不计数，最后一起保存。",
                    "开始检测",
                    "稍后再说") { Owner = Window.GetWindow(this) }.ShowDialog() == true;
                if (!start) return;
                if (triggersOnly) _gamepadCoordinator.BeginTriggerCalibration(device.RuntimeId);
                else _gamepadCoordinator.BeginGamepadAutomaticCalibration(device.RuntimeId);
                CalibrateTriggersButton.Visibility = Visibility.Collapsed;
                GamepadEnableStatsButton.IsEnabled = false;
                GamepadDetectDevicesButton.IsEnabled = false;
                GamepadDeviceSelector.IsEnabled = false;
                _gamepadCalibrationRuntimeId = device.RuntimeId;
                _gamepadCalibrationRefreshTimer.Start();
                GamepadStatusText.Text = "按下并松开提示的按键，识别后会自动进入下一项。";
            }
            RefreshGamepadUi();
        }
        catch (Exception error)
        {
            GamepadStatusText.Text = UserFacingError.Describe(error, "校准失败，请重试。");
        }
    }

    private void GamepadSkipButton_Click(object sender, RoutedEventArgs e)
    {
        if (_gamepadCoordinator?.HasGamepadCalibrationCandidate == true)
            _gamepadCoordinator.RetryGamepadCalibrationTarget();
        else
            _gamepadCoordinator?.SkipGamepadCalibrationTarget();
        RefreshGamepadUi(_gamepadCoordinator?.IsGamepadAutomaticCalibration == true);
    }

    private void GamepadManualCalibrationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_gamepadCoordinator?.IsGamepadAutomaticCalibration != true) return;
        _gamepadCoordinator.SwitchGamepadCalibrationToManual();
        _gamepadCalibrationRefreshTimer.Stop();
        GamepadStatusText.Text = "已切换到手动校准，请按提示操作并确认结果。";
        RefreshGamepadUi();
    }

    private async void GamepadEnableStatsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_gamepadCoordinator is null || _capture is null || _settings is null || SelectedGamepad is not { } device) return;
        bool configurationChanged = false;
        bool priorMotion = false;
        StorageGamepadConfiguration? previous = null;
        try
        {
            priorMotion = _settings.Load().GamepadMotionEnabled;
            previous = _gamepadCoordinator.GetGamepadConfiguration(device.RuntimeId);
            bool enable = sender == EnableMotionButton || !_gamepadCoordinator.IsGamepadEnabled(device.RuntimeId);
            if (enable)
            {
                if (_gamepadCoordinator.IsGamepadCalibrating || (previous is not { Bindings.Count: > 0 } && _gamepadCoordinator.AutomaticProfile(device.RuntimeId) is null))
                    throw new InvalidOperationException("请先校准并保存至少一个按键。");
                var profile = _gamepadCoordinator.AutomaticProfile(device.RuntimeId);
                string layout = previous is { Bindings.Count: > 0 } ? "已保存布局" : profile?.Name ?? "自动识别";
                if (previous is { Bindings.Count: > 0 } && profile is not null
                    && profile.AddMissingTriggers(previous.Bindings).Count > previous.Bindings.Count)
                    layout += "，自动补齐缺失的扳机";
                bool final = new GamepadConfirmationWindow(
                    "启用手柄统计？",
                    $"“{device.DisplayName}” · {layout}\n\n在本机统计按键次数、摇杆推动次数与方向、摇杆和扳机时长。不保存移动轨迹，可随时停用。",
                    "启用统计",
                    "暂不开启") { Owner = Window.GetWindow(this) }.ShowDialog() == true;
                if (!final) return;
            }
            _gamepadCoordinator.SetGamepadEnabled(device.RuntimeId, enable, includeMotion: enable);
            configurationChanged = true;
            if (enable) SaveSelectedGamepadBrand(device);
            bool captureEnabled = _settings.Load().GamepadConsentGranted;
            await _capture.SetGamepadCaptureEnabledAsync(captureEnabled);
            GamepadStatusText.Text = string.Empty;
            RefreshGamepadUi();
        }
        catch (Exception error)
        {
            if (configurationChanged)
            {
                try
                {
                    _gamepadCoordinator.SetGamepadEnabled(device.RuntimeId, previous?.Enabled == true, priorMotion);
                    await _capture.SetGamepadCaptureEnabledAsync(_settings.Load().GamepadConsentGranted);
                }
                catch { }
            }
            GamepadStatusText.Text = UserFacingError.Describe(error, "无法切换手柄统计，请重试。");
        }
    }

    private GamepadDeviceChoice? SelectedGamepad => GamepadDeviceSelector.SelectedItem as GamepadDeviceChoice;

    private void GamepadDeviceSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingGamepadUi) return;
        if (_gamepadCalibrationRuntimeId is RuntimeDeviceId calibrationDevice
            && SelectedGamepad?.RuntimeId != calibrationDevice)
        {
            _gamepadCalibrationRefreshTimer.Stop();
            _gamepadCoordinator?.CancelGamepadCalibration();
            _gamepadCalibrationRuntimeId = null;
            GamepadStatusText.Text = "所选手柄已变化，未保存的校准已取消。";
        }
        _userSelectedGamepadThisRun = true;
        GamepadStatusText.Text = string.Empty;
        RestoreRememberedGamepadPreferences(SelectedGamepad?.PersistentDeviceId, keepPendingBrand: true);
        RefreshGamepadUi();
    }

    private void GamepadBrandSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingGamepadUi) return;
        GamepadBrand? brand = SelectedGamepadBrand;
        if (SelectedGamepad is { PersistentDeviceId: Guid deviceId } && brand is GamepadBrand selectedBrand)
        {
            if (_settings?.Load().GamepadConsentGranted == true)
                _settings.SetGamepadBrand(deviceId, selectedBrand);
            _pendingGamepadBrand = null;
        }
        else
        {
            _pendingGamepadBrand = brand;
        }

        RefreshGamepadUi();
    }

    private GamepadBrand? SelectedGamepadBrand => GamepadBrandSelector.SelectedItem switch
    {
        "Xbox" => GamepadBrand.Xbox,
        "其他品牌 / 第三方" => GamepadBrand.ThirdParty,
        _ => null
    };

    private void SaveSelectedGamepadBrand(GamepadDeviceChoice device)
    {
        if (device.PersistentDeviceId is not Guid deviceId || SelectedGamepadBrand is not GamepadBrand brand
            || _settings?.Load().GamepadConsentGranted != true)
            return;

        _settings.SetGamepadBrand(deviceId, brand);
        _pendingGamepadBrand = null;
    }

    private void RestoreRememberedGamepadPreferences(Guid? deviceId, bool keepPendingBrand = false)
    {
        if (_settings is null) return;
        deviceId ??= FindRememberedGamepadDeviceId();
        GamepadBrand? brand = deviceId is Guid id ? _settings.GetGamepadBrand(id) : null;
        if (brand is not null) _pendingGamepadBrand = null;
        else if (!keepPendingBrand) _pendingGamepadBrand = null;
        brand ??= _pendingGamepadBrand;
        bool wasUpdatingGamepadUi = _updatingGamepadUi;
        _updatingGamepadUi = true;
        try
        {
            GamepadBrandSelector.SelectedItem = brand switch
            {
                GamepadBrand.Xbox => "Xbox",
                GamepadBrand.ThirdParty => "其他品牌 / 第三方",
                _ => null
            };
            StorageGamepadConfiguration? configuration = deviceId is Guid storedId
                ? _storage?.GetGamepadConfiguration(storedId)
                : null;
            if (configuration?.Layout == StorageGamepadLayout.Xbox)
                GamepadLayoutSelector.SelectedIndex = 0;
            else if (GamepadDeviceSelection.ShouldClearUnrememberedLayout(
                         _gamepadPreferenceDeviceId, deviceId, configuration?.Layout))
                GamepadLayoutSelector.SelectedIndex = -1;
            _gamepadPreferenceDeviceId = deviceId;
        }
        finally
        {
            _updatingGamepadUi = wasUpdatingGamepadUi;
        }
    }

    private Guid? FindRememberedGamepadDeviceId()
    {
        if (_storage is null) return null;
        Guid? preferredDeviceId = _settings?.Load().GamepadDeviceId;
        IReadOnlyList<StorageDeviceInfo> devices = _storage.ListDevices()
            .Where(device => device.Kind == StorageDeviceKind.Gamepad)
            .OrderBy(device => device.CreatedUtcMicroseconds)
            .ThenBy(device => device.DeviceId)
            .ToArray();
        if (preferredDeviceId is Guid preferred
            && _storage.GetGamepadConfiguration(preferred) is { Bindings.Count: > 0 })
            return preferred;

        return devices.FirstOrDefault(device =>
            _storage.GetGamepadConfiguration(device.DeviceId) is { Bindings.Count: > 0 })?.DeviceId;
    }

    private sealed record GamepadDeviceChoice(InputDeviceDescriptor Descriptor, string DisplayName, Guid? PersistentDeviceId)
    {
        public RuntimeDeviceId RuntimeId => Descriptor.RuntimeId;
    }

    private async void GamepadAutomaticCalibrationRefreshTimer_Tick(object? sender, EventArgs e)
    {
        if (_gamepadCoordinator is null || !_gamepadCoordinator.IsGamepadAutomaticCalibration)
        {
            _gamepadCalibrationRefreshTimer.Stop();
            if (_gamepadCoordinator?.IsGamepadCalibrating != true)
                _gamepadCalibrationRuntimeId = null;
            RefreshGamepadUi();
            return;
        }

        if (_gamepadAutomaticCalibrationTickInFlight) return;
        if (_gamepadCalibrationUiClosed || _capture is null)
        {
            _gamepadCalibrationRefreshTimer.Stop();
            _gamepadCoordinator.CancelGamepadCalibration();
            _gamepadCalibrationRuntimeId = null;
            RefreshGamepadUi();
            return;
        }
        if (_settings?.Load().GamepadConsentGranted != true)
        {
            _gamepadCalibrationRefreshTimer.Stop();
            _gamepadCoordinator.CancelGamepadCalibration();
            _gamepadCalibrationRuntimeId = null;
            try { await _capture.SetGamepadCaptureEnabledAsync(false); }
            catch { }
            RefreshGamepadUi();
            return;
        }

        _gamepadAutomaticCalibrationTickInFlight = true;
        try
        {
            await _capture.SetGamepadCaptureEnabledAsync(true);
            if (_gamepadCalibrationUiClosed || !_gamepadCalibrationRefreshTimer.IsEnabled
                || !_gamepadCoordinator.IsGamepadAutomaticCalibration)
                return;
            if (_settings.Load().GamepadConsentGranted != true)
            {
                _gamepadCalibrationRefreshTimer.Stop();
                _gamepadCoordinator.CancelGamepadCalibration();
                _gamepadCalibrationRuntimeId = null;
                await _capture.SetGamepadCaptureEnabledAsync(false);
                RefreshGamepadUi();
                return;
            }

            _gamepadCoordinator.UpdateGamepadAutomaticCalibration();
            if (_gamepadCoordinator.IsGamepadAutomaticCalibration)
                RefreshGamepadUi(automaticCalibrationProgressOnly: true);
            else
            {
                _gamepadCalibrationRefreshTimer.Stop();
                _gamepadCalibrationRuntimeId = null;
                RefreshGamepadUi();
            }
        }
        catch
        {
            _gamepadCalibrationRefreshTimer.Stop();
            _gamepadCoordinator.CancelGamepadCalibration();
            _gamepadCalibrationRuntimeId = null;
            GamepadStatusText.Text = "记录状态已改变，自动检测已停止。请检查手柄连接后重试。";
            RefreshGamepadUi();
        }
        finally
        {
            _gamepadAutomaticCalibrationTickInFlight = false;
        }
    }
}
