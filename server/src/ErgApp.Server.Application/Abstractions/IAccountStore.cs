using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Notifications;

namespace ErgApp.Server.Application.Abstractions;

/// <summary>Where accounts, boxes, memberships, sessions and the audit are kept. Changes are written together by <see cref="SaveChangesAsync"/>.</summary>
public interface IAccountStore
{
    Task<UserAccount?> FindUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<UserAccount?> FindUserByEmailAsync(EmailAddress email, CancellationToken cancellationToken);

    Task<Box?> FindBoxAsync(Guid boxId, CancellationToken cancellationToken);

    /// <summary>The box whose join code this is, exactly as kept.</summary>
    Task<Box?> FindBoxByJoinCodeAsync(string code, CancellationToken cancellationToken);

    Task<bool> AnyBoxAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Box>> BoxesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<UserAccount>> PlatformAdminsAsync(CancellationToken cancellationToken);

    /// <summary>Everyone in a box with their account, for the box's own members list.</summary>
    Task<IReadOnlyList<BoxMember>> MembersOfAsync(Guid boxId, CancellationToken cancellationToken);

    Task<Membership?> FindMembershipAsync(Guid boxId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<BoxMembership>> MembershipsOfAsync(Guid userId, CancellationToken cancellationToken);

    Task<Session?> FindSessionAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>The session whose current or previous refresh token has this hash.</summary>
    Task<Session?> FindSessionByRefreshHashAsync(string refreshTokenHash, CancellationToken cancellationToken);

    Task<IReadOnlyList<Session>> SessionsOfAsync(Guid userId, CancellationToken cancellationToken);

    void Add(UserAccount user);

    void Add(Box box);

    void Add(Membership membership);

    void Add(Session session);

    void Add(AuditEntry entry);

    /// <summary>Saved with the change that caused it, and sent afterwards.</summary>
    void Add(Notification notification);

    Task<AthleteProfile?> FindProfileAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The profiles of those people that have one.</summary>
    Task<IReadOnlyList<AthleteProfile>> ProfilesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    void Add(AthleteProfile profile);

    void Add(PasswordResetCode code);

    /// <summary>Every email code the account has asked for since then, open or not.</summary>
    Task<IReadOnlyList<PasswordResetCode>> ResetCodesOfAsync(Guid userId, CancellationToken cancellationToken);

    void Remove(Membership membership);

    /// <summary>
    /// Forgets the person: their account and everything that is only theirs (sessions, profile, memberships, results
    /// and the contests they created); their likes and their place in others' contests go; others' results done for
    /// their contests stay, without the contest.
    /// </summary>
    Task ForgetUserAsync(UserAccount user, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record BoxMembership(Box Box, Membership Membership);

public sealed record BoxMember(Membership Membership, UserAccount User);
