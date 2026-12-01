using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Accounts;

/// <summary>Someone creates their own account, without a box. Written but switched off: today accounts are created by each box's admin.</summary>
public sealed class Register(
    IAccountStore store,
    IPasswordHasher hasher,
    PasswordPolicy policy,
    SessionStarter sessions,
    IOptions<AccountOptions> options,
    TimeProvider timeProvider)
{
    public async Task<Outcome<SignedIn>> ExecuteAsync(string? email, string? displayName, string? password, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!options.Value.RegistrationEnabled)
        {
            return Outcome.Fail<SignedIn>(AccountError.RegistrationClosed);
        }

        if (!EmailAddress.TryCreate(email, out EmailAddress? address))
        {
            return Outcome.Fail<SignedIn>(AccountError.InvalidEmail);
        }

        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > UserAccount.MaximumDisplayNameLength)
        {
            return Outcome.Fail<SignedIn>(AccountError.InvalidName);
        }

        IReadOnlyList<string> problems = await policy.ProblemsAsync(password, cancellationToken);
        if (problems.Count > 0)
        {
            return Outcome.Fail<SignedIn>(AccountError.WeakPassword, problems);
        }

        if (await store.FindUserByEmailAsync(address!, cancellationToken) is not null)
        {
            return Outcome.Fail<SignedIn>(AccountError.EmailTaken);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        UserAccount user = UserAccount.Create(address!, displayName, hasher.Hash(password!), now, mustChangePassword: false);
        store.Add(user);
        SignedIn signedIn = sessions.Start(user, client.Device);
        store.Add(AuditEntry.Record(now, "registered", user.Id, ipAddress: client.IpAddress, device: client.Device));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(signedIn);
    }
}
