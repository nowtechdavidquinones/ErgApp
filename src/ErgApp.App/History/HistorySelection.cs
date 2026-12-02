using ErgApp.Domain.Results;

namespace ErgApp.App.History;

/// <summary>The workout whose every attempt the next page compares.</summary>
public sealed class HistorySelection
{
    public CompletedWorkout? Current { get; set; }
}
