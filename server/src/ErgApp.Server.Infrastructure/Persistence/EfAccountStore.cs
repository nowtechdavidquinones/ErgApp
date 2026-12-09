using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Inbox;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Notifications;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfAccountStore(ErgAppDbContext database) : IAccountStore
{
    public Task<UserAccount?> FindUserAsync(Guid userId, CancellationToken cancellationToken)
        => database.Set<UserAccount>().FirstOrDefaultAsync(user => user.Id == userId, cancellationToken);

    public Task<UserAccount?> FindUserByEmailAsync(EmailAddress email, CancellationToken cancellationToken)
        => database.Set<UserAccount>().FirstOrDefaultAsync(user => user.Email == email, cancellationToken);

    public Task<Box?> FindBoxAsync(Guid boxId, CancellationToken cancellationToken)
        => database.Set<Box>().FirstOrDefaultAsync(box => box.Id == boxId, cancellationToken);

    public Task<Box?> FindBoxByJoinCodeAsync(string code, CancellationToken cancellationToken)
        => database.Set<Box>().FirstOrDefaultAsync(box => box.JoinCode == code, cancellationToken);

    public Task<bool> AnyBoxAsync(CancellationToken cancellationToken) => database.Set<Box>().AnyAsync(cancellationToken);

    public async Task<IReadOnlyList<Box>> BoxesAsync(CancellationToken cancellationToken)
        => await database.Set<Box>().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UserAccount>> PlatformAdminsAsync(CancellationToken cancellationToken)
        => await database.Set<UserAccount>().Where(user => user.IsPlatformAdmin).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BoxMember>> MembersOfAsync(Guid boxId, CancellationToken cancellationToken)
    {
        return await database.Set<Membership>()
            .Where(membership => membership.BoxId == boxId)
            .Join(database.Set<UserAccount>(), membership => membership.UserId, user => user.Id, (membership, user) => new BoxMember(membership, user))
            .ToListAsync(cancellationToken);
    }

    public Task<Membership?> FindMembershipAsync(Guid boxId, Guid userId, CancellationToken cancellationToken)
        => database.Set<Membership>().FirstOrDefaultAsync(membership => membership.BoxId == boxId && membership.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<BoxMembership>> MembershipsOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await database.Set<Membership>()
            .Where(membership => membership.UserId == userId)
            .Join(database.Set<Box>(), membership => membership.BoxId, box => box.Id, (membership, box) => new BoxMembership(box, membership))
            .ToListAsync(cancellationToken);
    }

    public Task<Session?> FindSessionAsync(Guid sessionId, CancellationToken cancellationToken)
        => database.Set<Session>().FirstOrDefaultAsync(session => session.Id == sessionId, cancellationToken);

    public Task<Session?> FindSessionByRefreshHashAsync(string refreshTokenHash, CancellationToken cancellationToken)
        => database.Set<Session>().FirstOrDefaultAsync(
            session => session.RefreshTokenHash == refreshTokenHash || session.PreviousRefreshTokenHash == refreshTokenHash,
            cancellationToken);

    public async Task<IReadOnlyList<Session>> SessionsOfAsync(Guid userId, CancellationToken cancellationToken)
        => await database.Set<Session>().Where(session => session.UserId == userId && session.RevokedAt == null).ToListAsync(cancellationToken);

    public void Add(UserAccount user) => database.Add(user);

    public void Add(Box box) => database.Add(box);

    public void Add(Membership membership) => database.Add(membership);

    public void Add(Session session) => database.Add(session);

    public void Add(AuditEntry entry) => database.Add(entry);

    public void Add(Notification notification) => database.Add(notification);

    public Task<AthleteProfile?> FindProfileAsync(Guid userId, CancellationToken cancellationToken)
        => database.Set<AthleteProfile>().FirstOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<AthleteProfile>> ProfilesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        => await database.Set<AthleteProfile>().AsNoTracking().Where(profile => userIds.Contains(profile.UserId)).ToListAsync(cancellationToken);

    public void Add(AthleteProfile profile) => database.Add(profile);

    public void Add(PasswordResetCode code) => database.Add(code);

    public async Task<IReadOnlyList<PasswordResetCode>> ResetCodesOfAsync(Guid userId, CancellationToken cancellationToken)
        => await database.Set<PasswordResetCode>().Where(code => code.UserId == userId).ToListAsync(cancellationToken);

    public void Remove(Membership membership) => database.Remove(membership);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);

    public async Task ForgetUserAsync(UserAccount user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        List<Guid> owned = await database.Set<Contest>().Where(contest => contest.OwnerId == user.Id).Select(contest => contest.Id).ToListAsync(cancellationToken);
        foreach (WorkoutResult result in await database.Set<WorkoutResult>()
            .Where(result => result.ContestId != null && owned.Contains(result.ContestId.Value) && result.UserId != user.Id)
            .ToListAsync(cancellationToken))
        {
            result.LeaveContest();
        }

        database.RemoveRange(await database.Set<ContestMember>().Where(member => member.UserId == user.Id).ToListAsync(cancellationToken));
        database.RemoveRange(await database.Set<Domain.Challenges.ChallengeMember>().Where(member => member.UserId == user.Id).ToListAsync(cancellationToken));
        database.RemoveRange(await database.Set<ResultLike>().Where(like => like.UserId == user.Id).ToListAsync(cancellationToken));
        database.RemoveRange(await database.Set<Domain.Concept2.Concept2Link>().Where(link => link.UserId == user.Id).ToListAsync(cancellationToken));
        database.RemoveRange(await database.Set<Domain.Concept2.Concept2LinkRequest>().Where(request => request.UserId == user.Id).ToListAsync(cancellationToken));
        database.RemoveRange(await database.Set<Domain.Plans.PlanEnrollment>().Where(enrollment => enrollment.UserId == user.Id).ToListAsync(cancellationToken));
        database.RemoveRange(await database.Set<Notice>().Where(notice => notice.UserId == user.Id || notice.ActorId == user.Id).ToListAsync(cancellationToken));
        database.Remove(user);
    }
}
