using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

/// <summary>Dates are kept in UTC, so they sort the same on every engine.</summary>
internal sealed class EfResultStore(ErgAppDbContext database) : IResultStore
{
    public Task<WorkoutResult?> FindAsync(Guid resultId, CancellationToken cancellationToken)
        => database.Set<WorkoutResult>().Include(result => result.Segments).FirstOrDefaultAsync(result => result.Id == resultId, cancellationToken);

    public async Task<IReadOnlyList<WorkoutResult>> OfUserAsync(Guid userId, DateTimeOffset? before, int take, CancellationToken cancellationToken)
    {
        IQueryable<WorkoutResult> query = database.Set<WorkoutResult>().AsNoTracking().Where(result => result.UserId == userId);
        if (before is DateTimeOffset until)
        {
            DateTimeOffset utc = until.ToUniversalTime();
            query = query.Where(result => result.StartedAt < utc);
        }

        return await query.OrderByDescending(result => result.StartedAt).ThenBy(result => result.Id).Take(take).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BoxResult>> OfBoxAsync(Guid boxId, bool pendingOnly, DateTimeOffset? before, int take, CancellationToken cancellationToken)
    {
        IQueryable<WorkoutResult> query = database.Set<WorkoutResult>().AsNoTracking().Where(result => result.BoxId == boxId);
        if (pendingOnly)
        {
            query = query.Where(result => result.Review == ResultReview.Pending);
        }

        if (before is DateTimeOffset until)
        {
            DateTimeOffset utc = until.ToUniversalTime();
            query = query.Where(result => result.StartedAt < utc);
        }

        return await query
            .OrderByDescending(result => result.StartedAt).ThenBy(result => result.Id)
            .Take(take)
            .Join(database.Set<UserAccount>(), result => result.UserId, user => user.Id, (result, user) => new BoxResult(result, user.DisplayName))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WorkoutResult>> OfBoxBetweenAsync(Guid boxId, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken)
    {
        DateTimeOffset first = since.ToUniversalTime();
        DateTimeOffset last = until.ToUniversalTime();
        return await database.Set<WorkoutResult>().AsNoTracking().Include(result => result.Segments)
            .Where(result => result.BoxId == boxId && result.StartedAt >= first && result.StartedAt < last)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> TryAddAsync(WorkoutResult result, CancellationToken cancellationToken)
    {
        database.Add(result);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            database.ChangeTracker.Clear();
            if (await database.Set<WorkoutResult>().AsNoTracking().AnyAsync(saved => saved.Id == result.Id, cancellationToken))
            {
                return false;
            }

            throw;
        }
    }

    public void Remove(WorkoutResult result) => database.Remove(result);

    public Task<ResultPhoto?> FindPhotoAsync(Guid resultId, CancellationToken cancellationToken)
        => database.Set<ResultPhoto>().FirstOrDefaultAsync(photo => photo.ResultId == resultId, cancellationToken);

    public void Add(ResultPhoto photo) => database.Add(photo);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
