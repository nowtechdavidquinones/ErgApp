using ErgApp.App.Plans;
using ErgApp.App.Tests.Fakes;
using ErgApp.Application.Cloud;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Tests.Plans;

public sealed class PlanCardTests
{
    public PlanCardTests() => TestCulture.Use();

    private static readonly WorkoutPlan s_rowing = Workouts.Row2K();

    [Fact]
    public async Task TodaysSession_StartsItsWorkout_AndOneThisAppCannotRunIsShownButNotStarted()
    {
        WorkoutPlan? started = null;
        CloudPlanToday today = new(Guid.NewGuid(), "Base", 6, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 9), 2, 3,
            [new CloudPlanSession(2, 3, "Rodaje", null, s_rowing), new CloudPlanSession(2, 3, "Algo nuevo", null, null)]);

        PlanTodayCardViewModel card = new(today, plan => { started = plan; return Task.CompletedTask; }, _ => Task.CompletedTask);
        await card.Sessions[0].StartCommand.ExecuteAsync(null);

        Assert.Equal("Week 2 of 6", card.WeekText);
        Assert.False(card.IsRestDay);
        Assert.Same(s_rowing, started);
        Assert.False(card.Sessions[1].StartCommand.CanExecute(null));
        Assert.Contains("2000", card.Sessions[0].Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void ADayOff_IsSaidSo_AndAPlanStillToStart_SaysItsMonday()
    {
        CloudPlanToday off = new(Guid.NewGuid(), "Base", 6, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 13), 1, 7, []);
        CloudPlanToday ahead = new(Guid.NewGuid(), "Base", 6, new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 10), null, 4, []);

        PlanTodayCardViewModel rest = new(off, _ => Task.CompletedTask, _ => Task.CompletedTask);
        PlanTodayCardViewModel later = new(ahead, _ => Task.CompletedTask, _ => Task.CompletedTask);

        Assert.True(rest.IsRestDay);
        Assert.False(later.IsRestDay);
        Assert.StartsWith("Starts Mon", later.WeekText, StringComparison.Ordinal);
    }
}
