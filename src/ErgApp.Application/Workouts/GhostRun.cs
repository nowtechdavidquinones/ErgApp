using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

/// <summary>
/// An earlier run of the same workout to race against live, like ErgZone's ReRow, on a rower, a ski or a bike alike:
/// where it was at each moment of each segment on a machine, from the trace the phone recorded then. Segments it has
/// no trace for are simply not raced.
/// </summary>
public sealed class GhostRun
{
    private GhostRun(CompletedWorkout workout) => Workout = workout;

    public CompletedWorkout Workout { get; }

    /// <summary>The run to race against, when it has a trace of at least one segment on a machine.</summary>
    public static GhostRun? From(CompletedWorkout earlier)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        return earlier.Results.Any(result => result.Machine is not null && result.Trace?.Points.Count >= 2) ? new GhostRun(earlier) : null;
    }

    /// <summary>The best earlier run of this workout (the same plan or the same work) that can be raced against.</summary>
    public static GhostRun? BestFor(WorkoutPlan plan, IEnumerable<CompletedWorkout> history)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(history);
        string signature = HistoryInsights.Signature(plan);
        CompletedWorkout? best = history
            .Where(earlier => earlier.Plan.Id == plan.Id || HistoryInsights.Signature(earlier.Plan) == signature)
            .Where(earlier => From(earlier) is not null)
            .OrderBy(earlier => earlier.Score, WorkoutScore.BestFirst)
            .ThenBy(earlier => earlier.StartedAt)
            .FirstOrDefault();
        return best is null ? null : new GhostRun(best);
    }

    /// <summary>
    /// The metres the earlier run had done at that moment of the segment at that position (1 for the first), in
    /// between two points of its trace as in a straight line, and still at its last point once it had finished.
    /// </summary>
    public double? MetersAt(int position, TimeSpan elapsed)
    {
        if (position < 1 || position > Workout.Results.Count || Workout.Results[position - 1].Trace is not StrokeTrace trace || trace.Points.Count < 2)
        {
            return null;
        }

        IReadOnlyList<TracePoint> points = trace.Points;
        if (elapsed <= points[0].At)
        {
            return points[0].Meters;
        }

        for (int index = 1; index < points.Count; index++)
        {
            TracePoint before = points[index - 1], after = points[index];
            if (elapsed <= after.At)
            {
                double share = after.At == before.At ? 1 : (elapsed - before.At) / (after.At - before.At);
                return before.Meters + ((after.Meters - before.Meters) * share);
            }
        }

        return points[^1].Meters;
    }

    /// <summary>
    /// When the earlier run reached those metres in the segment at that position, in between two points of its trace;
    /// nothing when it never got that far (so only the metres can be compared).
    /// </summary>
    public TimeSpan? TimeAt(int position, double meters)
    {
        if (position < 1 || position > Workout.Results.Count || Workout.Results[position - 1].Trace is not StrokeTrace trace || trace.Points.Count < 2)
        {
            return null;
        }

        IReadOnlyList<TracePoint> points = trace.Points;
        if (meters <= points[0].Meters)
        {
            return points[0].At;
        }

        for (int index = 1; index < points.Count; index++)
        {
            TracePoint before = points[index - 1], after = points[index];
            if (meters <= after.Meters)
            {
                double share = after.Meters == before.Meters ? 0 : (meters - before.Meters) / (after.Meters - before.Meters);
                return before.At + ((after.At - before.At) * share);
            }
        }

        return null;
    }
}
