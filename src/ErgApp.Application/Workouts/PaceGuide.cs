using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

/// <summary>
/// The target paces of a workout worked out for the athlete who does it: a written pace as it is, one taken from the
/// 2000 m from their best 2000 m on that machine (from the phone's history, which may bring the cloud's too).
/// </summary>
public sealed class PaceGuide
{
    public static readonly PaceGuide None = new(new Dictionary<MachineType, TimeSpan>());

    private readonly IReadOnlyDictionary<MachineType, TimeSpan> _best2KPaces;

    private PaceGuide(IReadOnlyDictionary<MachineType, TimeSpan> best2KPaces) => _best2KPaces = best2KPaces;

    /// <summary>The guide for someone with these personal bests.</summary>
    public static PaceGuide From(IEnumerable<PersonalBest> bests)
    {
        ArgumentNullException.ThrowIfNull(bests);
        return new PaceGuide(bests
            .Where(best => best.Event.IsDistance && best.Event.Meters == 2000)
            .GroupBy(best => best.Machine)
            .ToDictionary(group => group.Key, group => group.Min(best => best.Time) * (group.Key.PaceReferenceDistance().Meters / 2000.0)));
    }

    /// <summary>The athlete's best 2000 m on that machine, as a pace per the machine's pace distance.</summary>
    public TimeSpan? Best2KPace(MachineType machine) => _best2KPaces.TryGetValue(machine, out TimeSpan pace) ? pace : null;

    /// <summary>The pace to hold in that segment; none without a target, or when it depends on a 2000 m never done.</summary>
    public PaceBand? BandFor(WorkoutSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        return segment is { PaceTarget: PaceTarget target, Machine: MachineType machine } ? target.BandFor(Best2KPace(machine)) : null;
    }

    /// <summary>A segment asks for the 2000 m pace and there is no 2000 m on that machine yet.</summary>
    public bool LacksBest2K(WorkoutSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        return segment is { PaceTarget.Kind: PaceTargetKind.FromBest2K, Machine: MachineType machine } && Best2KPace(machine) is null;
    }
}

/// <summary>Works out a workout's target paces from the athlete's history before it starts.</summary>
public sealed class PaceGuides(ICompletedWorkoutRepository repository)
{
    public async Task<PaceGuide> ForAsync(WorkoutPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.OneRound.Any(planned => planned.Segment.PaceTarget is { Kind: PaceTargetKind.FromBest2K }))
        {
            return PaceGuide.None;
        }

        return PaceGuide.From(PersonalBests.Of(await repository.ListAsync(cancellationToken)));
    }
}

/// <summary>
/// When to tell the athlete they have been off a target for a while: once per stretch off it, and not during the first
/// seconds of the segment, while they get going.
/// </summary>
public sealed class OffTargetTimer
{
    public static readonly TimeSpan SettlingTime = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan OffFor = TimeSpan.FromSeconds(5);

    private TimeSpan? _offSince;
    private bool _told;

    /// <summary>Whether this is the moment to tell them.</summary>
    public bool Observe(TimeSpan segmentTime, bool offTarget)
    {
        if (!offTarget || segmentTime < SettlingTime)
        {
            _offSince = null;
            _told = false;
            return false;
        }

        _offSince ??= segmentTime;
        if (!_told && segmentTime - _offSince.Value >= OffFor)
        {
            _told = true;
            return true;
        }

        return false;
    }
}

/// <summary>Follows the pace live against a segment's band: where it stands at each sample, and when to tell the athlete.</summary>
public sealed class PaceWatch(PaceBand band)
{
    private readonly OffTargetTimer _timer = new();

    public PaceBand Band { get; } = band;

    /// <summary>Where the pace stands now, and whether this is the moment to tell the athlete.</summary>
    public (PaceVerdict Verdict, bool Tell) Observe(TimeSpan segmentTime, TimeSpan pace)
    {
        PaceVerdict verdict = Band.Judge(pace);
        return (verdict, _timer.Observe(segmentTime, verdict != PaceVerdict.OnPace));
    }
}

/// <summary>Follows the cadence live against the segment's target, two strokes either side.</summary>
public sealed class RateWatch(int target)
{
    public const int Margin = 2;

    private readonly OffTargetTimer _timer = new();

    public int Target { get; } = target;

    /// <summary>Whether the cadence is off the target now, and whether this is the moment to tell the athlete.</summary>
    public (bool Off, bool Tell) Observe(TimeSpan segmentTime, int strokeRate)
    {
        bool off = strokeRate > 0 && Math.Abs(strokeRate - Target) > Margin;
        return (off, _timer.Observe(segmentTime, off));
    }
}
