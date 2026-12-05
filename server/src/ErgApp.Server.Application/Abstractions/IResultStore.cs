using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Abstractions;

public interface IResultStore
{
    /// <summary>The result with its segments.</summary>
    Task<WorkoutResult?> FindAsync(Guid resultId, CancellationToken cancellationToken);

    /// <summary>Someone's results, newest first, started before that moment.</summary>
    Task<IReadOnlyList<WorkoutResult>> OfUserAsync(Guid userId, DateTimeOffset? before, int take, CancellationToken cancellationToken);

    /// <summary>The same, each with its segments: to bring someone's history to a new phone.</summary>
    Task<IReadOnlyList<WorkoutResult>> OfUserWithSegmentsAsync(Guid userId, DateTimeOffset? before, int take, CancellationToken cancellationToken);

    /// <summary>The results shared with a box (all, those waiting for a coach, or those flagged), newest first, with the name of who did each.</summary>
    Task<IReadOnlyList<BoxResult>> OfBoxAsync(Guid boxId, BoxResultFilter filter, DateTimeOffset? before, int take, CancellationToken cancellationToken, Guid? athleteId = null);

    /// <summary>The results shared with a box that started in that span (the first moment included, the last excluded), with their segments.</summary>
    Task<IReadOnlyList<WorkoutResult>> OfBoxBetweenAsync(Guid boxId, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>Saves a new result; false when one with that id already exists (sent twice at the same time).</summary>
    Task<bool> TryAddAsync(WorkoutResult result, CancellationToken cancellationToken);

    void Remove(WorkoutResult result);

    Task<ResultPhoto?> FindPhotoAsync(Guid resultId, CancellationToken cancellationToken);

    /// <summary>The results of these people started between two moments, with their segments, whatever box they are in.</summary>
    Task<IReadOnlyList<WorkoutResult>> OfUsersBetweenAsync(IReadOnlyCollection<Guid> userIds, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken);

    void Add(ResultPhoto photo);

    void Remove(ResultPhoto photo);

    Task<ResultLike?> FindLikeAsync(Guid resultId, Guid userId, CancellationToken cancellationToken);

    void Add(ResultLike resultLike);

    void Remove(ResultLike resultLike);

    /// <summary>For each of those results that anyone likes: how many, and whether that person does.</summary>
    Task<IReadOnlyDictionary<Guid, LikeSummary>> LikesOfAsync(IReadOnlyCollection<Guid> resultIds, Guid userId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record BoxResult(WorkoutResult Result, string DisplayName);

/// <summary>Which of a box's results: all, those typed in by hand waiting for a coach, or those flagged and not looked at yet.</summary>
public enum BoxResultFilter
{
    All,
    Pending,
    Flagged,
}
