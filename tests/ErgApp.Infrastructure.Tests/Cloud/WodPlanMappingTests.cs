using ErgApp.Application.Cloud;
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
            new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, RestAfterMs: 60_000, TargetStrokeRate: 26, Note: "Suave"),
            new WodSegmentDto(ResultMachines.Bike, null, ResultTargets.Calories, 20),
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
        Assert.Equal((MachineType.RowErg, 26, "Suave", TimeSpan.FromMinutes(1)), (row.Machine!.Value, row.TargetStrokeRate!.Value, row.Notes!, row.RestAfter));
        Assert.True(plan.OneRound[0].Segment.IsManual);
        Assert.Equal(TransitionTiming.Included, plan.TransitionTiming);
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
    public void AnAmrap_KeepsItsCap_AndAWodTheAppCannotRun_HasNoPlan()
    {
        CloudWod amrap = WodPlanMapping.ToWod(Ladder(scoring: ResultScorings.Amrap));
        CloudWod open = WodPlanMapping.ToWod(Ladder([new WodSegmentDto(null, "Burpees", ResultTargets.None, 0), new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500)]));

        Assert.Equal(TimeSpan.FromMinutes(10), amrap.Plan!.Scoring.TimeCap);
        Assert.Null(open.Plan);
    }

    [Fact]
    public async Task TheLastWods_AreKeptOnThePhone_WithTheirPlans()
    {
        SqliteWodCache cache = new(new SqliteDatabase(_file.Options), new FakeTimeProvider());
        CloudWod wod = WodPlanMapping.ToWod(Ladder());

        await cache.SaveAsync(wod.BoxId, [wod], CancellationToken.None);
        CloudWod kept = Assert.Single(await cache.LoadAsync(wod.BoxId, CancellationToken.None));

        Assert.Equal((wod.Id, wod.Title, wod.ClosesAt, wod.Attempts), (kept.Id, kept.Title, kept.ClosesAt, kept.Attempts));
        Assert.Equal(wod.Plan!.OneRound.Count, kept.Plan!.OneRound.Count);
        Assert.Empty(await cache.LoadAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public void AWorkoutDoneForAWod_KeepsItsLink()
    {
        CompletedWorkout workout = StoredWorkouts.ForTime(s_opens).DoneFor(new WodLink(Guid.NewGuid(), Guid.NewGuid(), "Escalera"));

        CompletedWorkout read = CompletedWorkoutSerializer.Deserialize(CompletedWorkoutSerializer.Serialize(workout));

        Assert.Equal(workout.Wod, read.Wod);
    }

    public void Dispose() => _file.Dispose();
}
