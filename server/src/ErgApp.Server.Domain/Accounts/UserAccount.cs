using System.Security.Cryptography;

namespace ErgApp.Server.Domain.Accounts;

/// <summary>
/// A person who can sign in. The security stamp changes whenever every session must end (sign out everywhere, a new
/// password, a block); tokens carry the stamp they were issued with and stop working when it no longer matches.
/// </summary>
public sealed class UserAccount
{
    public const int MaximumDisplayNameLength = 80;
    public const int SignInsBeforeLockout = 5;

    private static readonly TimeSpan s_firstLockout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_longestLockout = TimeSpan.FromHours(1);

    private UserAccount(Guid id, EmailAddress email, string displayName, string passwordHash, DateTimeOffset createdAt, bool mustChangePassword)
    {
        Id = id;
        Email = email;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        CreatedAt = createdAt;
        MustChangePassword = mustChangePassword;
        SecurityStamp = NewStamp();
    }

    public Guid Id { get; private set; }

    public EmailAddress Email { get; private set; }

    public string DisplayName { get; private set; }

    public string PasswordHash { get; private set; }

    public string SecurityStamp { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The account was created with a temporary password that only its owner may replace.</summary>
    public bool MustChangePassword { get; private set; }

    public bool IsBlocked { get; private set; }

    /// <summary>Looks after the security of every account (block, end sessions) and sees no box's data.</summary>
    public bool IsPlatformAdmin { get; private set; }

    public int FailedSignIns { get; private set; }

    public DateTimeOffset? LockedUntil { get; private set; }

    public static UserAccount Create(EmailAddress email, string displayName, string passwordHash, DateTimeOffset now, bool mustChangePassword)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        return new UserAccount(Guid.NewGuid(), email, CleanName(displayName), passwordHash, now, mustChangePassword);
    }

    public bool IsLockedOut(DateTimeOffset now) => LockedUntil is DateTimeOffset until && until > now;

    /// <summary>After five wrong passwords the account waits a minute, then twice as long after each further one, up to an hour.</summary>
    public void RecordFailedSignIn(DateTimeOffset now)
    {
        FailedSignIns++;
        if (FailedSignIns >= SignInsBeforeLockout)
        {
            double minutes = s_firstLockout.TotalMinutes * Math.Pow(2, FailedSignIns - SignInsBeforeLockout);
            LockedUntil = now + TimeSpan.FromMinutes(Math.Min(minutes, s_longestLockout.TotalMinutes));
        }
    }

    public void RecordSignIn()
    {
        FailedSignIns = 0;
        LockedUntil = null;
    }

    /// <summary>A new password ends every session.</summary>
    public void ChangePassword(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
        MustChangePassword = false;
        RenewSecurityStamp();
    }

    /// <summary>The same password, stored again with stronger settings; sessions stay as they are.</summary>
    public void UpgradePasswordHash(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
    }

    public void Rename(string displayName) => DisplayName = CleanName(displayName);

    public void RenewSecurityStamp() => SecurityStamp = NewStamp();

    public void Block()
    {
        IsBlocked = true;
        RenewSecurityStamp();
    }

    public void Unblock() => IsBlocked = false;

    public void MakePlatformAdmin() => IsPlatformAdmin = true;

    public void RevokePlatformAdmin() => IsPlatformAdmin = false;

    /// <summary>An admin gives a temporary password: every session ends, any lockout too, and its owner must replace it.</summary>
    public void ResetPassword(string temporaryPasswordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(temporaryPasswordHash);
        PasswordHash = temporaryPasswordHash;
        MustChangePassword = true;
        RecordSignIn();
        RenewSecurityStamp();
    }

    private static string CleanName(string displayName)
    {
        string name = (displayName ?? string.Empty).Trim();
        return name.Length is > 0 and <= MaximumDisplayNameLength
            ? name
            : throw new ArgumentException($"The name must have between 1 and {MaximumDisplayNameLength} characters.", nameof(displayName));
    }

    private static string NewStamp() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
}
