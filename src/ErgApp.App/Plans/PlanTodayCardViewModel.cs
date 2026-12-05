using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Plans;

/// <summary>
/// A plan the athlete follows, on the home screen: «Base aeróbica · Semana 2 de 6», today's sessions with «Empezar»,
/// a day off said so, and a plan still to start with its Monday. Tapping it opens the whole plan.
/// </summary>
public sealed partial class PlanTodayCardViewModel
{
    private readonly Func<CloudPlanToday, Task> _open;

    public PlanTodayCardViewModel(CloudPlanToday today, Func<WorkoutPlan, Task> start, Func<CloudPlanToday, Task> open)
    {
        ArgumentNullException.ThrowIfNull(today);
        Today = today;
        _open = open;
        Sessions = [.. today.Sessions.Select(session => new PlanSessionViewModel(session, start, isToday: true))];
        WeekText = today.Week is int week
            ? Localized.Format(AppResources.PlanWeekOf, week, today.Weeks)
            : Localized.Format(AppResources.PlanStartsOn, PlanFormat.Monday(today.StartMonday));
        IsRestDay = today.Week is not null && Sessions.Count == 0;
    }

    public CloudPlanToday Today { get; }

    public string Name => Today.PlanName;

    public string WeekText { get; }

    public IReadOnlyList<PlanSessionViewModel> Sessions { get; }

    public bool IsRestDay { get; }

    [RelayCommand]
    private Task OpenAsync() => _open(Today);
}
