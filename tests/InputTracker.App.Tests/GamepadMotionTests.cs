using InputTracker.Input;
using InputTracker.Storage;
using Button = InputTracker.Storage.StorageGamepadButton;

namespace InputTracker.App.Tests;

public sealed class GamepadMotionTests
{
    private static GamepadControlEvent Axis(ushort usage, int value, long time, bool baseline = false) =>
        new(new(5), new(1, usage, 3, 0), value, time, baseline, 0, 255);

    internal static IEnumerable<GamepadControlEvent> Standard(int buttons = 10)
    {
        for (ushort i = 1; i <= buttons; i++)
            yield return new(new(5), new(9, i, 2, 0), 0, 1, true, 0, 1);
        yield return new(new(5), new(1, 0x39, 3, 0), -1, 1, true, 0, 7);
        for (ushort i = 0x30; i <= 0x34; i++) yield return Axis(i, 128, 1, true);
    }

    [Theory]
    [InlineData("VID_054C&PID_0CE6", 12, 2, 0x33)]
    [InlineData("VID_046D&PID_C216", 12, 2, 7)]
    [InlineData("VID_057E&PID_2009", 14, 1, 7)]
    [InlineData("VID_045E&PID_0B13", 15, 1, 0x33)]
    public void ProfilesUseObservedControlsAndDoNotDoubleCountTriggers(string id, int keys, int south, int lt)
    {
        var family = GamepadProfile.Family([id]);
        var profile = GamepadProfile.Detect(family, Standard(keys).Append(Axis(0x35, 128, 1, true)));
        Assert.NotNull(profile);
        Assert.Equal(16, profile.Bindings.Count);
        Assert.Equal(16, profile.Bindings.Select(b => b.Button).Distinct().Count());
        Assert.Equal(south, profile.Bindings.Single(b => b.Button == Button.South).Usage);
        Assert.Equal(lt, profile.Bindings.Single(b => b.Button == Button.LeftTrigger).Usage);
    }

    [Fact]
    public void AddOnlyMissingTriggersToCompatibleFourteenButtonLayout()
    {
        var profile = GamepadProfile.Detect(GamepadFamily.Standard, Standard())!;
        var saved = profile.Bindings.Take(14).ToArray();
        var merged = profile.AddMissingTriggers(saved);
        Assert.Equal(16, merged.Count);
        Assert.Equal(saved, merged.Take(14));
        Assert.Equal(16, profile.AddMissingTriggers(merged).Count);
        saved[0] = saved[0] with { Usage = 4 };
        Assert.Equal(14, profile.AddMissingTriggers(saved).Count);
    }

    [Fact]
    public void GenericDescriptorRequiresUnambiguousControls()
    {
        Assert.Null(GamepadProfile.Detect(GamepadFamily.Standard, Standard(9)));
        Assert.Null(GamepadProfile.Detect(GamepadFamily.Standard, Standard().Append(Axis(0x31, 128, 2))));
        var separate = Standard().Where(e => e.Control.Usage != 0x32)
            .Append(Axis(0x32, 0, 1)).Append(Axis(0x35, 0, 1));
        Assert.Equal(0x35, GamepadProfile.Detect(GamepadFamily.Standard, separate)!
            .Bindings.Single(b => b.Button == Button.RightTrigger).Usage);
    }

    [Fact]
    public void NoDriftOrHeldBaselineAndOnePushPerReturn()
    {
        var motion = new GamepadMotion();
        var events = new List<(Button, int, long, long)>();
        void Complete(Button button, int direction, long start, long end) => events.Add((button, direction, start, end));
        motion.ObserveAxis(Axis(0x30, 255, 1, true), false, Complete);
        motion.ObserveAxis(Axis(0x30, 128, 2), false, Complete);
        motion.ObserveAxis(Axis(0x30, 145, 3), false, Complete);
        Assert.Empty(events);
        motion.ObserveAxis(Axis(0x30, 240, 4), false, Complete);
        motion.ObserveAxis(Axis(0x31, 0, 4), false, Complete);
        motion.ObserveAxis(Axis(0x30, 128, 5), false, Complete);
        motion.ObserveAxis(Axis(0x31, 128, 6), false, Complete);
        motion.ObserveAxis(Axis(0x35, 255, 7), true, Complete);
        motion.Finish(9, Complete);
        motion.Finish(10, Complete);
        Assert.Equal([(Button.LeftThumb, 1, 4L, 6L), (Button.RightThumb, 4, 7L, 9L)], events);
    }
}
