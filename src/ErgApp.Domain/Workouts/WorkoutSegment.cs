using ErgApp.Domain.Machines;

namespace ErgApp.Domain.Workouts;

public sealed record WorkoutSegment
{
    /// <summary>The longest rest after a segment, as in ErgZone's editor; the PM5 counts rests in whole seconds.</summary>
    public static readonly TimeSpan MaximumRest = TimeSpan.FromMinutes(10);

    public WorkoutSegment(SegmentActivity activity, SegmentTarget target, TimeSpan restAfter = default)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(target);
        if (activity is ManualActivity && target is CaloriesTarget)
        {
            throw new ArgumentException("Only a machine can measure calories, so a manual activity cannot have a calories target.", nameof(target));
        }

        if (activity is ErgActivity && target is RepsTarget)
        {
            throw new ArgumentException("A machine does not count repetitions: repetitions are for a station off the machines.", nameof(target));
        }

        if (restAfter < TimeSpan.Zero || restAfter > MaximumRest || restAfter.Ticks % TimeSpan.TicksPerSecond != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(restAfter), restAfter, "A rest goes from 0 to 10:00 in whole seconds.");
        }

        if (restAfter > TimeSpan.Zero && activity is ManualActivity)
        {
            throw new ArgumentException("A station off the machines has no rest after it: the next one starts when it ends.", nameof(restAfter));
        }

        Activity = activity;
        Target = target;
        RestAfter = restAfter;
    }

    public WorkoutSegment(MachineType machine, SegmentTarget target, TimeSpan restAfter = default)
        : this(new ErgActivity(machine), target, restAfter)
    {
    }

    public SegmentActivity Activity { get; }

    public SegmentTarget Target { get; }

    /// <summary>The rest after the segment: the monitor counts it when the next segment is on the same machine, the phone otherwise.</summary>
    public TimeSpan RestAfter { get; }

    public bool HasRest => RestAfter > TimeSpan.Zero;

    /// <summary>Optional cadence to hold: strokes, pulls or revolutions per minute, shown next to the real one.</summary>
    public int? TargetStrokeRate
    {
        get;
        init
        {
            if (value is int rate && (Machine is not MachineType machine || rate < MinimumTargetStrokeRate || rate > ErgTargetLimits.MaximumStrokeRateOn(machine) || rate > StrokeRateCap))
            {
                throw new ArgumentOutOfRangeException(nameof(TargetStrokeRate), value, "A target cadence is for a machine segment, from 10 up to what that machine allows and never above its cap.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Optional cap on the average cadence of the segment: above it, a result of a WOD or contest stays out of the
    /// ranking (the work still counts for the athlete). Never below the cadence to hold.
    /// </summary>
    public int? StrokeRateCap
    {
        get;
        init
        {
            if (value is int cap && (Machine is not MachineType machine || cap < MinimumTargetStrokeRate || cap > ErgTargetLimits.MaximumStrokeRateOn(machine) || cap < TargetStrokeRate))
            {
                throw new ArgumentOutOfRangeException(nameof(StrokeRateCap), value, "A cadence cap is for a machine segment, from 10 up to what that machine allows and never below the cadence to hold.");
            }

            field = value;
        }
    }

    /// <summary>The average cadence of a segment done went above this segment's cap.</summary>
    public bool IsBrokenBy(int averageStrokeRate) => StrokeRateCap is int cap && averageStrokeRate > cap;

    /// <summary>Optional pace to hold on a machine segment, shown live and in the summary; a guide, never a rule.</summary>
    public PaceTarget? PaceTarget
    {
        get;
        init
        {
            if (value is not null && Machine is null)
            {
                throw new ArgumentException("A target pace is for a machine segment.", nameof(PaceTarget));
            }

            if (value is not null && PowerTarget is not null)
            {
                throw new ArgumentException("A segment aims at a pace or at a power, not both.", nameof(PaceTarget));
            }

            field = value;
        }
    }

    /// <summary>Optional power to hold on a machine segment, instead of a pace; a guide, never a rule.</summary>
    public PowerTarget? PowerTarget
    {
        get;
        init
        {
            if (value is not null && Machine is null)
            {
                throw new ArgumentException("A target power is for a machine segment.", nameof(PowerTarget));
            }

            if (value is not null && PaceTarget is not null)
            {
                throw new ArgumentException("A segment aims at a pace or at a power, not both.", nameof(PowerTarget));
            }

            field = value;
        }
    }

    /// <summary>Optional split for a workout made of this single segment: the PM5 shows and logs it split by split.</summary>
    public SegmentTarget? Split
    {
        get;
        init
        {
            if (value is not null && (Machine is null || !ErgTargetLimits.AllowsSplit(Target, value)))
            {
                throw new ArgumentOutOfRangeException(nameof(Split), value, "A split is for a machine segment: the same kind as its target, at least 0:20 or 100 m and at most 50 of them.");
            }

            field = value;
        }
    }

    public const double MaximumLoadKilograms = 500;

    /// <summary>The load for a station off the machines (a 40 kg snatch, a 9 kg wall ball), in kilograms, to the half kilo.</summary>
    public double? LoadKilograms
    {
        get;
        init
        {
            if (value is double load && (Activity is not ManualActivity || load <= 0 || load > MaximumLoadKilograms))
            {
                throw new ArgumentOutOfRangeException(nameof(LoadKilograms), value, "A load is for a station off the machines, above 0 and up to 500 kg.");
            }

            field = value is double kilos ? Math.Round(kilos * 2, MidpointRounding.AwayFromZero) / 2 : null;
        }
    }

    public const int MinimumTargetStrokeRate = 10;

    public const int MaximumNotesLength = 200;

    /// <summary>The coach's note, shown when the segment starts; at most 200 characters, as in ErgZone.</summary>
    public string? Notes
    {
        get;
        init
        {
            string? notes = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (notes?.Length > MaximumNotesLength)
            {
                throw new ArgumentOutOfRangeException(nameof(Notes), notes.Length, "A note has at most 200 characters.");
            }

            field = notes;
        }
    }

    public MachineType? Machine => (Activity as ErgActivity)?.Machine;

    public bool IsManual => Activity is ManualActivity;
}
