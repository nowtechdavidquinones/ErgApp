using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

public sealed class Pm5IntervalTrackerTests
{
    private static readonly Pm5Latest s_nothing = new(null, null, null);

    private readonly Pm5IntervalTracker _tracker = new();

    [Fact]
    public void BothSplitMessagesOfAnInterval_CloseItWithTheIntervalFigures()
    {
        _tracker.Follow(Intervals(500, 500));

        Assert.Empty(_tracker.OnSplit(Split(tenths: 1075, meters: 500, number: 1), s_nothing));
        SegmentMeasurement measurement = Assert.Single(_tracker.OnAdditionalSplit(AdditionalSplit(number: 1, heartRate: 0), s_nothing));

        Assert.Equal(Distance.FromMeters(500), measurement.Distance);
        Assert.Equal(TimeSpan.FromSeconds(107.5), measurement.ElapsedTime);
        Assert.Equal(32, measurement.Calories);
        Assert.Equal(28, measurement.AverageStrokeRate);
        Assert.Equal(280, measurement.AverageWatts);
        Assert.Null(measurement.AverageHeartRate);
        Assert.Equal(1, _tracker.Remaining);
    }

    [Fact]
    public void TheMessagesCanComeInEitherOrder()
    {
        _tracker.Follow(Intervals(500, 500));

        Assert.Empty(_tracker.OnAdditionalSplit(AdditionalSplit(number: 1), s_nothing));

        Assert.Single(_tracker.OnSplit(Split(tenths: 1075, meters: 500, number: 1), s_nothing));
    }

    [Fact]
    public void ARepeatedMessage_DoesNotCloseTheIntervalTwice()
    {
        _tracker.Follow(Intervals(500, 500));
        _tracker.OnSplit(Split(tenths: 1075, meters: 500, number: 1), s_nothing);
        _tracker.OnAdditionalSplit(AdditionalSplit(number: 1), s_nothing);

        Assert.Empty(_tracker.OnSplit(Split(tenths: 1075, meters: 500, number: 1), s_nothing));
        Assert.Empty(_tracker.OnAdditionalSplit(AdditionalSplit(number: 1), s_nothing));
        Assert.Equal(1, _tracker.Remaining);
    }

    [Fact]
    public void TheLastInterval_ClosingStopsFollowing()
    {
        _tracker.Follow(Intervals(500));
        _tracker.OnSplit(Split(tenths: 1075, meters: 500, number: 1), s_nothing);
        _tracker.OnAdditionalSplit(AdditionalSplit(number: 1), s_nothing);

        Assert.False(_tracker.IsFollowing);
    }

    [Fact]
    public void WhenTheEndOfWorkoutComesFirst_TheLastIntervalIsTheTotalsMinusTheEarlierOnes()
    {
        _tracker.Follow(Intervals(500, 1000));
        _tracker.OnSplit(Split(tenths: 1000, meters: 500, number: 1), s_nothing);
        _tracker.OnAdditionalSplit(AdditionalSplit(number: 1), s_nothing);
        Pm5EndOfWorkoutSummary summary = Pm5EndOfWorkoutSummary.Parse(Pm5Payloads.EndOfWorkoutSummary(elapsedHundredths: 32000, distanceTenths: 15000, averageStrokeRate: 27));

        SegmentMeasurement last = Assert.Single(_tracker.OnWorkoutEnd(summary, s_nothing));

        Assert.Equal(Distance.FromMeters(1000), last.Distance);
        Assert.Equal(TimeSpan.FromSeconds(220), last.ElapsedTime);
        Assert.False(_tracker.IsFollowing);
    }

    [Fact]
    public void AJumpInTheIntervalNumber_WorksOutTheMissedIntervalsFromTheirTargets()
    {
        _tracker.Follow(Intervals(500, 500, 500));
        _tracker.OnSplit(Split(tenths: 1000, meters: 500, number: 1), s_nothing);
        _tracker.OnAdditionalSplit(AdditionalSplit(number: 1), s_nothing);

        IReadOnlyList<SegmentMeasurement> closed = _tracker.OnSplit(Split(tenths: 1000, meters: 500, number: 3), s_nothing);
        closed = [.. closed, .. _tracker.OnAdditionalSplit(AdditionalSplit(number: 3), s_nothing)];

        Assert.Equal(2, closed.Count);
        Assert.Equal(Distance.FromMeters(500), closed[0].Distance);
        Assert.False(_tracker.IsFollowing);
    }

