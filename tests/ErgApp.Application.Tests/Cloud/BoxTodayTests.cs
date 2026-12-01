using ErgApp.Application.Cloud;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class BoxTodayTests : IDisposable
{
    private static readonly Guid s_box = Guid.NewGuid();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero));
    private readonly FakeSessionStore _store = new();
    private readonly Wods _api = new();
    private readonly MemoryCache _cache = new();
    private readonly FakeCompletedWorkoutRepository _workouts = new();
    private readonly CloudConnection _cloud;
    private readonly BoxToday _today;

    public BoxTodayTests()
    {
        _cloud = new CloudConnection(new NoCallsCloudApi(), _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
        _today = new BoxToday(_cloud, _api, _cache, _workouts, _clock, NullLogger<BoxToday>.Instance);
        _store.Session = new CloudSession(
            new Uri("https://box.thre3ways.com/"),
            new CloudTokens("access", _clock.GetUtcNow().AddDays(7), "refresh", Guid.NewGuid(), false),
            new CloudAccount(Guid.NewGuid(), "ana@box.com", "Ana", [new CloudBox(s_box, "Thre3ways", false, false, false)]))
        {
            LinkedAt = _clock.GetUtcNow(),
        };
    }

    [Fact]
    public async Task WithNetwork_TheServersList_IsShownAndKeptOnThePhone()
    {
        _api.Open = [Wod("Diario", hours: 6)];

        WodsToday today = await _today.LoadAsync(CancellationToken.None);

        Assert.Equal(("Thre3ways", false, CloudProblem.None), (today.BoxName, today.FromPhone, today.Problem));
        Assert.Equal("Diario", Assert.Single(today.Wods).Title);
        Assert.Single(_cache.Kept);
    }

    [Fact]
    public async Task InMoreThanOneBox_TheOneChosenIsShown_AndTheChoiceIsKept()
    {
        Guid other = Guid.NewGuid();
        _store.Session = _store.Session! with { Account = _store.Session.Account! with { Boxes = [new CloudBox(s_box, "Thre3ways", false, false, false), new CloudBox(other, "Otro box", false, false, false)] } };
        WodsToday before = await _today.LoadAsync(CancellationToken.None);

        await _cloud.ChooseBoxAsync(other, CancellationToken.None);
        WodsToday after = await _today.LoadAsync(CancellationToken.None);
        await _cloud.ChooseBoxAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(("Thre3ways", "Otro box"), (before.BoxName, after.BoxName));
        Assert.Equal(other, _store.Session!.ActiveBox!.BoxId);
    }

    [Fact]
    public async Task WithoutNetwork_ThePhonesList_StillShows_OnlyWhatIsStillOpen()
    {
        _api.Open = [Wod("Clase", hours: 1), Wod("Fin de semana", hours: 48)];
        await _today.LoadAsync(CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");
        _clock.Advance(TimeSpan.FromHours(2));

        WodsToday today = await _today.LoadAsync(CancellationToken.None);

        Assert.Equal((true, CloudProblem.Unreachable), (today.FromPhone, today.Problem));
        Assert.Equal("Fin de semana", Assert.Single(today.Wods).Title);
    }

    [Fact]
    public async Task TheStanding_CountsWhatThePhoneHoldsDone_EvenWithoutNetwork()
    {
        CloudWod wod = Wod("Diario", hours: 6);
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "Diario", [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        CompletedWorkout done = new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(row, _clock.GetUtcNow(), new SegmentMeasurement(Distance.FromMeters(500), TimeSpan.FromSeconds(100), 25, 28, 300, null))])
            .DoneFor(new WodLink(wod.Id, s_box, wod.Title));
        await _workouts.SaveAsync(done, CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");

        WodStanding standing = await _today.StandingAsync(wod, new CloudRankingFilter(), CancellationToken.None);

        Assert.Equal((1, (CloudWodStanding?)null, CloudProblem.Unreachable), (standing.DoneOnPhone, standing.Ranking, standing.Problem));
    }

    public void Dispose() => _cloud.Dispose();

    private CloudWod Wod(string title, int hours) => new(
        Guid.NewGuid(), s_box, DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime), title, null, CloudWodKind.Daily, CloudWodAttempts.Best,
        _clock.GetUtcNow().AddHours(-1), _clock.GetUtcNow().AddHours(hours), null);

    private sealed class Wods : ICloudWods
    {
        public IReadOnlyList<CloudWod> Open { get; set; } = [];

        public CloudApiException? Failure { get; set; }

        public Task<IReadOnlyList<CloudWod>> OpenAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
            => Failure is not null ? throw Failure : Task.FromResult(Open);

        public Task<CloudWodStanding> RankingAsync(Uri server, string accessToken, Guid boxId, Guid wodId, CloudRankingFilter filter, CancellationToken cancellationToken)
            => Failure is not null ? throw Failure : Task.FromResult(new CloudWodStanding([], null));
    }

    private sealed class MemoryCache : IWodCache
    {
        public Dictionary<Guid, IReadOnlyList<CloudWod>> Kept { get; } = [];

        public Task SaveAsync(Guid boxId, IReadOnlyList<CloudWod> wods, CancellationToken cancellationToken)
        {
            Kept[boxId] = wods;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<CloudWod>> LoadAsync(Guid boxId, CancellationToken cancellationToken)
            => Task.FromResult(Kept.GetValueOrDefault(boxId) ?? []);
    }
}
