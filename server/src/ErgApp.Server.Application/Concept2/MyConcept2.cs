using System.Security.Cryptography;
using System.Text;

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Concept2;
using ErgApp.Server.Domain.Results;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application.Concept2;

/// <summary>
/// An athlete's own Concept2 Logbook: connecting it (the athlete says yes on the Logbook's site, which sends them back
/// with a one-time state), whether new workouts go up by themselves, sending one by hand and disconnecting. Splitbox
/// asks only to read the athlete's profile and add results: it never changes or removes anything there.
/// </summary>
public sealed class MyConcept2(
    IConcept2Store store,
    IConcept2Logbook logbook,
    ISecretProtector secrets,
    IResultStore results,
    IAccountStore accounts,
    IOptions<Concept2Options> options,
    TimeProvider timeProvider)
{
    public const string Scope = "user:read,results:write";

    public bool IsAvailable => options.Value.IsEnabled;

    public async Task<Concept2Status> StatusAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Concept2Link? link = await store.FindLinkAsync(caller.UserId, cancellationToken);
        return new Concept2Status(IsAvailable, link, link is null ? new Concept2Counts(0, 0, 0) : await store.CountsAsync(caller.UserId, cancellationToken));
    }

    /// <summary>Where to send the athlete to say yes; the state that brings them back works once, for ten minutes.</summary>
    public async Task<Outcome<Uri>> StartAsync(Caller caller, string? timeZone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!IsAvailable)
        {
            return Outcome.Fail<Uri>(AccountError.Concept2Unavailable);
        }

        string zone = timeZone?.Trim() ?? string.Empty;
        if (zone.Length is 0 or > 64 || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
        {
            return Outcome.Fail<Uri>(AccountError.InvalidTimeZone);
        }

        string state = Base64Url(RandomNumberGenerator.GetBytes(32));
        await store.RemoveRequestsOfAsync(caller.UserId, cancellationToken);
        store.Add(Concept2LinkRequest.For(Hash(state), caller.UserId, zone, timeProvider.GetUtcNow()));
        await store.SaveChangesAsync(cancellationToken);
        Concept2Options settings = options.Value;
        string query = string.Join('&',
            $"client_id={Uri.EscapeDataString(settings.ClientId!)}",
            $"scope={Uri.EscapeDataString(Scope)}",
            "response_type=code",
            $"redirect_uri={Uri.EscapeDataString(settings.RedirectUri.ToString())}",
            $"state={state}");
        return Outcome.Success(new Uri(settings.BaseUrl, $"oauth/authorize?{query}"));
    }

    /// <summary>The Logbook sends the athlete back: the state says who, the code gives the tokens.</summary>
    public async Task<Outcome<Concept2Link>> CompleteAsync(string? code, string? state, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (!IsAvailable || string.IsNullOrWhiteSpace(state) || state.Length > 200)
        {
            return Outcome.Fail<Concept2Link>(AccountError.Concept2LinkExpired);
        }

        Concept2LinkRequest? request = await store.FindRequestAsync(Hash(state), cancellationToken);
        DateTimeOffset now = timeProvider.GetUtcNow();
        if (request is null)
        {
            return Outcome.Fail<Concept2Link>(AccountError.Concept2LinkExpired);
        }

        store.Remove(request);
        await store.SaveChangesAsync(cancellationToken);
        if (!request.IsValidAt(now) || string.IsNullOrWhiteSpace(code) || code.Length > 2000)
        {
            return Outcome.Fail<Concept2Link>(AccountError.Concept2LinkExpired);
        }

        Concept2Grant? grant = await logbook.ExchangeAsync(code, cancellationToken);
        if (grant is null)
        {
            return Outcome.Fail<Concept2Link>(AccountError.Concept2Refused);
        }

        Concept2Account? account = await logbook.AccountAsync(grant.AccessToken, cancellationToken);
        Concept2Tokens tokens = Protect(grant, now);
        Concept2Link? link = await store.FindLinkAsync(request.UserId, cancellationToken);
        if (link is null)
        {
            link = Concept2Link.Connect(request.UserId, tokens, account?.Id, account?.Username, request.TimeZone, now);
            store.Add(link);
        }
        else
        {
            link.Reconnect(tokens, account?.Id, account?.Username, request.TimeZone, now);
        }

        accounts.Add(AuditEntry.Record(now, "concept2_linked", request.UserId, null, client.IpAddress, client.Device, account?.Username is string name ? $"logbook {name}" : null));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(link);
    }

    public async Task<Outcome<Concept2Status>> ChooseAsync(Caller caller, bool automatic, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Concept2Link? link = await store.FindLinkAsync(caller.UserId, cancellationToken);
        if (link is null)
        {
            return Outcome.Fail<Concept2Status>(AccountError.Concept2NotLinked);
        }

        link.ChooseAutomatic(automatic);
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(await StatusAsync(caller, cancellationToken));
    }

    /// <summary>Forgets the tokens and what was still waiting; what is already in the Logbook stays there.</summary>
    public async Task<Outcome<bool>> UnlinkAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Concept2Link? link = await store.FindLinkAsync(caller.UserId, cancellationToken);
        if (link is null)
        {
            return Outcome.Success(true);
        }

        store.Remove(link);
        await store.RemovePendingOfAsync(caller.UserId, cancellationToken);
        accounts.Add(AuditEntry.Record(timeProvider.GetUtcNow(), "concept2_unlinked", caller.UserId, null, caller.Client.IpAddress, caller.Client.Device, null));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>
    /// Sends one of the caller's workouts (an older one, or one that could not go): only if it can go up, and never twice.
    /// Someone else's result does not exist.
    /// </summary>
    public async Task<Outcome<Concept2Upload>> SendAsync(Caller caller, Guid resultId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Concept2Link? link = await store.FindLinkAsync(caller.UserId, cancellationToken);
        if (link is null)
        {
            return Outcome.Fail<Concept2Upload>(AccountError.Concept2NotLinked);
        }

        WorkoutResult? result = await results.FindAsync(resultId, cancellationToken);
        if (result?.UserId != caller.UserId)
        {
            return Outcome.Fail<Concept2Upload>(AccountError.NotFound);
        }

        if (Concept2Workout.WhyNot(result) is string why)
        {
            return Outcome.Fail<Concept2Upload>(AccountError.Concept2NotEligible, [why]);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Concept2Upload? upload = await store.FindUploadAsync(resultId, cancellationToken);
        if (upload is null)
        {
            upload = Concept2Upload.Queue(resultId, caller.UserId, now);
            store.Add(upload);
        }
        else if (upload.State is Concept2UploadState.GaveUp or Concept2UploadState.Refused)
        {
            upload.Retry(now);
        }

        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(upload);
    }

    private Concept2Tokens Protect(Concept2Grant grant, DateTimeOffset now)
        => new(secrets.Protect(grant.AccessToken), secrets.Protect(grant.RefreshToken), now + grant.ExpiresIn);

    internal static string Hash(string state) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed record Concept2Status(bool IsAvailable, Concept2Link? Link, Concept2Counts Counts);
