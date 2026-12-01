namespace ErgApp.Server.Domain.Accounts;

/// <summary>
/// A one-time code sent to the account's email to choose a new password. Only its hash is kept; it expires soon, works
/// once, and stops working after a few wrong tries or when a newer code is asked for.
/// </summary>
public sealed class PasswordResetCode
{
    public const int MaximumAttempts = 5;
    public const int HashLength = 64;

    private PasswordResetCode(Guid id, Guid userId, string codeHash, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        Id = id;
        UserId = userId;
        CodeHash = codeHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>SHA-256 of the code, in hexadecimal.</summary>
    public string CodeHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public int FailedAttempts { get; private set; }

    /// <summary>Used, replaced by a newer one, or worn out by wrong tries.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    public static PasswordResetCode Issue(Guid userId, string codeHash, DateTimeOffset now, TimeSpan lifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);
        if (codeHash.Length != HashLength || lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentException("The code must be a SHA-256 hash with a positive lifetime.");
        }

        return new PasswordResetCode(Guid.NewGuid(), userId, codeHash, now, now + lifetime);
    }

    public bool IsUsable(DateTimeOffset now) => ClosedAt is null && ExpiresAt > now && FailedAttempts < MaximumAttempts;

    public void RecordWrongAttempt(DateTimeOffset now)
    {
        FailedAttempts++;
        if (FailedAttempts >= MaximumAttempts)
        {
            ClosedAt = now;
        }
    }

    public void Close(DateTimeOffset now) => ClosedAt ??= now;
}
