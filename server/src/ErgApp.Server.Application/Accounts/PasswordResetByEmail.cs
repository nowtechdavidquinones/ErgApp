using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Accounts;

/// <summary>
/// «¿Olvidaste la contraseña?»: an eight-digit code by email, kept only as a hash, that works once, for a few minutes,
/// with five tries. Asking for one always answers the same, so nobody learns whether an email has an account; a new
/// code closes the previous one; an account gets only a few an hour. Choosing the new password ends every session and
/// the person is told by email.
/// </summary>
public sealed class PasswordResetByEmail(
    IAccountStore store,
    IPasswordHasher hasher,
    PasswordPolicy policy,
    Notifier notifier,
    ISessionCache cache,
    IOptions<AccountOptions> options,
    TimeProvider timeProvider)
{
    public const int CodeLength = 8;

    /// <summary>Sends a code if the account exists and may have one. The answer is the same whatever happened.</summary>
    public async Task<Outcome<bool>> RequestCodeAsync(string? email, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        AccountOptions settings = options.Value;
        if (!settings.PasswordResetByEmail)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        // The code is made whether or not the account exists, so both answers take about as long.
        string code = NewCode();
        string codeHash = Hash(code);
        UserAccount? user = EmailAddress.TryCreate(email, out EmailAddress? address) ? await store.FindUserByEmailAsync(address!, cancellationToken) : null;
        if (user is null || user.IsBlocked)
        {
            return Outcome.Success(true);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        IReadOnlyList<PasswordResetCode> codes = await store.ResetCodesOfAsync(user.Id, cancellationToken);
        if (codes.Count(existing => existing.CreatedAt > now - TimeSpan.FromHours(1)) >= settings.PasswordResetCodesPerHour)
        {
            store.Add(AuditEntry.Record(now, "password_reset_code_refused", user.Id, ipAddress: client.IpAddress, device: client.Device, detail: "too many codes this hour"));
            await store.SaveChangesAsync(cancellationToken);
            return Outcome.Success(true);
        }

        foreach (PasswordResetCode open in codes.Where(existing => existing.IsUsable(now)))
        {
            open.Close(now);
        }

        PasswordResetCode issued = PasswordResetCode.Issue(user.Id, codeHash, now, settings.PasswordResetCodeLifetime);
        store.Add(issued);
        notifier.Queue(user, NotificationKinds.PasswordResetCode, client.Language, new Dictionary<string, string>
        {
            ["name"] = user.DisplayName,
            ["code"] = $"{code[..4]} {code[4..]}",
            ["minutes"] = ((int)settings.PasswordResetCodeLifetime.TotalMinutes).ToString(CultureInfo.InvariantCulture),
        }, issued.ExpiresAt);
        store.Add(AuditEntry.Record(now, "password_reset_code_sent", user.Id, ipAddress: client.IpAddress, device: client.Device));
        await store.SaveChangesAsync(cancellationToken);
        notifier.Wake();
        return Outcome.Success(true);
    }

    /// <summary>The new password, with the code from the email. Wrong, expired, used or missing codes all answer the same.</summary>
    public async Task<Outcome<bool>> ResetAsync(string? email, string? code, string? newPassword, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!options.Value.PasswordResetByEmail)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        string typed = new([.. (code ?? string.Empty).Where(char.IsAsciiDigit)]);
        UserAccount? user = EmailAddress.TryCreate(email, out EmailAddress? address) ? await store.FindUserByEmailAsync(address!, cancellationToken) : null;
        if (user is null || user.IsBlocked || typed.Length != CodeLength)
        {
            return Outcome.Fail<bool>(AccountError.InvalidCode);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        PasswordResetCode? open = (await store.ResetCodesOfAsync(user.Id, cancellationToken))
            .Where(existing => existing.IsUsable(now))
            .OrderByDescending(existing => existing.CreatedAt)
            .FirstOrDefault();
        if (open is null)
        {
            return Outcome.Fail<bool>(AccountError.InvalidCode);
        }

        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(typed)), Encoding.ASCII.GetBytes(open.CodeHash)))
        {
            open.RecordWrongAttempt(now);
            store.Add(AuditEntry.Record(now, "password_reset_code_wrong", user.Id, ipAddress: client.IpAddress, device: client.Device, detail: $"attempt {open.FailedAttempts}"));
            await store.SaveChangesAsync(cancellationToken);
            return Outcome.Fail<bool>(AccountError.InvalidCode);
        }

        // A weak password does not use up the code: the person may try another one.
        IReadOnlyList<string> problems = await policy.ProblemsAsync(newPassword, cancellationToken);
        if (problems.Count > 0)
        {
            return Outcome.Fail<bool>(AccountError.WeakPassword, problems);
        }

        user.ChangePassword(hasher.Hash(newPassword!));
        user.RecordSignIn();
        open.Close(now);
        await MySessions.RevokeEveryAsync(store, user.Id, now, cancellationToken);
        notifier.Queue(user, NotificationKinds.PasswordChanged, client.Language, new Dictionary<string, string> { ["name"] = user.DisplayName });
        store.Add(AuditEntry.Record(now, "password_reset_with_code", user.Id, ipAddress: client.IpAddress, device: client.Device));
        await store.SaveChangesAsync(cancellationToken);
        cache.Forget(user.Id);
        notifier.Wake();
        return Outcome.Success(true);
    }

    private static string NewCode()
        => string.Create(CodeLength, 0, static (digits, _) =>
        {
            for (int i = 0; i < digits.Length; i++)
            {
                digits[i] = (char)('0' + RandomNumberGenerator.GetInt32(10));
            }
        });

    private static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code)));
}
