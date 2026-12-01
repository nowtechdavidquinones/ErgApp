namespace ErgApp.Server.Domain.Notifications;

/// <summary>
/// Something to tell a person, saved in the same transaction as what caused it and sent afterwards by whatever channels
/// can reach them (email today). What it says lives in <see cref="Data"/> only until it is sent or given up on, so a
/// one-time code does not stay in the database.
/// </summary>
public sealed class Notification
{
    public const int MaximumKindLength = 64;
    public const int MaximumRecipientLength = 254;
    public const int MaximumLanguageLength = 16;
    public const int MaximumDataLength = 4000;
    public const int MaximumErrorLength = 300;

    private Notification(Guid id, Guid? userId, string recipient, string kind, string language, string? data, DateTimeOffset createdAt, DateTimeOffset? expiresAt)
    {
        Id = id;
        UserId = userId;
        Recipient = recipient;
        Kind = kind;
        Language = language;
        Data = data;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        NextAttemptAt = createdAt;
        Status = NotificationStatus.Pending;
    }

    public Guid Id { get; private set; }

    public Guid? UserId { get; private set; }

    /// <summary>Where it goes: the email address it was meant for at the time.</summary>
    public string Recipient { get; private set; }

    public string Kind { get; private set; }

    public string Language { get; private set; }

    /// <summary>The values the message is written with (JSON); cleared once it is sent or given up on.</summary>
    public string? Data { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>After this it is no use any more (a code that has expired): it is discarded instead of sent late.</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    public NotificationStatus Status { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>A sender has taken it until then, so two senders never send it twice.</summary>
    public DateTimeOffset? ClaimedUntil { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>Changes on every claim, so two senders cannot both take it (optimistic concurrency).</summary>
    public int Version { get; private set; }

    public static Notification Create(Guid? userId, string recipient, string kind, string language, string? data, DateTimeOffset now, DateTimeOffset? expiresAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        if (recipient.Length > MaximumRecipientLength || kind.Length > MaximumKindLength || language.Length > MaximumLanguageLength || data?.Length > MaximumDataLength)
        {
            throw new ArgumentException("The notification does not fit.");
        }

        return new Notification(Guid.NewGuid(), userId, recipient, kind, language, data, now, expiresAt);
    }

    public bool IsDue(DateTimeOffset now)
        => Status == NotificationStatus.Pending && NextAttemptAt <= now && (ClaimedUntil is null || ClaimedUntil <= now);

    /// <summary>A sender takes it for a while; if the sender dies, someone else can take it after that.</summary>
    public void Claim(DateTimeOffset until)
    {
        ClaimedUntil = until;
        Version++;
    }

    public bool IsExpired(DateTimeOffset now) => ExpiresAt is DateTimeOffset expires && expires <= now;

    public void Sent(DateTimeOffset now)
    {
        Attempts++;
        Status = NotificationStatus.Sent;
        SentAt = now;
        LastError = null;
        Finish();
    }

    /// <summary>It could not be sent now: it is tried again later, or given up on after the last attempt.</summary>
    public void Failed(DateTimeOffset now, string error, int maximumAttempts, TimeSpan retryAfter)
    {
        Attempts++;
        LastError = error is null || error.Length <= MaximumErrorLength ? error : error[..MaximumErrorLength];
        if (Attempts >= maximumAttempts || IsExpired(now + retryAfter))
        {
            Status = NotificationStatus.Failed;
            Finish();
            return;
        }

        NextAttemptAt = now + retryAfter;
        ClaimedUntil = null;
    }

    /// <summary>It is no use any more (expired, or nothing can deliver it): nothing is sent.</summary>
    public void Discard(string reason)
    {
        Status = NotificationStatus.Discarded;
        LastError = reason;
        Finish();
    }

    private void Finish()
    {
        Data = null;
        ClaimedUntil = null;
    }
}

public enum NotificationStatus
{
    Pending = 0,
    Sent = 1,
    Failed = 2,
    Discarded = 3,
}
