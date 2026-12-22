namespace InputTracker.Storage.Tests;

public sealed class StorageMouseButtonQueryTests
{
    private const ushort LeftDown = 1 << 0;
    private const ushort RightDown = 1 << 2;
    private const ushort MiddleDown = 1 << 4;
    private const ushort X1Down = 1 << 6;
    private const ushort X2Down = 1 << 8;

    [Fact]
    public void CustomRangeIncludesBothUiEndpointDatesAndExcludesAdjacentDates()
    {
        using var directory = new TemporaryDirectory();
        StorageLayout layout = StorageLayout.Create(directory.Path);
        Guid mouse = RegisterMouse(layout);
        using (StorageDatabase database = StorageDatabase.Open(layout, new FakeClock()))
        {
            database.CommitMouseButtonPresses(mouse, new DateOnly(2026, 9, 9), "UTC",
                [StorageMouseButton.Left], NoStorageServiceFaultInjector.Instance);
            database.CommitMouseButtonPresses(mouse, new DateOnly(2026, 9, 10), "UTC",
                [StorageMouseButton.Left], NoStorageServiceFaultInjector.Instance);
            database.CommitMouseButtonPresses(mouse, new DateOnly(2026, 9, 12), "UTC",
                [StorageMouseButton.Right], NoStorageServiceFaultInjector.Instance);
            database.CommitMouseButtonPresses(mouse, new DateOnly(2026, 9, 13), "UTC",
                [StorageMouseButton.Middle], NoStorageServiceFaultInjector.Instance);
        }

        using StorageService service = StorageService.OpenForTests(layout, new ControllableStorageClock());
        Assert.Equal(new DateOnly(2026, 9, 9), service.FirstRecordedDate("UTC"));
        Assert.Null(service.FirstRecordedDate("China Standard Time"));
        StorageMouseButtonPeriodResult result = service.QueryMouseButtonsRange(
            new DateOnly(2026, 9, 10), new DateOnly(2026, 9, 12), "UTC", mouse);

        Assert.Equal(StoragePeriodKind.Custom, result.Period.Kind);
        Assert.Equal(2, result.Aggregates.Sum(row => row.PressCount));
        Assert.Equal([StorageMouseButton.Left, StorageMouseButton.Right],
            result.Aggregates.Select(row => row.Button));
    }

    [Fact]
    public void QueryCountsButtonDownOnceByDeviceAndCaptureDate()
    {
        using var directory = new TemporaryDirectory();
        StorageLayout layout = StorageLayout.Create(directory.Path);
        Guid first = RegisterMouse(layout);
        Guid second = RegisterMouse(layout);
        TimeCalibrationSegment calibration = StorageServiceTestSupport.Calibration(
            "UTC",
            new DateTimeOffset(2026, 9, 6, 23, 59, 59, TimeSpan.Zero));

        using StorageService service = StorageService.OpenForTests(layout, new ControllableStorageClock());
        service.Start(calibration);
        service.WriteMouseButtonTransition(Point(first, calibration, 0, LeftDown | RightDown));
        service.WriteMouseButtonTransition(Point(first, calibration, 2_000_000, MiddleDown | X1Down | X2Down));
        service.WriteMouseButtonTransition(Point(second, calibration, 2_000_001, LeftDown));
        service.Checkpoint(2_000_001);

        StorageMouseButtonPeriodResult firstDay = service.QueryMouseButtonsPeriod(
            StoragePeriodKind.Day, new DateOnly(2026, 9, 6), "UTC", first);
        Assert.Equal(["UTC"], firstDay.AvailableCaptureTimeZoneIds);
        Assert.Equal(
            [(StorageMouseButton.Left, 1L), (StorageMouseButton.Right, 1L)],
            firstDay.Aggregates.Select(row => (row.Button, row.PressCount)));

        StorageMouseButtonPeriodResult secondDay = service.QueryMouseButtonsPeriod(
            StoragePeriodKind.Day, new DateOnly(2026, 9, 7), "UTC", first);
        Assert.Equal(
            [
                (StorageMouseButton.Middle, 1L),
                (StorageMouseButton.X1, 1L),
                (StorageMouseButton.X2, 1L)
            ],
            secondDay.Aggregates.Select(row => (row.Button, row.PressCount)));

        StorageMouseButtonPeriodResult allDevices = service.QueryMouseButtonsPeriod(
            StoragePeriodKind.Month, new DateOnly(2026, 9, 7), "UTC");
        Assert.Equal(6, allDevices.Aggregates.Sum(row => row.PressCount));
        Assert.Equal(5, allDevices.Aggregates.Count(row => row.DeviceId == first));
        Assert.Single(allDevices.Aggregates, row => row.DeviceId == second && row.Button == StorageMouseButton.Left);
    }

