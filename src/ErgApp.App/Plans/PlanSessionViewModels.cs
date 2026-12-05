using System.Globalization;

using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Plans;

/// <summary>The plan the athlete opened, handed from the list (or the home card) to its page.</summary>
public sealed class TrainingPlanSelection
{
    public Guid? PlanId { get; set; }

    public string Name { get; set; } = string.Empty;
}

/// <summary>One session of a plan: its day, title, workout and notes; «Empezar» loads it to train.</summary>
public sealed partial class PlanSessionViewModel
{
    private readonly Func<WorkoutPlan, Task> _start;

    public PlanSessionViewModel(CloudPlanSession session, Func<WorkoutPlan, Task> start, bool isToday = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        Session = session;
        _start = start;
        IsToday = isToday;
        DayText = PlanFormat.ShortDay(session.Day);
        Summary = session.Workout is null
            ? AppResources.WodCannotRun
            : string.Join(" → ", session.Workout.OneRound.Select(planned => Workout.WorkoutFormat.Segment(planned.Segment)));
    }

    public CloudPlanSession Session { get; }

    public string Title => Session.Title;

    public string Notes => Session.Notes ?? string.Empty;

    public bool HasNotes => Notes.Length > 0;

    public string DayText { get; }

    public string Summary { get; }

    public bool IsToday { get; }

    public bool CanStart => Session.Workout is not null;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync() => Session.Workout is WorkoutPlan plan ? _start(plan) : Task.CompletedTask;
}

/// <summary>A week of a plan with its sessions, the athlete's current one marked.</summary>
public sealed class PlanWeekViewModel(int week, int weeks, bool isCurrent, IReadOnlyList<PlanSessionViewModel> sessions)
{
    public string Title { get; } = Localized.Format(AppResources.PlanWeekOf, week, weeks);

    public bool IsCurrent { get; } = isCurrent;

    public IReadOnlyList<PlanSessionViewModel> Sessions { get; } = sessions;

    public bool IsRestWeek => Sessions.Count == 0;

    public bool HasSessions => Sessions.Count > 0;
}

/// <summary>How plan days are said.</summary>
public static class PlanFormat
{
    /// <summary>«lun», 1 Monday … 7 Sunday.</summary>
    public static string ShortDay(int day) => CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(day % 7));

    /// <summary>«lun 14 dic».</summary>
    public static string Monday(DateOnly monday) => monday.ToString("ddd d MMM", CultureInfo.CurrentCulture);
}
