namespace ErgApp.Application.Ergs;

/// <summary>
/// How the last stroke went, as the monitor measured it: how long the drive was and how hard it pulled, on average and
/// at its peak, how long the drive and the recovery took and the work it did. Newtons underneath; shown in kilos of
/// force, the way athletes here talk about it.
/// </summary>
public sealed record StrokeMetrics(double DriveLengthMeters, double AverageForceNewtons, double PeakForceNewtons)
{
    private const double NewtonsPerPound = 4.4482216152605;
    private const double NewtonsPerKilo = 9.80665;

    public double AverageForceKilos => AverageForceNewtons / NewtonsPerKilo;

    public double PeakForceKilos => PeakForceNewtons / NewtonsPerKilo;

    public TimeSpan DriveTime { get; init; }

    public TimeSpan RecoveryTime { get; init; }

    public double WorkJoules { get; init; }

    /// <summary>From what the PM5 sends; none when it measured nothing (before the first stroke, or on a bike).</summary>
    public static StrokeMetrics? FromPounds(double driveLengthMeters, double averageForcePounds, double peakForcePounds)
        => driveLengthMeters <= 0 && averageForcePounds <= 0 ? null : new StrokeMetrics(driveLengthMeters, averageForcePounds * NewtonsPerPound, peakForcePounds * NewtonsPerPound);

    public static double Kilos(double newtons) => newtons / NewtonsPerKilo;
}
