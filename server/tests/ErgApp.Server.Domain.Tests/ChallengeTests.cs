using ErgApp.Server.Domain.Challenges;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Domain.Tests;

public sealed class ChallengeTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 20, 18, 0, 0, TimeSpan.Zero);

    private static ChallengeInput November(ChallengeMetric metric = ChallengeMetric.Meters, ChallengeMachines machines = ChallengeMachines.All)
        => new("Noviembre 100 km", null, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), metric, machines, 100_000);

    [Fact]
    public void OnlyTheChallengesMachines_AddUp_InItsMetric()
    {
        Challenge rowAndSki = Challenge.Open(Guid.NewGuid(), November(machines: ChallengeMachines.Row | ChallengeMachines.Ski), Guid.NewGuid(), s_now);
        Challenge calories = Challenge.Open(Guid.NewGuid(), November(ChallengeMetric.Calories), Guid.NewGuid(), s_now);
        WorkoutResult result = WorkoutResult.Record(Guid.NewGuid(), Guid.NewGuid(), null, new ResultInput("Tres", ResultOrigin.Monitor, ResultScoring.Free, false, 0, false, s_now,
        [
            new SegmentInput(ErgMachine.Row, null, SegmentTargetKind.None, 0, s_now, TimeSpan.FromMinutes(8), 2000, 120, 26, 200),
            new SegmentInput(ErgMachine.Bike, null, SegmentTargetKind.None, 0, s_now.AddMinutes(9), TimeSpan.FromMinutes(5), 3000, 80, 85, 200),
            new SegmentInput(null, "Burpees", SegmentTargetKind.None, 0, s_now.AddMinutes(15), TimeSpan.FromMinutes(2), 0, 0, 0, 0),
        ]), s_now.AddHours(1));

        Assert.Equal(2000, result.Segments.Sum(rowAndSki.ValueOf));
        Assert.Equal(200, result.Segments.Sum(calories.ValueOf));
    }

    [Fact]
    public void AChallengeNeedsDaysInOrderAMachineAndASensibleGoal()
    {
        Assert.Empty(Challenge.Problems(November()));
        Assert.Contains("days", Challenge.Problems(November() with { LastDay = new DateOnly(2026, 10, 1) }));
        Assert.Contains("machines", Challenge.Problems(November(machines: ChallengeMachines.None)));
        Assert.Contains("goal", Challenge.Problems(November() with { Goal = 0 }));
        Assert.Contains("days", Challenge.Problems(November() with { LastDay = new DateOnly(2027, 12, 31) }));
    }
}
