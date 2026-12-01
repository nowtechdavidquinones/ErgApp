using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Notifications;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

/// <summary>
/// The outbox. Dates are compared in memory, not in the query, because not every engine compares them the same way;
/// only pending rows are read, through the index on their status, the never-tried ones first.
/// </summary>
internal sealed class EfNotificationStore(ErgAppDbContext database) : INotificationStore
{
    public async Task<IReadOnlyList<Notification>> PendingAsync(int take, CancellationToken cancellationToken)
        => await database.Set<Notification>().Where(notification => notification.Status == NotificationStatus.Pending)
            .OrderBy(notification => notification.Attempts).ThenBy(notification => notification.Id)
            .Take(take).ToListAsync(cancellationToken);

    public async Task<bool> TrySaveClaimAsync(CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException conflict)
        {
            foreach (Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry in conflict.Entries)
            {
                entry.State = EntityState.Detached;
            }

            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
