using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Announcements;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfAnnouncementStore(ErgAppDbContext database) : IAnnouncementStore
{
    public Task<Announcement?> FindAsync(Guid announcementId, CancellationToken cancellationToken)
        => database.Set<Announcement>().FirstOrDefaultAsync(announcement => announcement.Id == announcementId, cancellationToken);

    public async Task<IReadOnlyList<Announcement>> OfBoxAsync(Guid boxId, DateTimeOffset? shownAt, CancellationToken cancellationToken)
    {
        IQueryable<Announcement> query = database.Set<Announcement>().AsNoTracking().Where(announcement => announcement.BoxId == boxId);
        if (shownAt is DateTimeOffset now)
        {
            DateTimeOffset utc = now.ToUniversalTime();
            query = query.Where(announcement => announcement.ExpiresAt > utc);
        }

        return await query.OrderByDescending(announcement => announcement.CreatedAt).Take(200).ToListAsync(cancellationToken);
    }

    public void Add(Announcement announcement) => database.Add(announcement);

    public void Remove(Announcement announcement) => database.Remove(announcement);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
