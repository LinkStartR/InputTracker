using InputTracker.Storage;

namespace InputTracker;

internal sealed record DeviceChoice(Guid? DeviceId, string DisplayName, string? Alias)
{
    public bool IsOnline { get; init; }
    public string DefaultName { get; init; } = DisplayName;

    internal static DeviceChoice[] ForStatistics(string label, IEnumerable<DeviceChoice> devices,
        IReadOnlySet<Guid> online) =>
        WithTotal(label, devices.Select(device => device with
        {
            IsOnline = device.DeviceId is Guid id && online.Contains(id)
        }).OrderByDescending(device => device.IsOnline));

    internal static DeviceChoice[] For(IReadOnlyList<StorageDeviceInfo> devices, StorageDeviceKind kind) =>
        devices.Where(device => device.Kind == kind)
            .Select((device, index) => new DeviceChoice(
                device.DeviceId, FormatDeviceDisplayName(device, index + 1), device.Alias)
            {
                DefaultName = FormatDeviceDisplayName(device with { Alias = null }, index + 1)
            })
            .ToArray();

    internal static string FormatDeviceDisplayName(StorageDeviceInfo value, int ordinal = 1)
    {
        if (ordinal <= 0) throw new ArgumentOutOfRangeException(nameof(ordinal));
        string kind = value.Kind switch
        {
            StorageDeviceKind.Keyboard => "键盘",
            StorageDeviceKind.Mouse => "鼠标",
            _ => "手柄"
        };
        return value.Alias ?? value.DetectedName ?? $"{kind}{ordinal}";
    }

    internal static DeviceChoice[] WithTotal(string label, IEnumerable<DeviceChoice> devices) =>
        [new DeviceChoice(null, label, null), .. devices];

    internal static void UpdateSelector(
        System.Windows.Controls.ComboBox selector,
        DeviceChoice[] choices,
        Guid? selectedDeviceId,
        bool selectFirst = false)
    {
        DeviceChoice[] current = selector.Items.Cast<DeviceChoice>().ToArray();
        if (!current.SequenceEqual(choices)) selector.ItemsSource = choices;
        Guid? target = selectedDeviceId is Guid requested
            && choices.Any(choice => choice.DeviceId == requested)
                ? requested
                : selectFirst ? choices.FirstOrDefault()?.DeviceId : null;
        selector.SelectedItem = choices.FirstOrDefault(choice => choice.DeviceId == target);
    }
}
