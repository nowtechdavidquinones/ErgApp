using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Persistence.Documents;

namespace ErgApp.Infrastructure.Tests.Persistence;

public sealed class CompletedWorkoutSerializerTests
{
    private static readonly DateTimeOffset s_evening = new(2026, 11, 24, 19, 30, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Deserialize_AForTimeWorkoutWithRoundsManualAndCalories_GivesTheSameWorkoutBack()
    {
        CompletedWorkout original = StoredWorkouts.ForTime(s_evening);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));

        AssertSameWorkout(original, restored);
    }

    [Fact]
    public void Deserialize_AHybridAmrap_KeepsMovementsLoadsAndTheRepetitionsOfTheLastStation()
    {
        WorkoutSegment snatch = new(new ManualActivity("Snatch", "snatch"), new RepsTarget(5)) { LoadKilograms = 42.5 };
        WorkoutSegment toesToBar = new(new ManualActivity("Toes to bar", "toes_to_bar"), new RepsTarget(10));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Snatch + T2B", [new WorkoutBlock([snatch, toesToBar], rounds: 1)], new AmrapScoring(TimeSpan.FromMinutes(8)));
        CompletedWorkout original = new(CompletedWorkoutId.New(), plan,
        [
            new SegmentResult(snatch, s_evening, SegmentMeasurement.ForManualActivity(TimeSpan.FromMinutes(1), 5)),
            new SegmentResult(toesToBar, s_evening.AddMinutes(1), SegmentMeasurement.ForManualActivity(TimeSpan.FromMinutes(1), 10)),
            new SegmentResult(snatch, s_evening.AddMinutes(2), SegmentMeasurement.ForManualActivity(TimeSpan.FromMinutes(6), 3), isPartial: true),
        ], s_evening);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));

        AssertSameWorkout(original, restored);
        Assert.Equal(("snatch", 42.5), (((ManualActivity)restored.Plan.Segments[0].Activity).Movement, restored.Plan.Segments[0].LoadKilograms));
        Assert.Equal(original.Score, restored.Score);
        Assert.Equal(3, restored.Score.PartialWork.Amount);
    }

    [Fact]
    public void Deserialize_KeepsHowTheStrokesWent_AndAWorkoutStoredBeforeItReadsAsBefore()
    {
        double[] curve = [.. Enumerable.Range(0, StrokeTechnique.CurvePoints).Select(index => Math.Sin(index / 31.0 * Math.PI))];
        StrokeTechnique technique = new(42, 1.43, 520, 900, 990, TimeSpan.FromSeconds(0.82), TimeSpan.FromSeconds(1.9), 745, curve);
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "500 m", [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        SegmentMeasurement measurement = new(Distance.FromMeters(500), TimeSpan.FromSeconds(98), 30, 28, 320, null) { Details = new SegmentDetails(42, 410, null, 120, technique) };
        CompletedWorkout original = new(CompletedWorkoutId.New(), plan, [new SegmentResult(row, s_evening, measurement)], s_evening);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));
        CompletedWorkout older = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_evening)));

        StrokeTechnique kept = restored.Results[0].Measurement.Details.Technique!;
        Assert.Equal((42, 1.43, 520.0, 900.0, 990.0, 745.0), (kept.Strokes, kept.DriveLengthMeters, kept.AverageForceNewtons, kept.PeakForceNewtons, kept.MaximumForceNewtons, kept.WorkJoules));
        Assert.Equal((TimeSpan.FromSeconds(0.82), TimeSpan.FromSeconds(1.9)), (kept.DriveTime, kept.RecoveryTime));
        Assert.Equal(curve, kept.ForceCurve);
        Assert.All(older.Results, result => Assert.Null(result.Measurement.Details.Technique));
        Assert.DoesNotContain("technique", CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_evening)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deserialize_KeepsWhetherItWasScaledAndHidden()
    {
        CompletedWorkout original = StoredWorkouts.ForTime(s_evening).Scaled(true).Hidden(true);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));
        CompletedWorkout plain = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_evening)));

        Assert.Equal((true, true), (restored.IsScaled, restored.IsHidden));
        Assert.Equal((false, false), (plain.IsScaled, plain.IsHidden));
    }

    [Fact]
    public void Deserialize_AnAmrapCutInACaloriesSegment_KeepsItsScore()
    {
        CompletedWorkout original = StoredWorkouts.AmrapCutInTheBike(s_evening);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));

        AssertSameWorkout(original, restored);
        Assert.Equal(original.Score, restored.Score);
    }

    [Fact]
    public void Deserialize_IntervalsWithRests_KeepTheirRestsAndScoring()
    {
        CompletedWorkout original = StoredWorkouts.ThirtyThirtyIntervals(s_evening);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));

        AssertSameWorkout(original, restored);
        Assert.IsType<Domain.Workouts.IntervalsScoring>(restored.Plan.Scoring);
        Assert.All(restored.Plan.Segments, segment => Assert.Equal(TimeSpan.FromSeconds(30), segment.RestAfter));
    }

    [Fact]
    public void Deserialize_KeepsSplitsTargetCadenceAndTheMonitorDetails()
    {
        CompletedWorkout original = StoredWorkouts.LongBikeWithSplitsCadenceAndDetails(s_evening);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));

        Assert.Equal(original.Plan.Segments[0], restored.Plan.Segments[0]);
        Assert.Equal((85, 95), (restored.Plan.Segments[0].TargetStrokeRate, restored.Plan.Segments[0].StrokeRateCap));
        Assert.Equal(original.Results[0].Measurement, restored.Results[0].Measurement);
        Assert.Equal(10300, restored.Results[0].Measurement.Details.StrokeCount);
        Assert.Equal(12, restored.Results[0].Measurement.Splits.Count);
        Assert.Null(restored.Results[0].Measurement.Splits[2].HeartRate);
        Assert.Equal(original.Results[0].Trace, restored.Results[0].Trace);
        Assert.Equal(PaceTarget.Fixed(TimeSpan.FromSeconds(122.5), TimeSpan.FromSeconds(3)), restored.Plan.Segments[0].PaceTarget);
        Assert.Equal(original.Results[0].PaceBand, restored.Results[0].PaceBand);
    }

    [Fact]
    public void Deserialize_ATargetPaceFromThe2000m_KeepsItsSecondsAndMargin()
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(1000))) { PaceTarget = PaceTarget.FromBest2K(TimeSpan.FromSeconds(-3), TimeSpan.FromSeconds(1)) };
        WorkoutPlan plan = new(WorkoutPlanId.New(), "1000 a ritmo", [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        CompletedWorkout original = new(CompletedWorkoutId.New(), plan, [new SegmentResult(row, s_evening, new SegmentMeasurement(Distance.FromMeters(1000), TimeSpan.FromMinutes(3.5), 50, 28, 230, null))], s_evening);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));
        string stored = CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_evening));

        Assert.Equal(row.PaceTarget, restored.Plan.Segments[0].PaceTarget);
        Assert.Null(restored.Results[0].PaceBand);
        Assert.DoesNotContain("pace", stored, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deserialize_ATargetPower_KeepsItsKindValueMarginAndTheBandAimedAt()
    {
        WorkoutSegment bike = new(MachineType.BikeErg, new TimeTarget(TimeSpan.FromMinutes(20))) { PowerTarget = PowerTarget.FromFtp(90, 8) };
        WorkoutSegment row = new(MachineType.RowErg, new TimeTarget(TimeSpan.FromMinutes(5))) { PowerTarget = PowerTarget.Fixed(210) };
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Umbral", [new WorkoutBlock([bike, row], rounds: 1)], new IntervalsScoring());
        CompletedWorkout original = new(CompletedWorkoutId.New(), plan,
        [
            new SegmentResult(bike, s_evening, new SegmentMeasurement(Distance.FromMeters(11000), TimeSpan.FromMinutes(20), 300, 88, 225, null)) { PowerBand = new PowerBand(225, 8) },
            new SegmentResult(row, s_evening.AddMinutes(20), new SegmentMeasurement(Distance.FromMeters(1300), TimeSpan.FromMinutes(5), 80, 26, 205, null)),
        ], s_evening);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));
        string plain = CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_evening));

        Assert.Equal([bike.PowerTarget, row.PowerTarget], restored.Plan.Segments.Select(segment => segment.PowerTarget));
        Assert.Equal(new PowerBand(225, 8), restored.Results[0].PowerBand);
        Assert.Null(restored.Results[1].PowerBand);
        Assert.Null(restored.Results[0].PaceBand);
        Assert.DoesNotContain("power", plain, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("targetWatts", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void Deserialize_AWorkoutWithoutPowerFields_OrWithAKindOfALaterVersion_StillLoads()
    {
        WorkoutSegment bike = new(MachineType.BikeErg, new TimeTarget(TimeSpan.FromMinutes(20))) { PowerTarget = PowerTarget.FromFtp(90) };
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Umbral", [new WorkoutBlock([bike], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        CompletedWorkout original = new(CompletedWorkoutId.New(), plan,
            [new SegmentResult(bike, s_evening, new SegmentMeasurement(Distance.FromMeters(11000), TimeSpan.FromMinutes(20), 300, 88, 225, null)) { PowerBand = new PowerBand(225, 5) }], s_evening);
        System.Text.Json.Nodes.JsonNode stored = System.Text.Json.Nodes.JsonNode.Parse(CompletedWorkoutSerializer.Serialize(original))!;
        System.Text.Json.Nodes.JsonObject segment = Assert.IsType<System.Text.Json.Nodes.JsonObject>(FindObjectWith(stored, "powerKind"));
        System.Text.Json.Nodes.JsonObject result = Assert.IsType<System.Text.Json.Nodes.JsonObject>(FindObjectWith(stored, "targetWatts"));

        System.Text.Json.Nodes.JsonObject later = (System.Text.Json.Nodes.JsonObject)stored.DeepClone();
        Assert.IsType<System.Text.Json.Nodes.JsonObject>(FindObjectWith(later, "powerKind"))["powerKind"] = 9;
        segment.Remove("powerKind");
        segment.Remove("powerValue");
        segment.Remove("powerMarginPercent");
        result.Remove("targetWatts");
        result.Remove("powerMarginPercent");

        CompletedWorkout older = CompletedWorkoutSerializer.Deserialize(stored.ToJsonString());
        CompletedWorkout fromLater = CompletedWorkoutSerializer.Deserialize(later.ToJsonString());

        Assert.Null(older.Plan.Segments[0].PowerTarget);
        Assert.Null(older.Results[0].PowerBand);
        Assert.Null(fromLater.Plan.Segments[0].PowerTarget);
        Assert.Equal(new PowerBand(225, 5), fromLater.Results[0].PowerBand);
    }

    private static System.Text.Json.Nodes.JsonNode? FindObjectWith(System.Text.Json.Nodes.JsonNode? node, string property) => node switch
    {
        System.Text.Json.Nodes.JsonObject json when json.ContainsKey(property) => json,
        System.Text.Json.Nodes.JsonObject json => json.Select(pair => FindObjectWith(pair.Value, property)).FirstOrDefault(found => found is not null),
        System.Text.Json.Nodes.JsonArray array => array.Select(item => FindObjectWith(item, property)).FirstOrDefault(found => found is not null),
        _ => null,
    };

    [Fact]
    public void Deserialize_AResultTypedInByHand_KeepsItsMarkAndPhoto()
    {
        CompletedWorkout original = new(StoredWorkouts.ForTime(s_evening).Id, StoredWorkouts.ForTime(s_evening).Plan, StoredWorkouts.ForTime(s_evening).Results, s_evening)
        {
            IsManualEntry = true,
            PhotoFileName = "pm5.jpg",
        };

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));

        Assert.True(restored.IsManualEntry);
        Assert.Equal("pm5.jpg", restored.PhotoFileName);
    }

    [Fact]
    public void Deserialize_AnInterruptedWorkout_StaysInterrupted()
    {
        CompletedWorkout original = StoredWorkouts.InterruptedAfterTwoSegments(s_evening);

        CompletedWorkout restored = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(original));

        AssertSameWorkout(original, restored);
        Assert.True(restored.IsInterrupted);
    }

    [Fact]
    public void Deserialize_AWorkoutStoredBeforeInterruptionsExisted_IsNotInterrupted()
    {
        string json = CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_evening)).Replace(",\"isInterrupted\":false", string.Empty, StringComparison.Ordinal);

        Assert.DoesNotContain("isInterrupted", json, StringComparison.Ordinal);
        Assert.False(CompletedWorkoutSerializer.Deserialize(json).IsInterrupted);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"version":1}""")]
    public void Deserialize_SomethingThatIsNotAWorkout_Throws(string json)
    {
        Assert.Throws<InvalidWorkoutDocumentException>(() => CompletedWorkoutSerializer.Deserialize(json));
    }

    [Fact]
    public void Deserialize_AnUnknownVersion_Throws()
    {
        string json = CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_evening)).Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal);

        Assert.Throws<InvalidWorkoutDocumentException>(() => CompletedWorkoutSerializer.Deserialize(json));
    }

    [Fact]
    public void Deserialize_ASegmentWithTwoTargets_Throws()
    {
        string json = CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_evening)).Replace("\"calories\":20", "\"calories\":20,\"meters\":100", StringComparison.Ordinal);

        Assert.Throws<InvalidWorkoutDocumentException>(() => CompletedWorkoutSerializer.Deserialize(json));
    }

    [Fact]
    public void Deserialize_ResultsThatBreakTheDomainRules_Throws()
    {
        string json = CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_evening)).Replace("\"averageWatts\":245", "\"averageWatts\":-1", StringComparison.Ordinal);

        Assert.Throws<InvalidWorkoutDocumentException>(() => CompletedWorkoutSerializer.Deserialize(json));
    }

    private static void AssertSameWorkout(CompletedWorkout expected, CompletedWorkout actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.StartedAt, actual.StartedAt);
        Assert.Equal(expected.Plan.Id, actual.Plan.Id);
        Assert.Equal(expected.Plan.Name, actual.Plan.Name);
        Assert.Equal(expected.Plan.Scoring, actual.Plan.Scoring);
        Assert.Equal(expected.Plan.Blocks.Select(block => block.Rounds), actual.Plan.Blocks.Select(block => block.Rounds));
        Assert.Equal(expected.Plan.OneRound, actual.Plan.OneRound);
        Assert.Equal(expected.Results, actual.Results);
    }
}
