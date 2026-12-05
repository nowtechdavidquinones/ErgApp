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

    public async Task<IReadOnlyList<WorkoutResult>> OfUserWithSegmentsAsync(Guid userId, DateTimeOffset? before, int take, CancellationToken cancellationToken)
    {
        IQueryable<WorkoutResult> query = database.Set<WorkoutResult>().AsNoTracking().Include(result => result.Segments).Where(result => result.UserId == userId);
        if (before is DateTimeOffset until)
        {
            DateTimeOffset utc = until.ToUniversalTime();
            query = query.Where(result => result.StartedAt < utc);
        }

        return await query.OrderByDescending(result => result.StartedAt).ThenBy(result => result.Id).Take(take).AsSplitQuery().ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BoxResult>> OfBoxAsync(Guid boxId, BoxResultFilter filter, DateTimeOffset? before, int take, CancellationToken cancellationToken, Guid? athleteId = null)
    {
        IQueryable<WorkoutResult> query = database.Set<WorkoutResult>().AsNoTracking().Where(result => result.BoxId == boxId);
        if (athleteId is Guid athlete)
        {
            query = query.Where(result => result.UserId == athlete);
        }

        query = filter switch
        {
            BoxResultFilter.Pending => query.Where(result => result.Review == ResultReview.Pending && result.ArchivedAt == null),
            BoxResultFilter.Flagged => query.Where(result => result.Suspicions != null && result.ReviewedAt == null && result.Review != ResultReview.Disqualified && result.ArchivedAt == null),
            _ => query,
        };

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

    public async Task<IReadOnlyList<WorkoutResult>> OfUsersBetweenAsync(IReadOnlyCollection<Guid> userIds, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken)
    {
        DateTimeOffset first = since.ToUniversalTime();
        DateTimeOffset last = until.ToUniversalTime();
        List<Guid> people = [.. userIds];
        return await database.Set<WorkoutResult>().AsNoTracking().Include(result => result.Segments)
            .Where(result => people.Contains(result.UserId) && result.StartedAt >= first && result.StartedAt < last)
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

    public void Remove(ResultPhoto photo) => database.Remove(photo);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);

    public Task<ResultLike?> FindLikeAsync(Guid resultId, Guid userId, CancellationToken cancellationToken)
        => database.Set<ResultLike>().FirstOrDefaultAsync(like => like.ResultId == resultId && like.UserId == userId, cancellationToken);

    public void Add(ResultLike resultLike) => database.Add(resultLike);

    public void Remove(ResultLike resultLike) => database.Remove(resultLike);

    public async Task<IReadOnlyDictionary<Guid, LikeSummary>> LikesOfAsync(IReadOnlyCollection<Guid> resultIds, Guid userId, CancellationToken cancellationToken)
    {
        if (resultIds.Count == 0)
        {
            return new Dictionary<Guid, LikeSummary>();
        }

        List<ResultLike> likes = await database.Set<ResultLike>().AsNoTracking().Where(like => resultIds.Contains(like.ResultId)).ToListAsync(cancellationToken);
        return likes.GroupBy(like => like.ResultId).ToDictionary(group => group.Key, group => new LikeSummary(group.Count(), group.Any(like => like.UserId == userId)));
    }
}
