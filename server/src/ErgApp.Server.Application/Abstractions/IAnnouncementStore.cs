using ErgApp.Server.Domain.Announcements;

namespace ErgApp.Server.Application.Abstractions;

public interface IAnnouncementStore
{
    Task<Announcement?> FindAsync(Guid announcementId, CancellationToken cancellationToken);

    /// <summary>A box's announcements, the newest first; with <paramref name="shownAt"/>, only those still shown then.</summary>
    Task<IReadOnlyList<Announcement>> OfBoxAsync(Guid boxId, DateTimeOffset? shownAt, CancellationToken cancellationToken);

    void Add(Announcement announcement);

    void Remove(Announcement announcement);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
