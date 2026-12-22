using System.Text.RegularExpressions;

namespace InputTracker.Input.Win32;

internal static partial class DeviceDisplayName
{
    private static readonly HashSet<string> GenericNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Keyboard", "Mouse", "Gamepad", "Game Controller", "USB Keyboard", "USB Mouse",
        "Bluetooth Keyboard", "Bluetooth Mouse", "USB Input Device", "USB Composite Device",
        "HID Keyboard Device", "USB Gamepad", "USB Game Controller",
        "Bluetooth HID Device", "Bluetooth LE Generic Attribute Service",
        "Bluetooth Low Energy GATT compliant HID device",
        "键盘", "鼠标", "游戏控制器", "USB 输入设备", "USB 复合设备",
        "HID 键盘设备", "HID 标准鼠标", "HID 标准游戏控制器",
        "蓝牙 HID 设备", "HID 兼容鼠标", "HID 兼容游戏控制器",
        "符合蓝牙低能耗 GATT 的 HID 设备", "蓝牙低功耗 GATT 兼容 HID 设备"
    };

    // Drivers sometimes supply an instance path, address or unresolved resource in a label.
    [GeneratedRegex(@"[\\/#@\uFFFD\p{Cc}\p{Cf}\p{Zl}\p{Zp}]|VID_|PID_|DEV_|[0-9a-f]{8}-[0-9a-f]{4}-|\b(?:[0-9a-f]{2}[:-]?){5}[0-9a-f]{2}\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnsafeName();

    internal static string? Filter(string? name)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 128 || UnsafeName().IsMatch(name))
        {
            return null;
        }

        string compact = name.Replace(" ", "");
        return GenericNames.Contains(name) ||
            compact.StartsWith("符合HID标准的", StringComparison.OrdinalIgnoreCase) ||
            compact.StartsWith("HID-compliant", StringComparison.OrdinalIgnoreCase)
            ? null : name;
    }
}
