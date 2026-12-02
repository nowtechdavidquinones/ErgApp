using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Cloud;

public enum CloudProblem
{
    None,
    Unreachable,
    InvalidServer,
    InvalidCredentials,
    LockedOut,
    Blocked,
    WeakPassword,
    NotSignedIn,

    /// <summary>The server ended the session (signed out elsewhere, password changed, account blocked).</summary>
    SessionEnded,

    /// <summary>The code from the email is wrong, expired or already used.</summary>
    InvalidCode,

    /// <summary>A box's join code that is wrong or closed.</summary>
    InvalidJoinCode,

    /// <summary>There is already an account with that email: sign in and join with the code from the account.</summary>
    EmailTaken,

    InvalidEmail,

    InvalidName,
    Other,
}

public sealed record CloudOutcome(CloudProblem Problem)
{
    public static readonly CloudOutcome Done = new(CloudProblem.None);

    public bool Succeeded => Problem == CloudProblem.None;
}

/// <summary>Thrown by <see cref="CloudConnection.CallAsync{T}"/> when there is no usable session any more.</summary>
public sealed class CloudSignedOutException : Exception
{
    public CloudSignedOutException()
    {
    }

    public CloudSignedOutException(string message)
        : base(message)
    {
    }

    public CloudSignedOutException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public CloudSignedOutException(CloudProblem reason)
        : base($"No session with the server: {reason}.")
    {
        Reason = reason;
    }

    public CloudProblem Reason { get; }
}

public sealed record CloudOptions(string DeviceName)
{
    /// <summary>An access token this close to expiring is refreshed before it is used.</summary>
    public TimeSpan RefreshAhead { get; init; } = TimeSpan.FromMinutes(1);
}

