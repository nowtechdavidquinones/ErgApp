using ErgApp.Server.Application.Live;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Server.Tests.Live;

public sealed class LiveSessionTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Together_TheCoachCountsDown_WhoRowsTooSoonIsAFalseStart_AndTheStartEndsWhenTheLastFinishes()
    {
        LiveSession session = Open(LiveMode.Together);
        (Guid ana, Guid eva) = (Guid.NewGuid(), Guid.NewGuid());
        session.Join(ana, "Ana", Sex.Female, "30-39", s_now);
        session.Join(eva, "La Rayo", Sex.Female, "19-29", s_now);

        LiveProblem beforePreparing = session.Record(ana, Sample(meters: 50), s_now);
        LiveSample? keptBefore = session.Find(ana)!.Last;
        session.Prepare();
        session.SetReady(ana, ready: true);
        LiveProblem started = session.Start(s_now);
        session.Record(eva, Sample(meters: 3, started: true), s_now.AddSeconds(4));
        LiveSessionView counting = session.View(s_now.AddSeconds(5));
        session.Advance(s_now.AddSeconds(10));
        LivePhase racing = session.Phase;
        session.Record(ana, Sample(meters: 500, elapsedMs: 95_000, finished: true, progress: 1), s_now.AddSeconds(105));
        LivePhase oneLeft = session.Phase;
        session.Record(eva, Sample(meters: 500, elapsedMs: 99_000, finished: true, progress: 1), s_now.AddSeconds(109));

        Assert.Equal(LiveProblem.None, beforePreparing);
        Assert.Null(keptBefore);
        Assert.Equal(LiveProblem.None, started);
        Assert.Equal((LivePhase.Countdown, LiveView.Race, s_now.AddSeconds(10)), (counting.Phase, counting.View, counting.StartsAt));
        Assert.True(session.Find(eva)!.FalseStart);
        Assert.False(session.Find(ana)!.FalseStart);
        Assert.Equal(LivePhase.Racing, racing);
        Assert.Equal(LivePhase.Racing, oneLeft);
        Assert.Equal(LivePhase.HeatDone, session.Phase);
        HeatResult result = Assert.Single(session.Results);
        Assert.Equal(["Ana", "La Rayo"], result.Places.Select(place => place.Name));
        Assert.Equal([1, 2], result.Places.Select(place => place.Position));
        Assert.Equal(LiveView.Between, session.View(s_now.AddSeconds(110)).View);
    }

    [Fact]
    public void InTheRace_TheLeaderGoesFirst_WithTheGapOfTheOthersInMeters_AndWhoIsSilentHasNoSignal()
    {
        LiveSession session = Open(LiveMode.Together);
        (Guid ana, Guid eva) = (Guid.NewGuid(), Guid.NewGuid());
        session.Join(ana, "Ana", null, null, s_now);
        session.Join(eva, "Eva", null, null, s_now);
        session.Start(s_now);
        session.Advance(s_now.AddSeconds(10));

        session.Record(ana, Sample(meters: 180, progress: 0.36), s_now.AddSeconds(50));
        session.Record(eva, Sample(meters: 200, progress: 0.4), s_now.AddSeconds(50));
        LiveSessionView view = session.View(s_now.AddSeconds(57));

        Assert.Equal(["Eva", "Ana"], view.Athletes.Select(row => row.Athlete.Name));
        Assert.Equal([1, 2], view.Athletes.Select(row => row.Position));
        Assert.Equal([2, 1], view.Athletes.Select(row => row.Athlete.Lane));
        Assert.Equal([null, 20], view.Athletes.Select(row => row.GapMeters));
        Assert.All(view.Athletes, row => Assert.False(row.Signal));
    }

    [Fact]
    public void ByHeats_PeopleFillTheLanes_TheCoachMovesThemOrSharesThemOutByCategory_AndNobodyRacedMoves()
    {
        LiveSession session = Open(LiveMode.Heats, lanes: 2);
        Guid[] people = [.. Enumerable.Range(0, 5).Select(_ => Guid.NewGuid())];
        (Sex Sex, string Band)[] groups = [(Sex.Male, "40-49"), (Sex.Female, "30-39"), (Sex.Male, "40-49"), (Sex.Female, "30-39"), (Sex.Female, "30-39")];
        for (int index = 0; index < people.Length; index++)
        {
            session.Join(people[index], $"P{index}", groups[index].Sex, groups[index].Band, s_now.AddSeconds(index));
        }

        int[] joined = [.. people.Select(person => session.Find(person)!.Heat)];
        LiveProblem overfull = session.AssignHeats([(people[4], 1)]);
        LiveProblem byCategory = session.AutoHeats(byCategory: true);
        int[] shared = [.. people.Select(person => session.Find(person)!.Heat)];
        session.Start(s_now);
        session.Advance(s_now.AddSeconds(10));
        session.FinishHeat();
        LiveProblem moveRaced = session.AssignHeats([(people[1], 3)]);
        LiveProblem next = session.NextHeat();

        Assert.Equal([1, 1, 2, 2, 3], joined);
        Assert.Equal(LiveProblem.InvalidHeats, overfull);
        Assert.Equal(LiveProblem.None, byCategory);
        Assert.Equal([3, 1, 3, 1, 2], shared);
        Assert.Equal(LiveProblem.InvalidHeats, moveRaced);
        Assert.Equal(LiveProblem.None, next);
        Assert.Equal((2, LivePhase.Waiting), (session.CurrentHeat, session.Phase));
        Assert.All(Assert.Single(session.Results).Places, place => Assert.Equal(0, place.Position));
    }

    [Fact]
    public void Free_ShowsOnlyWhoIsTrainingNow_InCardsBeyondTwelve_AndClosesWithItsWod()
    {
        LiveSession session = Open(LiveMode.Free);
        Guid gone = Guid.NewGuid();
        session.Join(gone, "Se fue", null, null, s_now);
        session.Record(gone, Sample(meters: 100), s_now);
        for (int index = 0; index < 13; index++)
        {
            Guid athlete = Guid.NewGuid();
            session.Join(athlete, $"A{index}", null, null, s_now);
            session.Record(athlete, Sample(meters: 100), s_now.AddMinutes(1));
        }

        LiveSessionView busy = session.View(s_now.AddMinutes(1).AddSeconds(2));
        LiveProblem start = session.Start(s_now);
        session.Advance(s_now.AddHours(2));

        Assert.Equal(13, busy.Athletes.Count);
        Assert.DoesNotContain(busy.Athletes, row => row.Athlete.Name == "Se fue");
        Assert.Equal(LiveView.Cards, busy.View);
        Assert.Equal(LiveProblem.WrongPhase, start);
        Assert.Equal(LivePhase.Closed, session.Phase);
        Assert.Equal(LiveView.Podium, session.View(s_now.AddHours(2)).View);
        Assert.Equal(LiveProblem.Closed, session.Join(Guid.NewGuid(), "Tarde", null, null, s_now.AddHours(2)));
    }

    [Fact]
    public void ASampleWithImpossibleNumbers_IsRefused()
    {
        Assert.Empty(Sample(meters: 500).Problems());
        Assert.Equal(["segment", "work", "progress"], (Sample(meters: -1, progress: 1.5) with { SegmentIndex = 3, SegmentCount = 3 }).Problems());
        Assert.Equal(["station"], (Sample(meters: 0) with { Machine = null, Station = new string('x', 41) }).Problems());
        Assert.Equal(["progress"], (Sample(meters: 500) with { SegmentShare = 1.2 }).Problems());
        Assert.Equal(["progress"], (Sample(meters: 500) with { SegmentShare = double.NaN }).Problems());
        Assert.Empty((Sample(meters: 500) with { SegmentShare = 0.4 }).Problems());
    }

    [Fact]
    public void TheScreenGetsTheWodsPieces_InOrder_WithHowLongEachUsuallyTakes()
    {
        Wod wod = Wod.Plan(
            Guid.NewGuid(),
            DateOnly.FromDateTime(s_now.UtcDateTime),
            s_now.AddHours(-1),
            s_now.AddHours(1),
            new WodInput("Híbrido", null, ResultScoring.ForTime, true, null,
            [
                new WodSegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 1000),
                new WodSegmentInput(null, "Burpees", SegmentTargetKind.Repetitions, 20, Movement: "burpee"),
                new WodSegmentInput(null, "Correr", SegmentTargetKind.Meters, 400, Movement: "run"),
                new WodSegmentInput(ErgMachine.Bike, null, SegmentTargetKind.Time, 120_000),
            ], WodKind.Extra),
            Guid.NewGuid(),
            s_now.AddHours(-1));

        LiveSession session = LiveSession.Open(wod, LiveMode.Together, 8, Guid.NewGuid(), s_now);
        IReadOnlyList<LivePiece> pieces = session.View(s_now).Wod.Pieces;

        Assert.Equal([ErgMachine.Row, null, null, ErgMachine.Bike], pieces.Select(piece => piece.Machine));
        Assert.Equal([null, "burpee", "run", null], pieces.Select(piece => piece.Movement));
        Assert.Equal([240_000, 60_000, 120_000, 120_000], pieces.Select(piece => piece.EstimateMs));
    }

    [Fact]
    public void AScreenCode_WorksOnceForAFewMinutes_TypedAnyHow_AndItsTokenThenWatchesThatSessionOnly()
    {
        FakeTimeProvider clock = new(s_now);
        LiveScreens screens = new(clock);
        Guid session = Guid.NewGuid();
        (string code, string token, _) = screens.Start()!.Value;
        (string lateCode, string lateToken, _) = screens.Start()!.Value;

        ScreenState? waiting = screens.Find(token);
        ScreenView? wrong = screens.Pair("ZZZZ-ZZZZ", session);
        ScreenView? paired = screens.Pair($" {code[..4].ToLowerInvariant()}-{code[4..]} ", session);
        ScreenView? again = screens.Pair(code, Guid.NewGuid());
        clock.Advance(LiveScreens.CodeLifetime);
        ScreenState? watching = screens.Find(token);
        ScreenView? expired = screens.Pair(lateCode, session);
        bool disconnected = screens.Disconnect(session, paired!.Id);

        Assert.Equal((code, null), (waiting!.Code, waiting.SessionId));
        Assert.Null(wrong);
        Assert.NotNull(paired);
        Assert.Null(again);
        Assert.Equal(session, watching!.SessionId);
        Assert.Null(expired);
        Assert.Null(screens.Find(lateToken));
        Assert.True(disconnected);
        Assert.Null(screens.Find(token));
        Assert.Null(screens.Find("not-a-token"));
    }

    private static LiveSession Open(LiveMode mode, int lanes = 8)
    {
        Wod wod = Wod.Plan(
            Guid.NewGuid(),
            DateOnly.FromDateTime(s_now.UtcDateTime),
            s_now.AddHours(-1),
            s_now.AddHours(1),
            new WodInput("500 m", null, ResultScoring.ForTime, true, null, [new WodSegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, 500)], WodKind.Extra),
            Guid.NewGuid(),
            s_now.AddHours(-1));
        return LiveSession.Open(wod, mode, lanes, Guid.NewGuid(), s_now);
    }

    private static LiveSample Sample(int meters, int elapsedMs = 10_000, bool finished = false, double progress = 0.1, bool started = true)
        => new(started, finished, ErgMachine.Row, 0, 1, null, elapsedMs, meters, 0, 110_000, 200, 28, 150, 3, progress, false);
}
