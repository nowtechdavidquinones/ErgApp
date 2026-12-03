using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Domain.Tests;

public sealed class WodTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset s_opens = new(2026, 11, 30, 23, 0, 0, TimeSpan.Zero);

    private static WodInput ThreeMachines(ResultScoring scoring = ResultScoring.ForTime, TimeSpan? cap = null) => new(
        "Escalera", "Ritmo de 2k", scoring, true, cap,
        [
            new WodSegmentInput(ErgMachine.Ski, null, SegmentTargetKind.Meters, 500, Note: "Brazos largos"),
            new WodSegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 500, TargetStrokeRate: 26),
            new WodSegmentInput(null, "Burpees", SegmentTargetKind.None, 0),
        ]);

    private static ResultInput Done(Wod wod, int segments, Func<int, SegmentInput>? change = null)
    {
        List<SegmentInput> done = [];
        DateTimeOffset at = s_now;
        for (int index = 0; index < segments; index++)
        {
            WodSegment planned = wod.Segments[index % wod.Segments.Count];
            SegmentInput segment = planned.Machine is null
                ? new SegmentInput(null, planned.Activity, planned.TargetKind, planned.TargetValue, at, TimeSpan.FromSeconds(60), 0, 0, 0, 0)
                : new SegmentInput(planned.Machine, null, planned.TargetKind, planned.TargetValue, at, TimeSpan.FromSeconds(120), planned.TargetValue, 30, 28, 200);
            done.Add(change?.Invoke(index) ?? segment);
            at += TimeSpan.FromSeconds(130);
        }

        return new ResultInput("Escalera", ResultOrigin.Monitor, wod.Scoring, wod.TransitionsIncluded, wod.Segments.Count, false, s_now, done);
    }

    [Fact]
    public void AResult_FollowsTheWod_OnlyWithTheSameMachinesAndTargetsInOrder()
    {
        Wod wod = Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), s_opens, s_opens.AddDays(1), ThreeMachines(), Guid.NewGuid(), s_now);
        ResultInput followed = Done(wod, 3);
        ResultInput otherTarget = Done(wod, 3, index => index == 1 ? followed.Segments[1] with { TargetValue = 400 } : followed.Segments[index]);
        ResultInput otherMachine = Done(wod, 3, index => index == 0 ? followed.Segments[0] with { Machine = ErgMachine.Bike } : followed.Segments[index]);

        Assert.True(wod.IsFollowedBy(followed));
        Assert.True(wod.IsFollowedBy(followed with { Segments = [.. followed.Segments.Take(2)], IsInterrupted = true }));
        Assert.False(wod.IsFollowedBy(otherTarget));
        Assert.False(wod.IsFollowedBy(otherMachine));
        Assert.False(wod.IsFollowedBy(followed with { Scoring = ResultScoring.Intervals }));
    }

    [Fact]
    public void AResultTypedInByHand_FitsOnlyASinglePieceOnOneMachine()
    {
        static Wod Planned(ResultScoring scoring, params WodSegmentInput[] segments)
            => Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), s_opens, s_opens.AddDays(1), new WodInput("WOD", null, scoring, true, null, segments), Guid.NewGuid(), s_now);

        Assert.True(Planned(ResultScoring.ForTime, new WodSegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 2000)).TakesTypedResults);
        Assert.True(Planned(ResultScoring.ForTime, new WodSegmentInput(ErgMachine.Bike, null, SegmentTargetKind.Time, 1_200_000)).TakesTypedResults);
        Assert.True(Planned(ResultScoring.ForTime, new WodSegmentInput(ErgMachine.Ski, null, SegmentTargetKind.Calories, 50)).TakesTypedResults);
        Assert.False(Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), s_opens, s_opens.AddDays(1), ThreeMachines(), Guid.NewGuid(), s_now).TakesTypedResults);
        Assert.False(Planned(ResultScoring.ForTime, new WodSegmentInput(null, "Burpees", SegmentTargetKind.None, 0)).TakesTypedResults);
        Assert.False(Planned(ResultScoring.Intervals, new WodSegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 2000)).TakesTypedResults);
    }

    [Fact]
    public void AnAmrap_RepeatsItsRound_AndAlwaysCountsTheChanges()
    {
        Wod amrap = Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), s_opens, s_opens.AddDays(1), ThreeMachines(ResultScoring.Amrap, TimeSpan.FromMinutes(20)) with { TransitionsIncluded = false }, Guid.NewGuid(), s_now);

        Assert.True(amrap.TransitionsIncluded);
        Assert.True(amrap.IsFollowedBy(Done(amrap, 7)));
    }

    [Fact]
    public void AWod_CountsOnlyWhileItIsOpen()
    {
        DateTimeOffset classStarts = new(2026, 12, 1, 17, 0, 0, TimeSpan.Zero);
        Wod wod = Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), classStarts, classStarts.AddHours(2), ThreeMachines(), Guid.NewGuid(), s_now);

        Assert.False(wod.IsOpenAt(classStarts.AddMinutes(-1)));
        Assert.True(wod.IsOpenAt(classStarts));
        Assert.True(wod.IsOpenAt(classStarts.AddMinutes(119)));
        Assert.False(wod.IsOpenAt(classStarts.AddHours(2)));
    }

    [Fact]
    public void AWindow_LastsFromAQuarterOfAnHourToTwoWeeks()
    {
        Assert.False(Wod.IsValidWindow(s_now, s_now.AddMinutes(10)));
        Assert.True(Wod.IsValidWindow(s_now, s_now.AddHours(1)));
        Assert.True(Wod.IsValidWindow(s_now, s_now.AddDays(2)));
        Assert.False(Wod.IsValidWindow(s_now, s_now.AddDays(15)));
        Assert.False(Wod.IsValidWindow(s_now, s_now.AddHours(-1)));
    }

    [Fact]
    public void APlanTheMonitorWouldRefuse_IsRefused()
    {
        WodInput good = ThreeMachines();
        Assert.Empty(Wod.Problems(good));
        Assert.Contains("target", Wod.Problems(good with { Segments = [new WodSegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 50)] }));
        Assert.Contains("time_cap", Wod.Problems(good with { Scoring = ResultScoring.Amrap }));
        Assert.Contains("scoring", Wod.Problems(good with { Scoring = ResultScoring.Free }));
        Assert.Empty(Wod.Problems(good with { Segments = [new WodSegmentInput(null, "Burpees", SegmentTargetKind.Repetitions, 50, Movement: "burpee")] }));
        Assert.Contains("stroke_rate", Wod.Problems(good with { Segments = [new WodSegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 500, TargetStrokeRate: 90)] }));
    }

    [Fact]
    public void ATargetPace_IsForAMachine_WholeAndSensible_AndNeverChangesWhoFollowsTheWod()
    {
        WodInput good = ThreeMachines();
        WodSegmentInput row = good.Segments[1];
        WodInput paced = good with { Segments = [good.Segments[0], row with { PaceKind = PaceKind.Fixed, PaceMs = 115_000 }, good.Segments[2]] };

        Assert.Empty(Wod.Problems(paced));
        Assert.Empty(Wod.Problems(good with { Segments = [row with { PaceKind = PaceKind.FromBest2K, PaceMs = 5_000, PaceMarginMs = 3_000 }] }));
        Assert.Contains("pace", Wod.Problems(good with { Segments = [row with { PaceKind = PaceKind.Fixed, PaceMs = 20_000 }] }));
        Assert.Contains("pace", Wod.Problems(good with { Segments = [row with { PaceKind = PaceKind.Fixed, PaceMs = 115_050 }] }));
        Assert.Contains("pace", Wod.Problems(good with { Segments = [row with { PaceKind = PaceKind.FromBest2K, PaceMs = 90_000 }] }));
        Assert.Contains("pace", Wod.Problems(good with { Segments = [row with { PaceKind = PaceKind.Fixed, PaceMs = 115_000, PaceMarginMs = 30_000 }] }));
        Assert.Contains("pace", Wod.Problems(good with { Segments = [row with { PaceMs = 115_000 }] }));
        Assert.Contains("pace", Wod.Problems(good with { Segments = [row with { PaceKind = (PaceKind)(-1), PaceMs = 115_000 }] }));
        Assert.Contains("activity", Wod.Problems(good with { Segments = [good.Segments[2] with { PaceKind = PaceKind.Fixed, PaceMs = 115_000 }] }));

        Wod wod = Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), s_opens, s_opens.AddDays(1), paced, Guid.NewGuid(), s_now);
        Assert.Equal((PaceKind.Fixed, 115_000, 2_000), (wod.Segments[1].PaceKind, wod.Segments[1].PaceMs, wod.Segments[1].PaceMarginMs));
        Assert.True(wod.IsFollowedBy(Done(wod, 3)));
    }

    [Fact]
    public void ATargetPower_IsForAMachine_WholeAndSensible_NeverWithAPace_AndNeverChangesWhoFollowsTheWod()
    {
        WodInput good = ThreeMachines();
        WodSegmentInput bike = good.Segments[0] with { Machine = ErgMachine.Bike, TargetValue = 1000 };
        WodInput powered = good with { Segments = [bike with { PowerKind = PowerKind.FromFtp, PowerValue = 90 }, good.Segments[1], good.Segments[2]] };

        Assert.Empty(Wod.Problems(powered));
        Assert.Empty(Wod.Problems(good with { Segments = [bike with { PowerKind = PowerKind.Watts, PowerValue = 250, PowerMarginPercent = 10 }] }));
        Assert.Contains("power", Wod.Problems(good with { Segments = [bike with { PowerKind = PowerKind.Watts, PowerValue = 5 }] }));
        Assert.Contains("power", Wod.Problems(good with { Segments = [bike with { PowerKind = PowerKind.FromFtp, PowerValue = 250 }] }));
        Assert.Contains("power", Wod.Problems(good with { Segments = [bike with { PowerKind = PowerKind.Watts, PowerValue = 250, PowerMarginPercent = 50 }] }));
        Assert.Contains("power", Wod.Problems(good with { Segments = [bike with { PowerValue = 250 }] }));
        Assert.Contains("power", Wod.Problems(good with { Segments = [bike with { PowerKind = (PowerKind)(-1), PowerValue = 250 }] }));
        Assert.Contains("power", Wod.Problems(good with { Segments = [bike with { PowerKind = PowerKind.Watts, PowerValue = 250, PaceKind = PaceKind.Fixed, PaceMs = 115_000 }] }));
        Assert.Contains("activity", Wod.Problems(good with { Segments = [good.Segments[2] with { PowerKind = PowerKind.Watts, PowerValue = 250 }] }));

        Wod wod = Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), s_opens, s_opens.AddDays(1), powered, Guid.NewGuid(), s_now);
        Assert.Equal((PowerKind.FromFtp, 90, 5), (wod.Segments[0].PowerKind, wod.Segments[0].PowerValue, wod.Segments[0].PowerMarginPercent));
        Assert.Null(wod.Segments[1].PowerKind);
        Assert.True(wod.HasSamePlan(powered with { Segments = [bike with { PowerKind = PowerKind.Watts, PowerValue = 300 }, good.Segments[1], good.Segments[2]] }));
    }

    [Fact]
    public void AStrokeRateCap_IsForAMachine_NotBelowItsTargetRate_AndARoundAboveItBreaksIt()
    {
        WodInput capped = ThreeMachines(ResultScoring.Amrap, TimeSpan.FromMinutes(10)) is var amrap
            ? amrap with { Segments = [amrap.Segments[0], amrap.Segments[1] with { StrokeRateCap = 30 }, amrap.Segments[2]] }
            : amrap;
        Assert.Empty(Wod.Problems(capped));
        Assert.Contains("stroke_rate_cap", Wod.Problems(capped with { Segments = [capped.Segments[1] with { StrokeRateCap = 24 }] }));
        Assert.Contains("activity", Wod.Problems(capped with { Segments = [capped.Segments[2] with { StrokeRateCap = 30 }] }));

        Wod wod = Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), s_opens, s_opens.AddDays(1), capped, Guid.NewGuid(), s_now);
        ResultInput kept = Done(wod, 5);
        ResultInput secondRoundTooFast = Done(wod, 5, index => index == 4 ? new SegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 500, s_now.AddSeconds(520), TimeSpan.FromSeconds(110), 500, 30, 33, 230) : null!);

        Assert.False(wod.IsBrokenBy(kept));
        Assert.True(wod.IsBrokenBy(secondRoundTooFast));
        Assert.False(wod.HasSamePlan(capped with { Segments = [capped.Segments[0], capped.Segments[1] with { StrokeRateCap = 32 }, capped.Segments[2]] }));
    }

    [Fact]
    public void ChangingTheTitleOrNotes_KeepsThePlan()
    {
        Wod wod = Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), s_opens, s_opens.AddDays(1), ThreeMachines(), Guid.NewGuid(), s_now);

        Assert.True(wod.HasSamePlan(ThreeMachines() with { Title = "Otro nombre", Description = null }));
        Assert.False(wod.HasSamePlan(ThreeMachines() with { TransitionsIncluded = false }));
    }

    [Fact]
    public void AnActivity_CanSayHowFarOrHowLong_ButNotCalories()
    {
        WodInput run = ThreeMachines() with { Segments = [new WodSegmentInput(null, "Correr", SegmentTargetKind.Meters, 400), .. ThreeMachines().Segments.Take(2)] };
        WodInput calories = ThreeMachines() with { Segments = [new WodSegmentInput(null, "Correr", SegmentTargetKind.Calories, 20), .. ThreeMachines().Segments.Take(2)] };

        Assert.Empty(Wod.Problems(run));
        Assert.Contains("activity", Wod.Problems(calories));
    }

    [Fact]
    public void ItsKindAndRuleForAttempts_ArePartOfThePlan()
    {
        Wod wod = Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), s_opens, s_opens.AddDays(1), ThreeMachines() with { Attempts = WodAttempts.First }, Guid.NewGuid(), s_now);

        Assert.Equal((WodKind.Daily, WodAttempts.First), (wod.Kind, wod.Attempts));
        Assert.False(wod.HasSamePlan(ThreeMachines() with { Attempts = WodAttempts.Best }));
        Assert.False(wod.HasSamePlan(ThreeMachines() with { Kind = WodKind.Extra, Attempts = WodAttempts.First }));
        Assert.Contains("kind", Wod.Problems(ThreeMachines() with { Kind = (WodKind)7 }));
        Assert.Contains("attempts", Wod.Problems(ThreeMachines() with { Attempts = (WodAttempts)7 }));
    }

    [Fact]
    public void OnceDone_TheWindowCanOnlyCloseLater_ToTheSecond()
    {
        DateTimeOffset opens = s_opens.AddTicks(4_321);
        Wod wod = Wod.Plan(Guid.NewGuid(), new DateOnly(2026, 12, 1), opens, opens.AddHours(2), ThreeMachines(), Guid.NewGuid(), s_now);

        Assert.Equal(s_opens, wod.OpensAt);
        Assert.True(wod.AllowsWindowOnceDone(opens, opens.AddHours(2)));
        Assert.True(wod.AllowsWindowOnceDone(opens.ToOffset(TimeSpan.FromHours(1)), opens.AddDays(1)));
        Assert.False(wod.AllowsWindowOnceDone(opens, opens.AddHours(1)));
        Assert.False(wod.AllowsWindowOnceDone(opens.AddMinutes(-5), opens.AddHours(2)));
    }

    [Fact]
    public void Finished_BeatsUnfinished_AndThenTheFastestOrTheMostWork()
    {
        WorkoutResult fast = Result(TimeSpan.FromSeconds(400));
        WorkoutResult slow = Result(TimeSpan.FromSeconds(420));
        WorkoutResult stopped = Result(TimeSpan.FromSeconds(300), stopped: true);

        Assert.Equal([fast, slow, stopped], new[] { stopped, slow, fast }.OrderBy(result => result, ResultScore.BestFirst));
        Assert.True(ResultScore.Ties(Result(TimeSpan.FromSeconds(400)), fast));
    }

    private static WorkoutResult Result(TimeSpan time, bool stopped = false)
        => WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, new ResultInput("Remo", ResultOrigin.Monitor, ResultScoring.ForTime, true, 1, stopped, s_now,
            [new SegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 2000, s_now, time, stopped ? 1000 : 2000, 100, 28, 250, IsPartial: stopped)]), s_now.AddHours(1));
}
