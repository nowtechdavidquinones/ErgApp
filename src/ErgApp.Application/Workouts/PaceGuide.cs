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
/// Follows the pace live against a segment's band: where it stands at each sample, and when to tell the athlete they
/// have been off pace for a while (once per stretch off pace, and not during the first seconds of the segment, while
/// they get going).
/// </summary>
public sealed class PaceWatch(PaceBand band)
{
    public static readonly TimeSpan SettlingTime = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan OffPaceFor = TimeSpan.FromSeconds(5);

    private TimeSpan? _offSince;
    private bool _told;

    public PaceBand Band { get; } = band;

    /// <summary>Where the pace stands now, and whether this is the moment to tell the athlete.</summary>
    public (PaceVerdict Verdict, bool Tell) Observe(TimeSpan segmentTime, TimeSpan pace)
    {
        PaceVerdict verdict = Band.Judge(pace);
        if (verdict == PaceVerdict.OnPace || segmentTime < SettlingTime)
        {
            _offSince = null;
            _told = false;
            return (verdict, false);
        }

        _offSince ??= segmentTime;
        if (!_told && segmentTime - _offSince.Value >= OffPaceFor)
        {
            _told = true;
            return (verdict, true);
        }

        return (verdict, false);
    }
}
