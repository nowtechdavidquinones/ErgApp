using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Accounts;

/// <summary>
/// A new box with its first admin. Only run from the server's own console by whoever runs the server: there is no
/// endpoint for it, so nobody can create boxes from outside.
/// </summary>
public sealed class CreateBoxWithAdmin(IAccountStore store, IPasswordHasher hasher, ITemporaryPasswords temporaryPasswords, TimeProvider timeProvider)
{
    public async Task<Outcome<CreatedBox>> ExecuteAsync(string? boxName, string? adminEmail, string? adminName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(boxName) || boxName.Trim().Length > Box.MaximumNameLength)
        {
            return Outcome.Fail<CreatedBox>(AccountError.InvalidName);
        }

        if (!EmailAddress.TryCreate(adminEmail, out EmailAddress? address))
        {
            return Outcome.Fail<CreatedBox>(AccountError.InvalidEmail);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        UserAccount? admin = await store.FindUserByEmailAsync(address!, cancellationToken);
        string? temporaryPassword = null;
        if (admin is null)
        {
            if (string.IsNullOrWhiteSpace(adminName) || adminName.Trim().Length > UserAccount.MaximumDisplayNameLength)
            {
                return Outcome.Fail<CreatedBox>(AccountError.InvalidName);
            }

            temporaryPassword = temporaryPasswords.Generate();
            admin = UserAccount.Create(address!, adminName, hasher.Hash(temporaryPassword), now, mustChangePassword: true);
            store.Add(admin);
        }

        Box box = Box.Create(boxName, now);
        store.Add(box);
        store.Add(Membership.Join(box.Id, admin.Id, BoxRole.Admin, now));
        store.Add(AuditEntry.Record(now, "box_created", admin.Id, box.Id, detail: "from the server console"));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(new CreatedBox(box.Id, box.Name, admin.Email.Value, temporaryPassword));
    }
}

public sealed record CreatedBox(Guid BoxId, string Name, string AdminEmail, string? TemporaryPassword);
