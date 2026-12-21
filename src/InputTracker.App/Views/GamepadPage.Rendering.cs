using System.Windows;
using InputTracker.Storage;
using InputTracker.Input;

namespace InputTracker;

public partial class GamepadPage
{
    internal event Action<long?>? ButtonCountChanged;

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
        IReadOnlyList<StorageDeviceInfo> catalog = _storage?.ListDevices() ?? [];
        IReadOnlyDictionary<Guid, string> labels = GamepadDeviceLabels.Create(catalog);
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
        GamepadDetectDevicesButton.IsEnabled = _capture is not null && !gamepadCoordinator.IsGamepadCalibrating;
        GamepadDetectDevicesButton.Content = consented ? "重新检测" : "检测手柄";
        GamepadCheckButtonsButton.IsEnabled = consented && SelectedGamepad is not null;
        GamepadSkipButton.Visibility = consented && gamepadCoordinator.IsGamepadCalibrating
            ? Visibility.Visible : Visibility.Collapsed;
        GamepadSkipButton.IsEnabled = consented && gamepadCoordinator.IsGamepadCalibrating
            && gamepadCoordinator.CurrentCalibrationTarget is not null;
        GamepadSkipButton.Content = gamepadCoordinator.HasGamepadCalibrationCandidate ? "重新操作" : "此键不支持";
        StorageGamepadConfiguration? selectedConfiguration = SelectedGamepad is { } selectedChoice
            ? gamepadCoordinator.GetGamepadConfiguration(selectedChoice.RuntimeId) : null;
        GamepadProfile? profile = selectedDevice is null ? null : gamepadCoordinator.AutomaticProfile(selectedDevice.RuntimeId);
        GamepadEnableStatsButton.IsEnabled = consented && SelectedGamepad is not null
            && !gamepadCoordinator.IsGamepadCalibrating
            && (selectedConfiguration is { Bindings.Count: > 0 } || selectedConfiguration is { Enabled: true } || profile is not null);

        EnableMotionButton.Visibility = selectedDevice is not null && !settings.GamepadMotionEnabled
            && gamepadCoordinator.IsGamepadEnabled(selectedDevice.RuntimeId) ? Visibility.Visible : Visibility.Collapsed;
        CalibrateTriggersButton.Visibility = gamepadCoordinator.IsGamepadCalibrating ? Visibility.Collapsed : Visibility.Visible;
        CalibrateTriggersButton.IsEnabled = GamepadEnableStatsButton.IsEnabled && !gamepadCoordinator.HasEnabledGamepad;
        if (SelectedGamepad is { } gamepad)
        {
            RenderConnected(gamepadCoordinator, gamepad, settings, selectedConfiguration);
            bool enabled = gamepadCoordinator.IsGamepadEnabled(gamepad.RuntimeId);
            string layout = selectedConfiguration is { Bindings.Count: > 0 } ? "已保存布局"
                : profile is null ? "按键唤醒手柄，未识别时可在高级设置中校准" : $"自动识别 · {profile.Name}";
            if (selectedConfiguration is { Bindings.Count: > 0 } && profile is not null
                && profile.AddMissingTriggers(selectedConfiguration.Bindings).Count > selectedConfiguration.Bindings.Count)
                layout += " · 可自动补齐扳机";
            if (selectedConfiguration?.Bindings.Where(b => b.AxisDirection.HasValue)
                .GroupBy(b => (b.UsagePage, b.Usage, b.LinkCollection, b.ElementIndex)).Any(g => g.Count() > 1) == true)
                layout += " · 共享扳机轴";
            string? state = gamepadCoordinator.GetGamepadStatus(gamepad.RuntimeId);
            GamepadEnabledStatusText.Text = state is not (null or "已连接") ? "设备无法读取，请重新连接" : layout + (enabled
                ? settings.GamepadMotionEnabled ? " · 统计中" : " · 仅按键"
                : " · 未启用");
            if (!gamepadCoordinator.IsGamepadCalibrating && (GamepadStatusText.Text.StartsWith("请连接“", StringComparison.Ordinal)
                || GamepadStatusText.Text.StartsWith("未找到手柄", StringComparison.Ordinal)
                || GamepadStatusText.Text.StartsWith("按一下手柄", StringComparison.Ordinal)))
                GamepadStatusText.Text = string.Empty;
        }
        else
            RenderDisconnected(gamepadCoordinator, settings, labels, devices.Length == 0);

