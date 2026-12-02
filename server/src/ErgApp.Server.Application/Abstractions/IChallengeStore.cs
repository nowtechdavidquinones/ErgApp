using ErgApp.Server.Domain.Challenges;

namespace ErgApp.Server.Application.Abstractions;

public interface IChallengeStore
{
    Task<Challenge?> FindAsync(Guid challengeId, CancellationToken cancellationToken);

    /// <summary>A box's challenges, the latest first.</summary>
    Task<IReadOnlyList<Challenge>> OfBoxAsync(Guid boxId, CancellationToken cancellationToken);

    /// <summary>The global challenges that ended after that day, with who signed up.</summary>
    Task<IReadOnlyList<Challenge>> GlobalAsync(DateOnly endedAfter, CancellationToken cancellationToken);

    void Add(Challenge challenge);

    void Remove(Challenge challenge);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
