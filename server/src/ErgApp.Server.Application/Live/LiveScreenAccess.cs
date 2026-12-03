namespace ErgApp.Server.Application.Live;

/// <summary>
/// The box's screen, which signs in with no account: it asks for a code to show and, once a coach has typed that code
/// in the app, watches that one session with its token. It never sees anything else, and its token stops working when
/// the session is forgotten or the coach disconnects it.
/// </summary>
public sealed class LiveScreenAccess(LiveSessions sessions, LiveBoard board)
{
    /// <summary>A new code and token for a screen; null when too many screens are already waiting.</summary>
    public (string Code, string Token, DateTimeOffset ExpiresAt)? Start() => sessions.Screens.Start();

    /// <summary>What the screen with this token shows: its code while it waits, its session once paired; null when the token is no good.</summary>
    public async Task<ScreenAnswer?> ShowAsync(string? token, CancellationToken cancellationToken)
    {
        ScreenState? screen = sessions.Screens.Find(token);
        if (screen is null)
        {
            return null;
        }

        if (screen.SessionId is not Guid sessionId)
        {
            return new ScreenAnswer(screen.Code, screen.CodeExpiresAt, null);
        }

        LiveSnapshot? snapshot = await board.SnapshotAsync(sessionId, withScreens: false, cancellationToken);
        return snapshot is null ? null : new ScreenAnswer(null, null, snapshot);
    }
}

/// <summary>A screen's answer: the code to show while it waits, or the live session it is paired with.</summary>
public sealed record ScreenAnswer(string? Code, DateTimeOffset? CodeExpiresAt, LiveSnapshot? Live);
