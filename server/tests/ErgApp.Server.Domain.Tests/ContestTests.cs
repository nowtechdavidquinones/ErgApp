using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Domain.Tests;

public sealed class ContestTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid s_ana = Guid.NewGuid();

    private static WodInput Duel(WodAttempts attempts = WodAttempts.Best, int meters = 2000) => new(
        "Duelo 2k", null, ResultScoring.ForTime, false, null, [new WodSegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, meters)], Attempts: attempts);

    private static Contest Create() => Contest.Create(s_ana, "ABCD2345", s_now, s_now.AddDays(1), Duel(), s_now);

    [Fact]
    public void ItsCreator_IsInIt_AndCannotLeave_WhileAFriendCan()
    {
        Contest contest = Create();
        Guid bea = Guid.NewGuid();

        bool joined = contest.Join(bea, s_now);
        bool creatorLeft = contest.Leave(s_ana);
        bool beaLeft = contest.Leave(bea);

        Assert.True(contest.IsOwnedBy(s_ana) && contest.HasMember(s_ana));
        Assert.True(joined);
        Assert.False(creatorLeft);
        Assert.True(beaLeft);
        Assert.False(contest.HasMember(bea));
    }

    [Fact]
    public void ItTakesUpToTwelve_AndJoiningTwiceChangesNothing()
    {
        Contest contest = Create();
        for (int friend = 1; friend < Contest.MaximumMembers; friend++)
        {
            Assert.True(contest.Join(Guid.NewGuid(), s_now));
        }

        Assert.True(contest.Join(s_ana, s_now));
        Assert.False(contest.Join(Guid.NewGuid(), s_now));
        Assert.Equal(Contest.MaximumMembers, contest.Members.Count);
    }

    [Fact]
    public void TheSameWorkout_IsTheSameContest_ButNotWithAnotherDistanceOrRuleForAttempts()
    {
        Contest contest = Create();

        Assert.True(contest.HasSamePlan(Duel() with { Title = "Revancha" }));
        Assert.False(contest.HasSamePlan(Duel(meters: 5000)));
        Assert.False(contest.HasSamePlan(Duel(WodAttempts.First)));
    }

    [Fact]
    public void AWindowShorterThanAQuarterOfAnHour_OrLongerThanAMonth_IsRefused()
    {
        Assert.Contains("window", Contest.Problems(Duel(), s_now, s_now.AddMinutes(10)));
        Assert.Contains("window", Contest.Problems(Duel(), s_now, s_now.AddDays(32)));
        Assert.Empty(Contest.Problems(Duel(), s_now, s_now.AddDays(31)));
    }

    [Fact]
    public void AResult_FollowsIt_OnlyOnTheSameMachineAndDistance()
    {
        Contest contest = Create();
        static ResultInput Done(int meters) => new("Duelo 2k", ResultOrigin.Monitor, ResultScoring.ForTime, false, 1, false, s_now,
            [new SegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, meters, s_now, TimeSpan.FromMinutes(7), meters, 200, 28, 250)]);

        Assert.True(contest.IsFollowedBy(Done(2000)));
        Assert.False(contest.IsFollowedBy(Done(1000)));
        Assert.True(contest.IsOpenAt(s_now) && !contest.IsOpenAt(s_now.AddDays(1)));
    }
}
