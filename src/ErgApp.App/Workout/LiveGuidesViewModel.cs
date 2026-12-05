using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Ergs;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

/// <summary>
/// What the live screen measures the athlete against in each machine segment: the target pace or power, the cadence,
/// the heart rate zone and the ghost of an earlier run. Straying from the pace, the power or the cadence for a few
/// seconds raises <see cref="OffTarget"/>, so the phone can buzz without the athlete looking.
/// </summary>
public sealed partial class LiveGuidesViewModel : ObservableObject
{
    private PaceGuide _paceGuide = PaceGuide.None;
    private PaceWatch? _paceWatch;
    private PowerWatch? _powerWatch;
    private RateWatch? _rateWatch;
    private GhostRun? _ghost;
    private int? _maximumHeartRate;
    private int _position;

    /// <summary>The athlete has been off the target pace, power or cadence for a few seconds: a buzz tells them without looking.</summary>
    public event EventHandler? OffTarget;

    /// <summary>The segment has a target pace or power worked out for the athlete: shown beside the figures, in colour.</summary>
    [ObservableProperty]
    public partial bool HasPaceTarget { get; private set; }

    [ObservableProperty]
    public partial string PaceTargetText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnPace), nameof(IsSlow), nameof(IsFast))]
    public partial PaceVerdict? PaceState { get; private set; }

    public bool IsOnPace => PaceState is null or PaceVerdict.OnPace;

    public bool IsSlow => PaceState == PaceVerdict.Slow;

    public bool IsFast => PaceState == PaceVerdict.Fast;

    /// <summary>The segment asks for the 2000 m pace with no 2000 m on that machine yet, or for a share of an FTP not given.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPaceHint))]
    public partial string PaceHint { get; private set; } = string.Empty;

    public bool HasPaceHint => PaceHint.Length > 0;

    /// <summary>The cadence is more than two strokes off the segment's target.</summary>
    [ObservableProperty]
    public partial bool IsRateOff { get; private set; }

    /// <summary>The zone of the heart rate now against the athlete's maximum («Z4 · 86 %»); empty without both.</summary>
    [ObservableProperty]
    public partial string HeartRateZoneText { get; private set; } = string.Empty;

    /// <summary>An earlier run of this workout raced live, in this segment.</summary>
    [ObservableProperty]
    public partial bool HasGhost { get; private set; }

    /// <summary>Metres ahead of the earlier run (+) or behind it (−).</summary>
    [ObservableProperty]
    public partial string GhostText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsAheadOfGhost { get; private set; }

    [ObservableProperty]
    public partial bool IsBehindGhost { get; private set; }

    /// <summary>The earlier run to race against in this workout, if the athlete chose one.</summary>
    public void UseGhost(GhostRun? ghost) => _ghost = ghost;

    /// <summary>The athlete's maximum heart rate, for the zones; none hides them.</summary>
    public void UseHeartRateMaximum(int? maximum) => _maximumHeartRate = maximum;

    /// <summary>The target paces of the workout about to start, worked out for this athlete.</summary>
    public void UsePaceGuide(PaceGuide guide)
    {
        ArgumentNullException.ThrowIfNull(guide);
        _paceGuide = guide;
    }

    /// <summary>The segment's target pace band, if it has one (the live pace chart draws it).</summary>
    public PaceBand? Band => _paceWatch?.Band;

    /// <summary>A sample of the machine the athlete is on, in the current segment.</summary>
    public void Show(ErgSample sample, Distance reference)
    {
        ArgumentNullException.ThrowIfNull(sample);
        WatchPace(sample, reference);
        WatchPower(sample);
        WatchRate(sample);
        ShowZone(sample.HeartRate);
        ShowGhost(sample);
    }

    /// <summary>A new segment, or none: its pace band, cadence and ghost, from scratch.</summary>
    public void Begin(PlannedSegment? planned)
    {
        WorkoutSegment? segment = planned?.Segment;
        _position = planned?.Position ?? 0;
        _rateWatch = segment?.Machine is not null && segment.TargetStrokeRate is int rate ? new RateWatch(rate) : null;
        IsRateOff = false;
        HeartRateZoneText = string.Empty;
        HasGhost = segment?.Machine is not null && planned is not null && _ghost?.MetersAt(_position, TimeSpan.Zero) is not null;
        GhostText = HasGhost ? AppResources.GhostWaiting : string.Empty;
        IsAheadOfGhost = IsBehindGhost = false;
        PaceBand? band = segment?.Machine is null ? null : _paceGuide.BandFor(segment);
        if (_paceWatch?.Band != band || band is null)
        {
            _paceWatch = band is null ? null : new PaceWatch(band);
        }

        PowerBand? power = segment?.Machine is null ? null : _paceGuide.PowerBandFor(segment);
        if (_powerWatch?.Band != power || power is null)
        {
            _powerWatch = power is null ? null : new PowerWatch(power);
        }

        HasPaceTarget = band is not null || power is not null;
        PaceState = null;
        PaceTargetText = band is not null ? PaceTargetLine(band, null) : power is not null ? PowerTargetLine(power, null) : string.Empty;
        PaceHint = segment is null ? string.Empty
            : _paceGuide.LacksBest2K(segment) ? AppResources.PaceNoBest2K
            : _paceGuide.LacksFtp(segment) ? AppResources.PowerNoFtp
            : string.Empty;
    }

    /// <summary>The watts right now against the target, once the athlete is moving.</summary>
    private void WatchPower(ErgSample sample)
    {
        if (_powerWatch is not PowerWatch watch)
        {
            return;
        }

        if (sample.Watts <= 0 || sample.Distance.Meters == 0)
        {
            PaceState = null;
            PaceTargetText = PowerTargetLine(watch.Band, null);
            return;
        }

        (PaceVerdict verdict, bool tell) = watch.Observe(sample.ElapsedTime, sample.Watts);
        PaceState = verdict;
        PaceTargetText = PowerTargetLine(watch.Band, sample.Watts);
        if (tell)
        {
            OffTarget?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The pace right now (or the average until the monitor gives one) against the target, once the athlete is moving.</summary>
    private void WatchPace(ErgSample sample, Distance reference)
    {
        if (_paceWatch is not PaceWatch watch)
        {
            return;
        }

        TimeSpan? pace = sample.CurrentSpeedMetersPerSecond is double speed
            ? TimeSpan.FromSeconds(reference.Meters / speed)
            : Domain.Measures.Pace.Calculate(sample.Distance, sample.ElapsedTime, reference)?.Time;
        if (pace is not TimeSpan now || sample.Distance.Meters == 0)
        {
            PaceState = null;
            PaceTargetText = PaceTargetLine(watch.Band, null);
            return;
        }

        (PaceVerdict verdict, bool tell) = watch.Observe(sample.ElapsedTime, now);
        PaceState = verdict;
        PaceTargetText = PaceTargetLine(watch.Band, now);
        if (tell)
        {
            OffTarget?.Invoke(this, EventArgs.Empty);
        }
    }

    private void WatchRate(ErgSample sample)
    {
        if (_rateWatch is not RateWatch watch)
        {
            IsRateOff = false;
            return;
        }

        (bool off, bool tell) = watch.Observe(sample.ElapsedTime, sample.StrokeRate);
        IsRateOff = off;
        if (tell)
        {
            OffTarget?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ShowZone(int? heartRate)
    {
        HeartRateZoneText = heartRate is int beats && _maximumHeartRate is int maximum
            ? Localized.Format(AppResources.HeartRateZoneLive, HeartRateZones.ZoneOf(beats, maximum), (int)Math.Round(100.0 * beats / maximum))
            : string.Empty;
    }

    private void ShowGhost(ErgSample sample)
    {
        if (_ghost?.MetersAt(_position, sample.ElapsedTime) is not double ghostMeters || sample.ElapsedTime <= TimeSpan.Zero)
        {
            GhostText = HasGhost ? AppResources.GhostWaiting : string.Empty;
            IsAheadOfGhost = IsBehindGhost = false;
            return;
        }

        int gap = (int)Math.Round(sample.Distance.Meters - ghostMeters);
        IsAheadOfGhost = gap >= 0;
        IsBehindGhost = gap < 0;
        string apart = _ghost.TimeAt(_position, sample.Distance.Meters) is TimeSpan ghostThere
            ? Localized.Format(AppResources.GhostGapWithTime, Math.Abs(gap), Math.Abs((ghostThere - sample.ElapsedTime).TotalSeconds).ToString("0.0", CultureInfo.CurrentCulture))
            : Localized.Format(AppResources.GhostGap, Math.Abs(gap));
        GhostText = Localized.Format(gap >= 0 ? AppResources.GhostAhead : AppResources.GhostBehind, apart);
    }

    private static string PowerTargetLine(PowerBand band, int? now)
    {
        string target = Localized.Format(AppResources.PowerTargetLive, band.Lowest, band.Highest);
        if (now is not int watts)
        {
            return target;
        }

        string gap = (watts - band.Target).ToString("+0;-0;0", CultureInfo.CurrentCulture);
        return band.Judge(watts) switch
        {
            PaceVerdict.Slow => Localized.Format(AppResources.PowerLowLive, target, gap),
            PaceVerdict.Fast => Localized.Format(AppResources.PowerHighLive, target, gap),
            _ => Localized.Format(AppResources.PowerOnLive, target),
        };
    }

    private static string PaceTargetLine(PaceBand band, TimeSpan? now)
    {
        string target = Localized.Format(AppResources.PaceTargetLive, WorkoutFormat.PaceText(band.Target), (int)band.Margin.TotalSeconds);
        if (now is not TimeSpan pace)
        {
            return target;
        }

        string gap = (pace - band.Target).TotalSeconds.ToString("+0.0;-0.0;0.0", CultureInfo.CurrentCulture);
        return band.Judge(pace) switch
        {
            PaceVerdict.Slow => Localized.Format(AppResources.PaceSlowLive, target, gap),
            PaceVerdict.Fast => Localized.Format(AppResources.PaceFastLive, target, gap),
            _ => Localized.Format(AppResources.PaceOnLive, target),
        };
    }
}
