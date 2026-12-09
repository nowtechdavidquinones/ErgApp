using ErgApp.Server.Application.Concept2;
using ErgApp.Server.Domain.Concept2;
using ErgApp.Server.Domain.Results;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfConcept2Store(ErgAppDbContext database) : IConcept2Store
{
    public Task<Concept2Link?> FindLinkAsync(Guid userId, CancellationToken cancellationToken)
        => database.Set<Concept2Link>().FirstOrDefaultAsync(link => link.UserId == userId, cancellationToken);

    public void Add(Concept2Link link) => database.Add(link);

    public void Remove(Concept2Link link) => database.Remove(link);

    public Task<Concept2LinkRequest?> FindRequestAsync(string stateHash, CancellationToken cancellationToken)
        => database.Set<Concept2LinkRequest>().FirstOrDefaultAsync(request => request.StateHash == stateHash, cancellationToken);

    public async Task RemoveRequestsOfAsync(Guid userId, CancellationToken cancellationToken)
        => database.RemoveRange(await database.Set<Concept2LinkRequest>().Where(request => request.UserId == userId).ToListAsync(cancellationToken));

    public void Add(Concept2LinkRequest request) => database.Add(request);

    public void Remove(Concept2LinkRequest request) => database.Remove(request);

    public Task<Concept2Upload?> FindUploadAsync(Guid resultId, CancellationToken cancellationToken)
        => database.Set<Concept2Upload>().FirstOrDefaultAsync(upload => upload.ResultId == resultId, cancellationToken);

    public void Add(Concept2Upload upload) => database.Add(upload);

    public async Task<Concept2Counts> CountsAsync(Guid userId, CancellationToken cancellationToken)
    {
        List<Concept2UploadState> states = await database.Set<Concept2Upload>().AsNoTracking()
            .Where(upload => upload.UserId == userId && upload.State != Concept2UploadState.Skipped)
            .Select(upload => upload.State)
            .ToListAsync(cancellationToken);
        return new Concept2Counts(
            states.Count(state => state is Concept2UploadState.Uploaded or Concept2UploadState.AlreadyThere),
            states.Count(state => state == Concept2UploadState.Pending),
            states.Count(state => state is Concept2UploadState.Refused or Concept2UploadState.GaveUp));
    }

    public async Task RemovePendingOfAsync(Guid userId, CancellationToken cancellationToken)
        => database.RemoveRange(await database.Set<Concept2Upload>()
            .Where(upload => upload.UserId == userId && upload.State == Concept2UploadState.Pending)
            .ToListAsync(cancellationToken));

    public async Task<IReadOnlyList<WorkoutResult>> NewResultsAsync(int take, CancellationToken cancellationToken)
    {
        IQueryable<Concept2Link> automatic = database.Set<Concept2Link>().Where(link => link.UploadsAutomatically && !link.NeedsReconnect);
        List<(Guid Id, DateTimeOffset UploadedAt, DateTimeOffset LinkedAt)> candidates = [.. (await (
                from result in database.Set<WorkoutResult>().AsNoTracking()
                join link in automatic on result.UserId equals link.UserId
                where !database.Set<Concept2Upload>().Any(upload => upload.ResultId == result.Id)
                select new { result.Id, result.UploadedAt, link.LinkedAt })
            .ToListAsync(cancellationToken))
            .Select(row => (row.Id, row.UploadedAt, row.LinkedAt))];

        // Compared here, in UTC: SQLite keeps these moments as text that does not order across offsets.
        List<Guid> ids = [.. candidates
            .Where(row => row.UploadedAt.ToUniversalTime() >= row.LinkedAt.ToUniversalTime())
            .OrderBy(row => row.UploadedAt.ToUniversalTime())
            .Take(take)
            .Select(row => row.Id)];
        return ids.Count == 0
            ? []
            : await database.Set<WorkoutResult>().AsNoTracking().Include(result => result.Segments).Where(result => ids.Contains(result.Id)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Concept2Upload>> DueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
    {
        DateTimeOffset utc = now.ToUniversalTime();
        List<Concept2Upload> pending = await database.Set<Concept2Upload>().Where(upload => upload.State == Concept2UploadState.Pending).ToListAsync(cancellationToken);
        return [.. pending.Where(upload => upload.NextAttemptAt.ToUniversalTime() <= utc).OrderBy(upload => upload.NextAttemptAt.ToUniversalTime()).Take(take)];
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
