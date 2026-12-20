using System.Windows;
using InputTracker.Storage;
using InputTracker.Input;

namespace InputTracker;

public partial class GamepadPage
{
    private void RefreshGamepadUi()
        => RefreshGamepadUi(automaticCalibrationProgressOnly: false);

    private void RefreshGamepadUi(bool automaticCalibrationProgressOnly)
    {
        if (_gamepadCoordinator is null || _settings is null) return;
        if (_updatingGamepadUi || _gamepadCalibrationUiClosed) return;
        bool progressOnly = automaticCalibrationProgressOnly || _gamepadCoordinator.IsGamepadAutomaticCalibration;
        _updatingGamepadUi = true;
        try
        {
            if (progressOnly)
                RefreshGamepadCalibrationProgress(_gamepadCoordinator);
            else
                RefreshDevices(_gamepadCoordinator, _settings.Load());
        }
        finally
        {
            _updatingGamepadUi = false;
        }
    }

    private void RefreshDevices(AppStorageCoordinator gamepadCoordinator, PortableSettings settings)
    {
        bool consented = settings.GamepadConsentGranted;
        IReadOnlyDictionary<Guid, string> labels = _storage is null
            ? new Dictionary<Guid, string>()
            : GamepadDeviceLabels.Create(_storage.ListDevices());
        GamepadDeviceChoice[] devices = gamepadCoordinator.GamepadDevices
            .Select(device =>
            {
                Guid? persistentDeviceId = gamepadCoordinator.GetGamepadStorageId(device.RuntimeId);
                string displayName = persistentDeviceId is Guid id && labels.TryGetValue(id, out string? label)
                    ? label : "待识别手柄";
                return new GamepadDeviceChoice(device, displayName, persistentDeviceId);
            })
            .ToArray();
        Guid? preferredDeviceId = settings.GamepadDeviceId;
        RuntimeDeviceId? selectedRuntimeId = GamepadDeviceSelection.SelectRuntimeId(
            devices.Select(device => (device.RuntimeId, device.PersistentDeviceId)).ToArray(),
            preferredDeviceId,
            SelectedGamepad?.RuntimeId,
            _userSelectedGamepadThisRun);
        if (!GamepadDeviceSelector.Items.Cast<GamepadDeviceChoice>().SequenceEqual(devices))
            GamepadDeviceSelector.ItemsSource = devices;
        GamepadDeviceSelector.SelectedValue = selectedRuntimeId;
        GamepadDeviceChoice? selectedDevice = SelectedGamepad;
        if (selectedDevice?.PersistentDeviceId is Guid selectedStorageId)
            RestoreRememberedGamepadPreferences(selectedStorageId, keepPendingBrand: true);

        GamepadBrandSelector.IsEnabled = _capture is not null;
        GamepadLayoutSelector.IsEnabled = _capture is not null;
        GamepadDeviceSelector.IsEnabled = consented && !gamepadCoordinator.IsGamepadCalibrating;
        GamepadDetectDevicesButton.IsEnabled = _capture is not null
            && GamepadBrandSelector.SelectedItem is string && GamepadLayoutSelector.SelectedItem is not null;
        GamepadCheckButtonsButton.IsEnabled = consented && SelectedGamepad is not null;
        GamepadSkipButton.IsEnabled = consented && gamepadCoordinator.IsGamepadCalibrating
            && gamepadCoordinator.CurrentCalibrationTarget is not null;
        GamepadSkipButton.Content = gamepadCoordinator.HasGamepadCalibrationCandidate ? "重新操作" : "此键不支持";
        StorageGamepadConfiguration? selectedConfiguration = SelectedGamepad is { } selectedChoice
            ? gamepadCoordinator.GetGamepadConfiguration(selectedChoice.RuntimeId) : null;
        GamepadEnableStatsButton.IsEnabled = consented && SelectedGamepad is not null
            && !gamepadCoordinator.IsGamepadCalibrating
            && (selectedConfiguration is { Bindings.Count: > 0 } || selectedConfiguration is { Enabled: true });

        if (SelectedGamepad is not { } gamepad)
        {
            RenderDisconnected(gamepadCoordinator, settings, labels, devices.Length == 0);
            return;
        }

        RenderConnected(gamepadCoordinator, gamepad, settings, selectedConfiguration);
        RenderHeatmap(selectedConfiguration, gamepad.PersistentDeviceId);
    }

