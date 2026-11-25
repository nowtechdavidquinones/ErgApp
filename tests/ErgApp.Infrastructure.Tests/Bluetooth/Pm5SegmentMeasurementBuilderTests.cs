using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class Pm5SegmentMeasurementBuilderTests
{
    private static readonly Pm5EndOfWorkoutSummary s_summary = new(
        LogEntry: 1,
        ElapsedTime: TimeSpan.FromSeconds(101.4),
        DistanceMeters: 500.6,
        AverageStrokeRate: 29,
        EndingHeartRate: 165,
        AverageHeartRate: 152,
        MinimumHeartRate: 120,
        MaximumHeartRate: 168,
        AverageDragFactor: 120,
        RecoveryHeartRate: null,
        AveragePace: TimeSpan.FromSeconds(101.4));

    private static readonly Pm5AdditionalStatus2 s_additionalStatus2 = new(
        ElapsedTime: TimeSpan.FromSeconds(101),
        IntervalCount: 0,
        AveragePowerWatts: 342,
        TotalCalories: 31,
        SplitAveragePace: TimeSpan.FromSeconds(101),
        SplitAveragePowerWatts: 342,
        LastSplitTime: TimeSpan.Zero,
        LastSplitDistanceMeters: 0);

    [Fact]
    public void Complete_CombinesTheSummaryWithTheLatestCaloriesAndPower()
    {
        Pm5SegmentMeasurementBuilder builder = new();
        builder.Apply(s_additionalStatus2);

        SegmentMeasurement measurement = builder.Complete(s_summary);

        Assert.Equal(Distance.FromMeters(500), measurement.Distance);
        Assert.Equal(TimeSpan.FromSeconds(101.4), measurement.ElapsedTime);
        Assert.Equal(31, measurement.Calories);
        Assert.Equal(29, measurement.AverageStrokeRate);
        Assert.Equal(342, measurement.AverageWatts);
        Assert.Equal(152, measurement.AverageHeartRate);
    }

    [Fact]
    public void Complete_WithoutAdditionalStatus2_HasNoCaloriesNorPower()
    {
        SegmentMeasurement measurement = new Pm5SegmentMeasurementBuilder().Complete(s_summary);

        Assert.Equal(0, measurement.Calories);
        Assert.Equal(0, measurement.AverageWatts);
    }

    [Fact]
    public void Complete_DoesNotCarryCaloriesIntoTheNextSegment()
    {
        Pm5SegmentMeasurementBuilder builder = new();
        builder.Apply(s_additionalStatus2);
        builder.Complete(s_summary);

        SegmentMeasurement next = builder.Complete(s_summary);

        Assert.Equal(0, next.Calories);
    }

    [Fact]
    public void Complete_WithoutElapsedTime_Throws()
    {
        Assert.Throws<Pm5ProtocolException>(() => new Pm5SegmentMeasurementBuilder().Complete(s_summary with { ElapsedTime = TimeSpan.Zero }));
    }
}
