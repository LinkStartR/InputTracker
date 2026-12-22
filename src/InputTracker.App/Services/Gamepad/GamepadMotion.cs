using InputTracker.Input;
using InputTracker.Storage;
using Button = InputTracker.Storage.StorageGamepadButton;

namespace InputTracker;

// A full excursion counts once. The strongest displacement determines the compass sector.
internal sealed class GamepadMotion
{
    private readonly Stick _left = new(Button.LeftThumb);
    private readonly Stick _right = new(Button.RightThumb);
    private readonly Dictionary<Button, long> _triggers = [];

    internal void ObserveAxis(GamepadControlEvent e, bool rightOnZ, Action<Button, int, long, long> complete)
    {
        if (e.Control.UsagePage != 1 || e.Control.ElementIndex != 0
            || e.LogicalMinimum is not int min || e.LogicalMaximum is not int max || max <= min
            || e.Value < min || e.Value > max) return;
        double value = 2.0 * ((double)e.Value - min) / ((double)max - min) - 1;
        switch (e.Control.Usage)
        {
            case 0x30: _left.Update(true, value, e, complete); break;
            case 0x31: _left.Update(false, value, e, complete); break;
            case 0x33 when !rightOnZ:
            case 0x32 when rightOnZ: _right.Update(true, value, e, complete); break;
            case 0x34 when !rightOnZ:
            case 0x35 when rightOnZ: _right.Update(false, value, e, complete); break;
        }
    }

    internal void Trigger(Button button, bool pressed, long at, Action<Button, int, long, long> complete)
    {
        if (pressed) _triggers.TryAdd(button, at);
        else if (_triggers.Remove(button, out long start) && at > start) complete(button, -1, start, at);
    }

    internal void Finish(long at, Action<Button, int, long, long> complete)
    {
        _left.Finish(at, complete);
        _right.Finish(at, complete);
        foreach (var (button, start) in _triggers)
            if (at > start) complete(button, -1, start, at);
        _triggers.Clear();
    }

    private sealed class Stick(Button button)
    {
        private double _x, _y, _peak;
        private long? _start;
        private bool _waitForCenter;
        private int _direction;

        internal void Update(bool horizontal, double value, GamepadControlEvent e, Action<Button, int, long, long> complete)
        {
            if (horizontal) _x = value;
            else _y = value;
            double squared = _x * _x + _y * _y;
            if (squared <= .18 * .18)
            {
                Finish(e.Timestamp, complete);
                _waitForCenter = false;
                return;
            }
            if (e.IsBaseline && !_start.HasValue) _waitForCenter = true;
            if (_waitForCenter || (!_start.HasValue && squared < .30 * .30)) return;
            _start ??= e.Timestamp;
            if (squared <= _peak) return;
            _peak = squared;
            // 0 is north, clockwise; HID Y grows downwards.
            _direction = ((int)Math.Round(Math.Atan2(_x, -_y) * 4 / Math.PI) + 8) % 8;
        }

        internal void Finish(long at, Action<Button, int, long, long> complete)
        {
            if (_start is long start && at >= start) complete(button, _direction, start, at);
            _start = null;
            _peak = 0;
        }
    }
}
