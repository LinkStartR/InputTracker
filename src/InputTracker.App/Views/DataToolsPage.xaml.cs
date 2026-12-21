using System.Windows;
using System.Windows.Controls;
using InputTracker.Storage;

namespace InputTracker;

public partial class DataToolsPage : System.Windows.Controls.UserControl
{
    private AppStorageDataToolsController? _dataTools;
    private DashboardViewModel? _dashboard;
    private string _directoryPath = string.Empty;
    private Window? _owner;

    public DataToolsPage()
    {
        InitializeComponent();
        DeletionKindSelector.SelectionChanged += DeletionKindSelector_SelectionChanged;
        UpdateDeletionDeviceSelectorVisibility();
        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        DeletionDateRangePicker.SetRange(today, today, today);
    }

    internal event EventHandler<OfflineRestoreRequestedEventArgs>? OfflineRestoreRequested;

    internal void Configure(Window owner, DirectoryProbeResult directory,
        AppStorageDataToolsController? dataTools, DashboardViewModel? dashboard)
    {
        _owner = owner;
        _directoryPath = directory.DirectoryPath;
        _dataTools = dataTools;
        _dashboard = dashboard;
        SetDataToolsEnabled(dataTools is not null);
        if (dataTools is null)
            DataToolsStatusText.Text = "无法打开本地数据，暂时不能导出、备份或删除记录。";
    }

    internal void UpdateDevices(DeviceChoice[] keyboards, DeviceChoice[] mice, DeviceChoice[] gamepads)
    {
        Guid? keyboardId = DeletionKeyboardDeviceSelector.SelectedValue as Guid? ?? _dashboard?.SelectedKeyboardDeviceId;
        Guid? mouseId = DeletionMouseDeviceSelector.SelectedValue as Guid? ?? _dashboard?.SelectedMouseDeviceId;
        Guid? gamepadId = DeletionGamepadDeviceSelector.SelectedValue as Guid?;
        DeviceChoice.UpdateSelector(DeletionKeyboardDeviceSelector, keyboards, keyboardId, selectFirst: true);
        DeviceChoice.UpdateSelector(DeletionMouseDeviceSelector, mice, mouseId, selectFirst: true);
        DeviceChoice.UpdateSelector(DeletionGamepadDeviceSelector, gamepads, gamepadId, selectFirst: true);
    }

    internal void ShowExitBlocked() =>
        DataToolsStatusText.Text = "正在处理数据，请完成当前操作后再退出。";

    internal void PrepareForOfflineRestore()
    {
        SetDataToolsEnabled(false);
        DataToolsStatusText.Text = "正在停止记录并关闭本地数据，准备恢复备份…";
    }

    internal void ShowOfflineRestoreStatus(AppOfflineRestoreStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        DataToolsStatusText.Text = status.PreRestoreBackupPath is null
            ? status.Message
            : $"{status.Message} 自动生成的恢复前备份：{status.PreRestoreBackupPath}";
    }

    private async void ExportKeyboardButton_Click(object sender, RoutedEventArgs e)
    {
        if (_dataTools is null || _dashboard?.KeyboardPeriodResult is not { } period)
        {
            DataToolsStatusText.Text = "尚未加载键盘统计，请刷新后再导出。";
            return;
        }

        await RunDataToolAsync(async () =>
        {
            StorageDataToolsExportResult result = await _dataTools.ExportKeyboardAsync(period);
            if (CanUpdateDataToolsUi())
                DataToolsStatusText.Text = $"导出完成：{result.Csv.Path}；{result.Png.Path}";
        });
    }

    private async void CreateBackupButton_Click(object sender, RoutedEventArgs e) =>
        await RunDataToolAsync(async () =>
        {
            if (_dataTools is null) throw new InvalidOperationException("本地数据工具暂时不可用。");
            StorageBackupArtifact result = await _dataTools.CreateBackupAsync();
            if (CanUpdateDataToolsUi())
                DataToolsStatusText.Text = $"备份完成：{result.Path} · {result.FileCount:N0} 个文件";
        });

    private async void PreviewKeyboardDeletionButton_Click(object sender, RoutedEventArgs e) =>
        await DeleteSelectedRangeAsync();

    private void DeletionKindSelector_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateDeletionDeviceSelectorVisibility();

