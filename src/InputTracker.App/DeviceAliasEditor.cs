using InputTracker.Storage;
using System.Windows.Controls;

namespace InputTracker;

internal sealed class DeviceAliasEditor(
    System.Windows.Controls.ComboBox selector,
    DeviceAliasPopup popup,
    DashboardViewModel? dashboard,
    Func<Task> refreshDashboard,
    Action<bool> setSaving)
{
    private bool _saving;

    public bool IsUpdating { get; private set; }
    public Guid? SelectedId => selector.SelectedValue as Guid?;
    public string? SelectedName => (selector.SelectedItem as DeviceChoice)?.DisplayName;

    public void UpdateDevices(DeviceChoice[] choices, Guid? selectedDeviceId)
    {
        IsUpdating = true;
        try
        {
            Guid? previousId = SelectedId;
            DeviceChoice.UpdateSelector(selector, choices, selectedDeviceId);
            if (previousId != SelectedId) popup.Close();
            UpdateControls();
        }
        finally
        {
            IsUpdating = false;
        }
    }

    public void SetSaving(bool saving)
    {
        _saving = saving;
        UpdateControls();
    }

    public Task SelectionChangedAsync()
    {
        UpdateControls();
        popup.Status = "改名保留原记录。无序列号的同型号设备重连后可能无法区分。";
        return refreshDashboard();
    }

    public void Prepare()
    {
        DeviceChoice? selected = selector.SelectedItem as DeviceChoice;
        popup.Alias = selected?.Alias ?? string.Empty;
        popup.DefaultName = selected?.DefaultName ?? string.Empty;
        popup.Status = "改名保留原记录。无序列号的同型号设备重连后可能无法区分。";
        UpdateControls();
    }

    private void UpdateControls()
    {
        DeviceChoice? selected = selector.SelectedItem as DeviceChoice;
        if (!popup.IsOpen) popup.Alias = selected?.Alias ?? string.Empty;
        popup.DefaultName = selected?.DefaultName ?? string.Empty;

        bool enabled = selected?.DeviceId is not null && !_saving;
        popup.SetEnabled(enabled, selected?.Alias is not null);
    }

    public async Task<bool> ChangeDeviceAliasAsync(bool remove)
    {
        if (dashboard is null || SelectedId is not Guid deviceId)
        {
            popup.Status = "请先选择一个设备。";
            return false;
        }

        string? requestedAlias = remove ? null : popup.Alias;
        setSaving(true);
        try
        {
            StorageDeviceInfo updated = await dashboard.SetDeviceAliasAsync(deviceId, requestedAlias);
            if (SelectedId == deviceId)
            {
                popup.Alias = updated.Alias ?? string.Empty;
                popup.Status = updated.Alias is null
                    ? "已恢复默认名称。"
                    : $"已保存为“{updated.Alias}”。";
            }
            await refreshDashboard();
            return true;
        }
        catch (Exception error)
        {
            popup.Status = UserFacingError.Describe(error, "名称未保存，请重试。");
            return false;
        }
        finally
        {
            setSaving(false);
        }
    }
}
