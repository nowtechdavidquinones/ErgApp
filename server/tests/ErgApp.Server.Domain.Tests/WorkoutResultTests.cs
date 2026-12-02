using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Domain.Tests;

public sealed class WorkoutResultTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 1, 17, 0, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset s_now = s_start.AddHours(1);

    /// <summary>500 m ski, 500 m row and 1000 m bike with 20 s between machines.</summary>
    private static ResultInput ThreeMachines(bool transitionsIncluded = true, ResultOrigin origin = ResultOrigin.Monitor, bool lastPartial = false)
        => new("Tres máquinas", origin, ResultScoring.ForTime, transitionsIncluded, 3, false, s_start,
        [
            new SegmentInput(ErgMachine.Ski, null, SegmentTargetKind.Meters, 500, s_start, TimeSpan.FromSeconds(135), 500, 30, 40, 200, StrokeCount: 90, DragFactor: 100),
            new SegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 500, s_start.AddSeconds(155), TimeSpan.FromSeconds(125), 500, 32, 26, 220),
            new SegmentInput(ErgMachine.Bike, null, SegmentTargetKind.Meters, 1000, s_start.AddSeconds(300), TimeSpan.FromSeconds(115), lastPartial ? 700 : 1000, 25, 85, 210, IsPartial: lastPartial),
        ]);

    [Fact]
    public void TheServerWorksOutTheTotalsAndTheScore()
    {
        WorkoutResult with = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, ThreeMachines(), s_now);
        WorkoutResult without = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, ThreeMachines(transitionsIncluded: false), s_now);

        Assert.Equal((TimeSpan.FromSeconds(415), TimeSpan.FromSeconds(375), 2000, 87, true), (with.TotalTime, with.ActiveTime, with.TotalMeters, with.TotalCalories, with.IsFinished));
        Assert.Equal(TimeSpan.FromSeconds(375), without.TotalTime);
        Assert.Equal(TimeSpan.Zero, with.StartedAt.Offset);
    }

    [Fact]
    public void AWorkoutThatEndedInTheMiddleOfASegment_ScoresTheWorkDone()
    {
        ResultInput stopped = ThreeMachines(lastPartial: true) with { IsInterrupted = true };

        WorkoutResult result = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, stopped, s_now);

        Assert.Equal((false, 2, 700), (result.IsFinished, result.CompletedSegments, result.PartialWork));
    }

    [Theory]
    [InlineData("segment_order")]
    [InlineData("partial_not_last")]
    [InlineData("impossible_pace")]
    [InlineData("segment_values")]
    [InlineData("dates")]
    [InlineData("planned_segments")]
    [InlineData("activity")]
    public void AnImpossibleResult_IsRefusedWithItsReason(string problem)
    {
        ResultInput good = ThreeMachines();
        List<SegmentInput> segments = [.. good.Segments];
        ResultInput bad = problem switch
        {
            "segment_order" => good with { Segments = [segments[0], segments[1] with { StartedAt = s_start.AddSeconds(60) }, segments[2]] },
            "partial_not_last" => good with { Segments = [segments[0] with { IsPartial = true }, segments[1], segments[2]] },
            "impossible_pace" => good with { Segments = [segments[0], segments[1] with { Elapsed = TimeSpan.FromSeconds(50) }, segments[2]] },
            "segment_values" => good with { Segments = [segments[0], segments[1] with { AverageStrokeRate = 95 }, segments[2]] },
            "dates" => good with { StartedAt = s_now.AddDays(-500) },
            "planned_segments" => good with { PlannedSegments = 2 },
            _ => good with { Segments = [segments[0], new SegmentInput(null, "Burpees", SegmentTargetKind.None, 0, s_start.AddSeconds(140), TimeSpan.FromSeconds(10), 50, 0, 0, 0), segments[1] with { StartedAt = s_start.AddSeconds(155) }] },
        };

        Assert.Contains(problem, WorkoutResult.Problems(bad, s_now));
        Assert.Throws<ArgumentException>(() => WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, bad, s_now));
    }

    [Fact]
    public void AResultTypedInByHand_WaitsForACoachOnlyWhenSharedWithABox()
    {
        WorkoutResult mine = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, ThreeMachines(origin: ResultOrigin.Manual), s_now);
        Assert.Equal(ResultReview.NotNeeded, mine.Review);

        mine.ShareWith(Guid.NewGuid());
        Assert.Equal((ResultReview.Pending, false), (mine.Review, mine.CountsInBox));

        Assert.False(mine.Decide(approve: true, mine.UserId, null, s_now));
        Assert.True(mine.Decide(approve: true, Guid.NewGuid(), "Foto clara", s_now));
        Assert.Equal((ResultReview.Approved, true, "Foto clara"), (mine.Review, mine.CountsInBox, mine.ReviewNote));
        Assert.False(mine.Decide(approve: false, Guid.NewGuid(), null, s_now));

        mine.ShareWith(Guid.NewGuid());
        Assert.Equal((ResultReview.Pending, null), (mine.Review, mine.ReviewedBy));
    }

    [Fact]
    public void AResultFromTheMonitor_CountsInItsBoxAtOnce()
    {
        WorkoutResult result = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ThreeMachines(), s_now);

        Assert.Equal((ResultReview.NotNeeded, true), (result.Review, result.CountsInBox));
    }

    [Fact]
    public void ACoach_ArchivesAResultOfTheBox_OutOfEverything_AndPutsItBack_NeverTheirOwn()
    {
        WorkoutResult result = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ThreeMachines(), s_now);
        Guid coach = Guid.NewGuid();

        Assert.False(result.Archive(true, result.UserId, s_now));
        Assert.True(result.Archive(true, coach, s_now));
        Assert.Equal((true, false, coach), (result.IsArchived, result.CountsInBox, result.ArchivedBy));
        Assert.False(result.Archive(true, coach, s_now));
        Assert.True(result.Archive(false, coach, s_now));
        Assert.True(result.CountsInBox);
        Assert.False(WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, ThreeMachines(), s_now).Archive(true, coach, s_now));
    }

    [Fact]
    public void ACoach_GivesAResultToWhoDidIt_RemembersWhoseItWas_ButNeverOneOfAContestOrTheirOwn()
    {
        Guid ana = Guid.NewGuid();
        Guid luis = Guid.NewGuid();
        Guid coach = Guid.NewGuid();
        WorkoutResult result = WorkoutResult.Record(Guid.NewGuid(), ana, Guid.NewGuid(), ThreeMachines(), s_now);
        WorkoutResult forAContest = WorkoutResult.Record(Guid.NewGuid(), ana, Guid.NewGuid(), ThreeMachines(), s_now, contestId: Guid.NewGuid());

        Assert.False(result.TransferTo(ana, coach, s_now));
        Assert.False(result.TransferTo(luis, ana, s_now));
        Assert.False(forAContest.TransferTo(luis, coach, s_now));
        Assert.True(result.TransferTo(luis, coach, s_now));
        Assert.Equal((luis, ana, coach), (result.UserId, result.TransferredFrom!.Value, result.TransferredBy!.Value));
    }

    [Fact]
    public void BreakingTheStrokeRateCap_OnlyMarksAResultDoneForAWodOrAContest()
    {
        Assert.True(WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ThreeMachines(), s_now, wodId: Guid.NewGuid(), brokeRateCap: true).BrokeRateCap);
        Assert.False(WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ThreeMachines(), s_now, brokeRateCap: true).BrokeRateCap);
    }

    [Fact]
    public void ATraceThatAddsUp_IsKept_AndOneThatDoesNot_OrCannotBeRead_IsFlagged()
    {
        static ResultInput WithRowTrace(SegmentTrace trace)
        {
            ResultInput input = ThreeMachines();
            return input with { Segments = [input.Segments[0], input.Segments[1] with { Trace = trace }, input.Segments[2]] };
        }

        SegmentTrace honest = new("abc", [.. Enumerable.Range(0, 125).Select(second => new TraceSample(second * 10, second * 4, 220, 26, 150))]);
        SegmentTrace madeUp = honest with { Samples = [.. honest.Samples!.Select(sample => sample with { Meters = sample.Meters / 2 })] };
        SegmentTrace unreadable = new("???", null);

        WorkoutResult kept = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, WithRowTrace(honest), s_now);
        WorkoutResult wrong = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, WithRowTrace(madeUp), s_now);
        WorkoutResult broken = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, WithRowTrace(unreadable), s_now);

        Assert.DoesNotContain(ResultIntegrity.Trace, kept.Suspicions ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal((2, "abc"), (Assert.Single(kept.Traces).Position, kept.Traces[0].Data));
        Assert.Contains(ResultIntegrity.Trace, wrong.Suspicions!, StringComparison.Ordinal);
        Assert.Contains(ResultIntegrity.Trace, broken.Suspicions!, StringComparison.Ordinal);
        Assert.Empty(broken.Traces);
    }
}
