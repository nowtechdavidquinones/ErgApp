using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1.Contests;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Cloud;
using ErgApp.Infrastructure.Persistence;
using ErgApp.Infrastructure.Persistence.Documents;
using ErgApp.Infrastructure.Tests.Persistence;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Infrastructure.Tests.Cloud;

public sealed class WodPlanMappingTests : IDisposable
{
    private static readonly DateTimeOffset s_opens = new(2026, 12, 1, 6, 0, 0, TimeSpan.Zero);
    private readonly TemporaryDatabase _file = new();

    private static WodResponse Ladder(IReadOnlyList<WodSegmentDto>? segments = null, string scoring = ResultScorings.ForTime) => new(
        Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 12, 1), "Escalera", "Ritmo de 2k", scoring, true, scoring == ResultScorings.Amrap ? 600_000 : null,
        segments ??
        [
            new WodSegmentDto(null, "Correr", ResultTargets.Meters, 400),
            new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, RestAfterMs: 60_000, TargetStrokeRate: 26, Note: "Suave", StrokeRateCap: 30, PaceKind: PaceKinds.FromBest2K, PaceMs: 4_000, PaceMarginMs: 2_000),
            new WodSegmentDto(ResultMachines.Bike, null, ResultTargets.Calories, 20, PaceKind: PaceKinds.Fixed, PaceMs: 125_300, PaceMarginMs: 3_000),
        ],
        s_opens, s_opens.AddDays(1), WodKinds.Daily, WodAttemptRules.First);

    [Fact]
    public void TheCoachsWod_BecomesThePlanTheAppRuns_InTheSameOrder()
    {
        WodResponse response = Ladder();

        CloudWod wod = WodPlanMapping.ToWod(response);

        Assert.Equal((CloudWodKind.Daily, CloudWodAttempts.First), (wod.Kind, wod.Attempts));
        WorkoutPlan plan = wod.Plan!;
        Assert.Equal(new WorkoutPlanId(response.Id), plan.Id);
        Assert.Equal(3, plan.OneRound.Count);
        WorkoutSegment row = plan.OneRound[1].Segment;
        Assert.Equal((MachineType.RowErg, 26, 30, "Suave", TimeSpan.FromMinutes(1)), (row.Machine!.Value, row.TargetStrokeRate!.Value, row.StrokeRateCap!.Value, row.Notes!, row.RestAfter));
        Assert.True(plan.OneRound[0].Segment.IsManual);
        Assert.Equal(TransitionTiming.Included, plan.TransitionTiming);
        Assert.Equal(PaceTarget.FromBest2K(TimeSpan.FromSeconds(4)), row.PaceTarget);
        Assert.Equal(PaceTarget.Fixed(TimeSpan.FromSeconds(125.3), TimeSpan.FromSeconds(3)), plan.OneRound[2].Segment.PaceTarget);
    }

    [Fact]
    public void ATargetPaceThisAppDoesNotKnow_IsLeftOut_AndTheWodStillRuns()
    {
        WodResponse response = Ladder([new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, PaceKind: "zona-3", PaceMs: 120_000)]);

        WorkoutPlan plan = WodPlanMapping.ToWod(response).Plan!;

        Assert.Null(plan.OneRound[0].Segment.PaceTarget);
    }

    [Fact]
    public void ATargetPower_TravelsBothWays_AndOneThisAppDoesNotKnowIsLeftOut()
    {
        WodResponse response = Ladder(
        [
            new WodSegmentDto(ResultMachines.Bike, null, ResultTargets.Time, 300_000, PowerKind: PowerKinds.FromFtp, PowerValue: 88, PowerMarginPercent: 6),
            new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, PowerKind: PowerKinds.Watts, PowerValue: 240),
            new WodSegmentDto(ResultMachines.Ski, null, ResultTargets.Meters, 500, PowerKind: "zona-4", PowerValue: 240),
            new WodSegmentDto(ResultMachines.Ski, null, ResultTargets.Meters, 500, PowerKind: PowerKinds.Watts, PowerValue: 9_999),
            new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, PaceKind: PaceKinds.Fixed, PaceMs: 115_000, PowerKind: PowerKinds.Watts, PowerValue: 240),
        ]);

        WorkoutPlan plan = WodPlanMapping.ToWod(response).Plan!;
        WodRequest back = WodPlanMapping.ToRequest(new WodDraft(response.Day, response.Title, response.Description, CloudWodKind.Daily, CloudWodAttempts.Best, null, null, plan));

        Assert.Equal(
            [PowerTarget.FromFtp(88, 6), PowerTarget.Fixed(240), null, null, null],
            plan.OneRound.Select(planned => planned.Segment.PowerTarget));
        Assert.Equal(PaceTarget.Fixed(TimeSpan.FromSeconds(115)), plan.OneRound[4].Segment.PaceTarget);
        Assert.Equal((PowerKinds.FromFtp, 88, 6), (back.Segments[0].PowerKind, back.Segments[0].PowerValue, back.Segments[0].PowerMarginPercent));
        Assert.Equal((PowerKinds.Watts, 240, 5), (back.Segments[1].PowerKind, back.Segments[1].PowerValue, back.Segments[1].PowerMarginPercent));
        Assert.All(back.Segments.Skip(2), segment => Assert.Null(segment.PowerKind));
    }

    [Fact]
    public void ThePlanACoachPicks_GoesToTheServer_AsTheSameWod()
    {
        WodResponse ladder = Ladder();
        WorkoutPlan plan = WodPlanMapping.ToWod(ladder).Plan!;
        WodDraft draft = new(new DateOnly(2026, 12, 2), "Escalera", "Ritmo de 2k", CloudWodKind.Extra, CloudWodAttempts.First, s_opens, s_opens.AddHours(3), plan);

        WodRequest request = WodPlanMapping.ToRequest(draft);

        Assert.Equal(ladder.Segments, request.Segments);
        Assert.Equal((ResultScorings.ForTime, true, (int?)null), (request.Scoring, request.TransitionsIncluded, request.TimeCapMs));
        Assert.Equal((WodKinds.Extra, WodAttemptRules.First), (request.Kind, request.Attempts));
        Assert.Equal((s_opens, s_opens.AddHours(3)), (request.OpensAt!.Value, request.ClosesAt!.Value));
    }

    [Fact]
    public void AWodWithoutMachines_RunsWithItsMovementsRepetitionsAndLoads_AndGoesBackTheSame()
    {
        WodResponse hybrid = Ladder(
        [
            new WodSegmentDto(null, "Snatch", ResultTargets.Repetitions, 5, Movement: "snatch", LoadKg: 42.5),
            new WodSegmentDto(null, "Toes to bar", ResultTargets.Repetitions, 10, Movement: "toes_to_bar"),
            new WodSegmentDto(null, "Algo nuevo", ResultTargets.Repetitions, 8, Movement: "movimiento_del_futuro"),
        ], ResultScorings.Amrap);

        WorkoutPlan plan = WodPlanMapping.ToWod(hybrid).Plan!;
        WodRequest back = WodPlanMapping.ToRequest(new WodDraft(new DateOnly(2026, 12, 2), "Snatch + T2B", null, CloudWodKind.Extra, CloudWodAttempts.Best, null, null, plan));

        Assert.False(plan.UsesMachines);
        Assert.Equal(new RepsTarget(5), plan.Segments[0].Target);
        Assert.Equal(("snatch", 42.5), (((ManualActivity)plan.Segments[0].Activity).Movement, plan.Segments[0].LoadKilograms));
        Assert.Null(((ManualActivity)plan.Segments[2].Activity).Movement);
        Assert.Equal(hybrid.Segments.Take(2), back.Segments.Take(2));
    }

    [Fact]
    public void AnAmrap_KeepsItsCap_AndAWodTheAppCannotRun_HasNoPlan()
    {
        CloudWod amrap = WodPlanMapping.ToWod(Ladder(scoring: ResultScorings.Amrap));
        CloudWod open = WodPlanMapping.ToWod(Ladder([new WodSegmentDto(null, "Burpees", ResultTargets.None, 0), new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500)]));

        Assert.Equal(TimeSpan.FromMinutes(10), amrap.Plan!.Scoring.TimeCap);
        Assert.Null(open.Plan);
    }

    [Fact]
    public async Task TheLastWods_AreKeptOnThePhone_WithTheirPlans_EvenWithoutNotes()
    {
        SqliteWodCache cache = new(new SqliteDatabase(_file.Options), new FakeTimeProvider());
        CloudWod wod = WodPlanMapping.ToWod(Ladder());
        CloudWod withoutNotes = WodPlanMapping.ToWod(Ladder() with { Description = null, BoxId = wod.BoxId });

        await cache.SaveAsync(wod.BoxId, [wod, withoutNotes], CancellationToken.None);
        IReadOnlyList<CloudWod> both = await cache.LoadAsync(wod.BoxId, CancellationToken.None);
        CloudWod kept = both[0];

        Assert.Equal((wod.Id, wod.Title, wod.ClosesAt, wod.Attempts), (kept.Id, kept.Title, kept.ClosesAt, kept.Attempts));
        Assert.Equal(wod.Plan!.OneRound.Count, kept.Plan!.OneRound.Count);
        Assert.Null(both[1].Description);
        Assert.Empty(await cache.LoadAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public void AWorkoutDoneForAWod_KeepsItsLink()
    {
        CompletedWorkout workout = StoredWorkouts.ForTime(s_opens).DoneFor(new WodLink(Guid.NewGuid(), Guid.NewGuid(), "Escalera"));

        CompletedWorkout read = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(workout));

        Assert.Equal(workout.Wod, read.Wod);
    }

    [Fact]
    public async Task ASharedWorkout_KeepsItsLinkForItsCreator_OnThePhoneToo_AndItsWorkoutIsBorrowed()
    {
        WodResponse ladder = Ladder();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        ContestResponse response = new(Guid.NewGuid(), string.Empty, "Escalera", null, ladder.Scoring, ladder.TransitionsIncluded, null, ladder.Segments, now, now.AddDays(7), WodAttemptRules.Best, true, 1,
            IsShared: true, Invite: "ABCDEFGHJKMN", InviteExpiresAt: now.AddHours(24));
        CloudContest shared = WodPlanMapping.ToContest(response);
        CloudContest older = WodPlanMapping.ToContest(response with { IsShared = false, Invite = null, InviteExpiresAt = null });
        SqliteContestCache cache = new(new SqliteDatabase(_file.Options), new FakeTimeProvider());
        Guid me = Guid.NewGuid();
        Uri server = new("https://splitbox.example.com/");

        await cache.SaveAsync(me, [shared], CancellationToken.None);
        CloudContest kept = Assert.Single(await cache.LoadAsync(me, CancellationToken.None));
        ShareWorkoutRequest request = WodPlanMapping.ToShareRequest(StoredWorkouts.ForTime(now).Plan);

        Assert.Equal((true, "ABCDEFGHJKMN"), (shared.IsShared, shared.Invite));
        Assert.Equal(new Uri("https://splitbox.example.com/s/ABCDEFGHJKMN"), shared.LinkAt(server, now));
        Assert.Null(shared.LinkAt(server, now.AddHours(25)));
        Assert.Null(older.LinkAt(server, now));
        Assert.False(older.IsShared);
        Assert.True(shared.Plan!.IsBorrowed);
        Assert.Equal((true, "ABCDEFGHJKMN", response.InviteExpiresAt), (kept.IsShared, kept.Invite, kept.InviteExpiresAt));
        Assert.True(kept.Plan!.IsBorrowed);
        Assert.Equal(StoredWorkouts.ForTime(now).Plan.Name, request.Title);
        Assert.NotEmpty(request.Segments);
    }

    [Fact]
    public void ABorrowedWorkout_StaysBorrowed_WhenKept_Copied_OrStoredWithoutTheMarkByAnOlderVersion()
    {
        WorkoutPlan mine = StoredWorkouts.ForTime(s_opens).Plan;
        WorkoutPlan borrowed = WodPlanMapping.ToWod(Ladder()).Plan!;

        CompletedWorkout keptMine = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_opens)));
        string stored = System.Text.Json.JsonSerializer.Serialize(WorkoutPlanMapper.ToDocument(borrowed), PersistenceJsonContext.Default.WorkoutPlanDocument);
        WorkoutPlan Read(string json) => WorkoutPlanMapper.ToPlan(System.Text.Json.JsonSerializer.Deserialize(json, PersistenceJsonContext.Default.WorkoutPlanDocument)!);

        Assert.False(mine.IsBorrowed);
        Assert.True(borrowed.IsBorrowed);
        Assert.True(borrowed.CopyAs(WorkoutPlanId.New(), "Mía").IsBorrowed);
        Assert.False(keptMine.Plan.IsBorrowed);
        Assert.Contains("\"borrowed\":true", stored, StringComparison.Ordinal);
        Assert.True(Read(stored).IsBorrowed);
        Assert.False(Read(stored.Replace(",\"borrowed\":true", string.Empty, StringComparison.Ordinal)).IsBorrowed);
        Assert.DoesNotContain("borrowed", CompletedWorkoutSerializer.Serialize(StoredWorkouts.ForTime(s_opens)), StringComparison.Ordinal);
        Assert.True(WorkoutSharing.CanShare(mine));
        Assert.False(WorkoutSharing.CanShare(borrowed));
        Assert.False(WorkoutSharing.CanShare(mine, StoredWorkouts.ForTime(s_opens).DoneFor(new ContestLink(Guid.NewGuid(), "Duelo"))));
    }

    [Fact]
    public async Task AContest_RunsLikeAWod_IsKeptOnThePhone_AndAWorkoutDoneForItKeepsItsLink()
    {
        WodResponse ladder = Ladder();
        ContestResponse response = new(Guid.NewGuid(), "ABCD2345", "Duelo", null, ladder.Scoring, ladder.TransitionsIncluded, null, ladder.Segments, s_opens, s_opens.AddDays(2), WodAttemptRules.First, true, 3);
        CloudContest contest = WodPlanMapping.ToContest(response);
        SqliteContestCache cache = new(new SqliteDatabase(_file.Options), new FakeTimeProvider());
        Guid me = Guid.NewGuid();
        CompletedWorkout workout = StoredWorkouts.ForTime(s_opens).DoneFor(new ContestLink(contest.Id, contest.Title));

        await cache.SaveAsync(me, [contest], CancellationToken.None);
        CloudContest kept = Assert.Single(await cache.LoadAsync(me, CancellationToken.None));
        ContestRequest request = WodPlanMapping.ToRequest(new ContestDraft("Duelo", null, CloudWodAttempts.First, s_opens, s_opens.AddDays(2), contest.Plan!));
        CompletedWorkout read = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(workout));

        Assert.Equal((3, CloudWodAttempts.First, true), (contest.Plan!.OneRound.Count, contest.Attempts, contest.IsMine));
        Assert.Equal((contest.Id, contest.Code, contest.Plan.OneRound.Count), (kept.Id, kept.Code, kept.Plan!.OneRound.Count));
        Assert.Equal(ladder.Segments, request.Segments);
        Assert.Equal(WodAttemptRules.First, request.Attempts);
        Assert.Equal(workout.Contest, read.Contest);
        Assert.Null(read.Wod);
        Assert.Empty(await cache.LoadAsync(Guid.NewGuid(), CancellationToken.None));
    }

    public void Dispose() => _file.Dispose();
}
