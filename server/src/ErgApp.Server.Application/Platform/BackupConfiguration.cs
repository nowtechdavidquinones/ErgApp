using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Platform;

namespace ErgApp.Server.Application.Platform;

public interface IBackupSettingsStore
{
    Task<BackupSettings?> FindAsync(CancellationToken cancellationToken);

    void Add(BackupSettings settings);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Encrypts the destination's secret with a key only the server keeps; null back when it cannot be read.</summary>
public interface IBackupSecrets
{
    string Protect(string secret);

    string? Unprotect(string protectedSecret);
}

/// <summary>Where the copies go, as the copies' container needs it: the secret in clear, only over the stack's own network.</summary>
public sealed record BackupRemote(BackupDestination Destination, string Address, string User, string Secret, string? Path, string? Region, int KeepDays);

/// <summary>
/// The copies' destination for the platform admins: they see it without its secret and change it with a reason for the
/// audit. The copies' container asks for it (by the stack's internal port, with its token) and says how each copy went.
/// </summary>
public sealed class BackupConfiguration(IBackupSettingsStore store, IBackupSecrets secrets, PlatformAccess platform, IAccountStore accounts, TimeProvider timeProvider)
{
    public async Task<Outcome<BackupSettings>> GetAsync(Caller caller, CancellationToken cancellationToken)
    {
        Outcome<UserAccount> admin = await platform.RequireAsync(caller, cancellationToken);
        return admin.Succeeded ? Outcome.Success(await store.FindAsync(cancellationToken) ?? BackupSettings.Empty()) : Outcome.Fail<BackupSettings>(admin.Error!.Value);
    }

    /// <summary>Changes the destination; an empty secret keeps the one there was.</summary>
    public async Task<Outcome<BackupSettings>> SaveAsync(Caller caller, BackupSettingsInput input, string? secret, string? reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(input);
        Outcome<UserAccount> admin = await platform.RequireAsync(caller, cancellationToken);
        if (!admin.Succeeded)
        {
            return Outcome.Fail<BackupSettings>(admin.Error!.Value);
        }

        if (PlatformAccess.Reason(reason) is not string why)
        {
            return Outcome.Fail<BackupSettings>(AccountError.ReasonRequired);
        }

        BackupSettings? existing = await store.FindAsync(cancellationToken);
        string? newSecret = string.IsNullOrEmpty(secret) ? null : secret;
        List<string> problems = [.. BackupSettings.Problems(input, newSecret is not null || existing?.ProtectedSecret is not null)];
        if (newSecret?.Length > BackupSettings.MaximumSecretLength)
        {
            problems.Add("secret");
        }

        if (problems.Count > 0)
        {
            return Outcome.Fail<BackupSettings>(AccountError.InvalidBackupSettings, problems);
        }

        BackupSettings settings = existing ?? BackupSettings.Empty();
        if (existing is null)
        {
            store.Add(settings);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        settings.Change(input, newSecret is null ? null : secrets.Protect(newSecret), caller.UserId, now);
        accounts.Add(AuditEntry.Record(now, "backup_destination_changed", caller.UserId, null, caller.Client.IpAddress, caller.Client.Device, $"{input.Destination} {(input.Enabled ? "on" : "off")}: {why}"));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(settings);
    }

    /// <summary>The destination for the copies' container; nothing when it is off, incomplete or its secret cannot be read.</summary>
    public async Task<BackupRemote?> ForBackupAsync(CancellationToken cancellationToken)
    {
        BackupSettings? settings = await store.FindAsync(cancellationToken);
        if (settings is not { IsEnabled: true, Address: string address, User: string user, ProtectedSecret: string kept }
            || secrets.Unprotect(kept) is not string secret)
        {
            return null;
        }

        return new BackupRemote(settings.Destination, address, user, secret, settings.Path, settings.Region, settings.KeepDays);
    }

    public async Task ReportAsync(bool succeeded, long? bytes, string? message, CancellationToken cancellationToken)
    {
        BackupSettings? settings = await store.FindAsync(cancellationToken);
        if (settings is null)
        {
            settings = BackupSettings.Empty();
            store.Add(settings);
        }

        settings.Report(succeeded, bytes, message, timeProvider.GetUtcNow());
        await store.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>How the copies' container reaches the server: an internal port only the stack's network sees, and a token.</summary>
public sealed class BackupOptions
{
    public const string Section = "Backup";

    /// <summary>The port the internal routes answer on; 0 turns them off.</summary>
    public int InternalPort { get; set; }

    /// <summary>The file with the token the copies' container sends; without it the internal routes do not exist.</summary>
    public string? TokenFile { get; set; }
}
