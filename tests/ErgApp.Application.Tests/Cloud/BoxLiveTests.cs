using ErgApp.Application.Cloud;
using ErgApp.Application.Tests.Fakes;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class BoxLiveTests : IDisposable
{
    private static readonly Guid s_box = Guid.NewGuid();
    private static readonly Guid s_session = Guid.NewGuid();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero));
    private readonly FakeSessionStore _store = new();
    private readonly Live _api = new();
    private readonly CloudConnection _cloud;
    private readonly BoxLive _live;

    public BoxLiveTests()
    {
        _cloud = new CloudConnection(new NoCallsCloudApi(), _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
        _live = new BoxLive(_cloud, _api);
        _store.Session = new CloudSession(
            new Uri("https://box.splitbox.com/"),
            new CloudTokens("access", _clock.GetUtcNow().AddDays(7), "refresh", Guid.NewGuid(), false),
            new CloudAccount(Guid.NewGuid(), "ana@box.com", "Ana", [new CloudBox(s_box, "Box", false, false, false)]))
        {
            LinkedAt = _clock.GetUtcNow(),
        };
    }

    [Fact]
    public async Task Home_SeesOnlyTheOpenSessionsOfTheActiveBox_AndNothingWithoutNetwork()
    {
        _api.Sessions = [Session(CloudLivePhase.Waiting), Session(CloudLivePhase.Closed)];

        IReadOnlyList<CloudLiveSession> open = await _live.OpenAsync(CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");
        IReadOnlyList<CloudLiveSession> offline = await _live.OpenAsync(CancellationToken.None);

        Assert.Equal(CloudLivePhase.Waiting, Assert.Single(open).Phase);
        Assert.Equal(s_box, _api.Box);
        Assert.Empty(offline);
    }

    [Fact]
    public async Task TheServersRefusals_BecomeWhatTheAthleteIsTold()
    {
        CloudLiveReply joined = await _live.JoinAsync(s_session, CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Rejected, "live_full", "Full.");
        CloudLiveReply full = await _live.JoinAsync(s_session, CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Rejected, "live_closed", "Closed.");
        CloudLiveReply closed = await _live.SendAsync(s_session, Sample(), CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Rejected, "live_not_joined", "Out.");
        CloudLiveReply removed = await _live.ReadyAsync(s_session, true, CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");
        CloudLiveReply offline = await _live.StateAsync(s_session, CancellationToken.None);

        Assert.Equal((CloudLiveProblem.None, s_session), (joined.Problem, joined.State!.SessionId));
        Assert.Equal(CloudLiveProblem.Full, full.Problem);
        Assert.Equal(CloudLiveProblem.Gone, closed.Problem);
        Assert.Equal(CloudLiveProblem.NotJoined, removed.Problem);
        Assert.Equal(CloudLiveProblem.Unreachable, offline.Problem);
    }

    [Fact]
    public async Task TheBroadcast_SendsEverySecond_PausesWithoutNetwork_AndStopsWhenTheSessionIsGone()
    {
        LiveBroadcast broadcast = new(_live, _clock);
        RecordingProgress<CloudLiveReply> replies = new();
        using CancellationTokenSource stop = new();

        Task running = broadcast.RunAsync(s_session, Sample, replies, stop.Token);
        await WaitForAsync(() => _api.Sent == 1);
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");
        _clock.Advance(LiveBroadcast.Every);
        await WaitForAsync(() => _api.Sent == 2);
        _api.Failure = null;
        for (int second = 1; second < LiveBroadcast.OfflinePause; second++)
        {
            _clock.Advance(LiveBroadcast.Every);
            await Task.Delay(20);
        }

        int whileOffline = _api.Sent;
        _clock.Advance(LiveBroadcast.Every);
        await WaitForAsync(() => _api.Sent == 3);
        _api.Failure = new CloudApiException(CloudFailure.Rejected, "live_closed", "Closed.");
        _clock.Advance(LiveBroadcast.Every);
        await running.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(2, whileOffline);
        Assert.Equal([CloudLiveProblem.None, CloudLiveProblem.Unreachable, CloudLiveProblem.None, CloudLiveProblem.Gone], replies.Reports.Select(reply => reply.Problem));
    }

    public void Dispose() => _cloud.Dispose();

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int tries = 0; tries < 250 && !condition(); tries++)
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    private static CloudLiveSession Session(CloudLivePhase phase) => new(Guid.NewGuid(), Guid.NewGuid(), "500 m", CloudLiveMode.Together, phase, 3, false, DateTimeOffset.UnixEpoch);

    private static CloudLiveSample Sample() => new(true, false, "row", 0, 1, null, 1_000, 5, 0, 120_000, 150, 24, null, null, 0.01, false);

    private sealed class Live : ICloudLive
    {
        private int _sent;

        public CloudApiException? Failure { get; set; }

        public IReadOnlyList<CloudLiveSession> Sessions { get; set; } = [];

        public Guid Box { get; private set; }

        public int Sent => Volatile.Read(ref _sent);

        public Task<IReadOnlyList<CloudLiveSession>> SessionsAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        {
            Box = boxId;
            return Failure is null ? Task.FromResult(Sessions) : Task.FromException<IReadOnlyList<CloudLiveSession>>(Failure);
        }

        public Task<CloudLiveState> JoinAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken) => State(sessionId);

        public Task LeaveAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken) => State(sessionId);

        public Task<CloudLiveState> ReadyAsync(Uri server, string accessToken, Guid sessionId, bool ready, CancellationToken cancellationToken) => State(sessionId);

        public Task<CloudLiveState> SendAsync(Uri server, string accessToken, Guid sessionId, CloudLiveSample sample, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _sent);
            return State(sessionId);
        }

        public Task<CloudLiveState> StateAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken) => State(sessionId);

        private Task<CloudLiveState> State(Guid sessionId) => Failure is null
            ? Task.FromResult(new CloudLiveState(sessionId, Guid.NewGuid(), CloudLiveMode.Together, CloudLivePhase.Racing, DateTimeOffset.UnixEpoch, null, 1, 1, true, true, false))
            : Task.FromException<CloudLiveState>(Failure);
    }
}
