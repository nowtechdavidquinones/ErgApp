using ErgApp.Application.Cloud;
using ErgApp.Application.Tests.Fakes;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class PushRegistrationTests : IDisposable
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeSessionStore _store = new();
    private readonly FakePush _api = new();
    private readonly FakeTokens _tokens = new();
    private readonly Preferences _preferences = new();
    private readonly PushRegistration _push;

    public PushRegistrationTests()
    {
        CloudConnection cloud = new(new NoCallsCloudApi(), _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
        _push = new PushRegistration(cloud, _api, _tokens, _preferences, NullLogger<PushRegistration>.Instance);
    }

    [Fact]
    public async Task SignedIn_WithAToken_TheServerLearnsWherePushesGo()
    {
        SignedIn();

        await _push.SyncAsync(CancellationToken.None);

        Assert.Equal(("fcm-1", "android"), (_api.Registered!.Value.Token, _api.Registered.Value.Platform));
        Assert.True(_push.IsActive);
    }

    [Fact]
    public async Task WithoutAnAccount_OrWithoutAPushService_NothingIsSent_AndTheAppTellsTheNoticesItself()
    {
        _preferences.Active = true;
        await _push.SyncAsync(CancellationToken.None);
        bool signedOut = _push.IsActive;
        SignedIn();
        _tokens.Token = null;
        await _push.SyncAsync(CancellationToken.None);

        Assert.False(signedOut);
        Assert.Null(_api.Registered);
        Assert.False(_push.IsActive);
    }

    [Fact]
    public async Task ATestOfTheNotices_SaysTheFirstThingMissing_OrThatItWent()
    {
        PushCheck signedOut = await _push.TestAsync(CancellationToken.None);
        SignedIn();
        _preferences.Wanted = false;
        PushCheck notWanted = await _push.TestAsync(CancellationToken.None);
        _preferences.Wanted = true;
        _tokens.Token = null;
        PushCheck noService = await _push.TestAsync(CancellationToken.None);
        _tokens.Token = "fcm-1";
        _api.Test = new CloudPushTest(false, true, false);
        PushCheck serverOff = await _push.TestAsync(CancellationToken.None);
        _api.Test = new CloudPushTest(true, true, true);
        PushCheck sent = await _push.TestAsync(CancellationToken.None);

        Assert.Equal([PushCheck.NoAccount, PushCheck.NotWanted, PushCheck.NoPushService, PushCheck.ServerNotReady, PushCheck.Sent], [signedOut, notWanted, noService, serverOff, sent]);
        Assert.Equal("fcm-1", _api.Registered!.Value.Token);
    }

    [Fact]
    public async Task NotWantingNoticesOnThePhone_TheServerForgetsIt_Once()
    {
        SignedIn();
        await _push.SyncAsync(CancellationToken.None);
        _preferences.Wanted = false;

        await _push.SyncAsync(CancellationToken.None);
        await _push.SyncAsync(CancellationToken.None);

        Assert.Equal(1, _api.Forgotten);
        Assert.False(_push.IsActive);
    }

    [Fact]
    public async Task WithoutNetwork_ItStaysAsItWas_AndATokenThatFails_DoesNotBreakAnything()
    {
        SignedIn();
        await _push.SyncAsync(CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");
        await _push.SyncAsync(CancellationToken.None);
        bool afterOffline = _push.IsActive;
        _tokens.Throws = true;

        await _push.SyncAsync(CancellationToken.None);

        Assert.True(afterOffline);
        Assert.False(_push.IsActive);
    }

    [Fact]
    public async Task ATokenTheServerRefuses_MeansNoPushes()
    {
        SignedIn();
        _api.Failure = new CloudApiException(CloudFailure.Rejected, "invalid_push_token", "No.");

        await _push.SyncAsync(CancellationToken.None);

        Assert.False(_push.IsActive);
    }

    public void Dispose() => _push.Dispose();

    private void SignedIn() => _store.Session = new CloudSession(
        new Uri("https://box.splitbox.com/"),
        new CloudTokens("access", _clock.GetUtcNow().AddHours(1), "refresh", Guid.NewGuid(), false),
        new CloudAccount(Guid.NewGuid(), "ana@box.com", "Ana", []));

    private sealed class Preferences : IPushPreferences
    {
        public bool Wanted { get; set; } = true;

        public bool Active { get; set; }
    }

    private sealed class FakeTokens : IPushTokens
    {
        public string? Token { get; set; } = "fcm-1";

        public bool Throws { get; set; }

        public string Platform => "android";

        public event EventHandler? Renewed
        {
            add { }
            remove { }
        }

        public Task<string?> TokenAsync(CancellationToken cancellationToken)
            => Throws ? throw new InvalidOperationException("Firebase no está.") : Task.FromResult(Token);
    }

    private sealed class FakePush : ICloudPush
    {
        public (string Token, string Platform, string Language)? Registered { get; private set; }

        public int Forgotten { get; private set; }

        public CloudApiException? Failure { get; set; }

        public Task RegisterPushAsync(Uri server, string accessToken, string pushToken, string platform, string language, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Registered = (pushToken, platform, language);
            return Task.CompletedTask;
        }

        public CloudPushTest Test { get; set; } = new(true, true, true);

        public Task<CloudPushTest> TestPushAsync(Uri server, string accessToken, CancellationToken cancellationToken)
            => Failure is null ? Task.FromResult(Test) : throw Failure;

        public Task ForgetPushAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Forgotten++;
            return Task.CompletedTask;
        }
    }
}
