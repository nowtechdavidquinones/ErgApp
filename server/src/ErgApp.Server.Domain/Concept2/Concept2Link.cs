namespace ErgApp.Server.Domain.Concept2;

/// <summary>
/// An athlete's Concept2 Logbook connected to Splitbox: the tokens (kept encrypted), whose logbook it is, the time zone
/// workouts are dated in there, and whether new workouts go up by themselves. Splitbox only ever adds workouts to it.
/// </summary>
public sealed class Concept2Link
{
    public const int MaximumTokenLength = 4000;
    public const int MaximumNameLength = 100;
    public const int MaximumErrorLength = 200;

    private Concept2Link()
    {
        ProtectedAccessToken = ProtectedRefreshToken = TimeZone = string.Empty;
    }

    public Guid UserId { get; private set; }

    public string ProtectedAccessToken { get; private set; }

    public string ProtectedRefreshToken { get; private set; }

    public DateTimeOffset AccessTokenExpiresAt { get; private set; }

    public long? Concept2UserId { get; private set; }

    public string? Username { get; private set; }

    /// <summary>The athlete's time zone (an IANA name), as the Logbook dates workouts in local time.</summary>
    public string TimeZone { get; private set; }

    public bool UploadsAutomatically { get; private set; }

    public DateTimeOffset LinkedAt { get; private set; }

    /// <summary>The Logbook refused the tokens: the athlete has to connect again; nothing goes up until then.</summary>
    public bool NeedsReconnect { get; private set; }

    public string? LastError { get; private set; }

    public static Concept2Link Connect(Guid userId, Concept2Tokens tokens, long? concept2UserId, string? username, string timeZone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        Concept2Link link = new() { UserId = userId, UploadsAutomatically = true };
        link.Reconnect(tokens, concept2UserId, username, timeZone, now);
        return link;
    }

    /// <summary>Connecting again keeps the choice of uploading automatically and only uploads from now on.</summary>
    public void Reconnect(Concept2Tokens tokens, long? concept2UserId, string? username, string timeZone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        Renew(tokens);
        Concept2UserId = concept2UserId;
        Username = username?.Trim() is { Length: > 0 } name ? name[..Math.Min(name.Length, MaximumNameLength)] : null;
        TimeZone = timeZone;
        LinkedAt = now;
    }

    public void Renew(Concept2Tokens tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ProtectedAccessToken = tokens.ProtectedAccessToken;
        ProtectedRefreshToken = tokens.ProtectedRefreshToken;
        AccessTokenExpiresAt = tokens.ExpiresAt;
        NeedsReconnect = false;
        LastError = null;
    }

    public void ChooseAutomatic(bool automatic) => UploadsAutomatically = automatic;

    public void Broke(string error)
    {
        NeedsReconnect = true;
        Failed(error);
    }

    public void Failed(string error) => LastError = error.Length > MaximumErrorLength ? error[..MaximumErrorLength] : error;
}

/// <summary>Tokens from the Logbook, already encrypted for keeping.</summary>
public sealed record Concept2Tokens(string ProtectedAccessToken, string ProtectedRefreshToken, DateTimeOffset ExpiresAt);

/// <summary>
/// A connection under way: the athlete was sent to the Logbook to say yes, and comes back with this state. It works once
/// and for ten minutes; only its hash is kept, so a copy of the database cannot finish anyone's connection.
/// </summary>
public sealed class Concept2LinkRequest
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private Concept2LinkRequest()
    {
        StateHash = TimeZone = string.Empty;
    }

    public string StateHash { get; private set; }

    public Guid UserId { get; private set; }

    public string TimeZone { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public static Concept2LinkRequest For(string stateHash, Guid userId, string timeZone, DateTimeOffset now)
        => new() { StateHash = stateHash, UserId = userId, TimeZone = timeZone, ExpiresAt = now + Lifetime };

    public bool IsValidAt(DateTimeOffset now) => now < ExpiresAt;
}

public enum Concept2UploadState
{
    Pending = 0,
    Uploaded = 1,

    /// <summary>The Logbook already had it (same date, time and distance): nothing was added twice.</summary>
    AlreadyThere = 2,

    /// <summary>The Logbook said no to it as it is; it is not tried again.</summary>
    Refused = 3,

    /// <summary>It could not go up after many tries; the athlete can send it again.</summary>
    GaveUp = 4,

    /// <summary>Not for the Logbook (running, stations, several machines, typed in…): looked at once and left.</summary>
    Skipped = 5,
}

/// <summary>One workout on its way to (or already in) an athlete's Logbook. A workout goes up once and is never changed or taken away there.</summary>
public sealed class Concept2Upload
{
    public const int MostAttempts = 8;

    private static readonly TimeSpan[] s_waits =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1),
        TimeSpan.FromHours(3), TimeSpan.FromHours(8), TimeSpan.FromHours(24),
    ];

    private Concept2Upload()
    {
    }

    public Guid ResultId { get; private set; }

    public Guid UserId { get; private set; }

    public Concept2UploadState State { get; private set; }

    public long? Concept2ResultId { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    public string? Error { get; private set; }

    public DateTimeOffset QueuedAt { get; private set; }

    public DateTimeOffset? DoneAt { get; private set; }

    public bool IsDone => State is not (Concept2UploadState.Pending);

    public static Concept2Upload Queue(Guid resultId, Guid userId, DateTimeOffset now)
        => new() { ResultId = resultId, UserId = userId, State = Concept2UploadState.Pending, QueuedAt = now, NextAttemptAt = now };

    /// <summary>A workout that gave up or was refused, sent again by its athlete.</summary>
    public void Retry(DateTimeOffset now)
    {
        State = Concept2UploadState.Pending;
        Attempts = 0;
        Error = null;
        NextAttemptAt = now;
        DoneAt = null;
    }

    public void Uploaded(long? concept2ResultId, DateTimeOffset now) => Finish(Concept2UploadState.Uploaded, concept2ResultId, null, now);

    public void AlreadyThere(DateTimeOffset now) => Finish(Concept2UploadState.AlreadyThere, null, null, now);

    public void Refused(string error, DateTimeOffset now) => Finish(Concept2UploadState.Refused, null, Short(error), now);

    public static Concept2Upload Skip(Guid resultId, Guid userId, string why, DateTimeOffset now)
    {
        Concept2Upload upload = Queue(resultId, userId, now);
        upload.Finish(Concept2UploadState.Skipped, null, why, now);
        return upload;
    }

    /// <summary>It did not go this time: tried again later, waiting longer each time, until it gives up.</summary>
    public void Missed(string error, DateTimeOffset now)
    {
        Attempts++;
        Error = Short(error);
        if (Attempts >= MostAttempts)
        {
            Finish(Concept2UploadState.GaveUp, null, Error, now);
            return;
        }

        NextAttemptAt = now + s_waits[Math.Min(Attempts - 1, s_waits.Length - 1)];
    }

    /// <summary>Waits without counting a try (the athlete has to connect again first).</summary>
    public void Wait(DateTimeOffset until) => NextAttemptAt = until;

    private void Finish(Concept2UploadState state, long? concept2ResultId, string? error, DateTimeOffset now)
    {
        State = state;
        Concept2ResultId = concept2ResultId;
        Error = error;
        DoneAt = now;
    }

    private static string Short(string error) => error.Length > Concept2Link.MaximumErrorLength ? error[..Concept2Link.MaximumErrorLength] : error;
}
