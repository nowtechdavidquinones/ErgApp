using ErgApp.Domain.Results;

namespace ErgApp.Application.Cloud;

public enum UploadState
{
    /// <summary>Not on the server yet: it goes up as soon as there is a session and network.</summary>
    Pending,

    Uploaded,

    /// <summary>The server said no for a reason that will not change by trying again; it stays on the phone.</summary>
    Rejected,
}

/// <summary>
/// Where a finished workout stands with the server. The workout itself never leaves the phone's storage.
/// <see cref="HiddenOnServer"/> is whether the server keeps it out of the rankings; when the athlete changes their mind
/// it is sent again.
/// </summary>
public sealed record ResultUpload(
    CompletedWorkoutId WorkoutId,
    UploadState State,
    int Attempts = 0,
    DateTimeOffset? NextAttemptAt = null,
    string? Problem = null,
    DateTimeOffset? UploadedAt = null,
    bool PhotoPending = false,
    bool HiddenOnServer = false);

/// <summary>The phone's record of what went up, kept next to the workouts.</summary>
public interface IResultUploadLog
{
    Task<IReadOnlyDictionary<CompletedWorkoutId, ResultUpload>> ListAsync(CancellationToken cancellationToken);

    Task SaveAsync(ResultUpload upload, CancellationToken cancellationToken);
}

/// <summary>Sends results to the server. Sending one again is harmless: the server keeps it by its id.</summary>
public interface ICloudResults
{
    /// <summary>Sends the result, shared with a box or private, for a WOD or a contest between friends if it was done for one.</summary>
    Task UploadAsync(Uri server, string accessToken, CompletedWorkout workout, Guid? boxId, Guid? wodId, Guid? contestId, CancellationToken cancellationToken);

    Task UploadPhotoAsync(Uri server, string accessToken, CompletedWorkoutId workoutId, Stream photo, string contentType, CancellationToken cancellationToken);

    /// <summary>A page of the account's results, newest first, rebuilt as workouts; the next page starts before <c>Next</c>.</summary>
    Task<CloudHistoryPage> HistoryPageAsync(Uri server, string accessToken, DateTimeOffset? before, CancellationToken cancellationToken);

    /// <summary>
    /// Gives the server this phone's public key for the session, once, so the results it sends from now on come signed.
    /// Does nothing when it already has it, or when this app does not sign.
    /// </summary>
    Task RegisterDeviceKeyAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Keeps one of the athlete's results out of every ranking, or shows it again.</summary>
    Task HideAsync(Uri server, string accessToken, CompletedWorkoutId workoutId, bool hidden, CancellationToken cancellationToken);

    /// <summary>Likes someone else's result, or takes the like back.</summary>
    Task LikeAsync(Uri server, string accessToken, Guid resultId, bool liked, CancellationToken cancellationToken);
}

/// <summary>Results from the server as the phone keeps them; those it cannot rebuild are not in it.</summary>
public sealed record CloudHistoryPage(IReadOnlyList<CompletedWorkout> Workouts, DateTimeOffset? Next);

/// <summary>The photos of results typed in by hand, stored on the phone by file name.</summary>
public interface IResultPhotoFiles
{
    /// <summary>The photo, or null if it is no longer there.</summary>
    Stream? Open(string fileName);
}
