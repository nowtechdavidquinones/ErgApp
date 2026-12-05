using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Inbox;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Announcements;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Announcements;

/// <summary>
/// A box's announcements: its members see the ones still up; its coaches see them all, put them up (everyone else in
/// the box is told, with a push), change and take them down. Every change is in the audit log.
/// </summary>
public sealed class BoxAnnouncements(IAnnouncementStore announcements, IAccountStore accounts, BoxAccess access, NoticePoster notices, TimeProvider timeProvider)
{
    /// <summary>Those still up; a coach asking for <paramref name="all"/> gets the expired ones too.</summary>
    public async Task<Outcome<IReadOnlyList<Announcement>>> ListAsync(Caller caller, Guid boxId, bool all, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, all ? BoxPermissions.Coach : BoxPermissions.None, cancellationToken);
        return member.Succeeded
            ? Outcome.Success(await announcements.OfBoxAsync(boxId, all ? null : timeProvider.GetUtcNow(), cancellationToken))
            : Outcome.Fail<IReadOnlyList<Announcement>>(member.Error!.Value);
    }

    public async Task<Outcome<Announcement>> PostAsync(Caller caller, Guid boxId, AnnouncementInput input, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<Announcement>(coach.Error!.Value);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        IReadOnlyList<string> problems = Announcement.Problems(input, now);
        if (problems.Count > 0)
        {
            return Outcome.Fail<Announcement>(AccountError.InvalidAnnouncement, problems);
        }

        Announcement announcement = Announcement.Post(boxId, input, caller.UserId, now);
        announcements.Add(announcement);
        await notices.AnnouncedAsync(announcement, caller.UserId, cancellationToken);
        accounts.Add(AuditEntry.Record(now, "announcement_posted", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"announcement {announcement.Id}"));
        await announcements.SaveChangesAsync(cancellationToken);
        return Outcome.Success(announcement);
    }

    /// <summary>A change says nothing to anyone again: those who were told already have it on their home screen.</summary>
    public async Task<Outcome<Announcement>> ChangeAsync(Caller caller, Guid boxId, Guid announcementId, AnnouncementInput input, CancellationToken cancellationToken)
    {
        Outcome<Announcement> found = await CoachsAsync(caller, boxId, announcementId, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        IReadOnlyList<string> problems = Announcement.Problems(input, now);
        if (problems.Count > 0)
        {
            return Outcome.Fail<Announcement>(AccountError.InvalidAnnouncement, problems);
        }

        found.Value!.Change(input, now);
        accounts.Add(AuditEntry.Record(now, "announcement_changed", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"announcement {announcementId}"));
        await announcements.SaveChangesAsync(cancellationToken);
        return found;
    }

    public async Task<Outcome<bool>> DeleteAsync(Caller caller, Guid boxId, Guid announcementId, CancellationToken cancellationToken)
    {
        Outcome<Announcement> found = await CoachsAsync(caller, boxId, announcementId, cancellationToken);
        if (!found.Succeeded)
        {
            return Outcome.Fail<bool>(found.Error!.Value);
        }

        announcements.Remove(found.Value!);
        accounts.Add(AuditEntry.Record(timeProvider.GetUtcNow(), "announcement_deleted", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"announcement {announcementId}"));
        await announcements.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    private async Task<Outcome<Announcement>> CoachsAsync(Caller caller, Guid boxId, Guid announcementId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<Announcement>(coach.Error!.Value);
        }

        Announcement? announcement = await announcements.FindAsync(announcementId, cancellationToken);
        return announcement?.BoxId == boxId ? Outcome.Success(announcement) : Outcome.Fail<Announcement>(AccountError.NotFound);
    }
}
