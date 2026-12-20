using InputTracker.Storage;
using System.Windows.Controls;

namespace InputTracker;

internal sealed class DeviceAliasEditor(
    System.Windows.Controls.ComboBox selector,
    System.Windows.Controls.TextBox input,
    System.Windows.Controls.Button save,
    System.Windows.Controls.Button clear,
    TextBlock status,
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
            DeviceChoice.UpdateSelector(selector, choices, selectedDeviceId);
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
        status.Text = "改名保留原记录。无序列号的同型号设备重连后可能无法区分。";
        return refreshDashboard();
    }

    private void UpdateControls()
    {
        DeviceChoice? selected = selector.SelectedItem as DeviceChoice;
        if (!input.IsKeyboardFocusWithin)
            input.Text = selected?.Alias ?? string.Empty;

        bool enabled = selected?.DeviceId is not null && !_saving;
        input.IsEnabled = enabled;
        save.IsEnabled = enabled;
        clear.IsEnabled = enabled && selected?.Alias is not null;
    }

    public async Task ChangeDeviceAliasAsync(bool remove)
    {
        if (dashboard is null || SelectedId is not Guid deviceId)
        {
            status.Text = "请先选择一个设备。";
            return;
        }

        string? requestedAlias = remove ? null : input.Text;
        setSaving(true);
        try
        {
            StorageDeviceInfo updated = await dashboard.SetDeviceAliasAsync(deviceId, requestedAlias);
            if (SelectedId == deviceId)
            {
                input.Text = updated.Alias ?? string.Empty;
                status.Text = updated.Alias is null
                    ? "已恢复默认名称。"
                    : $"已保存为“{updated.Alias}”。";
            }
            await refreshDashboard();
        }
        catch (Exception error)
        {
            status.Text = UserFacingError.Describe(error, "名称未保存，请重试。");
        }
        finally
        {
            setSaving(false);
        }
    }
}
