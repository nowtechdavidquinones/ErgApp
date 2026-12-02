using ErgApp.Server.Domain.Inbox;

namespace ErgApp.Server.Application.Push;

public interface IPushDeviceStore
{
    Task<PushDevice?> OfSessionAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Other sessions' rows with that token: the phone changed account.</summary>
    Task<IReadOnlyList<PushDevice>> WithTokenAsync(string token, CancellationToken cancellationToken);

    /// <summary>The person's phones whose session is still open at that moment.</summary>
    Task<IReadOnlyList<PushDevice>> ActiveOfAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Drops the tokens the push service said no longer exist.</summary>
    Task ForgetTokensAsync(IReadOnlyCollection<string> tokens, CancellationToken cancellationToken);

    void Add(PushDevice device);

    void Remove(PushDevice device);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>What a push says: a short title and line, a tag so a newer one replaces the older, and the notice's kind.</summary>
public sealed record PushMessage(string Title, string Body, string Tag, IReadOnlyDictionary<string, string> Data);

public enum PushDelivery
{
    Sent,

    /// <summary>The token no longer exists (the app was uninstalled or the token renewed): forget it.</summary>
    Gone,

    /// <summary>It did not go now (the service is down, too many at once); a push is not retried.</summary>
    Failed,
}

/// <summary>Sends one push to one phone. When it is off (no Firebase account set) nothing is queued.</summary>
public interface IPushGateway
{
    bool IsEnabled { get; }

    Task<PushDelivery> SendAsync(string token, PushPlatform platform, PushMessage message, CancellationToken cancellationToken);
}

/// <summary>A notice just saved, to tell the person's phones about it.</summary>
public sealed record NoticePush(Guid UserId, NoticeKind Kind, Guid? SubjectId, string? Title, bool? Approved);