/// <summary>
/// The phone's account on a Splitbox server. The app never depends on it: everything works without a session or
/// without network, and the server is only asked when there is something to send or fetch. Tokens are refreshed one
/// call at a time (they rotate), and when the server ends the session the phone forgets it, never its own data.
/// </summary>
public sealed partial class CloudConnection(
    ICloudApi api,
    ICloudSessionStore store,
    CloudOptions options,
    TimeProvider timeProvider,
    ILogger<CloudConnection> logger) : IDisposable
{
    private readonly SemaphoreSlim _refreshing = new(1, 1);

    /// <summary>Raised when the session starts, changes or ends.</summary>
    public event EventHandler? SessionChanged;

    /// <summary>Why the last session ended without the athlete signing out, so the app can say it once.</summary>
    public CloudProblem LastEndReason { get; private set; }

    public Task<CloudSession?> CurrentAsync(CancellationToken cancellationToken) => store.LoadAsync(cancellationToken);

    /// <summary>
    /// The session ready to send results: signed in with its own password. A session kept by an older version has no
    /// link date; it gets today's, so nothing done before is shared with the box.
    /// </summary>
    public async Task<CloudSession?> ReadySessionAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await store.LoadAsync(cancellationToken);
        if (session is null || session.MustChangePassword || session.Account is null)
        {
            return null;
        }

        if (session.LinkedAt == DateTimeOffset.MaxValue)
        {
            session = session with { LinkedAt = timeProvider.GetUtcNow() };
            await store.SaveAsync(session, cancellationToken);
        }

        return session;
    }

    /// <summary>
    /// A new account with the code a box shared: signed in at once, waiting for one of that box's managers. The phone
    /// keeps its workouts; from now on, what is done is shared with the box once it accepts.
    /// </summary>
    public async Task<CloudOutcome> SignUpWithCodeAsync(string serverText, string code, string email, string displayName, string password, CancellationToken cancellationToken)
    {
        if (!CloudServerAddress.TryParse(serverText, out Uri server))
        {
            return new CloudOutcome(CloudProblem.InvalidServer);
        }

        try
        {
            CloudTokens tokens = await api.JoinSignUpAsync(server, code.Trim(), email.Trim(), displayName.Trim(), password, options.DeviceName, cancellationToken);
            CloudAccount account = await api.MeAsync(server, tokens.AccessToken, cancellationToken);
            await store.SaveAsync(new CloudSession(server, tokens, account) { LinkedAt = timeProvider.GetUtcNow() }, cancellationToken);
            LastEndReason = CloudProblem.None;
            SessionChanged?.Invoke(this, EventArgs.Empty);
            return CloudOutcome.Done;
        }
        catch (CloudApiException exception)
        {
            LogCallFailed(logger, "join-sign-up", exception.Failure, exception.Code, exception);
            return new CloudOutcome(exception.Code == "not_found" ? CloudProblem.InvalidJoinCode : ProblemOf(exception));
        }
    }

    public async Task<CloudOutcome> SignInAsync(string serverText, string email, string password, CancellationToken cancellationToken)
    {
        if (!CloudServerAddress.TryParse(serverText, out Uri server))
        {
            return new CloudOutcome(CloudProblem.InvalidServer);
        }

        try
        {
            CloudTokens tokens = await api.SignInAsync(server, email.Trim(), password, options.DeviceName, cancellationToken);
            CloudAccount? account = tokens.MustChangePassword ? null : await api.MeAsync(server, tokens.AccessToken, cancellationToken);
            await store.SaveAsync(new CloudSession(server, tokens, account) { LinkedAt = timeProvider.GetUtcNow() }, cancellationToken);
            LastEndReason = CloudProblem.None;
            SessionChanged?.Invoke(this, EventArgs.Empty);
            return CloudOutcome.Done;
        }
        catch (CloudApiException exception)
        {
            LogCallFailed(logger, "sign-in", exception.Failure, exception.Code, exception);
            return new CloudOutcome(ProblemOf(exception));
        }
    }

    /// <summary>The first password is temporary: until it changes, the session can do nothing else.</summary>
    public async Task<CloudOutcome> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        try
        {
            return await CallAsync(
                async (server, accessToken, token) =>
                {
                    CloudTokens tokens = await api.ChangePasswordAsync(server, accessToken, currentPassword, newPassword, token);
                    CloudAccount account = await api.MeAsync(server, tokens.AccessToken, token);
                    CloudSession? before = await store.LoadAsync(token);
                    await store.SaveAsync(new CloudSession(server, tokens, account) { LinkedAt = before?.LinkedAt ?? timeProvider.GetUtcNow(), ActiveBoxId = before?.ActiveBoxId }, token);
                    SessionChanged?.Invoke(this, EventArgs.Empty);
                    return CloudOutcome.Done;
                },
                cancellationToken,
                allowTemporaryPassword: true);
        }
        catch (CloudSignedOutException signedOut)
        {
            return new CloudOutcome(signedOut.Reason);
        }
        catch (CloudApiException exception)
        {
            LogCallFailed(logger, "change-password", exception.Failure, exception.Code, exception);
            return new CloudOutcome(ProblemOf(exception));
        }
    }

    /// <summary>Asks the server who the athlete is now (name, boxes, suspensions) and keeps it for offline.</summary>
    public async Task<CloudOutcome> RefreshAccountAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await CallAsync(
                async (server, accessToken, token) =>
                {
                    CloudAccount account = await api.MeAsync(server, accessToken, token);
                    CloudSession? latest = await store.LoadAsync(token);
                    if (latest is not null)
                    {
                        await store.SaveAsync(latest with { Account = account }, token);
                        SessionChanged?.Invoke(this, EventArgs.Empty);
                    }

                    return CloudOutcome.Done;
                },
                cancellationToken);
        }
        catch (CloudSignedOutException signedOut)
        {
            return new CloudOutcome(signedOut.Reason);
        }
        catch (CloudApiException exception)
        {
            LogCallFailed(logger, "me", exception.Failure, exception.Code, exception);
            return new CloudOutcome(ProblemOf(exception));
        }
    }

    /// <summary>The box to see and share with from now on, when the athlete is in more than one.</summary>
    public async Task ChooseBoxAsync(Guid boxId, CancellationToken cancellationToken)
    {
        CloudSession? session = await store.LoadAsync(cancellationToken);
        if (session?.Account?.Boxes.Any(box => box.BoxId == boxId) != true)
        {
            return;
        }

        await store.SaveAsync(session with { ActiveBoxId = boxId }, cancellationToken);
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ends the session on the server when it can, and always on the phone. The phone's workouts stay.</summary>
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await store.LoadAsync(cancellationToken);
        if (session is null)
        {
            return;
        }

        try
        {
            await api.SignOutAsync(session.Server, session.Tokens.AccessToken, cancellationToken);
        }
        catch (CloudApiException exception)
        {
            LogCallFailed(logger, "sign-out", exception.Failure, exception.Code, exception);
        }

        await store.ClearAsync(cancellationToken);
        LastEndReason = CloudProblem.None;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Makes an authenticated call with a fresh access token, refreshing it once if the server no longer takes it.
    /// Throws <see cref="CloudSignedOutException"/> when there is no session or the server ended it (the phone then
    /// forgets it), and <see cref="CloudApiException"/> for anything else, such as no network.
    /// </summary>
    public async Task<T> CallAsync<T>(Func<Uri, string, CancellationToken, Task<T>> call, CancellationToken cancellationToken, bool allowTemporaryPassword = false)
    {
        ArgumentNullException.ThrowIfNull(call);
        CloudSession session = await store.LoadAsync(cancellationToken) ?? throw new CloudSignedOutException(CloudProblem.NotSignedIn);
        if (session.MustChangePassword && !allowTemporaryPassword)
        {
            throw new CloudSignedOutException(CloudProblem.NotSignedIn);
        }

        if (session.Tokens.AccessTokenExpiresAt - timeProvider.GetUtcNow() < options.RefreshAhead)
        {
            session = await RefreshAsync(session.Tokens.RefreshToken, cancellationToken);
        }

        try
        {
            return await call(session.Server, session.Tokens.AccessToken, cancellationToken);
        }
        catch (CloudApiException exception) when (exception.Failure == CloudFailure.Unauthorized && exception.Code is null)
        {
            session = await RefreshAsync(session.Tokens.RefreshToken, cancellationToken);
            try
            {
                return await call(session.Server, session.Tokens.AccessToken, cancellationToken);
            }
            catch (CloudApiException again) when (again.Failure == CloudFailure.Unauthorized && again.Code is null)
            {
                await EndAsync(CloudProblem.SessionEnded, cancellationToken);
                throw new CloudSignedOutException(CloudProblem.SessionEnded);
            }
        }
        catch (CloudApiException exception) when (exception.Code is "blocked")
        {
            await EndAsync(CloudProblem.Blocked, cancellationToken);
            throw new CloudSignedOutException(CloudProblem.Blocked);
        }
    }

    /// <summary>
    /// One refresh at a time: refresh tokens rotate, so a second refresh with the same one would end the session. If
    /// another call already refreshed it, that new token is used.
    /// </summary>
    private async Task<CloudSession> RefreshAsync(string staleRefreshToken, CancellationToken cancellationToken)
    {
        await _refreshing.WaitAsync(cancellationToken);
        try
        {
            CloudSession session = await store.LoadAsync(cancellationToken) ?? throw new CloudSignedOutException(CloudProblem.NotSignedIn);
            if (session.Tokens.RefreshToken != staleRefreshToken)
            {
                return session;
            }

            try
            {
                CloudTokens tokens = await api.RefreshAsync(session.Server, session.Tokens.RefreshToken, cancellationToken);
                CloudSession refreshed = session with { Tokens = tokens };
                await store.SaveAsync(refreshed, cancellationToken);
                return refreshed;
            }
            catch (CloudApiException exception) when (exception.Failure != CloudFailure.Unreachable)
            {
                LogCallFailed(logger, "refresh", exception.Failure, exception.Code, exception);
                CloudProblem reason = exception.Code is "blocked" ? CloudProblem.Blocked : CloudProblem.SessionEnded;
                await EndAsync(reason, cancellationToken);
                throw new CloudSignedOutException(reason);
            }
        }
        finally
        {
            _refreshing.Release();
        }
    }

    private async Task EndAsync(CloudProblem reason, CancellationToken cancellationToken)
    {
        LogSessionEnded(logger, reason);
        await store.ClearAsync(cancellationToken);
        LastEndReason = reason;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => _refreshing.Dispose();

    internal static CloudProblem ProblemOf(CloudApiException exception) => exception.Failure switch
    {
        CloudFailure.Unreachable => CloudProblem.Unreachable,
        _ => exception.Code switch
        {
            "invalid_credentials" => CloudProblem.InvalidCredentials,
            "locked_out" => CloudProblem.LockedOut,
            "blocked" => CloudProblem.Blocked,
            "weak_password" => CloudProblem.WeakPassword,
            "invalid_code" => CloudProblem.InvalidCode,
            "email_taken" => CloudProblem.EmailTaken,
            "invalid_email" => CloudProblem.InvalidEmail,
            "invalid_name" => CloudProblem.InvalidName,
            null when exception.Failure == CloudFailure.Unauthorized => CloudProblem.SessionEnded,
            _ => CloudProblem.Other,
        },
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Server call {Call} failed: {Failure} {Code}.")]
    private static partial void LogCallFailed(ILogger logger, string call, CloudFailure failure, string? code, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The server ended the session ({Reason}); the phone forgets it and keeps its own data.")]
    private static partial void LogSessionEnded(ILogger logger, CloudProblem reason);
}
