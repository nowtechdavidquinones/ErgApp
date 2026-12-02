using ErgApp.Application.Cloud;

namespace ErgApp.Application.Tests.Fakes;

internal sealed class FakeSessionStore : ICloudSessionStore
{
    public CloudSession? Session { get; set; }

    public Task<CloudSession?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Session);

    public Task SaveAsync(CloudSession session, CancellationToken cancellationToken)
    {
        Session = session;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        Session = null;
        return Task.CompletedTask;
    }
}

/// <summary>For tests whose session never needs the server: any call fails the test.</summary>
internal sealed class NoCallsCloudApi : ICloudApi
{
    public Task<CloudTokens> SignInAsync(Uri server, string email, string password, string device, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<CloudTokens> RefreshAsync(Uri server, string refreshToken, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<CloudTokens> JoinSignUpAsync(Uri server, string code, string email, string displayName, string password, string device, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<CloudAccount> MeAsync(Uri server, string accessToken, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<CloudTokens> ChangePasswordAsync(Uri server, string accessToken, string currentPassword, string newPassword, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task SignOutAsync(Uri server, string accessToken, CancellationToken cancellationToken) => throw new NotSupportedException();
}