    [Fact]
    public void ReopenKeepsDirectButtonAggregatesWithoutTrajectoryFiles()
    {
        using var directory = new TemporaryDirectory();
        StorageLayout layout = StorageLayout.Create(directory.Path);
        Guid mouse = RegisterMouse(layout);
        TimeCalibrationSegment calibration = StorageServiceTestSupport.Calibration(
            "UTC",
            new DateTimeOffset(2026, 9, 7, 12, 0, 0, TimeSpan.Zero));
        using (StorageService service = StorageService.OpenForTests(layout, new ControllableStorageClock()))
        {
            service.Start(calibration);
            service.WriteMouseButtonTransition(Point(mouse, calibration, 0, LeftDown));
            service.Checkpoint(0);
        }

        using StorageService reopened = StorageService.OpenForTests(layout, new ControllableStorageClock());
        StorageMouseButtonPeriodResult result = reopened.QueryMouseButtonsPeriod(
            StoragePeriodKind.Day, new DateOnly(2026, 9, 7), "UTC", mouse);

        StorageMouseButtonPeriodAggregate row = Assert.Single(result.Aggregates);
        Assert.Equal(StorageMouseButton.Left, row.Button);
        Assert.Equal(1, row.PressCount);
        Assert.Empty(Directory.GetFiles(layout.SpoolDirectory, "*.mspool"));
        Assert.Empty(Directory.GetFiles(layout.ChunkDirectory, "*.mchunk"));
    }

    [Fact]
    public void DirectButtonAggregationDoesNotCreateTrajectoryArtifacts()
    {
        using var directory = new TemporaryDirectory();
        StorageLayout layout = StorageLayout.Create(directory.Path);
        Guid mouse = RegisterMouse(layout);
        TimeCalibrationSegment calibration = StorageServiceTestSupport.Calibration(
            "UTC",
            new DateTimeOffset(2026, 9, 7, 12, 0, 0, TimeSpan.Zero));

        using StorageService service = StorageService.OpenForTests(layout, new ControllableStorageClock());
        service.Start(calibration);
        service.WriteMouseButtonTransition(new StorageMouseButtonTransition(
            mouse,
            calibration.SessionId,
            0,
            LeftDown | RightDown));

        StorageMouseButtonPeriodResult result = service.QueryMouseButtonsPeriod(
            StoragePeriodKind.Day, new DateOnly(2026, 9, 7), "UTC", mouse);
        Assert.Equal(2, result.Aggregates.Sum(row => row.PressCount));
        Assert.Empty(Directory.GetFiles(layout.SpoolDirectory, "*.mspool"));
        Assert.Empty(Directory.GetFiles(layout.ChunkDirectory, "*.mchunk"));
    }

