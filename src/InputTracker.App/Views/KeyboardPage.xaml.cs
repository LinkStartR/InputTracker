using System.Windows;
using System.Windows.Controls;

namespace InputTracker;

public partial class KeyboardPage : System.Windows.Controls.UserControl
{
    private DeviceAliasEditor? _editor;

    public KeyboardPage()
    {
        InitializeComponent();
        KeyboardRenamePopup.Opening += (_, _) => _editor?.Prepare();
        KeyboardRenamePopup.SaveRequested += async (_, _) => { if (_editor is not null && await _editor.ChangeDeviceAliasAsync(false)) KeyboardRenamePopup.Close(); };
        KeyboardRenamePopup.ResetRequested += async (_, _) => { if (_editor is not null && await _editor.ChangeDeviceAliasAsync(true)) KeyboardRenamePopup.Close(); };
    }

    internal DeviceAliasEditor Configure(DashboardViewModel? dashboard, Func<Task> refresh, Action<bool> setSaving) =>
        _editor = new DeviceAliasEditor(KeyboardDeviceSelector, KeyboardRenamePopup, dashboard, refresh, setSaving);

    private async void QuerySelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_editor is null || _editor.IsUpdating) return;
        KeyboardRenamePopup.Close();
        await _editor.SelectionChangedAsync();
    }

    internal void Render(KeyboardHeatmapPresentation heatmap, string summary)
    {
        KeyboardSummary.Text = summary;
        HeatmapItems.ItemsSource = heatmap.PhysicalKeys;
        OtherHeatmapItems.ItemsSource = heatmap.OtherKeys;
    }
}
