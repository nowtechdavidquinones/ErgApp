namespace ErgApp.Application.Cloud;

/// <summary>A device with a session open on the account.</summary>
public sealed record CloudSessionInfo(Guid Id, string Device, DateTimeOffset CreatedAt, DateTimeOffset LastUsedAt, bool IsCurrent);

/// <summary>The account's own security and data: a lost password, open sessions, the export and forgetting it.</summary>
public interface ICloudAccountApi
{
    /// <summary>Asks for a code by email; the answer is the same whether the account exists or not.</summary>
    Task RequestPasswordCodeAsync(Uri server, string email, CancellationToken cancellationToken);

    Task ResetPasswordWithCodeAsync(Uri server, string email, string code, string newPassword, CancellationToken cancellationToken);

    Task<IReadOnlyList<CloudSessionInfo>> SessionsAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task RevokeSessionAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken);

    Task RevokeAllSessionsAsync(Uri server, string accessToken, string password, CancellationToken cancellationToken);

    /// <summary>Everything the server keeps about the account, as the JSON it sends.</summary>
    Task<string> ExportAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task DeleteAccountAsync(Uri server, string accessToken, string password, CancellationToken cancellationToken);

    /// <summary>Asks to join another box with its code; asking again changes nothing.</summary>
    Task<CloudJoinedBox> JoinBoxAsync(Uri server, string accessToken, string code, CancellationToken cancellationToken);
}

/// <summary>
/// The account's security and data from the app. A lost password works signed out (with the server's address and the
/// email); everything else needs the session. Forgetting the account signs out on the phone too, and the phone's
/// workouts stay on it.
/// </summary>
public sealed class AccountData(CloudConnection cloud, ICloudAccountApi api)
{
    public async Task<CloudOutcome> RequestPasswordCodeAsync(string serverText, string email, CancellationToken cancellationToken)
    {
        if (!CloudServerAddress.TryParse(serverText, out Uri server))
        {
            return new CloudOutcome(CloudProblem.InvalidServer);
        }

        try
        {
            await api.RequestPasswordCodeAsync(server, email.Trim(), cancellationToken);
            return CloudOutcome.Done;
        }
        catch (CloudApiException exception)
        {
            return new CloudOutcome(CloudConnection.ProblemOf(exception));
        }
    }

    public async Task<CloudOutcome> ResetPasswordWithCodeAsync(string serverText, string email, string code, string newPassword, CancellationToken cancellationToken)
    {
        if (!CloudServerAddress.TryParse(serverText, out Uri server))
        {
            return new CloudOutcome(CloudProblem.InvalidServer);
        }

        try
        {
            await api.ResetPasswordWithCodeAsync(server, email.Trim(), code.Trim(), newPassword, cancellationToken);
            return CloudOutcome.Done;
        }
        catch (CloudApiException exception)
        {
            return new CloudOutcome(CloudConnection.ProblemOf(exception));
        }
    }

    /// <summary>Joins another box with the code it shared; the account is refreshed so the box shows, waiting or not.</summary>
    public async Task<CloudReply<CloudJoinedBox>> JoinBoxAsync(string code, CancellationToken cancellationToken)
    {
        CloudReply<CloudJoinedBox> joined = await CloudReplies.RunAsync(cloud, (server, token, call) => api.JoinBoxAsync(server, token, code.Trim(), call), cancellationToken);
        if (joined.Succeeded)
        {
            await cloud.RefreshAccountAsync(cancellationToken);
        }

        return joined;
    }

    public Task<CloudReply<IReadOnlyList<CloudSessionInfo>>> SessionsAsync(CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.SessionsAsync(server, token, call), cancellationToken);

    public Task<CloudReply<bool>> RevokeSessionAsync(Guid sessionId, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.RevokeSessionAsync(server, token, sessionId, call), cancellationToken);

    /// <summary>Closes every session, this one included: the phone then signs out.</summary>
    public async Task<CloudReply<bool>> RevokeAllSessionsAsync(string password, CancellationToken cancellationToken)
    {
        CloudReply<bool> done = await CloudReplies.RunAsync(cloud, (server, token, call) => api.RevokeAllSessionsAsync(server, token, password, call), cancellationToken);
        if (done.Succeeded)
        {
            await cloud.SignOutAsync(cancellationToken);
        }

        return done;
    }

    public Task<CloudReply<string>> ExportAsync(CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.ExportAsync(server, token, call), cancellationToken);

    public async Task<CloudReply<bool>> DeleteAccountAsync(string password, CancellationToken cancellationToken)
    {
        CloudReply<bool> done = await CloudReplies.RunAsync(cloud, (server, token, call) => api.DeleteAccountAsync(server, token, password, call), cancellationToken);
        if (done.Succeeded)
        {
            await cloud.SignOutAsync(cancellationToken);
        }

        return done;
    }
}
