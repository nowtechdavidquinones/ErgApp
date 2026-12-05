using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfWodStore(ErgAppDbContext database) : IWodStore
{
    public Task<Wod?> FindAsync(Guid wodId, CancellationToken cancellationToken)
        => database.Set<Wod>().Include(wod => wod.Segments).FirstOrDefaultAsync(wod => wod.Id == wodId, cancellationToken);

    public async Task<IReadOnlyList<Wod>> OfBoxAsync(Guid boxId, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken)
        => await database.Set<Wod>().AsNoTracking().Include(wod => wod.Segments)
            .Where(wod => wod.BoxId == boxId && wod.Day >= firstDay && wod.Day <= lastDay)
            .OrderBy(wod => wod.Day).ThenBy(wod => wod.Title)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Wod>> LatestOfBoxAsync(Guid boxId, int take, CancellationToken cancellationToken)
        => await database.Set<Wod>().AsNoTracking().Include(wod => wod.Segments)
            .Where(wod => wod.BoxId == boxId)
            .OrderByDescending(wod => wod.Day)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<WorkoutResult>> ResultsOfAsync(Guid wodId, CancellationToken cancellationToken)
        => await database.Set<WorkoutResult>().AsNoTracking().Where(result => result.WodId == wodId).ToListAsync(cancellationToken);

    public void Add(Wod wod) => database.Add(wod);

    public async Task RemoveAsync(Wod wod, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wod);
        foreach (WorkoutResult result in await database.Set<WorkoutResult>().Where(result => result.WodId == wod.Id).ToListAsync(cancellationToken))
        {
            result.LeaveWod();
        }

        database.Remove(wod);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
