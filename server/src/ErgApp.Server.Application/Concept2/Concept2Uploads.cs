using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Concept2;
using ErgApp.Server.Domain.Results;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Concept2;

/// <summary>
/// Sends workouts to the athletes' Logbooks in the background. New results of those who upload automatically are looked
/// at once: those that can go up are queued, the rest left. Each queued workout is sent once; if the Logbook cannot be
/// reached it waits longer each time, and if it refuses the tokens the athlete is asked to connect again. The log holds
/// counts and kinds, never tokens or workouts.
/// </summary>
public sealed partial class Concept2Uploads(
    IConcept2Store store,
    IConcept2Logbook logbook,
    ISecretProtector secrets,
    IResultStore results,
    IAccountStore accounts,
    IOptions<Concept2Options> options,
    TimeProvider timeProvider,
    ILogger<Concept2Uploads> logger)
{
    private const int Batch = 25;
    private static readonly TimeSpan s_renewBefore = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan s_waitForReconnect = TimeSpan.FromHours(1);

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.IsEnabled)
        {
            return;
        }

        await QueueNewAsync(cancellationToken);
        int sent = 0;
        foreach (Concept2Upload upload in await store.DueAsync(timeProvider.GetUtcNow(), Batch, cancellationToken))
        {
            if (await SendAsync(upload, cancellationToken))
            {
                sent++;
            }

            await store.SaveChangesAsync(cancellationToken);
        }

        if (sent > 0)
        {
            LogSent(sent);
        }
    }

    private async Task QueueNewAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        IReadOnlyList<WorkoutResult> fresh = await store.NewResultsAsync(Batch * 4, cancellationToken);
        foreach (WorkoutResult result in fresh)
        {
            store.Add(Concept2Workout.WhyNot(result) is string why
                ? Concept2Upload.Skip(result.Id, result.UserId, why, now)
                : Concept2Upload.Queue(result.Id, result.UserId, now));
        }

        if (fresh.Count > 0)
        {
            await store.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<bool> SendAsync(Concept2Upload upload, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        Concept2Link? link = await store.FindLinkAsync(upload.UserId, cancellationToken);
        if (link is null || link.NeedsReconnect)
        {
            upload.Wait(now + s_waitForReconnect);
            return false;
        }

        string? token = await AccessTokenAsync(link, now, cancellationToken);
        if (token is null)
        {
            upload.Wait(now + s_waitForReconnect);
            return false;
        }

        WorkoutResult? result = await results.FindAsync(upload.ResultId, cancellationToken);
        AthleteProfile? profile = await accounts.FindProfileAsync(upload.UserId, cancellationToken);
        Concept2Workout? workout = result is null ? null : Concept2Workout.From(result, profile?.WeightClass, link.TimeZone);
        if (workout is null)
        {
            upload.Refused(result is null ? "gone" : Concept2Workout.WhyNot(result) ?? "not_eligible", now);
            return false;
        }

        Concept2Answer answer;
        try
        {
            answer = await logbook.AddAsync(token, workout, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            answer = new Concept2Answer(Concept2AnswerKind.Unavailable, Error: "unreachable");
        }

        switch (answer.Kind)
        {
            case Concept2AnswerKind.Created:
                upload.Uploaded(answer.Id, now);
                return true;
            case Concept2AnswerKind.Duplicate:
                upload.AlreadyThere(now);
                return false;
            case Concept2AnswerKind.Refused:
                upload.Refused(answer.Error ?? "refused", now);
                LogRefused(answer.Error ?? "refused");
                return false;
            case Concept2AnswerKind.Unauthorized:
                link.Broke("unauthorized");
                upload.Wait(now + s_waitForReconnect);
                return false;
            default:
                upload.Missed(answer.Error ?? "unavailable", now);
                return false;
        }
    }

    /// <summary>The access token, renewed first when it is about to end; none when the athlete has to connect again.</summary>
    private async Task<string?> AccessTokenAsync(Concept2Link link, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (link.AccessTokenExpiresAt - now > s_renewBefore && secrets.Unprotect(link.ProtectedAccessToken) is string current)
        {
            return current;
        }

        string? refresh = secrets.Unprotect(link.ProtectedRefreshToken);
        Concept2Grant? grant;
        try
        {
            grant = refresh is null ? null : await logbook.RefreshAsync(refresh, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            link.Failed("unreachable");
            return null;
        }

        if (grant is null)
        {
            link.Broke("reconnect");
            return null;
        }

        link.Renew(new Concept2Tokens(secrets.Protect(grant.AccessToken), secrets.Protect(grant.RefreshToken), now + grant.ExpiresIn));
        return grant.AccessToken;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Concept2 Logbook: {Count} workouts added.")]
    private partial void LogSent(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Concept2 Logbook refused a workout: {Reason}.")]
    private partial void LogRefused(string reason);
}
