using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Abstractions;

public interface IWodStore
{
    /// <summary>The WOD with its segments.</summary>
    Task<Wod?> FindAsync(Guid wodId, CancellationToken cancellationToken);

    /// <summary>A box's WODs between those days (both included), with their segments.</summary>
    Task<IReadOnlyList<Wod>> OfBoxAsync(Guid boxId, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken);

    /// <summary>The box's last <paramref name="take"/> WODs by day, newest first, with their segments.</summary>
    Task<IReadOnlyList<Wod>> LatestOfBoxAsync(Guid boxId, int take, CancellationToken cancellationToken);

    /// <summary>The results done for a WOD (without their segments).</summary>
    Task<IReadOnlyList<WorkoutResult>> ResultsOfAsync(Guid wodId, CancellationToken cancellationToken);

    void Add(Wod wod);

    /// <summary>Removes the WOD; the results done for it stay, no longer linked to it.</summary>
    Task RemoveAsync(Wod wod, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
