namespace InputTracker.App.Tests;

public sealed class DateRangeCalendarStateTests
{
    [Theory]
    [InlineData(2026, 12, 20, 2025, 12, 21)]
    [InlineData(2024, 2, 29, 2023, 3, 1)]
    [InlineData(2024, 3, 1, 2023, 3, 2)]
    public void YearEndsTodayAndIncludesLeapDay(int y, int m, int d, int sy, int sm, int sd)
    {
        DateOnly today = new(y, m, d);
        var state = new DateRangeCalendarState(today, today, today);
        state.SelectDate(today);
        state.ApplyYear();
        Assert.Equal(new DateOnly(sy, sm, sd), state.StartDate);
        Assert.Equal(today, state.EndDate);
        Assert.False(state.IsWaitingForEndDate);
    }

    [Fact]
    public void AllUsesFirstRecordAndHandlesEmptyHistory()
    {
        DateOnly today = new(2026, 12, 20);
        var state = new DateRangeCalendarState(today, today, today);
        state.ApplyAll(today.AddYears(-4));
        Assert.Equal(today.AddYears(-4), state.StartDate);
        Assert.Equal(today, state.EndDate);
        state.ApplyAll(null);
        Assert.Equal(today, state.StartDate);
        state.ApplyAll(today.AddDays(1));
        Assert.Equal(today, state.StartDate);
    }

    [Fact]
    public void TwoDateClicksCreateAnInclusiveRangeRegardlessOfOrder()
    {
        var state = new DateRangeCalendarState(
            new DateOnly(2026, 9, 18),
            new DateOnly(2026, 9, 18),
            new DateOnly(2026, 9, 30));

        state.SelectDate(new DateOnly(2026, 9, 14));
        state.SelectDate(new DateOnly(2026, 9, 10));

        Assert.Equal(new DateOnly(2026, 9, 10), state.StartDate);
        Assert.Equal(new DateOnly(2026, 9, 14), state.EndDate);
    }

    [Fact]
    public void PresetsAndMonthCellsRespectTodayAsTheMaximumDate()
    {
        var state = new DateRangeCalendarState(
            new DateOnly(2026, 9, 18),
            new DateOnly(2026, 9, 18),
            new DateOnly(2026, 9, 18));

        state.ApplyPreset(7);
        IReadOnlyList<DateRangeDayCell> cells = state.BuildMonth(new DateOnly(2026, 9, 1));

        Assert.Equal(new DateOnly(2026, 9, 12), state.StartDate);
        Assert.Equal(new DateOnly(2026, 9, 18), state.EndDate);
        Assert.Equal(42, cells.Count);
        Assert.True(cells.Single(cell => cell.Date == new DateOnly(2026, 9, 18)).IsEnabled);
        Assert.False(cells.Single(cell => cell.Date == new DateOnly(2026, 9, 19)).IsEnabled);
        Assert.All(cells.Where(cell => cell.Date >= state.StartDate && cell.Date <= state.EndDate),
            cell => Assert.True(cell.IsInRange));
        Assert.Throws<InvalidOperationException>(() => state.SelectDate(new DateOnly(2026, 9, 19)));
    }
}
