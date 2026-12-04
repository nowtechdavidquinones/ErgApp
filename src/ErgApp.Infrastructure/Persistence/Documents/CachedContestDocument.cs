using ErgApp.Application.Cloud;

namespace ErgApp.Infrastructure.Persistence.Documents;

/// <summary>A contest between friends kept on the phone; what may be missing goes last with a default.</summary>
internal sealed record CachedContestDocument(
    Guid Id,
    string Code,
    string Title,
    CloudWodAttempts Attempts,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    bool IsMine,
    int MemberCount,
    string? Description = null,
    WorkoutPlanDocument? Plan = null,
    bool? IsShared = null,
    string? Invite = null,
    DateTimeOffset? InviteExpiresAt = null)
{
    public static CachedContestDocument From(CloudContest contest) => new(
        contest.Id, contest.Code, contest.Title, contest.Attempts, contest.OpensAt, contest.ClosesAt, contest.IsMine, contest.MemberCount, contest.Description,
        contest.Plan is null ? null : WorkoutPlanMapper.ToDocument(contest.Plan),
        contest.IsShared ? true : null,
        contest.Invite,
        contest.InviteExpiresAt);

    public CloudContest ToContest() => new(
        Id, Code, Title, Description, Attempts, OpensAt, ClosesAt, IsMine, MemberCount,
        Plan is null ? null : WorkoutPlanMapper.ToPlan(Plan))
    {
        IsShared = IsShared == true,
        Invite = Invite,
        InviteExpiresAt = InviteExpiresAt,
    };
}