    [Fact]
    public void LiveFigures_AreForTheCurrentIntervalWhenThePm5KeepsAdding()
    {
        _tracker.Follow(Intervals(500, 500));
        _tracker.InCurrentInterval(Sample(seconds: 100, meters: 500, calories: 30));
        _tracker.OnSplit(Split(tenths: 1000, meters: 500, number: 1), s_nothing);
        _tracker.OnAdditionalSplit(AdditionalSplit(number: 1, calories: 30), s_nothing);

        ErgSample live = _tracker.InCurrentInterval(Sample(seconds: 110, meters: 540, calories: 33))!;

        Assert.Equal(TimeSpan.FromSeconds(10), live.ElapsedTime);
        Assert.Equal(Distance.FromMeters(40), live.Distance);
        Assert.Equal(3, live.Calories);
    }

    [Fact]
    public void LiveFigures_DuringARestThePm5Counts_AreNotShownAndTheNextIntervalStartsFromZero()
    {
        _tracker.Follow([new ErgInterval(new TimeTarget(TimeSpan.FromSeconds(30)), TimeSpan.FromSeconds(30)), new ErgInterval(new TimeTarget(TimeSpan.FromSeconds(30)))]);
        _tracker.InCurrentInterval(Sample(seconds: 30, meters: 150, calories: 8));
        _tracker.OnSplit(Split(tenths: 300, meters: 150, number: 1), s_nothing);
        _tracker.OnAdditionalSplit(AdditionalSplit(number: 1, calories: 8), s_nothing);

        _tracker.OnGeneralStatus(Status(seconds: 45, tenthsOfMeter: 1500, Pm5WorkoutState.IntervalRest), null);
        Assert.Null(_tracker.InCurrentInterval(Sample(seconds: 45, meters: 150, calories: 8)));
        _tracker.OnGeneralStatus(Status(seconds: 60, tenthsOfMeter: 1500, Pm5WorkoutState.IntervalWorkTime), null);

        ErgSample live = _tracker.InCurrentInterval(Sample(seconds: 66, meters: 180, calories: 9))!;
        Assert.Equal(TimeSpan.FromSeconds(6), live.ElapsedTime);
        Assert.Equal(Distance.FromMeters(30), live.Distance);
    }

    [Fact]
    public void LiveFigures_WhenNotFollowingIntervals_AreLeftAsThePm5SendsThem()
    {
        ErgSample sample = Sample(seconds: 110, meters: 540, calories: 33);

        Assert.Same(sample, _tracker.InCurrentInterval(sample));
    }

    private static List<ErgInterval> Intervals(params int[] meters) => [.. meters.Select(value => new ErgInterval(new DistanceTarget(Distance.FromMeters(value))))];

    private static Pm5SplitIntervalData Split(int tenths, int meters, byte number) => Pm5SplitIntervalData.Parse(Pm5Payloads.SplitIntervalData(tenths, meters, number));

    private static Pm5AdditionalSplitIntervalData AdditionalSplit(byte number, byte heartRate = 150, ushort calories = 32)
    {
        return Pm5AdditionalSplitIntervalData.Parse(Pm5Payloads.AdditionalSplitIntervalData(averageStrokeRate: 28, workHeartRate: heartRate, calories: calories, powerWatts: 280, intervalNumber: number));
    }

    private static Pm5GeneralStatus Status(int seconds, int tenthsOfMeter, Pm5WorkoutState state)
    {
        return Pm5GeneralStatus.Parse(Pm5Payloads.GeneralStatus(elapsedHundredths: seconds * 100, distanceTenths: tenthsOfMeter, workoutState: (byte)state, workoutType: (byte)Pm5WorkoutType.VariableInterval));
    }

    private static ErgSample Sample(double seconds, int meters, int calories)
    {
        return new ErgSample(TimeSpan.FromSeconds(seconds), Distance.FromMeters(meters), 28, 250, null, 4.5, calories);
    }
}