    private void RenderDisconnected(AppStorageCoordinator gamepadCoordinator, PortableSettings settings,
        IReadOnlyDictionary<Guid, string> labels, bool noDevices)
    {
        bool consented = settings.GamepadConsentGranted;
        Guid? rememberedId = FindRememberedGamepadDeviceId();
        StorageGamepadConfiguration? rememberedConfiguration = rememberedId is Guid id
            ? _storage?.GetGamepadConfiguration(id) : null;
        string rememberedLabel = rememberedId is Guid remembered
            && labels.TryGetValue(remembered, out string? savedLabel) ? savedLabel : "上次手柄";
        bool hasRestoredCalibration = rememberedConfiguration is { Bindings.Count: > 0, Layout: StorageGamepadLayout.Xbox };
        bool rememberedCaptureEnabled = rememberedConfiguration?.Enabled == true
            && settings.GamepadCaptureEnabled;
        GamepadEnabledStatusText.Text = !consented ? "尚未授权"
            : hasRestoredCalibration
                ? $"已加载校准设置 · {(rememberedCaptureEnabled ? "统计已启用" : "统计已停用，配置已保留")} · 等待上次手柄连接"
                : "等待连接";
        GamepadCalibrationStatusText.Text = hasRestoredCalibration
            ? $"已加载 Xbox 布局，已校准 {rememberedConfiguration!.Bindings.Count} 键"
            : gamepadCoordinator.GamepadCalibrationInterrupted ? "连接中断，请重新选择设备并校准" : "尚未校准";
        GamepadHeatmapItems.ItemsSource = GamepadLayoutModel.CreateXboxLayout();
        SetGamepadHighlights([], hasRestoredCalibration
            ? $"连接“{rememberedLabel}”并按任意键，即可加载已保存的 Xbox 布局。"
            : "连接手柄，完成校准后即可启用统计。");
        if (consented && hasRestoredCalibration)
            GamepadStatusText.Text = $"已加载“{rememberedLabel}”的校准设置，{(rememberedCaptureEnabled ? "统计已开启" : "统计仍处于关闭状态")}。请连接手柄或按任意键唤醒。";
        else if (consented && noDevices)
            GamepadStatusText.Text = "未找到手柄。请检查连接，或按任意键唤醒手柄。";
    }

