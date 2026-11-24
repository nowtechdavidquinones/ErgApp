using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Results;

public sealed record SegmentResult
{
    public SegmentResult(WorkoutSegment segment, DateTimeOffset startedAt, SegmentMeasurement measurement, bool isPartial = false)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(measurement);
        Segment = segment;
        StartedAt = startedAt;
        Measurement = measurement;
        IsPartial = isPartial;
    }

    public WorkoutSegment Segment { get; }

    public DateTimeOffset StartedAt { get; }

    public SegmentMeasurement Measurement { get; }

    public bool IsPartial { get; }

    public MachineType? Machine => Segment.Machine;

    public DateTimeOffset FinishedAt => StartedAt + Measurement.ElapsedTime;

    public Pace? AveragePace => Machine is MachineType machine
        ? Pace.Calculate(Measurement.Distance, Measurement.ElapsedTime, machine.PaceReferenceDistance())
        : null;
}
