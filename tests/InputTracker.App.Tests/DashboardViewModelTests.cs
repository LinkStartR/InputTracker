namespace InputTracker.App.Tests;

using InputTracker.Storage;

public sealed class DashboardViewModelTests
{
    [Theory]
    [InlineData(StorageDeviceKind.Keyboard)]
    [InlineData(StorageDeviceKind.Mouse)]
    [InlineData(StorageDeviceKind.Gamepad)]
    public void AliasOverridesDetectedNameWithoutChangingTheResetTarget(StorageDeviceKind kind)
    {
        var device = new StorageDeviceInfo(Guid.NewGuid(), kind,
            StorageDeviceIdentityConfidence.ReconnectableHardware,
            StorageDeviceIdentityAmbiguity.None, "自定义", 1, 2, "Device Model");
        DeviceChoice choice = Assert.Single(DeviceChoice.For([device], kind));
        Assert.Equal("自定义", choice.DisplayName);
        Assert.Equal("Device Model", choice.DefaultName);
        Assert.Equal("Device Model", DeviceChoice.FormatDeviceDisplayName(device with { Alias = null }));
        if (kind == StorageDeviceKind.Gamepad)
        {
            Assert.Equal("自定义", GamepadDeviceLabels.Create([device])[device.DeviceId]);
            Assert.Equal("Device Model", GamepadDeviceLabels.Create([device], useAliases: false)[device.DeviceId]);
        }
    }