    private void RenderConnected(AppStorageCoordinator gamepadCoordinator, GamepadDeviceChoice gamepad,
        PortableSettings settings, StorageGamepadConfiguration? config)
    {
        string deviceStatus = gamepadCoordinator.GetGamepadStatus(gamepad.RuntimeId) ?? "已连接";
        bool restoredConfiguration = config is { Bindings.Count: > 0, Layout: StorageGamepadLayout.Xbox }
            && settings.GamepadDeviceId == gamepad.PersistentDeviceId;
        GamepadEnabledStatusText.Text = $"{deviceStatus} · {(restoredConfiguration ? "已加载校准设置 · " : string.Empty)}{(config?.Enabled == true ? "统计已启用" : "统计已停用")}";
        bool globallyEnabled = gamepadCoordinator.IsGamepadEnabled(gamepad.RuntimeId);
        GamepadEnableStatsButton.Content = globallyEnabled ? "停用统计" : "启用统计";
        StorageGamepadButton? target = gamepadCoordinator.CurrentCalibrationTarget;
        GamepadCalibrationStatusText.Text = gamepadCoordinator.GamepadCalibrationInterrupted
            ? "连接中断，请重新校准"
            : gamepadCoordinator.IsGamepadCalibrating
            ? gamepadCoordinator.HasGamepadCalibrationCandidate
                ? $"已识别：{GetGamepadButtonLabel(target!.Value)}，请确认或重试"
                : target is null ? "可保存校准" : gamepadCoordinator.IsGamepadTriggerAwaitingRestingConfirmation
                    ? $"请松开并确认：{GetGamepadButtonLabel(target.Value)}" : $"请操作：{GetGamepadButtonLabel(target.Value)}"
            : config is null ? "尚未校准" : restoredConfiguration
                ? $"已加载 Xbox 布局，已校准 {config.Bindings.Count} 键"
                : $"已校准 {config.Bindings.Count} 键";
        GamepadCheckButtonsButton.Content = gamepadCoordinator.IsGamepadAutomaticCalibration
            ? target is null ? "确认并保存"
                : gamepadCoordinator.IsGamepadTriggerAwaitingRestingConfirmation ? "确认扳机松开值" : "取消自动检测"
            : gamepadCoordinator.IsGamepadCalibrating && target is null
                ? "确认并保存" : gamepadCoordinator.HasGamepadCalibrationCandidate ? "确认此键"
                : gamepadCoordinator.IsGamepadTriggerAwaitingRestingConfirmation ? "确认扳机松开值"
                : gamepadCoordinator.IsGamepadCalibrating ? "校准中" : "自动检测按键";
        GamepadManualCalibrationButton.Visibility = gamepadCoordinator.IsGamepadAutomaticCalibration
            ? Visibility.Visible : Visibility.Collapsed;
        GamepadManualCalibrationButton.IsEnabled = gamepadCoordinator.IsGamepadAutomaticCalibration;
    }

    private void RenderHeatmap(StorageGamepadConfiguration? config, Guid? storageId)
    {
        if (config is null || config.Bindings.Count == 0)
        {
            GamepadHeatmapItems.ItemsSource = GamepadLayoutModel.CreateXboxLayout();
            SetGamepadHighlights([], "请先校准手柄按键。");
            return;
        }

        var support = config.Bindings.Select(binding => ToPhysicalPosition(binding.Button)).ToHashSet();
        Dictionary<GamepadPhysicalPosition, long> counts = [];
        bool countsRead = false;
        if (_storage is not null && storageId is Guid deviceId)
        {
            try
            {
                StorageGamepadButtonPeriodResult result = _storage.QueryGamepadButtonsRange(
                    _range.InclusiveStartDate, _range.InclusiveEndDate,
                    TimeZoneInfo.Local.Id, deviceId);
                foreach (IGrouping<StorageGamepadButton, StorageGamepadButtonPeriodAggregate> group in result.Aggregates.GroupBy(row => row.Button))
                    counts[ToPhysicalPosition(group.Key)] = group.Sum(row => row.PressCount);
                countsRead = true;
            }
            catch (Exception error) { GamepadStatusText.Text = $"手柄统计读取失败：{error.Message}"; }
        }
        IReadOnlyList<GamepadHeatmapPosition> heatmap = GamepadLayoutModel.CreateXboxLayout(counts, support);
        GamepadHeatmapItems.ItemsSource = heatmap;
        GamepadHeatmapPosition[] highlights = heatmap
            .Where(position => position.Support == GamepadPositionSupport.Supported && position.PressCount > 0)
            .OrderByDescending(position => position.PressCount)
            .Take(4)
            .ToArray();
        string emptyMessage = countsRead ? "所选时间范围内暂无按键记录。" : "暂时无法加载手柄统计。";
        SetGamepadHighlights(highlights, emptyMessage);
    }

