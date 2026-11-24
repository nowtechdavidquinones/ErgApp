using ErgApp.Domain.Measures;

namespace ErgApp.Application.Ergs;

public sealed record ErgSample
{
    public ErgSample(TimeSpan elapsedTime, Distance distance, int strokeRate, int watts, int? heartRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsedTime, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(strokeRate);
        ArgumentOutOfRangeException.ThrowIfNegative(watts);
        if (heartRate is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(heartRate.Value, nameof(heartRate));
        }

        ElapsedTime = elapsedTime;
        Distance = distance;
        StrokeRate = strokeRate;
        Watts = watts;
        HeartRate = heartRate;
    }

    public TimeSpan ElapsedTime { get; }

    public Distance Distance { get; }

    public int StrokeRate { get; }

    public int Watts { get; }

    public int? HeartRate { get; }
}
