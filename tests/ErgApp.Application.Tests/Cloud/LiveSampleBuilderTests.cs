using ErgApp.Application.Cloud;
using ErgApp.Application.Ergs;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.Cloud;

public sealed class LiveSampleBuilderTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);
    private static readonly WorkoutSegment s_row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
    private static readonly WorkoutSegment s_burpees = new(new ManualActivity("Burpees", "burpee"), new RepsTarget(10));
    private static readonly WorkoutSegment s_bike = new(MachineType.BikeErg, new DistanceTarget(Distance.FromMeters(1000)));
    private static readonly WorkoutSegment s_plank = new(new ManualActivity("Plancha", "plank"), new TimeTarget(TimeSpan.FromSeconds(60)));

    [Fact]
    public void BeforeTheFirstStroke_ItSaysSo_AtTheStartOfThePlan()
    {
        LiveSampleBuilder builder = new(Plan(s_row, s_burpees, s_bike), _ => "Station");

        CloudLiveSample sample = builder.Build(s_start);

        Assert.False(sample.Started);
        Assert.Equal(("row", 0, 3, 0, 0.0), (sample.Machine, sample.SegmentIndex, sample.SegmentCount, sample.Meters, sample.Progress));
        Assert.Empty(new[] { sample.PaceMs, sample.Watts }.OfType<int>());
    }

    [Fact]
    public void OnAMachine_TheWorkDone_ThePaceAndTheShareOfThePlan_ComeFromTheMonitor()
    {
        LiveSampleBuilder builder = new(Plan(s_row, s_burpees, s_bike), _ => "Station", heartRateMaximum: 190);
        builder.Started(s_start);

        builder.Show(new ErgLiveSample(MachineType.RowErg, "PM5", new ErgSample(TimeSpan.FromSeconds(50), Distance.FromMeters(250), 30, 240, 160, 4.5, 12)));
        CloudLiveSample sample = builder.Build(s_start.AddSeconds(52), overRateCap: true);

        Assert.True(sample.Started);
        Assert.Equal((52_000, 250, 12, 111_111), (sample.ElapsedMs, sample.Meters, sample.Calories, sample.PaceMs));
        Assert.Equal((240, 30, 160, 4), (sample.Watts, sample.StrokeRate, sample.HeartRate, sample.HeartZone));
        Assert.Equal(0.5 / 3, sample.Progress, 3);
        Assert.True(sample.OverRateCap);
    }

    [Fact]
    public void AtAStation_ItIsNamed_AndTheMetersOfTheSegmentsDoneAddUp()
    {
        LiveSampleBuilder builder = new(Plan(s_row, s_burpees, s_bike), segment => segment.IsManual ? "Burpees · 10 reps" : "?");
        builder.Started(s_start);
        builder.Show(new ErgLiveSample(MachineType.RowErg, "PM5", new ErgSample(TimeSpan.FromSeconds(100), Distance.FromMeters(500), 30, 240, null)));

        builder.Show(new WorkoutProgress(1, 3, Done(s_row, 500, 25), new PlannedSegment(2, 1, 1, s_burpees)));
        CloudLiveSample atStation = builder.Build(s_start.AddSeconds(110));
        builder.Show(new WorkoutProgress(2, 3, Done(s_burpees, 0, 0), new PlannedSegment(3, 1, 1, s_bike)));
        builder.Show(new ErgLiveSample(MachineType.BikeErg, "PM5b", new ErgSample(TimeSpan.FromSeconds(30), Distance.FromMeters(400), 85, 300, null, 13.3)));
        CloudLiveSample onBike = builder.Build(s_start.AddSeconds(170));

        Assert.Equal((null, "Burpees · 10 reps", 1, 500, 25), (atStation.Machine, atStation.Station, atStation.SegmentIndex, atStation.Meters, atStation.Calories));
        Assert.Equal(1.0 / 3, atStation.Progress, 3);
        Assert.Equal(("bike", 2, 900), (onBike.Machine, onBike.SegmentIndex, onBike.Meters));
        Assert.Equal(75_188, onBike.PaceMs);
        Assert.Equal((2 + 0.4) / 3, onBike.Progress, 3);
    }

    [Fact]
    public void TheShareOfThePiece_ComesFromTheMonitor_OrTheClockAtAStationAgainstIt_AndARepetitionsStationJumpsWhenDone()
    {
        LiveSampleBuilder builder = new(Plan(s_row, s_burpees, s_plank), _ => "Station");
        double beforeStart = builder.Build(s_start).SegmentShare!.Value;
        builder.Started(s_start);

        builder.Show(new ErgLiveSample(MachineType.RowErg, "PM5", new ErgSample(TimeSpan.FromSeconds(50), Distance.FromMeters(200), 30, 240, null)));
        double rowing = builder.Build(s_start.AddSeconds(50)).SegmentShare!.Value;
        builder.Show(new WorkoutProgress(1, 3, Done(s_row, 500, 25), new PlannedSegment(2, 1, 1, s_burpees)), s_start.AddSeconds(100));
        double atBurpees = builder.Build(s_start.AddSeconds(130)).SegmentShare!.Value;
        builder.Show(new WorkoutProgress(2, 3, Done(s_burpees, 0, 0), new PlannedSegment(3, 1, 1, s_plank)), s_start.AddSeconds(140));
        double planking = builder.Build(s_start.AddSeconds(155)).SegmentShare!.Value;
        builder.Show(new WorkoutProgress(3, 3, Done(s_plank, 0, 0), null), s_start.AddSeconds(200));
        double finished = builder.Build(s_start.AddSeconds(200)).SegmentShare!.Value;

        Assert.Equal(0, beforeStart);
        Assert.Equal(0.4, rowing, 3);
        Assert.Equal(0, atBurpees);
        Assert.Equal(0.25, planking, 3);
        Assert.Equal(1, finished);
    }

    [Fact]
    public void AtTheEnd_ItIsFinished_WithTheWholePlanDone()
    {
        LiveSampleBuilder builder = new(Plan(s_row), _ => "Station");
        builder.Started(s_start);

        builder.Show(new WorkoutProgress(1, 1, Done(s_row, 500, 30), null));
        CloudLiveSample sample = builder.Build(s_start.AddSeconds(98));

        Assert.True(sample.Finished);
        Assert.Equal((1.0, 500, 0), (sample.Progress, sample.Meters, sample.SegmentIndex));
        Assert.Null(sample.Station);
    }

    private static SegmentResult Done(WorkoutSegment segment, int meters, int calories)
        => segment.IsManual
            ? new SegmentResult(segment, s_start, SegmentMeasurement.ForManualActivity(TimeSpan.FromSeconds(30)))
            : new SegmentResult(segment, s_start, new SegmentMeasurement(Distance.FromMeters(meters), TimeSpan.FromSeconds(100), calories, 30, 240, 150));

    private static WorkoutPlan Plan(params WorkoutSegment[] segments)
        => new(WorkoutPlanId.New(), "WOD", [new WorkoutBlock(segments, rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
}