    private void RefreshGamepadCalibrationProgress(AppStorageCoordinator gamepadCoordinator)
    {
        if (!gamepadCoordinator.IsGamepadAutomaticCalibration) return;
        StorageGamepadButton? target = gamepadCoordinator.CurrentCalibrationTarget;
        bool awaitingRestingPoint = gamepadCoordinator.IsGamepadTriggerAwaitingRestingConfirmation;
        GamepadCalibrationStatusText.Text = awaitingRestingPoint
            ? $"请松开并确认：{GetGamepadButtonLabel(target!.Value)}"
            : target is null ? "全部按键已检测，可统一保存校准"
            : gamepadCoordinator.HasGamepadCalibrationCandidate
                ? $"已识别：{GetGamepadButtonLabel(target.Value)}，请松开手柄"
                : $"请按下并松开：{GetGamepadButtonLabel(target.Value)}";
        GamepadCheckButtonsButton.Content = target is null ? "确认并保存"
            : awaitingRestingPoint ? "确认扳机松开值" : "取消自动检测";
        GamepadManualCalibrationButton.Visibility = Visibility.Visible;
        GamepadManualCalibrationButton.IsEnabled = true;
        GamepadSkipButton.Content = gamepadCoordinator.HasGamepadCalibrationCandidate ? "重新操作" : "此键不支持";
        GamepadSkipButton.IsEnabled = target is not null;
        GamepadStatusText.Text = gamepadCoordinator.GamepadAutomaticCalibrationFeedback
            ?? (awaitingRestingPoint ? "请松开当前扳机并确认松开值。"
                : target is null ? "所有支持的按键已识别；确认后统一保存。"
                : $"请按下并松开{GetGamepadButtonLabel(target.Value)}，识别后会自动进入下一项。");
    }

    private void SetGamepadHighlights(IReadOnlyCollection<GamepadHeatmapPosition> highlights, string emptyMessage)
    {
        GamepadHighlightsItems.ItemsSource = highlights;
        GamepadHighlightsItems.Visibility = highlights.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        GamepadHighlightsEmptyText.Text = emptyMessage;
        GamepadHighlightsEmptyText.Visibility = highlights.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string GetGamepadButtonLabel(StorageGamepadButton button) => button switch
    {
        StorageGamepadButton.South => "A",
        StorageGamepadButton.East => "B",
        StorageGamepadButton.West => "X",
        StorageGamepadButton.North => "Y",
        StorageGamepadButton.DpadUp => "方向键上",
        StorageGamepadButton.DpadRight => "方向键右",
        StorageGamepadButton.DpadDown => "方向键下",
        StorageGamepadButton.DpadLeft => "方向键左",
        StorageGamepadButton.LeftTrigger => "LT",
        StorageGamepadButton.RightTrigger => "RT",
        StorageGamepadButton.LeftShoulder => "LB",
        StorageGamepadButton.RightShoulder => "RB",
        StorageGamepadButton.LeftThumb => "L3",
        StorageGamepadButton.RightThumb => "R3",
        StorageGamepadButton.View => "View",
        StorageGamepadButton.Menu => "Menu",
        _ => button.ToString()
    };

    private static GamepadPhysicalPosition ToPhysicalPosition(StorageGamepadButton button) => button switch
    {
        StorageGamepadButton.South => GamepadPhysicalPosition.South,
        StorageGamepadButton.East => GamepadPhysicalPosition.East,
        StorageGamepadButton.West => GamepadPhysicalPosition.West,
        StorageGamepadButton.North => GamepadPhysicalPosition.North,
        StorageGamepadButton.DpadUp => GamepadPhysicalPosition.DpadUp,
        StorageGamepadButton.DpadRight => GamepadPhysicalPosition.DpadRight,
        StorageGamepadButton.DpadDown => GamepadPhysicalPosition.DpadDown,
        StorageGamepadButton.DpadLeft => GamepadPhysicalPosition.DpadLeft,
        StorageGamepadButton.LeftTrigger => GamepadPhysicalPosition.LeftTrigger,
        StorageGamepadButton.RightTrigger => GamepadPhysicalPosition.RightTrigger,
        StorageGamepadButton.LeftShoulder => GamepadPhysicalPosition.LeftShoulder,
        StorageGamepadButton.RightShoulder => GamepadPhysicalPosition.RightShoulder,
        StorageGamepadButton.LeftThumb => GamepadPhysicalPosition.LeftStickPress,
        StorageGamepadButton.RightThumb => GamepadPhysicalPosition.RightStickPress,
        StorageGamepadButton.View => GamepadPhysicalPosition.View,
        _ => GamepadPhysicalPosition.Menu
    };
}
