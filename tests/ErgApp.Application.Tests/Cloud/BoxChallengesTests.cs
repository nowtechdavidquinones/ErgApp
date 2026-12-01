using ErgApp.Application.Cloud;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Domain.Machines;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class BoxChallengesTests : IDisposable
{
    private static readonly Guid s_box = Guid.NewGuid();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeSessionStore _store = new();
    private readonly Challenges _api = new();
    private readonly CloudConnection _cloud;
    private readonly BoxChallenges _challenges;

    public BoxChallengesTests()
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        _cloud = new CloudConnection(new NoCallsCloudApi(), _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
        _challenges = new BoxChallenges(_cloud, _api, _clock);
        _store.Session = new CloudSession(
            new Uri("https://box.thre3ways.com/"),
            new CloudTokens("access", _clock.GetUtcNow().AddDays(7), "refresh", Guid.NewGuid(), false),
            new CloudAccount(Guid.NewGuid(), "ana@box.com", "Ana", [new CloudBox(s_box, "Thre3ways", false, false, false)]))
        {
            LinkedAt = _clock.GetUtcNow(),
        };
    }

    [Fact]
    public async Task OnlyThoseOnOrComing_AreShown_WithTheStandingOfThoseOn()
    {
        _api.All = [Challenge("Noviembre", 1, 9), Challenge("Diciembre", 1, 31), Challenge("Enero", 32, 62)];

        ChallengesToday today = await _challenges.LoadAsync(CancellationToken.None);

        Assert.Equal(["Diciembre", "Enero"], today.Challenges.Select(item => item.Challenge.Name));
        Assert.NotNull(today.Challenges[0].Standing);
        Assert.Null(today.Challenges[1].Standing);
    }

    [Fact]
    public async Task WithoutNetwork_ItSaysSo()
    {
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");

        ChallengesToday today = await _challenges.LoadAsync(CancellationToken.None);

        Assert.Equal(CloudProblem.Unreachable, today.Problem);
        Assert.Empty(today.Challenges);
    }

    public void Dispose() => _cloud.Dispose();

    private static CloudChallenge Challenge(string name, int firstDay, int lastDay)
    {
        DateOnly start = new(2026, 12, 1);
        return new CloudChallenge(Guid.NewGuid(), s_box, name, null, start.AddDays(firstDay - 1), start.AddDays(lastDay - 1), CloudChallengeMetric.Meters, [MachineType.RowErg], 100_000);
    }

    private sealed class Challenges : ICloudChallenges
    {
        public IReadOnlyList<CloudChallenge> All { get; set; } = [];

        public CloudApiException? Failure { get; set; }

        public Task<IReadOnlyList<CloudChallenge>> ListAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
            => Failure is not null ? throw Failure : Task.FromResult(All);

        public Task<CloudChallengeStanding> StandingAsync(Uri server, string accessToken, Guid boxId, Guid challengeId, CloudRankingFilter filter, CancellationToken cancellationToken)
            => Task.FromResult(new CloudChallengeStanding(All.Single(challenge => challenge.Id == challengeId), [], 1, 5000, new Dictionary<MachineType, long>(), 2, 21));

        public Task<CloudProfile> ProfileAsync(Uri server, string accessToken, CancellationToken cancellationToken) => Task.FromResult(new CloudProfile(null, null, null));

        public Task SaveProfileAsync(Uri server, string accessToken, CloudProfile profile, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
