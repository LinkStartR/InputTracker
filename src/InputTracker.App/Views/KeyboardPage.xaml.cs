using System.Windows;
using System.Windows.Controls;

namespace InputTracker;

public partial class KeyboardPage : System.Windows.Controls.UserControl
{
    private DeviceAliasEditor? _editor;

    public KeyboardPage() => InitializeComponent();

    internal DeviceAliasEditor Configure(DashboardViewModel? dashboard, Func<Task> refresh, Action<bool> setSaving) =>
        _editor = new DeviceAliasEditor(KeyboardDeviceSelector, KeyboardAliasInput,
            SaveKeyboardAliasButton, ClearKeyboardAliasButton, KeyboardAliasStatusText, dashboard, refresh, setSaving);

    private async void QuerySelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_editor is null || _editor.IsUpdating) return;
        await _editor.SelectionChangedAsync();
    }

    private async void SaveKeyboardAliasButton_Click(object sender, RoutedEventArgs e)
    {
        if (_editor is not null) await _editor.ChangeDeviceAliasAsync(remove: false);
    }

    private async void ClearKeyboardAliasButton_Click(object sender, RoutedEventArgs e)
    {
        if (_editor is not null) await _editor.ChangeDeviceAliasAsync(remove: true);
    }

    internal void Render(KeyboardHeatmapPresentation heatmap, string summary)
    {
        KeyboardSummary.Text = summary;
        HeatmapItems.ItemsSource = heatmap.PhysicalKeys;
        OtherHeatmapItems.ItemsSource = heatmap.OtherKeys;
    }
}
