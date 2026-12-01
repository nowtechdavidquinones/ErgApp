using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Setup;

/// <summary>
/// On every start, makes sure what the configuration asks for exists: on a database without boxes, the first box with
/// its admin, and the platform admin (who may be the same person). Running it again changes nothing. Accounts it creates must change their
/// password on first sign-in, whether it was given or generated.
/// </summary>
public sealed class InitialSetup(
    IAccountStore store,
    IPasswordHasher hasher,
    ITemporaryPasswords temporaryPasswords,
    PasswordPolicy policy,
    IOptions<BootstrapOptions> options,
    TimeProvider timeProvider)
{
    public async Task<InitialSetupReport> RunAsync(CancellationToken cancellationToken)
    {
        List<string> done = [];
        List<GeneratedPassword> generated = [];
        BootstrapOptions settings = options.Value;
        DateTimeOffset now = timeProvider.GetUtcNow();

        if (!string.IsNullOrWhiteSpace(settings.Box.Name))
        {
            if (await store.AnyBoxAsync(cancellationToken))
            {
                done.Add("The database already has boxes; the configured first box is not created again.");
            }
            else
            {
                if (string.IsNullOrWhiteSpace(settings.Box.Admin.Email))
                {
                    throw new InvalidOperationException($"{BootstrapOptions.Section}:Box:Admin:Email is needed to create the first box.");
                }

                (UserAccount admin, _) = await FindOrCreateAsync(settings.Box.Admin, $"{BootstrapOptions.Section}:Box:Admin", generated, now, cancellationToken);
                Box box = Box.Create(settings.Box.Name, now);
                store.Add(box);
                store.Add(Membership.Join(box.Id, admin.Id, BoxPermissions.All, now));
                store.Add(AuditEntry.Record(now, "box_created", admin.Id, box.Id, detail: "from the configuration"));
                done.Add($"Box \"{box.Name}\" created with {admin.Email} as its admin.");

                // Saved now, so the platform admin can be this same account.
                await store.SaveChangesAsync(cancellationToken);
            }
        }

        if (!string.IsNullOrWhiteSpace(settings.PlatformAdmin.Email))
        {
            (UserAccount admin, bool created) = await FindOrCreateAsync(settings.PlatformAdmin, $"{BootstrapOptions.Section}:PlatformAdmin", generated, now, cancellationToken);
            if (!admin.IsPlatformAdmin)
            {
                admin.MakePlatformAdmin();
                store.Add(AuditEntry.Record(now, "platform_admin_granted", admin.Id, detail: "from the configuration"));
                done.Add($"{admin.Email} is the platform admin{(created ? " (new account)" : string.Empty)}.");
            }
        }

        await store.SaveChangesAsync(cancellationToken);
        return new InitialSetupReport(done, generated);
    }

    private async Task<(UserAccount Account, bool Created)> FindOrCreateAsync(
        BootstrapAccount configured,
        string section,
        List<GeneratedPassword> generated,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!EmailAddress.TryCreate(configured.Email, out EmailAddress? email))
        {
            throw new InvalidOperationException($"{section}:Email is not a valid email address.");
        }

        UserAccount? existing = await store.FindUserByEmailAsync(email!, cancellationToken);
        if (existing is not null)
        {
            return (existing, false);
        }

        if (string.IsNullOrWhiteSpace(configured.Name) || configured.Name.Trim().Length > UserAccount.MaximumDisplayNameLength)
        {
            throw new InvalidOperationException($"{section}:Name is needed to create the account.");
        }

        string password;
        if (string.IsNullOrEmpty(configured.Password))
        {
            password = temporaryPasswords.Generate();
            generated.Add(new GeneratedPassword(email!.Value, password));
        }
        else
        {
            IReadOnlyList<string> problems = await policy.ProblemsAsync(configured.Password, cancellationToken);
            if (problems.Count > 0)
            {
                throw new InvalidOperationException($"{section}:Password is not accepted ({string.Join(", ", problems)}).");
            }

            password = configured.Password;
        }

        UserAccount account = UserAccount.Create(email!, configured.Name, hasher.Hash(password), now, mustChangePassword: true);
        store.Add(account);
        return (account, true);
    }
}

public sealed record InitialSetupReport(IReadOnlyList<string> Done, IReadOnlyList<GeneratedPassword> GeneratedPasswords);

/// <summary>A temporary password nobody configured; it is shown once and must be changed at the first sign-in.</summary>
public sealed record GeneratedPassword(string Email, string Password);
