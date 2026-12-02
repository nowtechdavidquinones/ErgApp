using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Results;
using ErgApp.Server.Domain.Inbox;

namespace ErgApp.Server.Application.Inbox;

/// <summary>Each person's inbox: only their own notices, the newest first; those older than two months go away.</summary>
public sealed class MyNotices(INoticeStore notices, ResultAccess access, TimeProvider timeProvider)
{
    public const int LargestPage = 50;

    public async Task<Outcome<NoticePage>> ListAsync(Caller caller, DateTimeOffset? before, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<NoticePage>(problem);
        }

        if (before is null)
        {
            await notices.PruneAsync(caller.UserId, timeProvider.GetUtcNow().AddDays(-Notice.KeepDays), cancellationToken);
        }

        int size = Math.Clamp(take, 1, LargestPage);
        IReadOnlyList<NoticeEntry> page = await notices.MineAsync(caller.UserId, before, size, cancellationToken);
        int unread = await notices.UnreadCountAsync(caller.UserId, cancellationToken);
        return Outcome.Success(new NoticePage(page, unread, page.Count == size ? page[^1].Notice.CreatedAt : null));
    }

    /// <summary>Everything in the inbox, read.</summary>
    public async Task<Outcome<bool>> ReadAllAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<bool>(problem);
        }

        IReadOnlyList<Notice> unread = await notices.UnreadAsync(caller.UserId, cancellationToken);
        if (unread.Count > 0)
        {
            DateTimeOffset now = timeProvider.GetUtcNow();
            foreach (Notice notice in unread)
            {
                notice.MarkRead(now);
            }

            await notices.SaveChangesAsync(cancellationToken);
        }

        return Outcome.Success(true);
    }
}

/// <summary>A page of notices, how many are unread in all, and where the next page starts.</summary>
public sealed record NoticePage(IReadOnlyList<NoticeEntry> Items, int Unread, DateTimeOffset? Next);
