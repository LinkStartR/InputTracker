using InputTracker.Input;
using InputTracker.Storage;
using Button = InputTracker.Storage.StorageGamepadButton;

namespace InputTracker;

internal enum GamepadFamily { Standard, PlayStation, LogitechDirect, XboxBluetooth, SwitchPro }

internal sealed record GamepadProfile(string Name, IReadOnlyList<StorageGamepadHidBinding> Bindings)
{
    internal IReadOnlyList<StorageGamepadHidBinding> AddMissingTriggers(IReadOnlyList<StorageGamepadHidBinding> saved)
    {
        // Preserve manual assignments. Never attach a second logical button to an occupied control.
        bool SameControl(StorageGamepadHidBinding a, StorageGamepadHidBinding b) =>
            a.UsagePage == b.UsagePage && a.Usage == b.Usage && a.LinkCollection == b.LinkCollection
                && a.ElementIndex == b.ElementIndex;
        var face = saved.Where(b => b.Button is Button.South or Button.East or Button.West or Button.North).ToArray();
        if (face.Length != 4 || face.Any(b => !Bindings.Any(a => a.Button == b.Button && SameControl(a, b))))
            return saved;
        var merged = saved.ToList();
        foreach (var trigger in Bindings.Where(b => b.Button is Button.LeftTrigger or Button.RightTrigger))
        {
            if (merged.Any(b => b.Button == trigger.Button || SameControl(b, trigger)
                && (b.AxisDirection is null || trigger.AxisDirection is null || b.AxisDirection == trigger.AxisDirection))) continue;
            merged.Add(trigger);
        }
        return merged;
    }

    internal static GamepadFamily Family(IEnumerable<string> ids)
    {
        foreach (var raw in ids)
        {
            string id = raw.ToUpperInvariant().Replace("VID&0002", "VID_").Replace("PID&", "PID_");
            if (id.Contains("VID_054C")) return GamepadFamily.PlayStation;
            if (id.Contains("VID_046D") && (id.Contains("PID_C216") || id.Contains("PID_C218") || id.Contains("PID_C219")))
                return GamepadFamily.LogitechDirect;
            if (id.Contains("VID_045E") && (id.Contains("PID_0B20") || id.Contains("PID_0B21") ||
                id.Contains("PID_0B22") || id.Contains("PID_0B13"))) return GamepadFamily.XboxBluetooth;
            if (id.Contains("VID_057E") && id.Contains("PID_2009")) return GamepadFamily.SwitchPro;
        }
        return GamepadFamily.Standard;
    }

