using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Results;

using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Cloud;

/// <summary>How a round of sending went: what is up, what waits, what the server refused, and why it stopped.</summary>
public sealed record SyncReport(int Uploaded, int Pending, int Rejected, CloudProblem Problem);

/// <summary>
/// Sends the phone's finished workouts to the server, oldest first, whenever it is asked (after a workout, when the
/// network comes back, when the app opens). Workouts are always saved on the phone first; this never blocks or loses
/// them. Without network it waits and tries again later, a little later each time. What the server refuses for good
/// (impossible values, for instance) is marked with the reason and not sent again. Results done since the phone signed
/// in are shared with the athlete's box; older ones go up private. Hiding a result from the rankings, or showing it
/// again, goes up the same way.
/// </summary>
public sealed partial class ResultSync(
    CloudConnection cloud,
    ICompletedWorkoutRepository workouts,
    RunningWorkouts running,
    IResultUploadLog log,
    ICloudResults results,
    IResultPhotoFiles photos,
    TimeProvider timeProvider,
    ILogger<ResultSync> logger) : IDisposable
{
    private static readonly TimeSpan[] s_backoff =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(6),
    ];

    private static readonly string[] s_boxRefusals = ["forbidden", "box_suspended", "suspended_in_box"];

    private readonly SemaphoreSlim _running = new(1, 1);

    /// <summary>Raised after a round that changed anything.</summary>
    public event EventHandler? Changed;

    public async Task<SyncReport> SyncAsync(CancellationToken cancellationToken)
    {
        await _running.WaitAsync(cancellationToken);
        try
        {
            return await RoundAsync(cancellationToken);
        }
        finally
        {
            _running.Release();
        }
    }

    public void Dispose() => _running.Dispose();

    private static string ProblemOf(CloudApiException exception)
        => exception.Details.Count > 0 ? $"{exception.Code}:{string.Join(',', exception.Details)}" : exception.Code ?? "rejected";

    private async Task<SyncReport> RoundAsync(CancellationToken cancellationToken)
    {
        Dictionary<CompletedWorkoutId, ResultUpload> uploads = new(await log.ListAsync(cancellationToken));
        IReadOnlyList<CompletedWorkout> all = await workouts.ListAsync(cancellationToken);
        if (running.Any)
        {
            // A workout is on: what it keeps along the way is not final, and the monitors come first.
            return Report(all, uploads, CloudProblem.None);
        }

        CloudSession? session = await cloud.ReadySessionAsync(cancellationToken);
        if (session is null)
        {
            return Report(all, uploads, CloudProblem.NotSignedIn);
        }

        Guid? box = session.ActiveBox?.BoxId;
        DateTimeOffset now = timeProvider.GetUtcNow();
        bool changed = false;
        CloudProblem stopped = CloudProblem.None;
        bool keySent = false;
        foreach (CompletedWorkout workout in all.OrderBy(workout => workout.StartedAt))
        {
            ResultUpload upload = uploads.GetValueOrDefault(workout.Id) ?? new ResultUpload(workout.Id, UploadState.Pending);
            bool needsResult = upload.State == UploadState.Pending;
            bool needsPhoto = upload.State == UploadState.Uploaded && upload.PhotoPending;
            bool needsHidden = upload.State == UploadState.Uploaded && upload.HiddenOnServer != workout.IsHidden;
            if ((!needsResult && !needsPhoto && !needsHidden) || upload.NextAttemptAt > now)
            {
                continue;
            }

            try
            {
                if (needsResult && !keySent)
                {
                    keySent = await SendDeviceKeyAsync(session, cancellationToken);
                }

                if (needsResult)
                {
                    Guid? sharedWith = workout.Wod?.BoxId ?? (workout.StartedAt >= session.LinkedAt ? box : null);
                    upload = await SendResultAsync(workout, sharedWith, now, cancellationToken);
                }

                if (upload.PhotoPending)
                {
                    upload = await SendPhotoAsync(workout, upload, cancellationToken);
                }

                if (upload.State == UploadState.Uploaded && upload.HiddenOnServer != workout.IsHidden)
                {
                    upload = await SendHiddenAsync(workout, upload, cancellationToken);
                }
            }
            catch (CloudSignedOutException signedOut)
            {
                stopped = signedOut.Reason;
                break;
            }
            catch (CloudApiException exception) when (exception.Failure == CloudFailure.Unreachable)
            {
                // No network or no server: everything waits for the next round.
                upload = upload with { Attempts = upload.Attempts + 1, NextAttemptAt = now + s_backoff[Math.Min(upload.Attempts, s_backoff.Length - 1)] };
                await log.SaveAsync(upload, cancellationToken);
                uploads[workout.Id] = upload;
                stopped = CloudProblem.Unreachable;
                changed = true;
                break;
            }

            await log.SaveAsync(upload, cancellationToken);
            uploads[workout.Id] = upload;
            changed = true;
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return Report(all, uploads, stopped);
    }

    private async Task<ResultUpload> SendResultAsync(CompletedWorkout workout, Guid? box, DateTimeOffset now, CancellationToken cancellationToken)
    {
        bool hasPhoto = workout.IsManualEntry && !string.IsNullOrEmpty(workout.PhotoFileName);
        Guid? wod = workout.Wod?.WodId;
        Guid? contest = workout.Contest?.ContestId;
        try
        {
            await cloud.CallAsync((server, token, call) => SendAsync(server, token, workout, box, wod, contest, call), cancellationToken);
        }
        catch (CloudApiException refused) when (refused.Failure == CloudFailure.Rejected && wod is not null && IsAbout(refused, "wod"))
        {
            // It did not count for the WOD (closed, a different plan): it still goes up, as the athlete's own workout.
            string details = string.Join(',', refused.Details);
            LogNotFor(logger, workout.Id.Value, "WOD", details);
            return await SendAgainAsync(workout, box, null, contest, now, hasPhoto, $"wod:{details}", cancellationToken);
        }
        catch (CloudApiException refused) when (refused.Failure == CloudFailure.Rejected && contest is not null && IsAbout(refused, "contest"))
        {
            // It did not count for the contest (closed, typed in by hand, no longer in it): it still goes up, as the athlete's own.
            string details = string.Join(',', refused.Details);
            LogNotFor(logger, workout.Id.Value, "contest", details);
            return await SendAgainAsync(workout, box, wod, null, now, hasPhoto, $"contest:{details}", cancellationToken);
        }
        catch (CloudApiException refused) when (refused.Failure == CloudFailure.Rejected && box is not null && s_boxRefusals.Contains(refused.Code))
        {
            // The box no longer takes it (suspended, no longer a member): it still goes up, private.
            LogSentPrivate(logger, workout.Id.Value, refused.Code);
            return await SendAgainAsync(workout, null, null, contest, now, hasPhoto, refused.Code, cancellationToken);
        }
        catch (CloudApiException refused) when (refused.Failure == CloudFailure.Rejected)
        {
            LogRefused(logger, workout.Id.Value, refused.Code, string.Join(',', refused.Details));
            return new ResultUpload(workout.Id, UploadState.Rejected, Problem: ProblemOf(refused));
        }

        return new ResultUpload(workout.Id, UploadState.Uploaded, UploadedAt: now, PhotoPending: hasPhoto, HiddenOnServer: workout.IsHidden);
    }

    /// <summary>
    /// The phone's key for this session, before its first result goes up; if the server will not take it the results
    /// still go, just without the check. No network stops the round as for a result.
    /// </summary>
    private async Task<bool> SendDeviceKeyAsync(CloudSession session, CancellationToken cancellationToken)
    {
        try
        {
            await cloud.CallAsync(
                async (server, token, call) =>
                {
                    await results.RegisterDeviceKeyAsync(server, token, session.Tokens.SessionId, call);
                    return true;
                },
                cancellationToken);
        }
        catch (CloudApiException refused) when (refused.Failure == CloudFailure.Rejected)
        {
            LogRefused(logger, Guid.Empty, refused.Code, "device-key");
        }

        return true;
    }

    /// <summary>
    /// Tells the server the athlete hid the result, or showed it again. If the server no longer has it (deleted from
    /// another phone), there is nothing left to hide.
    /// </summary>
    private async Task<ResultUpload> SendHiddenAsync(CompletedWorkout workout, ResultUpload upload, CancellationToken cancellationToken)
    {
        try
        {
            await cloud.CallAsync(
                async (server, token, call) =>
                {
                    await results.HideAsync(server, token, workout.Id, workout.IsHidden, call);
                    return true;
                },
                cancellationToken);
        }
        catch (CloudApiException refused) when (refused.Failure == CloudFailure.Rejected)
        {
            LogRefused(logger, workout.Id.Value, refused.Code, "hidden");
        }

        return upload with { HiddenOnServer = workout.IsHidden, Attempts = 0, NextAttemptAt = null };
    }

    private async Task<ResultUpload> SendAgainAsync(CompletedWorkout workout, Guid? box, Guid? wod, Guid? contest, DateTimeOffset now, bool hasPhoto, string? note, CancellationToken cancellationToken)
    {
        try
        {
            await cloud.CallAsync((server, token, call) => SendAsync(server, token, workout, box, wod, contest, call), cancellationToken);
            return new ResultUpload(workout.Id, UploadState.Uploaded, UploadedAt: now, PhotoPending: hasPhoto, Problem: note, HiddenOnServer: workout.IsHidden);
        }
        catch (CloudApiException refused) when (refused.Failure == CloudFailure.Rejected && contest is not null && IsAbout(refused, "contest"))
        {
            // Without the box it could not go for the contest either: it goes up on its own.
            return await SendAgainAsync(workout, box, wod, null, now, hasPhoto, $"{note};contest:{string.Join(',', refused.Details)}", cancellationToken);
        }
        catch (CloudApiException refused) when (refused.Failure == CloudFailure.Rejected)
        {
            LogRefused(logger, workout.Id.Value, refused.Code, string.Join(',', refused.Details));
            return new ResultUpload(workout.Id, UploadState.Rejected, Problem: ProblemOf(refused));
        }
    }

    /// <summary>The server refused only what it was done for (a WOD or a contest), not the result itself.</summary>
    private static bool IsAbout(CloudApiException refused, string what)
        => refused.Code == "invalid_result" && refused.Details.Count > 0 && refused.Details.All(detail => detail.StartsWith(what, StringComparison.Ordinal));

    private async Task<ResultUpload> SendPhotoAsync(CompletedWorkout workout, ResultUpload upload, CancellationToken cancellationToken)
    {
        Stream? photo = photos.Open(workout.PhotoFileName!);
        if (photo is null)
        {
            return upload with { PhotoPending = false };
        }

        await using (photo)
        {
            try
            {
                await cloud.CallAsync(
                    async (server, token, call) =>
                    {
                        photo.Position = 0;
                        await results.UploadPhotoAsync(server, token, workout.Id, photo, "image/jpeg", call);
                        return true;
                    },
                    cancellationToken);
            }
            catch (CloudApiException refused) when (refused.Failure == CloudFailure.Rejected)
            {
                LogRefused(logger, workout.Id.Value, refused.Code, "photo");
            }
        }

        return upload with { PhotoPending = false };
    }

    private async Task<bool> SendAsync(Uri server, string token, CompletedWorkout workout, Guid? box, Guid? wod, Guid? contest, CancellationToken cancellationToken)
    {
        await results.UploadAsync(server, token, workout, box, wod, contest, cancellationToken);
        return true;
    }

    private static SyncReport Report(IReadOnlyList<CompletedWorkout> all, Dictionary<CompletedWorkoutId, ResultUpload> uploads, CloudProblem problem)
    {
        int uploaded = all.Count(workout => uploads.GetValueOrDefault(workout.Id)?.State == UploadState.Uploaded);
        int rejected = all.Count(workout => uploads.GetValueOrDefault(workout.Id)?.State == UploadState.Rejected);
        return new SyncReport(uploaded, all.Count - uploaded - rejected, rejected, problem);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The server refused result {ResultId}: {Code} {Details}. It stays on the phone.")]
    private static partial void LogRefused(ILogger logger, Guid resultId, string? code, string details);

    [LoggerMessage(Level = LogLevel.Information, Message = "Result {ResultId} did not count for its {What} ({Details}); it went up as the athlete's own.")]
    private static partial void LogNotFor(ILogger logger, Guid resultId, string what, string details);

    [LoggerMessage(Level = LogLevel.Information, Message = "The box refused result {ResultId} ({Code}); it went up private.")]
    private static partial void LogSentPrivate(ILogger logger, Guid resultId, string? code);
}
