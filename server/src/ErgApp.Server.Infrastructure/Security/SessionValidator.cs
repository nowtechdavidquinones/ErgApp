using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Infrastructure.Security;

/// <summary>Every request with a valid signature still has to belong to a live session of an unblocked user whose stamp has not changed.</summary>
public sealed class SessionValidator(IAccountStore store, SessionStateCache cache, TimeProvider timeProvider)
{
    public async Task<bool> IsValidAsync(Guid userId, Guid sessionId, string stamp, CancellationToken cancellationToken)
    {
        UserSessionState? state = await LoadAsync(userId, cancellationToken);
        if (state is not null && !state.LiveSessions.Contains(sessionId))
        {
            // A session opened since the state was cached, on another device.
            cache.Forget(userId);
            state = await LoadAsync(userId, cancellationToken);
        }

        return state is not null
            && !state.IsBlocked
            && string.Equals(state.SecurityStamp, stamp, StringComparison.Ordinal)
            && state.LiveSessions.Contains(sessionId);
    }

    private Task<UserSessionState?> LoadAsync(Guid userId, CancellationToken cancellationToken)
    {
        return cache.GetOrLoadAsync(userId, async () =>
        {
            UserAccount? user = await store.FindUserAsync(userId, cancellationToken);
            if (user is null)
            {
                return null;
            }

            DateTimeOffset now = timeProvider.GetUtcNow();
            IReadOnlyList<Session> sessions = await store.SessionsOfAsync(userId, cancellationToken);
            return new UserSessionState(user.SecurityStamp, user.IsBlocked, sessions.Where(session => session.IsActive(now)).Select(session => session.Id).ToHashSet());
        });
    }
}
