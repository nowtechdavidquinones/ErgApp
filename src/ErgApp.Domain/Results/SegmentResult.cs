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

    /// <summary>What the monitor said about once a second during the segment, when the phone recorded it.</summary>
    public StrokeTrace? Trace { get; init; }

    /// <summary>The pace the athlete aimed at in this segment, as it was worked out when they did it.</summary>
    public PaceBand? PaceBand { get; init; }

    /// <summary>
    /// How much of the segment's time went at the target pace, from the trace (0 to 1); none without a target or a
    /// trace. Each second between two points of the trace counts at the pace of that stretch.
    /// </summary>
    public double? ShareOnPace
    {
        get
        {
            if (PaceBand is not PaceBand band || Machine is not MachineType machine || Trace is not StrokeTrace trace || trace.Points.Count < 2)
            {
                return null;
            }

            double reference = machine.PaceReferenceDistance().Meters;
            TimeSpan total = TimeSpan.Zero, onPace = TimeSpan.Zero;
            for (int index = 1; index < trace.Points.Count; index++)
            {
                TracePoint before = trace.Points[index - 1], after = trace.Points[index];
                TimeSpan stretch = after.At - before.At;
                if (stretch <= TimeSpan.Zero)
                {
                    continue;
                }

                total += stretch;
                int meters = after.Meters - before.Meters;
                if (meters > 0 && band.Judge(stretch * (reference / meters)) == PaceVerdict.OnPace)
                {
                    onPace += stretch;
                }
            }

            return total > TimeSpan.Zero ? onPace / total : null;
        }
    }

    /// <summary>The power the athlete aimed at in this segment, as it was worked out when they did it.</summary>
    public PowerBand? PowerBand { get; init; }

    /// <summary>
    /// How much of the segment's time went at the target power, from the trace (0 to 1); none without a target or a
    /// trace. Each second between two points of the trace counts at the watts of the later point.
    /// </summary>
    public double? ShareOnPower
    {
        get
        {
            if (PowerBand is not PowerBand band || Machine is null || Trace is not StrokeTrace trace || trace.Points.Count < 2)
            {
                return null;
            }

            TimeSpan total = TimeSpan.Zero, onTarget = TimeSpan.Zero;
            for (int index = 1; index < trace.Points.Count; index++)
            {
                TracePoint before = trace.Points[index - 1], after = trace.Points[index];
                TimeSpan stretch = after.At - before.At;
                if (stretch <= TimeSpan.Zero)
                {
                    continue;
                }

                total += stretch;
                if (after.Watts > 0 && band.Judge(after.Watts) == PaceVerdict.OnPace)
                {
                    onTarget += stretch;
                }
            }

            return total > TimeSpan.Zero ? onTarget / total : null;
        }
    }

    public MachineType? Machine => Segment.Machine;

    public DateTimeOffset FinishedAt => StartedAt + Measurement.ElapsedTime;

    public Pace? AveragePace => Machine is MachineType machine
        ? Pace.Calculate(Measurement.Distance, Measurement.ElapsedTime, machine.PaceReferenceDistance())
        : null;
}
