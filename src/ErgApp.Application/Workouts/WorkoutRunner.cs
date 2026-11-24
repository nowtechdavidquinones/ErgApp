using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed class WorkoutRunner(TimeProvider timeProvider)
{
    public async Task<CompletedWorkout> RunAsync(WorkoutPlan plan, IEnumerable<IErgConnection> connections, CancellationToken cancellationToken)
    {
        WorkoutErgs ergs = new(plan, connections);
        Dictionary<MachineType, Queue<WorkoutSegment>> upcomingSegmentsByMachine = plan.Segments
            .GroupBy(segment => segment.Machine)
            .ToDictionary(group => group.Key, group => new Queue<WorkoutSegment>(group));
        List<SegmentResult> results = new(plan.Segments.Count);

        foreach (MachineType machine in plan.RequiredMachines)
        {
            await ProgramNextSegmentAsync(ergs.For(machine), upcomingSegmentsByMachine[machine], cancellationToken);
        }

        foreach (WorkoutSegment segment in plan.Segments)
        {
            IErgConnection erg = ergs.For(segment.Machine);
            SegmentMeasurement measurement = await erg.WaitForSegmentMeasurementAsync(cancellationToken);
            results.Add(CreateResult(segment, measurement, results.LastOrDefault()));
            await ProgramNextSegmentAsync(erg, upcomingSegmentsByMachine[segment.Machine], cancellationToken);
        }

        return new CompletedWorkout(CompletedWorkoutId.New(), plan, results);
    }

    private static async Task ProgramNextSegmentAsync(IErgConnection erg, Queue<WorkoutSegment> upcomingSegments, CancellationToken cancellationToken)
    {
        if (upcomingSegments.TryDequeue(out WorkoutSegment? nextSegment))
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
