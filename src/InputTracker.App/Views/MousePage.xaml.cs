using System.Windows;
using System.Windows.Controls;

namespace InputTracker;

public partial class MousePage : System.Windows.Controls.UserControl
{
    private DeviceAliasEditor? _editor;

    public MousePage()
    {
        InitializeComponent();
        MouseRenamePopup.Opening += (_, _) => _editor?.Prepare();
        MouseRenamePopup.SaveRequested += async (_, _) => { if (_editor is not null && await _editor.ChangeDeviceAliasAsync(false)) MouseRenamePopup.Close(); };
        MouseRenamePopup.ResetRequested += async (_, _) => { if (_editor is not null && await _editor.ChangeDeviceAliasAsync(true)) MouseRenamePopup.Close(); };
    }

    internal DeviceAliasEditor Configure(DashboardViewModel? dashboard, Func<Task> refresh, Action<bool> setSaving) =>
        _editor = new DeviceAliasEditor(MouseDeviceSelector, MouseRenamePopup, dashboard, refresh, setSaving);

    private async void QuerySelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_editor is null || _editor.IsUpdating) return;
        MouseRenamePopup.Close();
        MousePageStatusText.Text = "正在加载…";
        SetMouseButtonCountLabels(null);
        await _editor.SelectionChangedAsync();
    }

    internal void Render(MouseButtonCounts buttons)
    {
        MousePageStatusText.Text = $"共点击 {buttons.Total:N0} 次";
        SetMouseButtonCountLabels(buttons);
    }

    internal void ShowReadFailure()
    {
        MousePageStatusText.Text = "暂时无法加载鼠标统计，请刷新重试。";
        SetMouseButtonCountLabels(null);
    }

    private void SetMouseButtonCountLabels(MouseButtonCounts? buttons)
    {
        MouseLeftCountText.Text = buttons is null ? "— 次" : $"{buttons.Left:N0} 次";
        MouseRightCountText.Text = buttons is null ? "— 次" : $"{buttons.Right:N0} 次";
        MouseMiddleCountText.Text = buttons is null ? "— 次" : $"{buttons.Middle:N0} 次";
        MouseX1CountText.Text = buttons is null ? "— 次" : $"{buttons.X1:N0} 次";
        MouseX2CountText.Text = buttons is null ? "— 次" : $"{buttons.X2:N0} 次";
    }
}
