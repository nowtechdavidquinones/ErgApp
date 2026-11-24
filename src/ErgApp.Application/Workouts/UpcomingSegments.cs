using System.Diagnostics.CodeAnalysis;

using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

internal sealed class UpcomingSegments
{
    private readonly Dictionary<MachineType, Queue<WorkoutSegment>> _segmentsByMachine;

    public UpcomingSegments(WorkoutPlan plan)
    {
        _segmentsByMachine = plan.Segments
            .Where(segment => segment.Machine is not null)
            .GroupBy(segment => segment.Machine!.Value)
            .ToDictionary(group => group.Key, group => new Queue<WorkoutSegment>(group));
    }

    public bool TryTakeNext(MachineType machine, [NotNullWhen(true)] out WorkoutSegment? segment)
    {
        segment = null;
        return _segmentsByMachine.TryGetValue(machine, out Queue<WorkoutSegment>? segments)
            && segments.TryDequeue(out segment);
    }
}
