using ErgApp.App.History;
using ErgApp.App.Tests.Fakes;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.App.Tests.History;

public sealed class HistoryCalendarViewModelTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 2, 18, 0, 0, TimeSpan.Zero);
    private readonly HistoryCalendarViewModel _calendar = new(new FakeTimeProvider(s_now));

    public HistoryCalendarViewModelTests() => TestCulture.Use();

    [Fact]
    public void ItOpensOnThisMonth_MondayFirst_AndCannotGoPastIt()
    {
        _calendar.Show([s_now.AddDays(-1), s_now.AddMonths(-2)]);

        Assert.Equal("DECEMBER 2026", _calendar.MonthText);
        Assert.Equal("Mo", _calendar.WeekDays[0]);
        Assert.Equal(1, _calendar.Days.Count(day => day.Date is null));
        Assert.True(_calendar.Days.Single(day => day.Date == new DateOnly(2026, 12, 1)).IsActive);
        Assert.False(_calendar.NextMonthCommand.CanExecute(null));
        Assert.True(_calendar.PreviousMonthCommand.CanExecute(null));
    }

    [Fact]
    public void ItGoesBack_AsFarAsTheFirstMonthWithAWorkout_AndForwardAgain()
    {
        _calendar.Show([s_now.AddMonths(-2)]);

        _calendar.PreviousMonthCommand.Execute(null);
        _calendar.PreviousMonthCommand.Execute(null);

        Assert.Equal("OCTOBER 2026", _calendar.MonthText);
        Assert.Contains("1", _calendar.StatsText, StringComparison.Ordinal);
        Assert.False(_calendar.PreviousMonthCommand.CanExecute(null));
        Assert.True(_calendar.NextMonthCommand.CanExecute(null));
    }

    [Fact]
    public void ADayTrained_NarrowsTheList_AndTappedAgainShowsEverything()
    {
        DateTimeOffset yesterday = s_now.AddDays(-1);
        _calendar.Show([yesterday, s_now.AddDays(-5)]);
        int changes = 0;
        _calendar.ChosenDayChanged += (_, _) => changes++;
        CalendarDayViewModel day = _calendar.Days.Single(day => day.Date == new DateOnly(2026, 12, 1));

        day.ChooseCommand.Execute(null);

        Assert.True(_calendar.HasChosenDay && day.IsSelected);
        Assert.True(_calendar.Includes(yesterday));
        Assert.False(_calendar.Includes(s_now.AddDays(-5)));

        day.ChooseCommand.Execute(null);

        Assert.False(_calendar.HasChosenDay || day.IsSelected);
        Assert.True(_calendar.Includes(s_now.AddDays(-5)));
        Assert.Equal(2, changes);
    }

    [Fact]
    public void ADayWithoutWorkouts_CannotBeChosen()
    {
        _calendar.Show([s_now.AddDays(-1)]);

        Assert.False(_calendar.Days.Single(day => day.Date == new DateOnly(2026, 12, 2)).ChooseCommand.CanExecute(null));
    }
    [Fact]
    public void ItStartsFolded_OnThisWeek_MondayToSunday()
    {
        _calendar.Show([s_now.AddDays(-1)]);

        Assert.True(_calendar.ShowsWeek);
        Assert.Equal(new DateOnly(2026, 11, 30), _calendar.Week[0].Date);
        Assert.Equal(new DateOnly(2026, 12, 6), _calendar.Week[^1].Date);
        Assert.True(_calendar.Week.Single(day => day.Date == new DateOnly(2026, 12, 1)).IsActive);
        Assert.True(_calendar.Week.Single(day => day.Date == new DateOnly(2026, 12, 2)).IsToday);
    }

    [Fact]
    public void FoldedAgain_ItShowsTheChosenDaysWeek()
    {
        _calendar.Show([s_now.AddMonths(-1)]);
        _calendar.ToggleMonthCommand.Execute(null);
        _calendar.PreviousMonthCommand.Execute(null);
        _calendar.Days.Single(day => day.Date == new DateOnly(2026, 11, 2)).ChooseCommand.Execute(null);

        _calendar.ToggleMonthCommand.Execute(null);

        Assert.True(_calendar.ShowsWeek);
        Assert.Equal("NOVEMBER 2026", _calendar.MonthText);
        Assert.Equal(new DateOnly(2026, 11, 2), _calendar.Week[0].Date);
        Assert.True(_calendar.Week[0].IsSelected);
    }
}
