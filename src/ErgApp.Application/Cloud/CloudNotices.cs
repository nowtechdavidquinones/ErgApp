using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Cloud;

public enum CloudNoticeKind
{
    WodPublished,
    Beaten,
    Liked,
    ContestJoined,
    ResultReviewed,

    /// <summary>A coach took one of their results out of the box because it was wrong.</summary>
    ResultArchived,

    /// <summary>A coach gave them a result recorded on someone else's phone.</summary>
    ResultReceived,

    /// <summary>A coach gave one of their results to the athlete who actually did it.</summary>
    ResultGivenAway,

    /// <summary>A kind a newer server sends that this version does not know: shown plainly.</summary>
    Other,

    /// <summary>A coach put up an announcement for the box (after <see cref="Other"/>, so saved notices keep their kind).</summary>
    Announcement,
}

/// <summary>A notice in the athlete's inbox: what happened, who did it (empty once their account is gone) and what it is about.</summary>
public sealed record CloudNotice(
    Guid Id,
    CloudNoticeKind Kind,
    DateTimeOffset CreatedAt,
    bool Read,
    string? Actor,
    string? Title,
    Guid? SubjectId,
    bool? Approved = null);

/// <summary>The newest notices and how many are unread in all.</summary>
public sealed record CloudNoticePage(IReadOnlyList<CloudNotice> Items, int Unread)
{
    public static readonly CloudNoticePage Empty = new([], 0);
}

public interface ICloudNotices
{
    Task<CloudNoticePage> NoticesAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task ReadAllAsync(Uri server, string accessToken, CancellationToken cancellationToken);
}

/// <summary>The last inbox the server gave each account, for when there is no network.</summary>
public interface INoticeCache
{
    Task SaveAsync(Guid userId, CloudNoticePage page, CancellationToken cancellationToken);

    Task<CloudNoticePage?> LoadAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>The inbox as it stands: from the server, or the last one kept when there is no network.</summary>
public sealed record InboxNow(CloudNoticePage Page, bool FromPhone, CloudProblem Problem)
{
    public static readonly InboxNow None = new(CloudNoticePage.Empty, false, CloudProblem.NotSignedIn);
}

/// <summary>
/// The athlete's inbox: what happened in their box and contests that concerns them. Without network the last one kept
/// is shown; marking it read waits for the network.
/// </summary>
public sealed partial class Inbox(CloudConnection cloud, ICloudNotices api, INoticeCache cache, ILogger<Inbox> logger)
{
    public async Task<InboxNow> LoadAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await cloud.ReadySessionAsync(cancellationToken);
        if (session?.Account is not CloudAccount account)
        {
            return InboxNow.None;
        }

        try
        {
            CloudNoticePage page = await cloud.CallAsync((server, token, call) => api.NoticesAsync(server, token, call), cancellationToken);
            await cache.SaveAsync(account.UserId, page, cancellationToken);
            return new InboxNow(page, false, CloudProblem.None);
        }
        catch (CloudSignedOutException signedOut)
        {
            return InboxNow.None with { Problem = signedOut.Reason };
        }
        catch (CloudApiException exception)
        {
            LogFromPhone(logger, exception.Failure, exception.Code);
            CloudNoticePage kept = await cache.LoadAsync(account.UserId, cancellationToken) ?? CloudNoticePage.Empty;
            return new InboxNow(kept, true, exception.Failure == CloudFailure.Unreachable ? CloudProblem.Unreachable : CloudProblem.Other);
        }
    }

    /// <summary>Everything read, on the server and in the copy kept on the phone.</summary>
    public async Task<CloudReply<bool>> ReadAllAsync(CancellationToken cancellationToken)
    {
        CloudReply<bool> done = await CloudReplies.RunAsync(cloud, (server, token, call) => api.ReadAllAsync(server, token, call), cancellationToken);
        if (done.Succeeded && (await cloud.ReadySessionAsync(cancellationToken))?.Account is CloudAccount account
            && await cache.LoadAsync(account.UserId, cancellationToken) is CloudNoticePage kept)
        {
            await cache.SaveAsync(account.UserId, new CloudNoticePage([.. kept.Items.Select(notice => notice with { Read = true })], 0), cancellationToken);
        }

        return done;
    }

    /// <summary>The unread notices newer than that moment, oldest first: what to tell the athlete about now.</summary>
    public static IReadOnlyList<CloudNotice> NewSince(CloudNoticePage page, DateTimeOffset since)
    {
        ArgumentNullException.ThrowIfNull(page);
        return [.. page.Items.Where(notice => !notice.Read && notice.CreatedAt > since).OrderBy(notice => notice.CreatedAt)];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The inbox comes from the phone ({Failure}, {Code}).")]
    private static partial void LogFromPhone(ILogger logger, CloudFailure failure, string? code);
}
