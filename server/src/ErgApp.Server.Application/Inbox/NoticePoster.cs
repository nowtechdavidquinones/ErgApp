using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Wods;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Inbox;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Inbox;

/// <summary>
/// Leaves notices in people's inboxes when something concerns them. The notices are added to the same unit of work as
/// what caused them, so they are saved with it or not at all. Nobody is told anything they could not see in the app: no
/// notice about a ranking that is hidden, or about a result its owner hid.
/// </summary>
public sealed class NoticePoster(INoticeStore notices, IAccountStore accounts, IWodStore wods, TimeProvider timeProvider)
{
    /// <summary>Every active member of the box but the coach who published it.</summary>
    public async Task WodPublishedAsync(Wod wod, Guid coachId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wod);
        DateTimeOffset now = timeProvider.GetUtcNow();
        foreach (BoxMember member in await accounts.MembersOfAsync(wod.BoxId, cancellationToken))
        {
            if (member.Membership.IsActive && member.User.Id != coachId)
            {
                notices.Add(Notice.For(member.User.Id, NoticeKind.WodPublished, now, coachId, wod.BoxId, wod.Id, wod.Title));
            }
        }
    }

    /// <summary>Every active member of the box but the coach who put the announcement up.</summary>
    public async Task AnnouncedAsync(Domain.Announcements.Announcement announcement, Guid coachId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(announcement);
        DateTimeOffset now = timeProvider.GetUtcNow();
        foreach (BoxMember member in await accounts.MembersOfAsync(announcement.BoxId, cancellationToken))
        {
            if (member.Membership.IsActive && member.User.Id != coachId)
            {
                notices.Add(Notice.For(member.User.Id, NoticeKind.Announcement, now, coachId, announcement.BoxId, announcement.Id, announcement.Title));
            }
        }
    }

    /// <summary>The owner of a result someone liked, once per person and result however often they like it again.</summary>
    public async Task LikedAsync(WorkoutResult result, Guid likedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!await notices.ExistsAsync(result.UserId, NoticeKind.Liked, likedBy, result.Id, cancellationToken))
        {
            notices.Add(Notice.For(result.UserId, NoticeKind.Liked, timeProvider.GetUtcNow(), likedBy, result.BoxId, result.Id, result.Name));
        }
    }

    /// <summary>The creator of a contest someone joined.</summary>
    public void ContestJoined(Contest contest, Guid joinedBy)
    {
        ArgumentNullException.ThrowIfNull(contest);
        if (contest.OwnerId != joinedBy)
        {
            notices.Add(Notice.For(contest.OwnerId, NoticeKind.ContestJoined, timeProvider.GetUtcNow(), joinedBy, null, contest.Id, contest.Title));
        }
    }

    /// <summary>The owner of a result typed in by hand, when a coach decides on it.</summary>
    public void Reviewed(WorkoutResult result, Guid coachId, bool approved)
    {
        ArgumentNullException.ThrowIfNull(result);
        notices.Add(Notice.For(result.UserId, NoticeKind.ResultReviewed, timeProvider.GetUtcNow(), coachId, result.BoxId, result.Id, result.Name, approved));
    }

    /// <summary>The owner of a result a coach has taken out of the box.</summary>
    public void Archived(WorkoutResult result, Guid coachId)
    {
        ArgumentNullException.ThrowIfNull(result);
        notices.Add(Notice.For(result.UserId, NoticeKind.ResultArchived, timeProvider.GetUtcNow(), coachId, result.BoxId, result.Id, result.Name));
    }

    /// <summary>Both athletes of a result a coach has given from one to the other.</summary>
    public void Transferred(WorkoutResult result, Guid previousOwner, Guid coachId)
    {
        ArgumentNullException.ThrowIfNull(result);
        DateTimeOffset now = timeProvider.GetUtcNow();
        notices.Add(Notice.For(result.UserId, NoticeKind.ResultReceived, now, coachId, result.BoxId, result.Id, result.Name));
        notices.Add(Notice.For(previousOwner, NoticeKind.ResultGivenAway, now, coachId, result.BoxId, result.Id, result.Name));
    }

    /// <summary>
    /// A result that now counts in a WOD's ranking (read from the monitor, or approved by a coach): those in the box
    /// it has just got ahead of, if the result the athlete had before was not already ahead of them.
    /// </summary>
    public async Task CountedForWodAsync(WorkoutResult result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.WodId is not Guid wodId || result.BoxId is not Guid boxId || !result.CountsInBox || result.IsHidden || result.BrokeRateCap)
        {
            return;
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Wod? wod = await wods.FindAsync(wodId, cancellationToken);
        if (wod is null || wod.BoxId != boxId || wod.RankingHiddenAt(now))
        {
            return;
        }

        HashSet<Guid> active = [.. (await accounts.MembersOfAsync(boxId, cancellationToken)).Where(member => member.Membership.IsActive).Select(member => member.User.Id)];
        List<WorkoutResult> counted = [.. (await wods.ResultsOfAsync(wodId, cancellationToken))
            .Where(other => other.Id != result.Id && other.BoxId == boxId && other.CountsInBox && active.Contains(other.UserId)), result];
        List<WorkoutResult> athletes = [.. counted.Where(other => other.UserId == result.UserId)];
        if (WodRanking.CountingOf(wod, athletes)?.Id != result.Id)
        {
            return;
        }

        WorkoutResult? before = WodRanking.CountingOf(wod, athletes.Where(other => other.Id != result.Id));
        foreach (IGrouping<Guid, WorkoutResult> theirs in counted.Where(other => other.UserId != result.UserId).GroupBy(other => other.UserId))
        {
            WorkoutResult? best = WodRanking.CountingOf(wod, theirs);
            if (best is { IsHidden: false } && WodRanking.IsAhead(result, best) && (before is null || !WodRanking.IsAhead(before, best)))
            {
                notices.Add(Notice.For(theirs.Key, NoticeKind.Beaten, now, result.UserId, boxId, wod.Id, wod.Title));
            }
        }
    }
}
