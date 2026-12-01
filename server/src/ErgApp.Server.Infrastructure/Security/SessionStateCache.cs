using ErgApp.Server.Application.Abstractions;

using Microsoft.Extensions.Caching.Memory;

namespace ErgApp.Server.Infrastructure.Security;

/// <summary>What each request checks about a user (stamp, blocked, live sessions), kept 30 seconds and forgotten at once on any change.</summary>
public sealed class SessionStateCache(IMemoryCache cache) : ISessionCache
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    public void Forget(Guid userId) => cache.Remove(Key(userId));

    internal async Task<UserSessionState?> GetOrLoadAsync(Guid userId, Func<Task<UserSessionState?>> load)
    {
        if (cache.TryGetValue(Key(userId), out UserSessionState? state))
        {
            return state;
        }

        state = await load();
        if (state is not null)
        {
            cache.Set(Key(userId), state, Lifetime);
        }

        return state;
    }

    private static string Key(Guid userId) => $"session-state:{userId:N}";
}

internal sealed record UserSessionState(string SecurityStamp, bool IsBlocked, IReadOnlySet<Guid> LiveSessions);
