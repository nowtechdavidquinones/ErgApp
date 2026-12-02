using System.Net.Http.Json;

using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The account's own security and data.</summary>
public sealed partial class HttpCloudApi : ICloudAccountApi
{
    public Task<CloudJoinedBox> JoinBoxAsync(Uri server, string accessToken, string code, CancellationToken cancellationToken)
        => SendAsync(server, HttpMethod.Post, "v1/me/boxes/join", accessToken, new JoinBoxRequest(code), ContractsJsonContext.Default.JoinBoxRequest, ContractsJsonContext.Default.JoinedBoxResponse,
            joined => new CloudJoinedBox(joined.BoxId, joined.Name, joined.IsPending), cancellationToken);

    public async Task RequestPasswordCodeAsync(Uri server, string email, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, HttpMethod.Post, "v1/auth/forgot-password", null);
        request.Content = JsonContent.Create(new ForgotPasswordRequest(email), ContractsJsonContext.Default.ForgotPasswordRequest);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task ResetPasswordWithCodeAsync(Uri server, string email, string code, string newPassword, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, HttpMethod.Post, "v1/auth/reset-password", null);
        request.Content = JsonContent.Create(new ResetPasswordRequest(email, code, newPassword), ContractsJsonContext.Default.ResetPasswordRequest);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<IReadOnlyList<CloudSessionInfo>> SessionsAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => await SendAsync<object, IReadOnlyList<SessionResponse>, IReadOnlyList<CloudSessionInfo>>(
            server, HttpMethod.Get, "v1/auth/sessions", accessToken, null, null, ContractsJsonContext.Default.IReadOnlyListSessionResponse,
            sessions => [.. sessions.Select(session => new CloudSessionInfo(session.Id, session.Device, session.CreatedAt, session.LastUsedAt, session.IsCurrent))],
            cancellationToken);

    public Task RevokeSessionAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Delete, $"v1/auth/sessions/{sessionId}", accessToken, null, cancellationToken);

    public Task RevokeAllSessionsAsync(Uri server, string accessToken, string password, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, "v1/auth/sessions/revoke-all", accessToken, JsonContent.Create(new RevokeAllSessionsRequest(password), ContractsJsonContext.Default.RevokeAllSessionsRequest), cancellationToken);

    public async Task<string> ExportAsync(Uri server, string accessToken, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(server, HttpMethod.Get, "v1/me/export", accessToken);
        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    public Task DeleteAccountAsync(Uri server, string accessToken, string password, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, "v1/me/delete", accessToken, JsonContent.Create(new DeleteAccountRequest(password), ContractsJsonContext.Default.DeleteAccountRequest), cancellationToken);
}
