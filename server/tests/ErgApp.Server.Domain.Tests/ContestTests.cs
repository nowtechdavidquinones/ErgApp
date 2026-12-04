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

    [Fact]
    public void ASharedWorkout_IsOpenSevenDays_TheBestAttemptCounting_WithALinkForADay()
    {
        Contest shared = Contest.CreateShared(s_ana, "ABCD2345", "ABCDEFGHJKMN", Duel(WodAttempts.First), s_now);

        Assert.True(shared.IsShared);
        Assert.Equal((s_now, s_now.AddDays(7)), (shared.OpensAt, shared.ClosesAt));
        Assert.Equal(WodAttempts.Best, shared.Attempts);
        Assert.Equal(s_now.AddHours(24), shared.InviteExpiresAt);
        Assert.True(shared.Admits("ABCDEFGHJKMN", s_now.AddHours(23)));
        Assert.False(shared.Admits("ABCDEFGHJKMN", s_now.AddHours(24)));
        Assert.False(shared.Admits("ABCDEFGHJKMP", s_now));
        Assert.Equal("ABCDEFGHJKMN", shared.InviteAt(s_now));
        Assert.Null(shared.InviteAt(s_now.AddDays(2)));
        Assert.Equal(50, Contest.MaximumMembers);
    }

    [Fact]
    public void ANewLink_ReplacesTheLastOne_AndNeverOutlastsTheWorkout()
    {
        Contest shared = Contest.CreateShared(s_ana, "ABCD2345", "ABCDEFGHJKMN", Duel(), s_now);

        shared.Renew("PQRSTUVWXYZ2", s_now.AddDays(3));
        bool oldOne = shared.Admits("ABCDEFGHJKMN", s_now.AddDays(3));
        bool newOne = shared.Admits("PQRSTUVWXYZ2", s_now.AddDays(3));
        shared.Renew("PQRSTUVWXYZ3", s_now.AddDays(6).AddHours(12));

        Assert.False(oldOne);
        Assert.True(newOne);
        Assert.Equal(shared.ClosesAt, shared.InviteExpiresAt);
        Assert.Throws<InvalidOperationException>(() => Create().Renew("PQRSTUVWXYZ2", s_now));
        Assert.Throws<InvalidOperationException>(() => shared.Renew("CORTO", s_now));
    }

    [Fact]
    public void ASharedWorkout_KeepsItsSevenDays_AnOrdinaryContestNeedNot()
    {
        Contest shared = Contest.CreateShared(s_ana, "ABCD2345", "ABCDEFGHJKMN", Duel(), s_now);
        Contest ordinary = Create();

        Assert.True(shared.KeepsSharedWindow(s_now, s_now.AddDays(7)));
        Assert.False(shared.KeepsSharedWindow(s_now, s_now.AddDays(8)));
        Assert.True(ordinary.KeepsSharedWindow(s_now, s_now.AddDays(20)));
        Assert.False(ordinary.Admits(ordinary.Code, s_now));
    }
}
