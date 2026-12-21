namespace InputTracker.Input.Tests;

public sealed class InputWorkerBehaviorTests
{
    [Theory]
    [InlineData((int)IngressEventKind.Keyboard, CapturedInputKind.Keyboard)]
    [InlineData((int)IngressEventKind.Mouse, CapturedInputKind.Mouse)]
    public async Task UnknownDeviceArrivalIsAcknowledgedBeforeFirstInput(
        int ingressKindValue,
        CapturedInputKind capturedKind)
    {
        var ingressKind = (IngressEventKind)ingressKindValue;
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(8, counters);
        var sink = new ArrivalBlockingSink();
        var worker = new InputWorker(
            queue,
            counters,
            sink,
            new FixedProvider(ingressKind == IngressEventKind.Keyboard
                ? RawDeviceKind.Keyboard
                : RawDeviceKind.Mouse),
            error => ValueTask.FromException(error));
        Task run = worker.Start();
        nint handle = new(20);
        const long timestamp = 101;

        Assert.True(queue.TryWrite(ingressKind == IngressEventKind.Keyboard
            ? new InputIngressEvent(
                ingressKind,
                handle,
                timestamp,
                MakeCode: 30,
                KeyTransition: PhysicalKeyTransition.Down)
            : new InputIngressEvent(ingressKind, handle, timestamp, DeltaX: 1, DeltaY: -1)));
        queue.Complete();

        await sink.ArrivalEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        CapturedInput arrival = Assert.Single(sink.Items);
        Assert.Equal(CapturedInputKind.DeviceChange, arrival.Kind);
        Assert.Equal(DeviceChangeKind.Arrived, arrival.DeviceChange.Change);
        Assert.Equal(timestamp, arrival.DeviceChange.Timestamp);
        Assert.Null(arrival.DeviceChange.Device.InterfacePath);
        Assert.Equal("test", arrival.DeviceChange.Device.HardwareSummary);
        Assert.False(run.IsCompleted);

        sink.ReleaseArrival.TrySetResult(true);
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        CapturedInput[] items = sink.Items.ToArray();
        Assert.Equal(2, items.Length);
        Assert.Equal(capturedKind, items[1].Kind);
        Assert.Equal(arrival.DeviceChange.Device.RuntimeId, DeviceId(items[1]));
        Assert.Equal(timestamp, Timestamp(items[1]));
        Assert.Equal(2, counters.Snapshot(queue.Capacity).SinkAcknowledged);
    }

