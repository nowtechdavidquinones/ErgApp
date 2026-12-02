using ErgApp.Application.Cloud;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class CloudConnectionTests : IDisposable
{
    private static readonly Uri s_server = new("https://box.splitbox.com/");
    private static readonly CloudAccount s_ana = new(Guid.NewGuid(), "ana@box.com", "Ana", [new CloudBox(Guid.NewGuid(), "Splitbox", false, false, false)]);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero));
    private readonly FakeCloudApi _api;
    private readonly MemorySessionStore _store = new();
    private readonly CloudConnection _connection;

    public CloudConnectionTests()
    {
        _api = new FakeCloudApi(_clock);
        _connection = new CloudConnection(_api, _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
    }

    [Theory]
    [InlineData("box.splitbox.com", "https://box.splitbox.com/")]
    [InlineData(" https://box.splitbox.com/api ", "https://box.splitbox.com/api/")]
    [InlineData("http://10.0.2.2:8080", "http://10.0.2.2:8080/")]
    public void AServerAddress_IsHttps_OrTheDevelopmentMachine(string text, string expected)
    {
        Assert.True(CloudServerAddress.TryParse(text, out Uri server));
        Assert.Equal(expected, server.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://box.splitbox.com")]
    [InlineData("https://ana:secreto@box.splitbox.com")]
    [InlineData("https://box.splitbox.com/?x=1")]
    [InlineData("ftp://box.splitbox.com")]
    public void APlainOrOddAddress_IsRefused(string text)
    {
        Assert.False(CloudServerAddress.TryParse(text, out _));
    }

    [Fact]
    public async Task SigningIn_KeepsTheSessionAndWhoTheAthleteIs()
    {
        _api.Account = s_ana;

        CloudOutcome outcome = await _connection.SignInAsync("box.splitbox.com", " ana@box.com ", "contraseña-buena", CancellationToken.None);

        Assert.True(outcome.Succeeded);
        Assert.Equal(("ana@box.com", "Pixel"), (_api.LastEmail, _api.LastDevice));
        CloudSession session = (await _store.LoadAsync(CancellationToken.None))!;
        Assert.Equal((s_server, "Ana"), (session.Server, session.Account!.DisplayName));
    }

    [Fact]
    public async Task SigningUpWithABoxsCode_SignsIn_AndTheBoxWaitsWithoutBeingUsed()
    {
        Guid waiting = Guid.NewGuid();
        _api.Account = s_ana with { Boxes = [new CloudBox(waiting, "Splitbox", false, false, false, IsPending: true)] };
        int changes = 0;
        _connection.SessionChanged += (_, _) => changes++;

        CloudOutcome outcome = await _connection.SignUpWithCodeAsync("box.splitbox.com", " ABCD-2345 ", " ana@box.com ", "Ana", "contraseña-buena", CancellationToken.None);

        CloudSession session = (await _store.LoadAsync(CancellationToken.None))!;
        Assert.True(outcome.Succeeded);
        Assert.Equal(("ABCD-2345", "ana@box.com", 1), (_api.LastJoinCode, _api.LastEmail, changes));
        Assert.True(Assert.Single(session.Account!.Boxes).IsPending);
        Assert.Null(session.ActiveBox);
        Assert.False(StaffAccess.Of(session).Any);
    }

    [Fact]
    public async Task AWrongCode_OrAnEmailWithAnAccount_SaysWhich()
    {
        _api.JoinFailure = new CloudApiException(CloudFailure.Rejected, "not_found", "No.");
        CloudOutcome wrongCode = await _connection.SignUpWithCodeAsync("box.splitbox.com", "ZZZZZZZZ", "ana@box.com", "Ana", "contraseña-buena", CancellationToken.None);
        _api.JoinFailure = new CloudApiException(CloudFailure.Rejected, "email_taken", "No.");
        CloudOutcome taken = await _connection.SignUpWithCodeAsync("box.splitbox.com", "ABCD2345", "ana@box.com", "Ana", "contraseña-buena", CancellationToken.None);

        Assert.Equal((CloudProblem.InvalidJoinCode, CloudProblem.EmailTaken), (wrongCode.Problem, taken.Problem));
        Assert.Null(await _store.LoadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AWrongPasswordOrNoServer_SaysWhy_AndKeepsNothing()
    {
        _api.SignInFailure = new CloudApiException(CloudFailure.Unauthorized, "invalid_credentials", "No.");
        CloudOutcome wrong = await _connection.SignInAsync("box.splitbox.com", "ana@box.com", "mala", CancellationToken.None);
        _api.SignInFailure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");
        CloudOutcome offline = await _connection.SignInAsync("box.splitbox.com", "ana@box.com", "buena", CancellationToken.None);

        Assert.Equal((CloudProblem.InvalidCredentials, CloudProblem.Unreachable), (wrong.Problem, offline.Problem));
        Assert.Null(await _store.LoadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task WithATemporaryPassword_NothingElseWorks_UntilItIsChanged()
    {
        _api.Account = s_ana;
        _api.MustChangePassword = true;
        await _connection.SignInAsync("box.splitbox.com", "ana@box.com", "temporal", CancellationToken.None);

        CloudSignedOutException blocked = await Assert.ThrowsAsync<CloudSignedOutException>(() => _connection.CallAsync((_, _, _) => Task.FromResult(1), CancellationToken.None));
        _api.MustChangePassword = false;
        CloudOutcome changed = await _connection.ChangePasswordAsync("temporal", "una-contraseña-larga", CancellationToken.None);

        Assert.Equal(CloudProblem.NotSignedIn, blocked.Reason);
        Assert.True(changed.Succeeded);
        CloudSession session = (await _store.LoadAsync(CancellationToken.None))!;
        Assert.False(session.MustChangePassword);
        Assert.Equal("Ana", session.Account!.DisplayName);
    }

    [Fact]
    public async Task ATokenAboutToExpire_IsRefreshedBeforeTheCall()
    {
        await SignedInAsync();
        _clock.Advance(TimeSpan.FromMinutes(14.5));

        string used = await _connection.CallAsync((_, accessToken, _) => Task.FromResult(accessToken), CancellationToken.None);

        Assert.Equal(1, _api.Refreshes);
        Assert.Equal("access-2", used);
    }

    [Fact]
    public async Task ATokenTheServerNoLongerTakes_IsRefreshedOnce_AndTheCallRetried()
    {
        await SignedInAsync();
        int calls = 0;

        string used = await _connection.CallAsync(
            (_, accessToken, _) => ++calls == 1 ? throw new CloudApiException(CloudFailure.Unauthorized, null, "401") : Task.FromResult(accessToken),
            CancellationToken.None);

        Assert.Equal(("access-2", 1), (used, _api.Refreshes));
    }

    [Fact]
    public async Task ManyCallsAtOnce_RefreshTheTokenOnlyOnce()
    {
        await SignedInAsync();
        _clock.Advance(TimeSpan.FromMinutes(20));
        _api.RefreshDelay = TimeSpan.FromMilliseconds(50);

        string[] used = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _connection.CallAsync((_, accessToken, _) => Task.FromResult(accessToken), CancellationToken.None)));

        Assert.Equal(1, _api.Refreshes);
        Assert.All(used, token => Assert.Equal("access-2", token));
    }

    [Fact]
    public async Task WhenTheServerEndedTheSession_ThePhoneForgetsIt_AndSaysWhy()
    {
        await SignedInAsync();
        _clock.Advance(TimeSpan.FromMinutes(20));
        _api.RefreshFailure = new CloudApiException(CloudFailure.Unauthorized, "invalid_refresh_token", "Ended.");
        int changes = 0;
        _connection.SessionChanged += (_, _) => changes++;

        CloudSignedOutException ended = await Assert.ThrowsAsync<CloudSignedOutException>(() => _connection.CallAsync((_, _, _) => Task.FromResult(1), CancellationToken.None));

        Assert.Equal(CloudProblem.SessionEnded, ended.Reason);
        Assert.Equal(CloudProblem.SessionEnded, _connection.LastEndReason);
        Assert.Null(await _store.LoadAsync(CancellationToken.None));
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task ABlockedAccount_EndsTheSession()
    {
        await SignedInAsync();

        CloudSignedOutException ended = await Assert.ThrowsAsync<CloudSignedOutException>(() => _connection.CallAsync<int>(
            (_, _, _) => throw new CloudApiException(CloudFailure.Rejected, "blocked", "403"), CancellationToken.None));

        Assert.Equal(CloudProblem.Blocked, ended.Reason);
        Assert.Null(await _store.LoadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task WithoutNetwork_TheSessionStays_ForLater()
    {
        await SignedInAsync();
        _clock.Advance(TimeSpan.FromMinutes(20));
        _api.RefreshFailure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");

        await Assert.ThrowsAsync<CloudApiException>(() => _connection.CallAsync((_, _, _) => Task.FromResult(1), CancellationToken.None));
        CloudOutcome refreshed = await _connection.RefreshAccountAsync(CancellationToken.None);

        Assert.Equal(CloudProblem.Unreachable, refreshed.Problem);
        Assert.NotNull(await _store.LoadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SigningOut_ForgetsTheSession_EvenWithoutNetwork()
    {
        await SignedInAsync();
        _api.SignOutFailure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");

        await _connection.SignOutAsync(CancellationToken.None);

        Assert.Null(await _store.LoadAsync(CancellationToken.None));
        Assert.Equal(CloudProblem.None, _connection.LastEndReason);
    }

    public void Dispose() => _connection.Dispose();

    private async Task SignedInAsync()
    {
        _api.Account = s_ana;
        Assert.True((await _connection.SignInAsync("box.splitbox.com", "ana@box.com", "buena", CancellationToken.None)).Succeeded);
    }

    private sealed class FakeCloudApi(TimeProvider clock) : ICloudApi
    {
        private int _issued;

        public CloudAccount? Account { get; set; }

        public bool MustChangePassword { get; set; }

        public CloudApiException? SignInFailure { get; set; }

        public CloudApiException? RefreshFailure { get; set; }

        public CloudApiException? SignOutFailure { get; set; }

        public TimeSpan RefreshDelay { get; set; }

        public int Refreshes { get; private set; }

        public string? LastEmail { get; private set; }

        public string? LastDevice { get; private set; }

        public string? LastJoinCode { get; private set; }

        public CloudApiException? JoinFailure { get; set; }

        public Task<CloudTokens> JoinSignUpAsync(Uri server, string code, string email, string displayName, string password, string device, CancellationToken cancellationToken)
        {
            LastJoinCode = code;
            LastEmail = email;
            return JoinFailure is not null ? throw JoinFailure : Task.FromResult(Issue());
        }

        public Task<CloudTokens> SignInAsync(Uri server, string email, string password, string device, CancellationToken cancellationToken)
        {
            LastEmail = email;
            LastDevice = device;
            return SignInFailure is not null ? throw SignInFailure : Task.FromResult(Issue());
        }

        public async Task<CloudTokens> RefreshAsync(Uri server, string refreshToken, CancellationToken cancellationToken)
        {
            await Task.Delay(RefreshDelay, cancellationToken);
            if (RefreshFailure is not null)
            {
                throw RefreshFailure;
            }

            Refreshes++;
            return Issue();
        }

        public Task<CloudAccount> MeAsync(Uri server, string accessToken, CancellationToken cancellationToken)
            => Task.FromResult(Account ?? throw new InvalidOperationException("No account scripted."));

        public Task<CloudTokens> ChangePasswordAsync(Uri server, string accessToken, string currentPassword, string newPassword, CancellationToken cancellationToken)
            => Task.FromResult(Issue());

        public Task SignOutAsync(Uri server, string accessToken, CancellationToken cancellationToken)
            => SignOutFailure is not null ? throw SignOutFailure : Task.CompletedTask;

        private CloudTokens Issue()
        {
            _issued++;
            return new CloudTokens($"access-{_issued}", clock.GetUtcNow().AddMinutes(15), $"refresh-{_issued}", Guid.NewGuid(), MustChangePassword);
        }
    }

    private sealed class MemorySessionStore : ICloudSessionStore
    {
        private CloudSession? _session;

        public Task<CloudSession?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(_session);

        public Task SaveAsync(CloudSession session, CancellationToken cancellationToken)
        {
            _session = session;
            return Task.CompletedTask;
        }

        public Task ClearAsync(CancellationToken cancellationToken)
        {
            _session = null;
            return Task.CompletedTask;
        }
    }
}
