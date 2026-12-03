namespace ErgApp.Domain.Results;

/// <summary>
/// How the strokes of a segment went on average, as the monitor measured them: how long the drive was, how hard it
/// pulled (on average, at its usual peak and at its hardest), how long the drive and the recovery took, the work of a
/// stroke and the shape of the pull (the force curve, from 0 to 1 of its peak). Newtons and joules underneath.
/// </summary>
public sealed record StrokeTechnique
{
    /// <summary>The points of the averaged force curve.</summary>
    public const int CurvePoints = 32;

    public StrokeTechnique(
        int strokes,
        double driveLengthMeters,
        double averageForceNewtons,
        double peakForceNewtons,
        double maximumForceNewtons,
        TimeSpan driveTime,
        TimeSpan recoveryTime,
        double workJoules,
        IReadOnlyList<double>? forceCurve = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(strokes);
        ArgumentOutOfRangeException.ThrowIfNegative(driveLengthMeters);
        ArgumentOutOfRangeException.ThrowIfNegative(averageForceNewtons);
        ArgumentOutOfRangeException.ThrowIfNegative(peakForceNewtons);
        ArgumentOutOfRangeException.ThrowIfNegative(workJoules);
        ArgumentOutOfRangeException.ThrowIfLessThan(driveTime, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(recoveryTime, TimeSpan.Zero);
        if (forceCurve is not null && (forceCurve.Count != CurvePoints || forceCurve.Any(point => double.IsNaN(point) || point is < 0 or > 1)))
        {
            throw new ArgumentException($"A force curve has {CurvePoints} points from 0 to 1.", nameof(forceCurve));
        }

        Strokes = strokes;
        DriveLengthMeters = driveLengthMeters;
        AverageForceNewtons = averageForceNewtons;
        PeakForceNewtons = peakForceNewtons;
        MaximumForceNewtons = Math.Max(maximumForceNewtons, peakForceNewtons);
        DriveTime = driveTime;
        RecoveryTime = recoveryTime;
        WorkJoules = workJoules;
        ForceCurve = forceCurve ?? [];
    }

    /// <summary>The strokes these averages come from.</summary>
    public int Strokes { get; }

    public double DriveLengthMeters { get; }

    public double AverageForceNewtons { get; }

    /// <summary>The usual peak of a stroke (the average of the peaks).</summary>
    public double PeakForceNewtons { get; }

    /// <summary>The hardest pull of the segment.</summary>
    public double MaximumForceNewtons { get; }

    public TimeSpan DriveTime { get; }

    public TimeSpan RecoveryTime { get; }

    public double WorkJoules { get; }

    /// <summary>The shape of the average pull, from 0 to 1 of its peak; empty when the monitor sent no curves.</summary>
    public IReadOnlyList<double> ForceCurve { get; }

    /// <summary>The recovery for each second of drive (a 1:2 rhythm is 2); none without a drive time.</summary>
    public double? RecoveryRatio => DriveTime > TimeSpan.Zero && RecoveryTime > TimeSpan.Zero ? RecoveryTime / DriveTime : null;
}
