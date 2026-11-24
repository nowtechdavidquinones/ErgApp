using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed class WorkoutRunner(TimeProvider timeProvider)
{
    public async Task<CompletedWorkout> RunAsync(
        WorkoutPlan plan,
        IEnumerable<IErgConnection> connections,
        IProgress<WorkoutProgress>? progress,
        CancellationToken cancellationToken)
    {
        WorkoutErgs ergs = new(plan, connections);
        List<SegmentResult> results = new(plan.Segments.Count);

        try
        {
            await RunSegmentsAsync(plan, ergs, results, progress, cancellationToken);
        }
        catch (ErgConnectionLostException connectionLost)
        {
            throw new WorkoutInterruptedException(plan, [.. results], connectionLost);
        }

        return new CompletedWorkout(CompletedWorkoutId.New(), plan, results);
    }

    private async Task RunSegmentsAsync(
        WorkoutPlan plan,
        WorkoutErgs ergs,
        List<SegmentResult> results,
        IProgress<WorkoutProgress>? progress,
        CancellationToken cancellationToken)
    {
        UpcomingSegments upcomingSegments = new(plan);
        foreach (MachineType machine in plan.RequiredMachines)
        {
            await ProgramNextSegmentAsync(ergs.For(machine), upcomingSegments, cancellationToken);
        }

        progress?.Report(Progress(plan, results));

        foreach (WorkoutSegment segment in plan.Segments)
        {
            IErgConnection erg = ergs.For(segment.Machine ?? throw new NotSupportedException("Manual segments cannot be run yet."));
            SegmentMeasurement measurement = await erg.WaitForSegmentMeasurementAsync(cancellationToken);
            results.Add(CreateResult(segment, measurement, results.LastOrDefault()));
            await ProgramNextSegmentAsync(erg, upcomingSegments, cancellationToken);
            progress?.Report(Progress(plan, results));
        }
    }

    private static WorkoutProgress Progress(WorkoutPlan plan, List<SegmentResult> results)
    {
        WorkoutSegment? nextSegment = results.Count < plan.Segments.Count ? plan.Segments[results.Count] : null;
        return new WorkoutProgress(results.Count, plan.Segments.Count, results.LastOrDefault(), nextSegment);
    }

    private static async Task ProgramNextSegmentAsync(IErgConnection erg, UpcomingSegments upcomingSegments, CancellationToken cancellationToken)
    {
        if (upcomingSegments.TryTakeNext(erg.Machine, out WorkoutSegment? nextSegment))
        {
            await erg.ProgramSegmentAsync(nextSegment.Target, cancellationToken);
        }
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
