using ErgApp.Application.Ergs;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed class WorkoutRunner(TimeProvider timeProvider)
{
    public async Task<CompletedWorkout> RunAsync(WorkoutPlan plan, IEnumerable<IErgConnection> connections, CancellationToken cancellationToken)
    {
        WorkoutErgs ergs = new(plan, connections);
        List<SegmentResult> results = new(plan.Segments.Count);

        foreach (WorkoutSegment segment in plan.Segments)
        {
            IErgConnection erg = ergs.For(segment.Machine);
            await erg.ProgramSegmentAsync(segment.Target, cancellationToken);
            SegmentMeasurement measurement = await erg.WaitForSegmentMeasurementAsync(cancellationToken);
            results.Add(CreateResult(segment, measurement, results.LastOrDefault()));
        }

        return new CompletedWorkout(CompletedWorkoutId.New(), plan, results);
    }

    private SegmentResult CreateResult(WorkoutSegment segment, SegmentMeasurement measurement, SegmentResult? previous)
    {
        DateTimeOffset startedAt = timeProvider.GetUtcNow() - measurement.ElapsedTime;
        if (previous is not null && startedAt < previous.FinishedAt)
        {
            startedAt = previous.FinishedAt;
        }

        return new SegmentResult(segment, startedAt, measurement);
    }
}