    [Fact]
    public async Task OverrunClearsOnlyTheAffectedKeyboardAndTheWorkerContinues()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(8, counters);
        var sink = new RecordingSink();
        var worker = CreateWorker(queue, counters, sink, new FixedProvider(RawDeviceKind.Keyboard));
        Task run = worker.Start();
        Assert.True(queue.TryWrite(new(IngressEventKind.Keyboard, 1, 1, MakeCode: 30)));
        Assert.True(queue.TryWrite(new(IngressEventKind.Keyboard, 2, 2, MakeCode: 30)));
        Assert.True(queue.TryWrite(new(IngressEventKind.KeyboardOverrun, 1, 3)));
        Assert.True(queue.TryWrite(new(IngressEventKind.Keyboard, 1, 4, MakeCode: 30)));
        Assert.True(queue.TryWrite(new(IngressEventKind.Keyboard, 2, 5, MakeCode: 30)));
        queue.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));

        var keys = sink.Items.Where(item => item.Kind == CapturedInputKind.Keyboard).ToArray();
        Assert.Equal(new long[] { 1, 2, 4 }, keys.Select(item => item.Keyboard.Timestamp));
        var reset = Assert.Single(sink.Items, item => item.Kind == CapturedInputKind.AggregationBoundary);
        Assert.Equal(AggregationBoundaryKind.KeyboardOverrun, reset.Boundary.Boundary);
        Assert.Equal(keys[0].Keyboard.DeviceId, reset.Boundary.DeviceId);
        Assert.Equal(keys[0].Keyboard.DeviceId, keys[2].Keyboard.DeviceId);
    }

    [Fact]
    public async Task ExplicitArrivalIsNotRepeatedBeforeInput()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(8, counters);
        var sink = new RecordingSink();
        var worker = CreateWorker(queue, counters, sink, new FixedProvider(RawDeviceKind.Mouse));
        Task run = worker.Start();
        nint handle = new(21);

        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.DeviceArrived,
            handle,
            1,
            DeviceKind: RawDeviceKind.Mouse)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Mouse, handle, 2, DeltaX: 4)));
        queue.Complete();
        await run;

        Assert.Single(sink.Items, item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Arrived);
        Assert.Equal(2, sink.Items.Count);
    }

    [Fact]
    public async Task ExplicitArrivalAfterImplicitArrivalKeepsOneRuntimeIdentity()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(8, counters);
        var sink = new RecordingSink();
        var worker = CreateWorker(queue, counters, sink, new FixedProvider(RawDeviceKind.Mouse));
        Task run = worker.Start();
        nint handle = new(23);

        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Mouse, handle, 1, DeltaX: 1)));
        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.DeviceArrived,
            handle,
            2,
            DeviceKind: RawDeviceKind.Mouse)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Mouse, handle, 3, DeltaX: 2)));
        queue.Complete();
        await run;

        CapturedInput arrival = Assert.Single(sink.Items, item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Arrived);
        CapturedInput[] inputs = sink.Items.Where(item => item.Kind == CapturedInputKind.Mouse).ToArray();
        Assert.Equal(2, inputs.Length);
        Assert.All(inputs, input => Assert.Equal(arrival.DeviceChange.Device.RuntimeId, input.Mouse.DeviceId));
        Assert.Equal(1, arrival.DeviceChange.Device.ArrivalGeneration);
    }

    [Fact]
    public async Task ZeroHandleInputStaysUnattributedWithoutArrival()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(8, counters);
        var sink = new RecordingSink();
        var provider = new CountingProvider();
        var worker = CreateWorker(queue, counters, sink, provider);
        Task run = worker.Start();

        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.DeviceArrived,
            0,
            1,
            DeviceKind: RawDeviceKind.Mouse)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Mouse, 0, 2, DeltaX: 2)));
        queue.Complete();
        await run;

        CapturedInput input = Assert.Single(sink.Items);
        Assert.Equal(CapturedInputKind.Mouse, input.Kind);
        Assert.Equal(RuntimeDeviceId.Unattributed, input.Mouse.DeviceId);
        Assert.Equal(0, provider.QueryCount);
    }

    [Fact]
    public async Task RemovedHandleImplicitReappearanceGetsNewArrivalGeneration()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(16, counters);
        var sink = new RecordingSink();
        var worker = CreateWorker(queue, counters, sink, new FixedProvider(RawDeviceKind.Mouse));
        Task run = worker.Start();
        nint handle = new(22);

        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.DeviceArrived,
            handle,
            1,
            DeviceKind: RawDeviceKind.Mouse)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Mouse, handle, 2, DeltaX: 1)));
        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.DeviceRemoved,
            handle,
            3,
            DeviceKind: RawDeviceKind.Mouse)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Mouse, handle, 4, DeltaX: 2)));
        queue.Complete();
        await run;

        CapturedInput[] arrivals = sink.Items.Where(item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Arrived).ToArray();
        Assert.Equal(2, arrivals.Length);
        Assert.Equal(1, arrivals[0].DeviceChange.Device.ArrivalGeneration);
        Assert.Equal(2, arrivals[1].DeviceChange.Device.ArrivalGeneration);
        Assert.NotEqual(
            arrivals[0].DeviceChange.Device.RuntimeId,
            arrivals[1].DeviceChange.Device.RuntimeId);

        int secondArrivalIndex = sink.Items.IndexOf(arrivals[1]);
        Assert.Equal(CapturedInputKind.Mouse, sink.Items[secondArrivalIndex + 1].Kind);
        Assert.Equal(4, arrivals[1].DeviceChange.Timestamp);
        Assert.Equal(4, sink.Items[secondArrivalIndex + 1].Mouse.Timestamp);
        Assert.Equal(
            arrivals[1].DeviceChange.Device.RuntimeId,
            sink.Items[secondArrivalIndex + 1].Mouse.DeviceId);
    }

    [Fact]
    public async Task KeyboardRepeatIsFilteredAndRemovalClosesPressedState()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(32, counters);
        var sink = new RecordingSink();
        var worker = new InputWorker(
            queue,
            counters,
            sink,
            new FixedProvider(RawDeviceKind.Keyboard),
            error => ValueTask.FromException(error));
        Task run = worker.Start();
        nint handle = new(10);

        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.DeviceArrived, handle, 1, DeviceKind: RawDeviceKind.Keyboard)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Keyboard, handle, 2, MakeCode: 30, KeyTransition: PhysicalKeyTransition.Down)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Keyboard, handle, 3, MakeCode: 30, KeyTransition: PhysicalKeyTransition.Down)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.DeviceRemoved, handle, 4, DeviceKind: RawDeviceKind.Keyboard)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.DeviceArrived, handle, 5, DeviceKind: RawDeviceKind.Keyboard)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Keyboard, handle, 6, MakeCode: 30, KeyTransition: PhysicalKeyTransition.Down)));
        queue.Complete();
        await run;

        CapturedInput[] keyboard = sink.Items.Where(item => item.Kind == CapturedInputKind.Keyboard).ToArray();
        CapturedInput[] arrivals = sink.Items.Where(item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Arrived).ToArray();
        Assert.Equal(2, keyboard.Length);
        Assert.Equal(2, arrivals.Length);
        Assert.NotEqual(arrivals[0].DeviceChange.Device.RuntimeId, arrivals[1].DeviceChange.Device.RuntimeId);
        Assert.Contains(sink.Items, item =>
            item.Kind == CapturedInputKind.AggregationBoundary &&
            item.Boundary.Boundary == AggregationBoundaryKind.DeviceRemoved);
    }

    [Fact]
    public async Task GamepadControlAndStatusKeepRawIdentityAndDescriptorState()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(16, counters);
        var sink = new RecordingSink();
        var worker = CreateWorker(queue, counters, sink, new FixedProvider(RawDeviceKind.Gamepad));
        Task run = worker.Start();
        nint handle = new(31);

        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.GamepadStatus,
            handle,
            1,
            GamepadStatus: GamepadCaptureStatus.Ready)));
        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.Gamepad,
            handle,
            2,
            GamepadControl: new GamepadControlId(0x01, 0x32, 3, 0),
            GamepadValue: 127,
            GamepadBaseline: true,
            GamepadLogicalMinimum: 0,
            GamepadLogicalMaximum: 255)));
        queue.Complete();
        await run;

        CapturedInput status = Assert.Single(sink.Items, item => item.Kind == CapturedInputKind.GamepadStatus);
        Assert.Equal(GamepadCaptureStatus.Ready, status.GamepadStatus.Status);
        CapturedInput control = Assert.Single(sink.Items, item => item.Kind == CapturedInputKind.Gamepad);
        Assert.Equal(new GamepadControlId(0x01, 0x32, 3, 0), control.Gamepad.Control);
        Assert.Equal(127, control.Gamepad.Value);
        Assert.True(control.Gamepad.IsBaseline);
        Assert.Equal(0, control.Gamepad.LogicalMinimum);
        Assert.Equal(255, control.Gamepad.LogicalMaximum);
        Assert.Equal(status.GamepadStatus.DeviceId, control.Gamepad.DeviceId);
    }

    [Fact]
    public async Task SnapshotFindsIdleDevicesAndOnlyReplacesMissingMouseAfterPause()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(8, counters);
        var sink = new RecordingSink();
        Task run = CreateWorker(queue, counters, sink, new HintProvider()).Start();
        void Snapshot(long timestamp, nint mouse) =>
            Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.KeyboardMouseSnapshot, 0,
                timestamp, ConnectedDevices: new Dictionary<nint, RawDeviceKind>
                {
                    [1] = RawDeviceKind.Keyboard, [mouse] = RawDeviceKind.Mouse
                })));
        Snapshot(1, 2);
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Boundary, 0, 2,
            BoundaryKind: AggregationBoundaryKind.Paused, PauseReasons: PauseReason.User)));
        Snapshot(3, 3);
        queue.Complete();
        await run;

        var changes = sink.Items.Where(item => item.Kind == CapturedInputKind.DeviceChange)
            .Select(item => item.DeviceChange).ToArray();
        Assert.Single(changes, change => change.Device.Kind == RawDeviceKind.Keyboard);
        var mice = changes.Where(change => change.Device.Kind == RawDeviceKind.Mouse).ToArray();
        Assert.Equal(new[] { DeviceChangeKind.Arrived, DeviceChangeKind.Removed, DeviceChangeKind.Arrived },
            mice.Select(change => change.Change));
        Assert.Equal(mice[0].Device.RuntimeId, mice[1].Device.RuntimeId);
        Assert.NotEqual(mice[0].Device.RuntimeId, mice[2].Device.RuntimeId);
    }

    [Fact]
    public async Task PauseInvalidatesGamepadHandleIdentityButPreservesKeyboardIdentity()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(32, counters);
        var sink = new RecordingSink();
        var worker = CreateWorker(queue, counters, sink, new HintProvider());
        Task run = worker.Start();
        nint gamepadHandle = new(51);
        nint keyboardHandle = new(52);

        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.DeviceArrived,
            gamepadHandle,
            1,
            DeviceKind: RawDeviceKind.Gamepad)));
        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.DeviceArrived,
            keyboardHandle,
            2,
            DeviceKind: RawDeviceKind.Keyboard)));
        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.Gamepad,
            gamepadHandle,
            3,
            GamepadControl: new GamepadControlId(0x09, 1, 0, 0),
            GamepadValue: 1)));
        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.Keyboard,
            keyboardHandle,
            4,
            MakeCode: 30,
            KeyTransition: PhysicalKeyTransition.Down)));
        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.Boundary,
            0,
            5,
            BoundaryKind: AggregationBoundaryKind.Paused,
            PauseReasons: PauseReason.User)));
        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.Gamepad,
            gamepadHandle,
            6,
            GamepadControl: new GamepadControlId(0x09, 1, 0, 0),
            GamepadValue: 1)));
        Assert.True(queue.TryWrite(new InputIngressEvent(
            IngressEventKind.Keyboard,
            keyboardHandle,
            7,
            MakeCode: 30,
            KeyTransition: PhysicalKeyTransition.Down)));
        queue.Complete();
        await run;

        CapturedInput[] gamepadArrivals = sink.Items.Where(item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Arrived &&
            item.DeviceChange.Device.Kind == RawDeviceKind.Gamepad).ToArray();
        Assert.Equal(2, gamepadArrivals.Length);
        Assert.Equal(1, gamepadArrivals[0].DeviceChange.Device.ArrivalGeneration);
        Assert.Equal(2, gamepadArrivals[1].DeviceChange.Device.ArrivalGeneration);
        Assert.NotEqual(
            gamepadArrivals[0].DeviceChange.Device.RuntimeId,
            gamepadArrivals[1].DeviceChange.Device.RuntimeId);
        Assert.Contains(sink.Items, item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Removed &&
            item.DeviceChange.Device.RuntimeId == gamepadArrivals[0].DeviceChange.Device.RuntimeId);

        CapturedInput[] keyboardEvents = sink.Items.Where(item => item.Kind == CapturedInputKind.Keyboard).ToArray();
        Assert.Equal(2, keyboardEvents.Length);
        Assert.Equal(keyboardEvents[0].Keyboard.DeviceId, keyboardEvents[1].Keyboard.DeviceId);
        Assert.Single(sink.Items, item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Arrived &&
            item.DeviceChange.Device.Kind == RawDeviceKind.Keyboard);
    }

    [Fact]
    public async Task DisablingGamepadCaptureInvalidatesOnlyGamepadIdentity()
    {
        var counters = new InputPipelineCounters();
        var queue = new BoundedInputQueue(32, counters);
        var sink = new RecordingSink();
        var worker = CreateWorker(queue, counters, sink, new HintProvider());
        Task run = worker.Start();
        nint gamepadHandle = new(61);
        nint keyboardHandle = new(62);

        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.DeviceArrived, gamepadHandle, 1, DeviceKind: RawDeviceKind.Gamepad)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.DeviceArrived, keyboardHandle, 2, DeviceKind: RawDeviceKind.Keyboard)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Gamepad, gamepadHandle, 3, GamepadControl: new GamepadControlId(0x09, 1, 0, 0), GamepadValue: 1)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Keyboard, keyboardHandle, 4, MakeCode: 30, KeyTransition: PhysicalKeyTransition.Down)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.GamepadBarrier, 0, 5, GamepadCaptureEnabled: false)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Keyboard, keyboardHandle, 6, MakeCode: 30, KeyTransition: PhysicalKeyTransition.Up)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.GamepadBarrier, 0, 7, GamepadCaptureEnabled: true)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Gamepad, gamepadHandle, 8, GamepadControl: new GamepadControlId(0x09, 1, 0, 0), GamepadValue: 1)));
        Assert.True(queue.TryWrite(new InputIngressEvent(IngressEventKind.Keyboard, keyboardHandle, 9, MakeCode: 30, KeyTransition: PhysicalKeyTransition.Down)));
        queue.Complete();
        await run;

        CapturedInput[] gamepadArrivals = sink.Items.Where(item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Arrived &&
            item.DeviceChange.Device.Kind == RawDeviceKind.Gamepad).ToArray();
        Assert.Equal(2, gamepadArrivals.Length);
        Assert.Equal(1, gamepadArrivals[0].DeviceChange.Device.ArrivalGeneration);
        Assert.Equal(2, gamepadArrivals[1].DeviceChange.Device.ArrivalGeneration);
        Assert.NotEqual(gamepadArrivals[0].DeviceChange.Device.RuntimeId, gamepadArrivals[1].DeviceChange.Device.RuntimeId);
        Assert.Contains(sink.Items, item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Removed &&
            item.DeviceChange.Device.RuntimeId == gamepadArrivals[0].DeviceChange.Device.RuntimeId);

        CapturedInput[] keyboardEvents = sink.Items.Where(item => item.Kind == CapturedInputKind.Keyboard).ToArray();
        Assert.Equal(3, keyboardEvents.Length);
        Assert.All(keyboardEvents, item => Assert.Equal(keyboardEvents[0].Keyboard.DeviceId, item.Keyboard.DeviceId));
        Assert.Single(sink.Items, item =>
            item.Kind == CapturedInputKind.DeviceChange &&
            item.DeviceChange.Change == DeviceChangeKind.Arrived &&
            item.DeviceChange.Device.Kind == RawDeviceKind.Keyboard);
    }

    private sealed class RecordingSink : IInputEventSink
    {
        public List<CapturedInput> Items { get; } = [];

        public ValueTask WriteAsync(CapturedInput input, CancellationToken cancellationToken)
        {
            Items.Add(input);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ArrivalBlockingSink : IInputEventSink
    {
        public System.Collections.Concurrent.ConcurrentQueue<CapturedInput> Items { get; } = new();
        public TaskCompletionSource<bool> ArrivalEntered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> ReleaseArrival { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask WriteAsync(CapturedInput input, CancellationToken cancellationToken)
        {
            Items.Enqueue(input);
            if (input.Kind == CapturedInputKind.DeviceChange &&
                input.DeviceChange.Change == DeviceChangeKind.Arrived)
            {
                ArrivalEntered.TrySetResult(true);
                await ReleaseArrival.Task.WaitAsync(cancellationToken);
            }
        }
    }

    private sealed class CountingProvider : IRawDeviceInfoProvider
    {
        public int QueryCount { get; private set; }

        public RawDeviceMetadata Query(nint deviceHandle, RawDeviceKind hintedKind)
        {
            QueryCount++;
            return new RawDeviceMetadata(
                hintedKind,
                $"path-{deviceHandle}",
                "test",
                DeviceIdentityConfidence.SessionOnly);
        }
    }

    private sealed class FixedProvider(RawDeviceKind kind) : IRawDeviceInfoProvider
    {
        public RawDeviceMetadata Query(nint deviceHandle, RawDeviceKind hintedKind) => new(
            kind,
            $"path-{deviceHandle}",
            "test",
            DeviceIdentityConfidence.SessionOnly);
    }

    private sealed class HintProvider : IRawDeviceInfoProvider
    {
        public RawDeviceMetadata Query(nint deviceHandle, RawDeviceKind hintedKind) => new(
            hintedKind,
            $"path-{deviceHandle}",
            "test",
            DeviceIdentityConfidence.SessionOnly);
    }

    private static InputWorker CreateWorker(
        BoundedInputQueue queue,
        InputPipelineCounters counters,
        IInputEventSink sink,
        IRawDeviceInfoProvider provider) =>
        new(queue, counters, sink, provider, error => ValueTask.FromException(error));

    private static RuntimeDeviceId DeviceId(CapturedInput input) => input.Kind switch
    {
        CapturedInputKind.Keyboard => input.Keyboard.DeviceId,
        CapturedInputKind.Mouse => input.Mouse.DeviceId,
        _ => throw new InvalidOperationException("Expected an input event.")
    };

    private static long Timestamp(CapturedInput input) => input.Kind switch
    {
        CapturedInputKind.Keyboard => input.Keyboard.Timestamp,
        CapturedInputKind.Mouse => input.Mouse.Timestamp,
        _ => throw new InvalidOperationException("Expected an input event.")
    };
}
