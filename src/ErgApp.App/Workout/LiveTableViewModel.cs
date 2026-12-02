using System.Collections.ObjectModel;

using ErgApp.Application.Ergs;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

/// <summary>
/// The live screen as a table: one row per segment of a round, the one in progress marked and filling as it goes, the
/// finished ones with their result; an AMRAP clears the table at the start of each new round.
/// </summary>
public sealed class LiveTableViewModel
{
    private WorkoutPlan? _plan;
    private int _finishedPosition;
    private int _shownRound;

    public ObservableCollection<LiveRowViewModel> Rows { get; } = [];

    /// <summary>A new workout: one row per segment of its round.</summary>
    public void Start(WorkoutPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Clear();
        _plan = plan;
        foreach (PlannedSegment planned in plan.OneRound)
        {
            Rows.Add(new LiveRowViewModel(planned.Position, planned.Segment));
        }
    }

    /// <summary>The table follows the workout: the segment just finished gets its result, the next one is marked, and a new AMRAP round starts clean.</summary>
    public void Show(WorkoutProgress? progress, PlannedSegment? current)
    {
        if (_plan is null)
        {
            return;
        }

        if (progress?.LastResult is SegmentResult last && progress.CompletedSegments != _finishedPosition
            && _plan.SegmentAt(progress.CompletedSegments) is PlannedSegment finished)
        {
            _finishedPosition = progress.CompletedSegments;
            if (RoundOf(finished) == _shownRound)
            {
                RowOf(finished)?.Finish(last);
            }
        }

        if (current is null)
        {
            return;
        }

        int round = RoundOf(current);
        if (round != _shownRound)
        {
            _shownRound = round;
            foreach (LiveRowViewModel row in Rows)
            {
                row.Reset();
            }
        }

        RowOf(current)?.MakeCurrent();
    }

    /// <summary>A sample of the segment in progress, on its row.</summary>
    public void ShowLive(PlannedSegment current, ErgSample sample) => RowOf(current)?.ShowLive(sample);

    /// <summary>No workout any more.</summary>
    public void Clear()
    {
        _plan = null;
        Rows.Clear();
        _finishedPosition = 0;
        _shownRound = 0;
    }

    /// <summary>Which pass through the table a segment is in: always the first, except in an AMRAP.</summary>
    private int RoundOf(PlannedSegment planned) => _plan is { OneRound.Count: > 0 } plan ? (planned.Position - 1) / plan.OneRound.Count : 0;

    private LiveRowViewModel? RowOf(PlannedSegment planned)
    {
        int index = _plan is { OneRound.Count: > 0 } plan ? (planned.Position - 1) % plan.OneRound.Count : -1;
        return index >= 0 && index < Rows.Count ? Rows[index] : null;
    }
}