    internal static GamepadProfile? Detect(GamepadFamily family, IEnumerable<GamepadControlEvent> controls)
    {
        var reports = controls.GroupBy(v => (v.Control.UsagePage, v.Control.Usage))
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());
        GamepadControlEvent? Axis(ushort usage) =>
            reports.TryGetValue((1, usage), out var axis) && axis.LogicalMinimum is int min
            && axis.LogicalMaximum is int max && (long)max - min >= 16 ? axis : null;
        if (Axis(0x30) is null || Axis(0x31) is null ||
            !reports.TryGetValue((1, 0x39), out var hat) || hat.LogicalMinimum is not (0 or 1)
            || hat.LogicalMaximum - hat.LogicalMinimum is not (3 or 7)) return null;
        int start = hat.LogicalMinimum.Value;
        bool sony = family == GamepadFamily.PlayStation;
        bool logitech = family == GamepadFamily.LogitechDirect;
        bool bluetooth = family == GamepadFamily.XboxBluetooth && reports.ContainsKey((9, 15));
        bool nintendo = family == GamepadFamily.SwitchPro;
        List<StorageGamepadHidBinding> result = [];
        void Digital(Button button, GamepadControlId c, int[] values) =>
            result.Add(new(button, c.UsagePage, c.Usage, c.LinkCollection, c.ElementIndex, values));
        Button[] buttons = [Button.South, Button.East, Button.West, Button.North,
            Button.LeftShoulder, Button.RightShoulder, Button.View, Button.Menu,
            Button.LeftThumb, Button.RightThumb, Button.LeftTrigger, Button.RightTrigger];
        int[] usages = (sony || logitech) ? [2, 3, 1, 4, 5, 6, 9, 10, 11, 12, 7, 8]
            : bluetooth ? [1, 2, 4, 5, 7, 8, 11, 12, 14, 15]
            : nintendo ? [1, 2, 3, 4, 5, 6, 9, 10, 11, 12, 7, 8]
            : [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
        for (int i = 0; i < usages.Length; i++)
        {
            if (sony && i >= 10) break;
            if (!reports.TryGetValue((9, (ushort)usages[i]), out var key)) return null;
            Digital(buttons[i], key.Control, [1]);
        }
        Button[] directions = [Button.DpadUp, Button.DpadRight, Button.DpadDown, Button.DpadLeft];
        for (int i = 0; i < directions.Length; i++)
        {
            int d = i * 2;
            Digital(directions[i], hat.Control, hat.LogicalMaximum - start == 3
                ? [start + i] : [start + (d + 7) % 8, start + d, start + (d + 1) % 8]);
        }
        void Trigger(Button button, GamepadControlEvent axis, bool shared, bool increasing)
        {
            int min = axis.LogicalMinimum!.Value, max = axis.LogicalMaximum!.Value;
            double rest = shared ? ((double)min + max) / 2 : min;
            double travel = (increasing ? max : min) - rest;
            GamepadControlId c = axis.Control;
            result.Add(new(button, c.UsagePage, c.Usage, c.LinkCollection, c.ElementIndex, [],
                (int)Math.Round(rest + travel * .30), (int)Math.Round(rest + travel * .15),
                increasing ? StorageGamepadAxisDirection.Increasing : StorageGamepadAxisDirection.Decreasing));
        }
        if (logitech || nintendo)
        {
            if (Axis(0x32) is null || Axis(0x35) is null) return null;
            return new(logitech ? "Logitech · D 模式" : "Switch Pro", result);
        }
        if (Axis(0x32) is not { } z) return null;
        if (bluetooth && reports.TryGetValue((2, 0xC5), out var brake)
            && reports.TryGetValue((2, 0xC4), out var accelerator)
            && brake.LogicalMinimum is int b && brake.LogicalMaximum - (long)b >= 16
            && accelerator.LogicalMinimum is int a && accelerator.LogicalMaximum - (long)a >= 16
            && Axis(0x35) is not null)
        {
            Trigger(Button.LeftTrigger, brake, false, true);
            Trigger(Button.RightTrigger, accelerator, false, true);
            return new("Xbox · 蓝牙", result);
        }
        if (Axis(0x33) is not { } rx || Axis(0x34) is not { } ry) return null;
        if (sony || bluetooth)
        {
            if (Axis(0x35) is null) return null;
            Trigger(Button.LeftTrigger, rx, false, true);
            Trigger(Button.RightTrigger, ry, false, true);
            return new(sony ? "PlayStation" : "Xbox · 蓝牙", result);
        }
        if (Axis(0x35) is { } rz)
        {
            if (!AtMinimum(z) || !AtMinimum(rz)) return null;
            Trigger(Button.LeftTrigger, z, false, true);
            Trigger(Button.RightTrigger, rz, false, true);
            return new("双扳机轴", result);
        }
        if (reports.ContainsKey((9, 11)) || reports.ContainsKey((1, 0x36))) return null;
        Trigger(Button.LeftTrigger, z, true, true);
        Trigger(Button.RightTrigger, z, true, false);
        return new("Xbox 兼容 · 共享扳机轴", result);
    }

    private static bool AtMinimum(GamepadControlEvent axis) =>
        Math.Abs((long)axis.Value - axis.LogicalMinimum!.Value) <=
        ((long)axis.LogicalMaximum!.Value - axis.LogicalMinimum.Value) * .05;
}