    private void UpdateDeletionDeviceSelectorVisibility()
    {
        DeletionTargetKind target = DeletionKindSelector.SelectedItem is ComboBoxItem item
            && Enum.TryParse(item.Tag?.ToString(), out DeletionTargetKind selected)
                ? selected
                : DeletionTargetKind.Keyboard;
        DeletionKeyboardDevicePanel.Visibility = target is DeletionTargetKind.Keyboard or DeletionTargetKind.All
            ? Visibility.Visible : Visibility.Collapsed;
        DeletionMouseDevicePanel.Visibility = target is DeletionTargetKind.Mouse or DeletionTargetKind.All
            ? Visibility.Visible : Visibility.Collapsed;
        DeletionGamepadDevicePanel.Visibility = target == DeletionTargetKind.Gamepad
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task DeleteSelectedRangeAsync() =>
        await RunDataToolAsync(async () =>
        {
            if (_dataTools is null || _dashboard is null)
                throw new InvalidOperationException("本地数据工具暂时不可用。");
            DeletionTargetKind targetKind = DeletionKindSelector.SelectedItem is ComboBoxItem item
                && Enum.TryParse(item.Tag?.ToString(), out DeletionTargetKind selectedKind)
                    ? selectedKind
                    : throw new InvalidOperationException("请选择要删除的记录类型。");
            AppDateRangeSelection dates = new(
                DeletionDateRangePicker.InclusiveStartDate,
                DeletionDateRangePicker.InclusiveEndDate);
            StorageResolvedPeriod period = StoragePeriodResolver.ResolveRange(
                dates.InclusiveStartDate, dates.InclusiveEndDate, TimeZoneInfo.Local.Id);
            string localRange = dates.InclusiveStartDate == dates.InclusiveEndDate
                ? dates.InclusiveStartDate.ToString("yyyy-MM-dd")
                : $"{dates.InclusiveStartDate:yyyy-MM-dd} 至 {dates.InclusiveEndDate:yyyy-MM-dd}";

            if (targetKind == DeletionTargetKind.All)
            {
                if (DeletionKeyboardDeviceSelector.SelectedValue is not Guid batchKeyboardId
                    || DeletionMouseDeviceSelector.SelectedValue is not Guid batchMouseId)
                    throw new InvalidOperationException("请选择一台键盘和一只鼠标。");
                StorageDeletionBatchDisplay preview = await _dataTools.PreviewDeletionBatchAsync(
                    batchKeyboardId, batchMouseId, period.UtcRange);
                if (!preview.CanExecute)
                {
                    if (CanUpdateDataToolsUi()) DataToolsStatusText.Text = preview.Status;
                    return;
                }
                string keyboardName = (DeletionKeyboardDeviceSelector.SelectedItem as DeviceChoice)?.DisplayName ?? "所选键盘";
                string mouseName = (DeletionMouseDeviceSelector.SelectedItem as DeviceChoice)?.DisplayName ?? "所选鼠标";
                MessageBoxResult confirmation = System.Windows.MessageBox.Show(
                    $"将永久删除 {localRange} 内“{keyboardName}”的 {preview.KeyboardPressCount:N0} 次键盘按键，"
                    + $"以及“{mouseName}”的 {preview.MouseButtonPressCount:N0} 次鼠标按键。\n\n"
                    + "删除前会创建一份完整备份。其他设备和日期的记录不受影响。确认删除这两组记录吗？",
                    "确认删除键盘和鼠标记录",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No);
                if (confirmation != MessageBoxResult.Yes)
                {
                    if (CanUpdateDataToolsUi()) DataToolsStatusText.Text = "已取消删除，没有改动数据。";
                    return;
                }
                StorageDeletionBatchResult result = await _dataTools.ExecutePreparedDeletionBatchAsync(
                    preview, finalConfirmed: true);
                if (CanUpdateDataToolsUi())
                    DataToolsStatusText.Text =
                        $"已删除 {result.DeletedKeyboardPressCount:N0} 次键盘按键和 "
                        + $"{result.DeletedMouseButtonPressCount:N0} 次鼠标按键。删除前备份：{result.PreDeletionBackup.Path}";
                return;
            }

            StorageDeviceKind deviceKind = targetKind switch
            {
                DeletionTargetKind.Keyboard => StorageDeviceKind.Keyboard,
                DeletionTargetKind.Mouse => StorageDeviceKind.Mouse,
                DeletionTargetKind.Gamepad => StorageDeviceKind.Gamepad,
                _ => throw new InvalidOperationException("请选择单个设备类型。")
            };
            System.Windows.Controls.ComboBox selector = deviceKind switch
            {
                StorageDeviceKind.Keyboard => DeletionKeyboardDeviceSelector,
                StorageDeviceKind.Mouse => DeletionMouseDeviceSelector,
                _ => DeletionGamepadDeviceSelector
            };
            Guid? deviceId = selector.SelectedValue is Guid selectedDeviceId ? selectedDeviceId : null;
            if (deviceId is not Guid selected)
                throw new InvalidOperationException(deviceKind switch
                {
                    StorageDeviceKind.Keyboard => "请先选择一个键盘。",
                    StorageDeviceKind.Mouse => "请先选择一只鼠标。",
                    _ => "请先选择一个手柄。"
                });
            StorageDeletionDisplay single = await _dataTools.PreviewDeletionAsync(
                selected, deviceKind, period.UtcRange);
            if (!single.CanExecute)
            {
                if (CanUpdateDataToolsUi()) DataToolsStatusText.Text = single.Status;
                return;
            }
            string target = deviceKind switch
            {
                StorageDeviceKind.Keyboard => "键盘统计",
                StorageDeviceKind.Mouse => "鼠标按键统计",
                _ => "手柄操作（含摇杆推动及累计时长）"
            };
            string deviceName = (selector.SelectedItem as DeviceChoice)?.DisplayName ?? "所选设备";
            MessageBoxResult singleConfirmation = System.Windows.MessageBox.Show(
                $"将永久删除“{deviceName}”在 {localRange} 的 {single.PressCount:N0} 次{target}。\n\n"
                + "删除前会自动创建完整备份；其他设备和其他日期不受影响。是否继续？",
                $"确认删除{target}",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);
            if (singleConfirmation != MessageBoxResult.Yes)
            {
                if (CanUpdateDataToolsUi()) DataToolsStatusText.Text = "已取消删除，没有改动数据。";
                return;
            }
            StorageDeletionResult singleResult = await _dataTools.ExecutePreparedDeletionAsync(
                single, finalConfirmed: true);
            if (CanUpdateDataToolsUi()) DataToolsStatusText.Text =
                $"已删除 {(deviceKind switch { StorageDeviceKind.Keyboard => singleResult.DeletedKeyboardPressCount, StorageDeviceKind.Mouse => singleResult.DeletedMouseButtonPressCount, _ => singleResult.DeletedGamepadPressCount }):N0} 次{target}。"
                + $"删除前备份：{singleResult.PreDeletionBackup.Path}";
        });

    private void ValidateRestoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (_dataTools is null)
        {
            DataToolsStatusText.Text = "本地数据工具暂时不可用。";
            return;
        }

        bool transferred = false;
        SetDataToolsEnabled(false);
        try
        {
            using AppStorageDataToolsController.RestoreInteraction interaction = _dataTools.TryBeginInteraction();
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择程序文件夹中的备份",
                Filter = "InputTracker backup (*.itbackup)|*.itbackup",
                InitialDirectory = System.IO.Path.Combine(_directoryPath, "backups"),
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(_owner) != true) return;
            RestoreSelection selection = interaction.Validate(dialog.FileName);
            DataToolsStatusText.Text = selection.Status;
            MessageBoxResult confirmation = System.Windows.MessageBox.Show(
                "当前记录会停止，现有数据将被替换。InputTracker 会自动生成恢复前备份。无论恢复成功还是失败，应用都会退出。是否继续？",
                "确认恢复备份",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);
            if (confirmation != MessageBoxResult.Yes)
            {
                DataToolsStatusText.Text = "已取消恢复，数据未更改。记录仍处于暂停状态。";
                return;
            }
            if (OfflineRestoreRequested is null)
                throw new InvalidOperationException("暂时无法恢复备份，请重启应用后重试。");
            AppStorageDataToolsController.RestoreLease lease = interaction.TransferToRestore(
                selection,
                finalConfirmed: true);
            transferred = true;
            OfflineRestoreRequested?.Invoke(_owner, new OfflineRestoreRequestedEventArgs(lease));
        }
        catch (Exception error)
        {
            if (CanUpdateDataToolsUi())
                DataToolsStatusText.Text = UserFacingError.Describe(error, "未能恢复备份，数据未更改。");
        }
        finally
        {
            if (!transferred && CanUpdateDataToolsUi()) SetDataToolsEnabled(true);
        }
    }

    private async Task RunDataToolAsync(Func<Task> action)
    {
        SetDataToolsEnabled(false);
        try
        {
            DataToolsStatusText.Text = "正在处理数据…";
            await action();
        }
        catch (Exception error)
        {
            if (CanUpdateDataToolsUi())
                DataToolsStatusText.Text = UserFacingError.Describe(error, "操作失败，请检查文件和可用空间。");
        }
        finally
        {
            if (CanUpdateDataToolsUi())
                SetDataToolsEnabled(_dataTools is not null);
        }
    }

    private void SetDataToolsEnabled(bool enabled)
    {
        ExportKeyboardButton.IsEnabled = enabled;
        CreateBackupButton.IsEnabled = enabled;
        PreviewKeyboardDeletionButton.IsEnabled = enabled;
        DeletionKindSelector.IsEnabled = enabled;
        DeletionKeyboardDeviceSelector.IsEnabled = enabled;
        DeletionMouseDeviceSelector.IsEnabled = enabled;
        DeletionGamepadDeviceSelector.IsEnabled = enabled;
        DeletionDateControls.IsEnabled = enabled;
        ValidateRestoreButton.IsEnabled = enabled;
    }

    // Switching tabs unloads the page even while a backup is in progress.
    private bool CanUpdateDataToolsUi() => _owner?.IsLoaded == true && !(_dataTools?.IsClosing ?? false);

    private enum DeletionTargetKind
    {
        Keyboard,
        Mouse,
        Gamepad,
        All
    }
}

internal sealed class OfflineRestoreRequestedEventArgs(
    AppStorageDataToolsController.RestoreLease lease) : EventArgs
{
    public AppStorageDataToolsController.RestoreLease Lease { get; } = lease
        ?? throw new ArgumentNullException(nameof(lease));
}
