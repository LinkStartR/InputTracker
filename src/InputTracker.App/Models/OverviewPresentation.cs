namespace InputTracker;

internal sealed record RankedButton(string Label, string Count, double Ratio);

internal sealed record OverviewPresentation(
    IReadOnlyList<RankedButton> KeyboardRanking,
    IReadOnlyList<RankedButton> MouseRanking,
    long? MouseCount)
{
    internal static string FormatMouseSummary(MouseButtonCounts buttons)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        return $"左键 {buttons.Left:N0} 次 · 右键 {buttons.Right:N0} 次 · 中键 {buttons.Middle:N0} 次 · "
            + $"侧键一 {buttons.X1:N0} 次 · 侧键二 {buttons.X2:N0} 次";
    }

    public static OverviewPresentation Create(KeyboardHeatmapPresentation heatmap, MouseButtonCounts? mouse)
    {
        var keys = heatmap.PhysicalKeys.Concat(heatmap.OtherKeys)
            .Where(key => key.PressCount > 0)
            .Select(key => (Label: KeyboardLabel(key), Count: key.PressCount));
        (string Label, long Count)[] buttons = mouse is null ? [] :
        [
            ("左键", mouse.Left), ("右键", mouse.Right), ("中键", mouse.Middle),
            ("X1", mouse.X1), ("X2", mouse.X2)
        ];
        return new OverviewPresentation(
            Rank(keys), Rank(buttons), mouse?.Total);
    }

    private static string KeyboardLabel(KeyboardHeatmapKey key) => key switch
    {
        { Region: KeyboardRegion.Numpad } => $"Num {key.Label}",
        { Label: "Win" } => key.Identity.MakeCode == 0x5B ? "LWin" : "RWin",
        _ => key.Label
    };

    private static RankedButton[] Rank(IEnumerable<(string Label, long Count)> buttons)
    {
        var top = buttons.OrderByDescending(button => button.Count).Take(5).ToArray();
        if (top.Length == 0 || top[0].Count == 0) return [];

        double maximum = top[0].Count;
        return top.Select(button =>
            new RankedButton(button.Label, button.Count.ToString("N0"), button.Count / maximum)).ToArray();
    }
}