    [Fact]
    public void IndependentButtonsAndDevicesSplitHoldsAcrossMidnightAndPause()
    {
        using var directory = new TemporaryDirectory();
        var layout = StorageLayout.Create(directory.Path);
        Guid a = RegisterMouse(layout), b = RegisterMouse(layout);
        var clock = StorageServiceTestSupport.Calibration("UTC", new DateTimeOffset(2026, 12, 1, 23, 59, 59, TimeSpan.Zero));
        using var service = StorageService.OpenForTests(layout, new ControllableStorageClock());
        service.Start(clock);
        service.WriteMouseButtonTransition(Point(a, clock, 0, LeftDown | X2Down));
        service.WriteMouseButtonTransition(Point(b, clock, 200_000, RightDown));
        service.WriteMouseButtonTransition(Point(a, clock, 500_000, 2));
        service.Checkpoint(800_000);
        service.RemoveDevice(b, 900_000);
        service.Pause(StoragePauseReason.User, 1_400_000);
        service.Resume(StoragePauseReason.User);
        service.WriteMouseButtonTransition(Point(a, clock, 2_000_000, 1 << 9));
        service.WriteMouseButtonTransition(Point(a, clock, 2_100_000, MiddleDown));
        service.Stop(2_400_000);
        var day = new DateOnly(2026, 12, 1);
        var first = service.QueryMouseButtonsPeriod(StoragePeriodKind.Day, day, "UTC", a);
        Assert.Equal(500_000, first.Activity.Single(x => x.Metric == StorageMouseMetric.LeftHold).Amount);
        Assert.Equal(1_000_000, first.Activity.Single(x => x.Metric == StorageMouseMetric.X2Hold).Amount);
        var next = service.QueryMouseButtonsPeriod(StoragePeriodKind.Day, day.AddDays(1), "UTC", a);
        Assert.Equal(400_000, next.Activity.Single(x => x.Metric == StorageMouseMetric.X2Hold).Amount);
        Assert.Equal(300_000, next.Activity.Single(x => x.Metric == StorageMouseMetric.MiddleHold).Amount);
        var other = service.QueryMouseButtonsRange(day, day.AddDays(1), "UTC", b);
        Assert.Equal(700_000, Assert.Single(other.Activity).Amount);
    }

    [Fact]
    public async Task WheelOnlyDaySupportsPartialStepsDeletionAndRestore()
    {
        using var directory = new TemporaryDirectory();
        var layout = StorageLayout.Create(directory.Path);
        Guid mouse = RegisterMouse(layout);
        var clock = StorageServiceTestSupport.Calibration("UTC", new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
        var day = new DateOnly(2026, 12, 2);
        using var service = StorageService.OpenForTests(layout, new ControllableStorageClock());
        service.Start(clock);
        service.WriteMouseButtonTransition(new(mouse, clock.SessionId, 1, 0, 30, -120));
        service.WriteMouseButtonTransition(new(mouse, clock.SessionId, 2, 0, 90, 60));
        service.WriteMouseButtonTransition(new(mouse, clock.SessionId, 3, 0, short.MinValue));
        service.Stop(4);
        Assert.Equal(day, service.FirstRecordedDate("UTC"));
        var result = service.QueryMouseButtonsPeriod(StoragePeriodKind.Day, day, "UTC", mouse);
        Assert.Empty(result.Aggregates);
        Assert.Equal([120L, 32768L, 120L, 60L], result.Activity.Select(x => x.Amount));
        var preview = await service.PreviewDeletionAsync(mouse, result.Period.UtcRange);
        Assert.Equal(0, preview.MouseButtonPressCount);
        Assert.Equal(4, preview.MouseButtonAggregateCount);
        var deleted = service.ExecuteDeletion(preview, preview.Token, "backups/wheel.itbackup");
        Assert.Empty(service.QueryMouseButtonsRange(day, day, "UTC").Activity);
        service.Dispose();
        StorageBackup.Restore(layout, Path.GetRelativePath(layout.ProgramDirectory, deleted.PreDeletionBackup.Path));
        using var restored = StorageService.OpenForTests(layout, new ControllableStorageClock());
        Assert.Equal(result.Activity, restored.QueryMouseButtonsRange(day, day, "UTC").Activity);
    }

    private static Guid RegisterMouse(StorageLayout layout)
    {
        Guid deviceId = Guid.NewGuid();
        using StorageDatabase database = StorageDatabase.Open(layout, new FakeClock());
        database.RegisterDevice(deviceId, (int)StorageDeviceKind.Mouse, 0, 1);
        return deviceId;
    }

    private static StorageMouseButtonTransition Point(
        Guid deviceId,
        TimeCalibrationSegment calibration,
        long timestamp,
        ushort buttons) => new(
            deviceId,
            calibration.SessionId,
            timestamp,
            ButtonChanges: buttons);
}
