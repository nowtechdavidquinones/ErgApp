using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Results;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfContestStore(ErgAppDbContext database) : IContestStore
{
    public Task<Contest?> FindAsync(Guid contestId, CancellationToken cancellationToken)
        => Contests().FirstOrDefaultAsync(contest => contest.Id == contestId, cancellationToken);

    public Task<Contest?> FindByCodeAsync(string code, CancellationToken cancellationToken)
        => Contests().FirstOrDefaultAsync(contest => contest.Code == code, cancellationToken);

    public Task<Contest?> FindByInviteAsync(string invite, CancellationToken cancellationToken)
        => Contests().FirstOrDefaultAsync(contest => contest.Invite == invite, cancellationToken);

    public async Task<IReadOnlyList<Contest>> OfMemberAsync(Guid userId, DateTimeOffset closedAfter, CancellationToken cancellationToken)
    {
        List<Guid> ids = await database.Set<ContestMember>().AsNoTracking()
            .Where(member => member.UserId == userId)
            .Select(member => member.ContestId)
            .ToListAsync(cancellationToken);
        List<Contest> found = await Contests().AsNoTracking().Where(contest => ids.Contains(contest.Id)).ToListAsync(cancellationToken);
        return [.. found.Where(contest => contest.ClosesAt > closedAfter)];
    }

    public async Task<IReadOnlyList<Contest>> GlobalAsync(DateTimeOffset closedAfter, CancellationToken cancellationToken)
    {
        DateTimeOffset after = closedAfter.ToUniversalTime();
        List<Contest> found = await Contests().AsNoTracking().Where(contest => contest.IsGlobal).ToListAsync(cancellationToken);
        return [.. found.Where(contest => contest.ClosesAt > after).OrderBy(contest => contest.OpensAt)];
    }

    public async Task<int> OpenOwnedByAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<DateTimeOffset> closes = await database.Set<Contest>().AsNoTracking()
            .Where(contest => contest.OwnerId == userId && !contest.IsGlobal)
            .Select(contest => contest.ClosesAt)
            .ToListAsync(cancellationToken);
        return closes.Count(closesAt => closesAt > now);
    }

    public async Task<IReadOnlyList<WorkoutResult>> ResultsOfAsync(Guid contestId, CancellationToken cancellationToken)
        => await database.Set<WorkoutResult>().AsNoTracking().Where(result => result.ContestId == contestId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> NamesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        => await database.Set<UserAccount>().AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellationToken);

    public void Add(Contest contest) => database.Add(contest);

    public async Task RemoveAsync(Contest contest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contest);
        foreach (WorkoutResult result in await database.Set<WorkoutResult>().Where(result => result.ContestId == contest.Id).ToListAsync(cancellationToken))
        {
            result.LeaveContest();
        }

        database.Remove(contest);
    }

    public async Task UnlinkResultsAsync(Guid contestId, Guid userId, CancellationToken cancellationToken)
    {
        foreach (WorkoutResult result in await database.Set<WorkoutResult>().Where(result => result.ContestId == contestId && result.UserId == userId).ToListAsync(cancellationToken))
        {
            result.LeaveContest();
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);

    /// <summary>
    /// Window times are compared in memory: SQLite (development and tests) cannot compare DateTimeOffset in a query.
    /// </summary>
    private IQueryable<Contest> Contests()
        => database.Set<Contest>().Include(contest => contest.Segments).Include(contest => contest.Members).AsSplitQuery();
}
