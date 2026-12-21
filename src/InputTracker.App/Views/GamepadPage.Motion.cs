using System.Windows;
using System.Windows.Controls;
using InputTracker.Storage;
using ButtonId = InputTracker.Storage.StorageGamepadButton;
using TextBlock = System.Windows.Controls.TextBlock;
using Border = System.Windows.Controls.Border;

namespace InputTracker;

public partial class GamepadPage
{
    private Guid? _renameId;
    private IReadOnlyList<StorageGamepadButtonPeriodAggregate>? _lastMotion;

    private void UpdateRename(Guid? id, IReadOnlyDictionary<Guid, string> labels, IReadOnlyList<StorageDeviceInfo> devices)
    {
        GamepadRename.Visibility = id.HasValue ? Visibility.Visible : Visibility.Collapsed;
        if (_renameId == id) return;
        GamepadRename.IsExpanded = false;
        _renameId = id;
        AliasFeedback.Text = "";
        if (id is not Guid device) return;
        GamepadRename.Header = $"重命名 · {labels.GetValueOrDefault(device, "手柄")}";
        GamepadAlias.Text = devices.FirstOrDefault(d => d.DeviceId == device)?.Alias ?? "";
    }

    private void SaveAlias_Click(object sender, RoutedEventArgs e) => Rename(GamepadAlias.Text);
    private void ClearAlias_Click(object sender, RoutedEventArgs e) => Rename(null);

    private void Rename(string? alias)
    {
        if (_storage is null || _renameId is not Guid id) return;
        try
        {
            _storage.SetDeviceAlias(id, alias);
            _renameId = null;
            RefreshGamepadUi();
            GamepadRename.IsExpanded = true;
            AliasFeedback.Text = string.IsNullOrWhiteSpace(alias) ? "已恢复默认名称" : "已保存";
        }
        catch (Exception) { AliasFeedback.Text = "名称未保存，请重试。"; }
    }

    private void RenderMovement(IReadOnlyList<StorageGamepadButtonPeriodAggregate> rows)
    {
        if (_lastMotion?.SequenceEqual(rows) == true) return;
        _lastMotion = rows;
        RenderSide(ButtonId.LeftThumb, ButtonId.LeftTrigger, "左摇杆", "LT", LeftMotionText, LeftTriggerText, LeftCompass);
        RenderSide(ButtonId.RightThumb, ButtonId.RightTrigger, "右摇杆", "RT", RightMotionText, RightTriggerText, RightCompass);

        void RenderSide(ButtonId stick, ButtonId trigger, string label, string key, TextBlock header,
            TextBlock triggerText, System.Windows.Controls.Primitives.UniformGrid compass)
        {
            long[] counts = new long[8];
            long duration = 0, presses = 0, held = 0;
            foreach (var row in rows)
            {
                if (row.Button == stick && row.Direction >= 0)
                {
                    counts[row.Direction] += row.PressCount;
                    duration += row.DurationMicroseconds;
                }
                if (row.Button == trigger)
                {
                    presses += row.PressCount;
                    held += row.DurationMicroseconds;
                }
            }
            static string Time(long us) => us >= 60_000_000 ? $"{us / 60_000_000d:N1} 分钟" : $"{us / 1_000_000d:N1} 秒";
            header.Text = $"{label}   {counts.Sum():N0} 次  ·  {Time(duration)}";
            triggerText.Text = $"{key}   {presses:N0} 次  ·  {Time(held)}";
            compass.Children.Clear();
            long peak = counts.Max();
            string[] names = ["上", "右上", "右", "右下", "下", "左下", "左", "左上"];
            foreach (int direction in new[] { 7, 0, 1, 6, -1, 2, 5, 4, 3 })
            {
                var cell = new Border { CornerRadius = new CornerRadius(6), Margin = new Thickness(2), Height = 34 };
                compass.Children.Add(cell);
                if (direction < 0) continue;
                long count = counts[direction];
                int level = count == 0 ? 0 : (int)Math.Ceiling(5.0 * count / peak);
                cell.SetResourceReference(Border.BackgroundProperty, $"HeatmapLevel{level}Brush");
                var text = new TextBlock { Text = $"{names[direction]}  {count:N0}", FontSize = 14, Margin = new Thickness(4, 0, 4, 0) };
                text.SetResourceReference(TextBlock.ForegroundProperty, level >= 4 ? "CardBackgroundBrush" : "PrimaryTextBrush");
                cell.Child = new Viewbox { Child = text, StretchDirection = System.Windows.Controls.StretchDirection.DownOnly };
            }
        }
    }
}
