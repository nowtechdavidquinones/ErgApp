using ErgApp.Domain.Results;

namespace ErgApp.App.History;

/// <summary>The workout whose every attempt the next page compares.</summary>
public sealed class HistorySelection
{
    public CompletedWorkout? Current { get; set; }
}

/// <summary>A day in the month's calendar: blank before the 1st, filled when there was a workout.</summary>
public sealed record CalendarDayViewModel(string Number, bool IsActive, bool IsToday);
