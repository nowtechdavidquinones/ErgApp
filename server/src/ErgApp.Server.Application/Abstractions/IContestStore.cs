using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Abstractions;

public interface IContestStore
{
    /// <summary>The contest with its workout and its members.</summary>
    Task<Contest?> FindAsync(Guid contestId, CancellationToken cancellationToken);

    Task<Contest?> FindByCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>The shared workout whose current link this is, whether or not it still lets people in.</summary>
    Task<Contest?> FindByInviteAsync(string invite, CancellationToken cancellationToken);

    /// <summary>The contests someone is in that closed after that moment, with their workouts and members.</summary>
    Task<IReadOnlyList<Contest>> OfMemberAsync(Guid userId, DateTimeOffset closedAfter, CancellationToken cancellationToken);

    /// <summary>The global WODs that closed after that moment, with their workouts and members.</summary>
    Task<IReadOnlyList<Contest>> GlobalAsync(DateTimeOffset closedAfter, CancellationToken cancellationToken);

    /// <summary>How many contests someone created that are still open or coming at that moment.</summary>
    Task<int> OpenOwnedByAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The results done for a contest (without their segments).</summary>
    Task<IReadOnlyList<WorkoutResult>> ResultsOfAsync(Guid contestId, CancellationToken cancellationToken);

    /// <summary>The names people show to their friends.</summary>
    Task<IReadOnlyDictionary<Guid, string>> NamesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    void Add(Contest contest);

    /// <summary>Removes the contest; the results done for it stay with their owners, no longer linked to it.</summary>
    Task RemoveAsync(Contest contest, CancellationToken cancellationToken);

    /// <summary>Someone leaves: their results for it stay theirs, no longer linked to it.</summary>
    Task UnlinkResultsAsync(Guid contestId, Guid userId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
