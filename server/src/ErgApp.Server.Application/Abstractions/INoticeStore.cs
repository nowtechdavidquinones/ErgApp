using ErgApp.Server.Domain.Inbox;

namespace ErgApp.Server.Application.Abstractions;

public interface INoticeStore
{
    void Add(Notice notice);

    /// <summary>Someone's notices, newest first, created before that moment, with the name of who did each while their account exists.</summary>
    Task<IReadOnlyList<NoticeEntry>> MineAsync(Guid userId, DateTimeOffset? before, int take, CancellationToken cancellationToken);

    Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The notices not read yet, to mark them.</summary>
    Task<IReadOnlyList<Notice>> UnreadAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Whether that person already has a notice of that kind, from that actor, about that subject.</summary>
    Task<bool> ExistsAsync(Guid userId, NoticeKind kind, Guid actorId, Guid subjectId, CancellationToken cancellationToken);

    /// <summary>Removes someone's notices created before that moment.</summary>
    Task PruneAsync(Guid userId, DateTimeOffset before, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>A notice and the name of who did it (empty once their account is gone).</summary>
public sealed record NoticeEntry(Notice Notice, string? ActorName);
