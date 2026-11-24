using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;

namespace ErgApp.Infrastructure.Bluetooth;

internal sealed class Pm5SegmentMeasurementBuilder
{
    private Pm5AdditionalStatus2? _latestAdditionalStatus2;

    public void Apply(Pm5AdditionalStatus2 additionalStatus2)
    {
        _latestAdditionalStatus2 = additionalStatus2;
    }

    public SegmentMeasurement Complete(Pm5EndOfWorkoutSummary summary)
    {
        if (summary.ElapsedTime <= TimeSpan.Zero)
        {
            throw new Pm5ProtocolException("The end of workout summary reports no elapsed time.");
        }

        SegmentMeasurement measurement = new(
            Distance.FromMeters((int)Math.Floor(summary.DistanceMeters)),
            summary.ElapsedTime,
            _latestAdditionalStatus2?.TotalCalories ?? 0,
            summary.AverageStrokeRate,
            _latestAdditionalStatus2?.AveragePowerWatts ?? 0,
            summary.AverageHeartRate);

        _latestAdditionalStatus2 = null;
        return measurement;
    }
}
