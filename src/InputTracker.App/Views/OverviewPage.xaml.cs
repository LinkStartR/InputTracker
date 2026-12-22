using System.Windows;
using ComboBox = System.Windows.Controls.ComboBox;

namespace InputTracker;

public partial class OverviewPage : System.Windows.Controls.UserControl
{
    private static readonly KeyboardHeatmapPresentation EmptyHeatmap =
        KeyboardHeatmapPresentation.Create(KeyboardLayoutModel.CreateDefault(), []);

    public OverviewPage()
    {
        InitializeComponent();
        OverviewHeatmap.ItemsSource = EmptyHeatmap.PhysicalKeys;
        KeyboardEmpty.Text = MouseEmpty.Text = "暂无记录";
        SetShare(0, 0);
    }

    internal void ConnectFilters(KeyboardPage keyboard, MousePage mouse, GamepadPage gamepad)
    {
        LinkSelector(KeyboardFilter, keyboard.KeyboardDeviceSelector);
        LinkSelector(MouseFilter, mouse.MouseDeviceSelector);
        LinkSelector(GamepadFilter, gamepad.GamepadStatsSelector);
        gamepad.ButtonCountChanged += count => OverviewGamepadCount.Text = count?.ToString("N0") ?? "—";
    }

    private static void LinkSelector(ComboBox overview, ComboBox detail)
    {
        // The detail page owns selection and refresh. Ignore transient clears during a list rebuild.
        void Sync()
        {
            if (detail.SelectedItem is not DeviceChoice choice) return;
            overview.ItemsSource = detail.ItemsSource;
            overview.SelectedItem = choice;
        }

        detail.SelectionChanged += (_, _) => Sync();
        overview.SelectionChanged += (_, _) =>
        {
            if (overview.SelectedItem is DeviceChoice choice && !Equals(detail.SelectedItem, choice))
                detail.SelectedItem = choice;
        };
        Sync();
    }

    internal void Render(long keyboardCount, long holdMicroseconds, KeyboardHeatmapPresentation heatmap, MouseButtonCounts? mouse)
    {
        OverviewHeatmap.ItemsSource = heatmap.PhysicalKeys;
        OverviewPresentation overview = OverviewPresentation.Create(heatmap, mouse);
        double seconds = holdMicroseconds / 1_000_000d;
        (HoldTime.Text, HoldUnit.Text) = seconds switch
        {
            >= 3600 => ((seconds / 3600).ToString("N2"), "小时"),
            >= 60 => ((seconds / 60).ToString("N1"), "分钟"),
            _ => (seconds.ToString("N1"), "秒")
        };
        OverviewKeyboardCount.Text = keyboardCount.ToString("N0");
        OverviewMouseCount.Text = overview.MouseCount?.ToString("N0") ?? "—";
        KeyboardEmpty.Text = "这段时间没有按键记录";
        MouseEmpty.Text = "这段时间没有按键记录";
        OverviewMouseCount.ToolTip = mouse is null ? null : OverviewPresentation.FormatMouseSummary(mouse);
        SetShare(overview.MouseCount.HasValue ? keyboardCount : 0, overview.MouseCount ?? 0);
        SetRankings(overview.KeyboardRanking, overview.MouseRanking);
    }

    internal void ShowReadFailure()
    {
        OverviewHeatmap.ItemsSource = EmptyHeatmap.PhysicalKeys;
        HoldTime.Text = "—";
        HoldUnit.Text = string.Empty;
        OverviewKeyboardCount.Text = OverviewMouseCount.Text = "—";
        OverviewGamepadCount.Text = "—";
        OverviewMouseCount.ToolTip = null;
        KeyboardEmpty.Text = MouseEmpty.Text = "读取失败，请稍后重试";
        SetShare(0, 0);
        SetRankings([], []);
    }

    private void SetShare(long keyboard, long mouse)
    {
        double total = (double)keyboard + mouse;
        KeyboardShareLabel.Text = total == 0 ? "键盘" : $"键盘  {keyboard / total:P1}";
        MouseShareLabel.Text = total == 0 ? "鼠标" : $"鼠标  {mouse / total:P1}";
        KeyboardShare.Visibility = keyboard == 0 ? Visibility.Collapsed : Visibility.Visible;
        MouseShare.Visibility = mouse == 0 ? Visibility.Collapsed : Visibility.Visible;
        KeyboardShareColumn.Width = new GridLength(keyboard, GridUnitType.Star);
        MouseShareColumn.Width = new GridLength(mouse, GridUnitType.Star);
    }

    private void SetRankings(IReadOnlyList<RankedButton> keyboard, IReadOnlyList<RankedButton> mouse)
    {
        KeyboardRanking.ItemsSource = keyboard;
        MouseRanking.ItemsSource = mouse;
        KeyboardEmpty.Visibility = keyboard.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        MouseEmpty.Visibility = mouse.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