    [Fact]
    public void StatisticsKeepOfflineHistoryAndNamesAsDevicesReconnect()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        DeviceChoice[] devices = [new(a, "键盘1", null), new(b, "常用", "常用"), new(c, "键盘3", null)];
        DeviceChoice[] choices = DeviceChoice.ForStatistics("全部键盘", devices, new HashSet<Guid> { c, b });
        Assert.Null(choices[0].DeviceId);
        Assert.Equal(new Guid?[] { b, c, a }, choices.Skip(1).Select(item => item.DeviceId));
        Assert.Equal(new[] { true, true, false }, choices.Skip(1).Select(item => item.IsOnline));
        Assert.Equal("常用", choices[1].Alias);
        Assert.Equal("键盘1", choices[3].DisplayName);
        Assert.Equal(devices, DeviceChoice.ForStatistics("全部键盘", devices, new HashSet<Guid>()).Skip(1));
        Assert.Equal(a, DeviceChoice.ForStatistics("全部键盘", devices, new HashSet<Guid> { a })[1].DeviceId);
    }

    [Fact]
    public async Task DefaultScopeRequestsAllDevicesWithoutChangingSingleDeviceChoices()
    {
        var source = new FakeDashboardDataSource(Guid.NewGuid(), Guid.NewGuid());
        var model = new DashboardViewModel(source) { TimeZoneId = "UTC" };
        await model.RefreshAsync();
        Assert.Null(source.KeyboardRequest.Item2);
        Assert.Null(source.MouseButtonsRequest.Item2);
        DeviceChoice[] devices = DeviceChoice.For(model.Devices, StorageDeviceKind.Keyboard);
        DeviceChoice[] choices = DeviceChoice.WithTotal("全部键盘", devices);
        Assert.Null(choices[0].DeviceId);
        Assert.Equal(Assert.Single(devices), choices[1]);
        Assert.NotNull(devices[0].DeviceId);
    }

    [Fact]
    public void AllMiceSumRawButtonsAndSwapSideLabelsOnlyOnce()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        StorageMouseButtonPeriodAggregate[] rows = [
            new(first, StorageMouseButton.X1, 2), new(second, StorageMouseButton.X1, 5),
            new(first, StorageMouseButton.X2, 1), new(second, StorageMouseButton.X2, 3)];
        Assert.Equal(new MouseButtonCounts(0, 0, 0, 4, 7), DashboardViewModel.ToMouseButtonCounts(rows, null));
        Assert.Equal(new MouseButtonCounts(0, 0, 0, 1, 2), DashboardViewModel.ToMouseButtonCounts(rows, first));
    }

    [Fact]
    public void GamepadTotalsCombineDevicesAndCalibrationRevisionsByPosition()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        var counts = GamepadPage.SumByPosition([
            new(first, 1, StorageGamepadButton.South, 3),
            new(first, 2, StorageGamepadButton.South, 2),
            new(second, 1, StorageGamepadButton.South, 7),
            new(second, 1, StorageGamepadButton.LeftThumb, 1)]);
        Assert.Equal(12, counts[GamepadPhysicalPosition.South]);
        Assert.Equal(1, counts[GamepadPhysicalPosition.LeftStickPress]);
    }

    [Fact]
    public async Task RefreshUsesSelectedPeriodAndDevicesWithoutReadingTrajectory()
    {
        Guid keyboard = Guid.NewGuid();
        Guid mouse = Guid.NewGuid();
        var source = new FakeDashboardDataSource(keyboard, mouse);
        var model = new DashboardViewModel(source)
        {
            Period = StoragePeriodKind.Week,
            AnchorDate = new DateOnly(2026, 8, 13),
            TimeZoneId = "China Standard Time",
            SelectedKeyboardDeviceId = keyboard,
            SelectedMouseDeviceId = mouse
        };

        await model.RefreshAsync();

        Assert.Equal((StoragePeriodKind.Week, keyboard), source.KeyboardRequest);
        Assert.Equal(7, model.TotalPressCount);
        Assert.Equal(2, model.Heatmap.Count);
        Assert.Equal(new MouseButtonCounts(2, 1, 0, 4, 1), model.MouseButtons);
        Assert.Equal((StoragePeriodKind.Week, mouse), source.MouseButtonsRequest);
        Assert.Equal(
            "左键 2 次 · 右键 1 次 · 中键 0 次 · 侧键一 4 次 · 侧键二 1 次",
            OverviewPresentation.FormatMouseSummary(model.MouseButtons));
    }

    [Fact]
    public async Task CustomDateRangeQueriesKeyboardAndMouseWithTheSameInclusiveDates()
    {
        Guid keyboard = Guid.NewGuid();
        Guid mouse = Guid.NewGuid();
        var source = new FakeDashboardDataSource(keyboard, mouse);
        var model = new DashboardViewModel(source)
        {
            CustomStartDate = new DateOnly(2026, 9, 5),
            CustomEndDate = new DateOnly(2026, 9, 18),
            TimeZoneId = "UTC",
            SelectedKeyboardDeviceId = keyboard,
            SelectedMouseDeviceId = mouse
        };

        await model.RefreshAsync();

        Assert.Equal((new DateOnly(2026, 9, 5), new DateOnly(2026, 9, 18), keyboard), source.KeyboardRangeRequest);
        Assert.Equal((new DateOnly(2026, 9, 5), new DateOnly(2026, 9, 18), mouse), source.MouseRangeRequest);
        Assert.Equal(StoragePeriodKind.Custom, model.ResolvedPeriod?.Kind);
    }

    [Fact]
    public void DateRangePresetAndValidationUseInclusiveDates()
    {
        AppDateRangeSelection preset = AppDateRangeSelection.EndingToday(7, new DateOnly(2026, 9, 18));

        Assert.Equal(new DateOnly(2026, 9, 12), preset.InclusiveStartDate);
        Assert.Equal(new DateOnly(2026, 9, 18), preset.InclusiveEndDate);
        Assert.Throws<InvalidOperationException>(() => AppDateRangeSelection.Create(
            new DateTime(2026, 9, 19), new DateTime(2026, 9, 18)));
    }

    [Fact]
    public async Task LargeButtonCountsAreQueriedOffTheCallingThread()
    {
        Guid mouse = Guid.NewGuid();
        int callerThread = 0;
        var source = new LargeMouseDataSource(mouse);
        var model = new DashboardViewModel(source)
        {
            SelectedMouseDeviceId = mouse,
            TimeZoneId = "UTC"
        };

        await RunOnDedicatedThreadAsync(async () =>
        {
            callerThread = Environment.CurrentManagedThreadId;
            Assert.False(Thread.CurrentThread.IsThreadPoolThread);
            await model.RefreshAsync();
        });

        Assert.Equal(1_000_000, model.MouseButtons.Left);
        Assert.DoesNotContain(callerThread, source.QueryThreads);
        Assert.True(source.AllQueryThreadsWereThreadPoolThreads);
    }

    private static Task RunOnDedicatedThreadAsync(Func<Task> action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                action().GetAwaiter().GetResult();
                completion.SetResult();
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        })
        {
            IsBackground = true,
            Name = "DashboardViewModelTests dedicated caller"
        };
        thread.Start();
        return completion.Task;
    }

    [Fact]
    public async Task RepeatedRefreshUsesOnlyAggregateQueries()
    {
        Guid keyboard = Guid.NewGuid();
        Guid mouse = Guid.NewGuid();
        var source = new FakeDashboardDataSource(keyboard, mouse);
        var model = new DashboardViewModel(source)
        {
            SelectedMouseDeviceId = mouse,
            TimeZoneId = "UTC"
        };

        await model.RefreshAsync();
        await model.RefreshAsync();

        Assert.Equal(2, source.MouseButtonQueryCount);
        Assert.DoesNotContain(
            typeof(IDashboardDataSource).GetMethods(),
            method => method.Name.Contains("StreamMouse", StringComparison.Ordinal));
    }

    [Fact]
    public void MouseSummaryContainsOnlyButtonCounts()
    {
        string summary = OverviewPresentation.FormatMouseSummary(new MouseButtonCounts(1, 2, 3, 4, 5));

        Assert.Equal("左键 1 次 · 右键 2 次 · 中键 3 次 · 侧键一 4 次 · 侧键二 5 次", summary);
        Assert.DoesNotContain("移动", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void DeviceLabelContainsOnlyTheFriendlyName()
    {
        var device = new StorageDeviceInfo(
            Guid.Parse("11111111-2222-3333-4444-555555555555"),
            StorageDeviceKind.Mouse,
            StorageDeviceIdentityConfidence.ReconnectableHardware,
            StorageDeviceIdentityAmbiguity.MissingPermanentIdentifier,
            "Desk mouse",
            1,
            2);

        string label = DeviceChoice.FormatDeviceDisplayName(device);

        Assert.Equal("Desk mouse", label);
    }

    [Fact]
    public void UnnamedDevicesUseKindAndStableOrdinalInsteadOfGuidText()
    {
        var keyboard = new StorageDeviceInfo(
            Guid.Parse("11111111-2222-3333-4444-555555555555"),
            StorageDeviceKind.Keyboard,
            StorageDeviceIdentityConfidence.TransientInterface,
            StorageDeviceIdentityAmbiguity.MissingPermanentIdentifier,
            null, 1, 2);
        var mouse = keyboard with
        {
            DeviceId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
            Kind = StorageDeviceKind.Mouse
        };

        string keyboardLabel = DeviceChoice.FormatDeviceDisplayName(keyboard, 2);
        string mouseLabel = DeviceChoice.FormatDeviceDisplayName(mouse, 3);

        Assert.Equal("键盘2", keyboardLabel);
        Assert.Equal("鼠标3", mouseLabel);
        Assert.DoesNotContain("11111111", keyboardLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("aaaaaaaa", mouseLabel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameDeviceUpdatesDisplayWithoutChangingDeviceId()
    {
        Guid keyboard = Guid.NewGuid();
        var source = new FakeDashboardDataSource(keyboard, Guid.NewGuid());
        var model = new DashboardViewModel(source);
        await model.RefreshAsync();

        StorageDeviceInfo renamed = await model.SetDeviceAliasAsync(keyboard, "工作键盘");

        Assert.Equal((keyboard, "工作键盘"), source.AliasRequest);
        Assert.Equal(keyboard, renamed.DeviceId);
        Assert.Equal("工作键盘", renamed.Alias);
        Assert.Equal("工作键盘", Assert.Single(model.Devices, value => value.DeviceId == keyboard).Alias);
    }

    private sealed class FakeDashboardDataSource(Guid keyboard, Guid mouse) : IDashboardDataSource
    {
        public (StoragePeriodKind, Guid?) KeyboardRequest { get; private set; }
        public (StoragePeriodKind, Guid?) MouseButtonsRequest { get; private set; }
        public (DateOnly Start, DateOnly End, Guid? Device)? KeyboardRangeRequest { get; private set; }
        public (DateOnly Start, DateOnly End, Guid? Device)? MouseRangeRequest { get; private set; }
        public int MouseButtonQueryCount { get; private set; }
        public (Guid DeviceId, string? Alias)? AliasRequest { get; private set; }

        public Task<IReadOnlyList<StorageDeviceInfo>> ListDevicesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StorageDeviceInfo>>([
                new(keyboard, StorageDeviceKind.Keyboard, StorageDeviceIdentityConfidence.TransientInterface,
                    StorageDeviceIdentityAmbiguity.MissingPermanentIdentifier, "Keyboard", 0, 0),
                new(mouse, StorageDeviceKind.Mouse, StorageDeviceIdentityConfidence.PersistentHardware,
                    StorageDeviceIdentityAmbiguity.None, "Mouse", 0, 0)]);

        public Task<StorageKeyboardPeriodResult> QueryKeyboardAsync(
            StoragePeriodKind kind, DateOnly date, string zone, Guid? deviceId, CancellationToken cancellationToken)
        {
            KeyboardRequest = (kind, deviceId);
            return Task.FromResult(new StorageKeyboardPeriodResult(
                StoragePeriodResolver.Resolve(kind, date, zone),
                [new(keyboard, 30, false, false, 4, 10), new(keyboard, 31, true, false, 3, 20)], [zone]));
        }

        public Task<StorageMouseButtonPeriodResult> QueryMouseButtonsAsync(
            StoragePeriodKind kind, DateOnly date, string zone, Guid? deviceId, CancellationToken cancellationToken)
        {
            MouseButtonsRequest = (kind, deviceId);
            MouseButtonQueryCount++;
            return Task.FromResult(new StorageMouseButtonPeriodResult(
                StoragePeriodResolver.Resolve(kind, date, zone),
                [
                    new(mouse, StorageMouseButton.Left, 2),
                    new(mouse, StorageMouseButton.Right, 1),
                    new(mouse, StorageMouseButton.X1, 1),
                    new(mouse, StorageMouseButton.X2, 4)
                ],
                [zone]));
        }

        public Task<StorageKeyboardPeriodResult> QueryKeyboardRangeAsync(
            DateOnly start, DateOnly end, string zone, Guid? deviceId, CancellationToken cancellationToken)
        {
            KeyboardRangeRequest = (start, end, deviceId);
            return Task.FromResult(new StorageKeyboardPeriodResult(
                StoragePeriodResolver.ResolveRange(start, end, zone),
                [new(keyboard, 30, false, false, 4, 10), new(keyboard, 31, true, false, 3, 20)], [zone]));
        }

        public Task<StorageMouseButtonPeriodResult> QueryMouseButtonsRangeAsync(
            DateOnly start, DateOnly end, string zone, Guid? deviceId, CancellationToken cancellationToken)
        {
            MouseRangeRequest = (start, end, deviceId);
            MouseButtonQueryCount++;
            return Task.FromResult(new StorageMouseButtonPeriodResult(
                StoragePeriodResolver.ResolveRange(start, end, zone),
                [new(mouse, StorageMouseButton.Left, 2)], [zone]));
        }

        public Task<StorageDeviceInfo> SetDeviceAliasAsync(
            Guid deviceId, string? alias, CancellationToken cancellationToken)
        {
            AliasRequest = (deviceId, alias);
            StorageDeviceKind kind = deviceId == keyboard ? StorageDeviceKind.Keyboard : StorageDeviceKind.Mouse;
            return Task.FromResult(new StorageDeviceInfo(
                deviceId, kind, StorageDeviceIdentityConfidence.ReconnectableHardware,
                StorageDeviceIdentityAmbiguity.MissingPermanentIdentifier,
                alias, 0, 0));
        }

    }

    private sealed class LargeMouseDataSource(Guid mouse) : IDashboardDataSource
    {
        public HashSet<int> QueryThreads { get; } = [];
        public bool AllQueryThreadsWereThreadPoolThreads { get; private set; } = true;
        public Task<IReadOnlyList<StorageDeviceInfo>> ListDevicesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StorageDeviceInfo>>([]);
        public Task<StorageKeyboardPeriodResult> QueryKeyboardAsync(
            StoragePeriodKind kind, DateOnly date, string zone, Guid? deviceId, CancellationToken cancellationToken)
        {
            RecordThread();
            return Task.FromResult(new StorageKeyboardPeriodResult(
                StoragePeriodResolver.Resolve(kind, date, zone), [], []));
        }
        public Task<StorageMouseButtonPeriodResult> QueryMouseButtonsAsync(
            StoragePeriodKind kind, DateOnly date, string zone, Guid? deviceId, CancellationToken cancellationToken)
        {
            RecordThread();
            return Task.FromResult(new StorageMouseButtonPeriodResult(
                StoragePeriodResolver.Resolve(kind, date, zone),
                [new(mouse, StorageMouseButton.Left, 1_000_000)], []));
        }
        public Task<StorageDeviceInfo> SetDeviceAliasAsync(
            Guid deviceId, string? alias, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        private void RecordThread()
        {
            QueryThreads.Add(Environment.CurrentManagedThreadId);
            AllQueryThreadsWereThreadPoolThreads &= Thread.CurrentThread.IsThreadPoolThread;
        }
    }
}
