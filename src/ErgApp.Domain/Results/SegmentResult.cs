using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.Domain.Results;

public sealed record SegmentResult
{
    public SegmentResult(WorkoutSegment segment, DateTimeOffset startedAt, SegmentMeasurement measurement)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(measurement);
        Segment = segment;
        StartedAt = startedAt;
        Measurement = measurement;
    }

    public WorkoutSegment Segment { get; }

    public DateTimeOffset StartedAt { get; }

    public SegmentMeasurement Measurement { get; }

    public MachineType? Machine => Segment.Machine;

    public DateTimeOffset FinishedAt => StartedAt + Measurement.ElapsedTime;

    public Pace? AveragePace => Machine is MachineType machine
        ? Pace.Calculate(Measurement.Distance, Measurement.ElapsedTime, machine.PaceReferenceDistance())
        : null;
}
