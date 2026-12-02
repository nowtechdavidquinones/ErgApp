using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Challenges;

using Microsoft.EntityFrameworkCore;

namespace ErgApp.Server.Infrastructure.Persistence;

internal sealed class EfChallengeStore(ErgAppDbContext database) : IChallengeStore
{
    public Task<Challenge?> FindAsync(Guid challengeId, CancellationToken cancellationToken)
        => database.Set<Challenge>().Include(challenge => challenge.Members).FirstOrDefaultAsync(challenge => challenge.Id == challengeId, cancellationToken);

    public async Task<IReadOnlyList<Challenge>> GlobalAsync(DateOnly endedAfter, CancellationToken cancellationToken)
        => await database.Set<Challenge>().AsNoTracking().Include(challenge => challenge.Members)
            .Where(challenge => challenge.BoxId == null && challenge.LastDay > endedAfter)
            .OrderBy(challenge => challenge.FirstDay).ThenBy(challenge => challenge.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Challenge>> OfBoxAsync(Guid boxId, CancellationToken cancellationToken)
        => await database.Set<Challenge>().AsNoTracking().Where(challenge => challenge.BoxId == boxId)
            .OrderByDescending(challenge => challenge.FirstDay).ThenBy(challenge => challenge.Name)
            .ToListAsync(cancellationToken);

    public void Add(Challenge challenge) => database.Add(challenge);

    public void Remove(Challenge challenge) => database.Remove(challenge);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);
}
