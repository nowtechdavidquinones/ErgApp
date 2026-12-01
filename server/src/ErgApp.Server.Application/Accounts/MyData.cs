using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Accounts;

/// <summary>
/// The person's own data (RGPD): everything the server keeps about them, to take away, and forgetting them for good.
/// Forgetting asks for the password and is refused while a box or the platform would be left without anyone to run it.
/// </summary>
public sealed class MyData(IAccountStore accounts, IResultStore results, IPasswordHasher hasher, ISessionCache cache, TimeProvider timeProvider)
{
    private const int ResultsPerPage = 200;

    public async Task<Outcome<DataExport>> ExportAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? user = await accounts.FindUserAsync(caller.UserId, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<DataExport>(AccountError.NotFound);
        }

        List<WorkoutResult> all = [];
        DateTimeOffset? before = null;
        while (true)
        {
            IReadOnlyList<WorkoutResult> page = await results.OfUserAsync(user.Id, before, ResultsPerPage, cancellationToken);
            foreach (WorkoutResult summary in page)
            {
                all.Add(await results.FindAsync(summary.Id, cancellationToken) ?? summary);
            }

            if (page.Count < ResultsPerPage)
            {
                break;
            }

            before = page[^1].StartedAt;
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        accounts.Add(AuditEntry.Record(now, "data_exported", user.Id, ipAddress: caller.Client.IpAddress, device: caller.Client.Device));
        await accounts.SaveChangesAsync(cancellationToken);
        return Outcome.Success(new DataExport(
            user,
            await accounts.FindProfileAsync(user.Id, cancellationToken),
            await accounts.MembershipsOfAsync(user.Id, cancellationToken),
            await accounts.SessionsOfAsync(user.Id, cancellationToken),
            all,
            now));
    }

    public async Task<Outcome<bool>> ForgetMeAsync(Caller caller, string? password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? user = await accounts.FindUserAsync(caller.UserId, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (hasher.Verify(user.PasswordHash, password ?? string.Empty) == PasswordCheck.Wrong)
        {
            return Outcome.Fail<bool>(AccountError.InvalidCredentials);
        }

        if (user.IsPlatformAdmin && (await accounts.PlatformAdminsAsync(cancellationToken)).Count <= 1)
        {
            return Outcome.Fail<bool>(AccountError.LastPlatformAdmin);
        }

        foreach (BoxMembership mine in await accounts.MembershipsOfAsync(user.Id, cancellationToken))
        {
            if (mine.Membership.IsActiveManager
                && (await accounts.MembersOfAsync(mine.Box.Id, cancellationToken)).Count(member => member.Membership.IsActiveManager) <= 1)
            {
                return Outcome.Fail<bool>(AccountError.LastManager);
            }
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        await accounts.ForgetUserAsync(user, cancellationToken);
        accounts.Add(AuditEntry.Record(now, "account_deleted", user.Id, ipAddress: caller.Client.IpAddress, device: caller.Client.Device));
        await accounts.SaveChangesAsync(cancellationToken);
        cache.Forget(user.Id);
        return Outcome.Success(true);
    }
}

public sealed record DataExport(
    UserAccount User,
    AthleteProfile? Profile,
    IReadOnlyList<BoxMembership> Boxes,
    IReadOnlyList<Session> Sessions,
    IReadOnlyList<WorkoutResult> Results,
    DateTimeOffset ExportedAt);
