namespace ErgApp.Contracts.V1.Concept2;

/// <summary>
/// The caller's Concept2 Logbook. <see cref="Available"/> is false when the server has no Logbook set up (then nothing
/// else applies). Counts are of workouts looked at since connecting: added (or already there), waiting, and not added.
/// </summary>
public sealed record Concept2StatusResponse(
    bool Available,
    bool Connected,
    string? Username,
    bool UploadsAutomatically,
    bool NeedsReconnect,
    DateTimeOffset? LinkedAt,
    int Uploaded,
    int Pending,
    int NotUploaded);

/// <summary>Starts connecting: the athlete's time zone (an IANA name), as the Logbook dates workouts in local time.</summary>
public sealed record Concept2ConnectRequest(string TimeZone);

/// <summary>Where to open the browser for the athlete to say yes; it works once, for ten minutes.</summary>
public sealed record Concept2ConnectResponse(Uri AuthorizeUrl);

public sealed record Concept2SettingsRequest(bool UploadsAutomatically);

/// <summary>A workout sent by hand: pending, uploaded, already_there, refused, gave_up (see <see cref="Concept2UploadStates"/>).</summary>
public sealed record Concept2UploadResponse(Guid ResultId, string State, string? Error);

public static class Concept2UploadStates
{
    public const string Pending = "pending";
    public const string Uploaded = "uploaded";
    public const string AlreadyThere = "already_there";
    public const string Refused = "refused";
    public const string GaveUp = "gave_up";
    public const string Skipped = "skipped";
}