        var online = devices.Select(device => device.PersistentDeviceId).OfType<Guid>().ToHashSet();
        DeviceChoice[] choices = DeviceChoice.ForStatistics("全部手柄",
            labels.Select(pair => new DeviceChoice(pair.Key, pair.Value, null)), online);
        DeviceChoice.UpdateSelector(GamepadStatsSelector, choices, GamepadStatsSelector.SelectedValue as Guid?);
        Guid? filter = GamepadStatsSelector.SelectedValue as Guid?;
        UpdateRename(filter, GamepadDeviceLabels.Create(catalog, useAliases: false));
        RenderHeatmap(filter, labels.Keys);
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
                ? $"等待连接 · {(rememberedCaptureEnabled ? "统计已开启" : "统计已关闭")}"
                : "等待连接";
        GamepadCalibrationStatusText.Text = hasRestoredCalibration
            ? $"已加载 Xbox 布局，已校准 {rememberedConfiguration!.Bindings.Count} 键"
            : gamepadCoordinator.GamepadCalibrationInterrupted ? "连接中断，请重新选择设备并校准" : "尚未校准";
        if (consented && hasRestoredCalibration)
            GamepadStatusText.Text = $"请连接“{rememberedLabel}”或按键唤醒。";
        else if (consented && noDevices)
            GamepadStatusText.Text = "未找到手柄，请连接或按键唤醒。";
    }

    private void RenderConnected(AppStorageCoordinator gamepadCoordinator, GamepadDeviceChoice gamepad,
        PortableSettings settings, StorageGamepadConfiguration? config)
    {
        bool restoredConfiguration = config is { Bindings.Count: > 0, Layout: StorageGamepadLayout.Xbox }
            && settings.GamepadDeviceId == gamepad.PersistentDeviceId;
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

    internal static Dictionary<GamepadPhysicalPosition, long> SumByPosition(
        IEnumerable<StorageGamepadButtonPeriodAggregate> rows) =>
        rows.Where(row => row.Direction < 0).GroupBy(row => ToPhysicalPosition(row.Button))
            .ToDictionary(group => group.Key, group => group.Sum(row => row.PressCount));

    private void RenderHeatmap(Guid? deviceId, IEnumerable<Guid> deviceIds)
    {
        if (_storage is null) return;
        IReadOnlyList<GamepadHeatmapPosition> heatmap;
        try
        {
            StorageGamepadButtonPeriodResult result = _storage.QueryGamepadButtonsRange(
                _range.InclusiveStartDate, _range.InclusiveEndDate, TimeZoneInfo.Local.Id, deviceId);
            RenderMovement(result.Aggregates);
            var counts = SumByPosition(result.Aggregates);
            var support = counts.Keys.ToHashSet();
            foreach (Guid id in deviceIds)
            {
                if (deviceId.HasValue && id != deviceId.Value) continue;
                if (_storage.GetGamepadConfiguration(id) is { } config)
                    support.UnionWith(config.Bindings.Select(binding => ToPhysicalPosition(binding.Button)));
            }

            heatmap = support.Count == 0 ? GamepadLayoutModel.CreateXboxLayout()
                : GamepadLayoutModel.CreateXboxLayout(counts, support);
            long total = counts.Values.Sum();
            GamepadTotalText.Text = $"共 {total:N0} 次";
            ButtonCountChanged?.Invoke(total);
        }
        catch (Exception)
        {
            RenderMovement([]);
            GamepadTotalText.Text = "读取失败";
            ButtonCountChanged?.Invoke(null);
            GamepadHeatmapItems.ItemsSource = GamepadLayoutModel.CreateXboxLayout();
            SetGamepadHighlights([], "请刷新后重试");
            return;
        }
        GamepadHeatmapItems.ItemsSource = heatmap;
        GamepadHeatmapPosition[] highlights = heatmap
            .Where(position => position.Support == GamepadPositionSupport.Supported && position.PressCount > 0)
            .OrderByDescending(position => position.PressCount)
            .Take(4)
            .ToArray();
        SetGamepadHighlights(highlights, "这段时间没有按键记录");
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
        GamepadSkipButton.Visibility = Visibility.Visible;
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
