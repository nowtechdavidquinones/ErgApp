using ErgApp.Application.Cloud;
using ErgApp.Application.Tests.Fakes;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class TrainingPlansTests : IDisposable
{
    private static readonly Guid s_box = Guid.NewGuid();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeSessionStore _store = new();
    private readonly Plans _api = new();
    private readonly CloudConnection _cloud;
    private readonly TrainingPlans _plans;

    public TrainingPlansTests()
    {
        _cloud = new CloudConnection(new NoCallsCloudApi(), _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
        _plans = new TrainingPlans(_cloud, _api);
    }

    [Fact]
    public async Task TheHomeScreen_GetsTodaysSessions_OfThePlansFollowedInTheActiveBox()
    {
        SignIn();
        _api.Today = [new CloudPlanToday(Guid.NewGuid(), "Base", 4, new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 10), 1, 4, [new CloudPlanSession(1, 4, "Rodaje", null, null)])];

        IReadOnlyList<CloudPlanToday> today = await _plans.TodayAsync(CancellationToken.None);

        Assert.Equal("Rodaje", Assert.Single(Assert.Single(today).Sessions).Title);
        Assert.Equal(s_box, _api.AskedBox);
    }

    [Fact]
    public async Task WithoutABox_OrWithoutNetwork_TheHomeScreenShowsNoPlan()
    {
        Assert.Empty(await _plans.TodayAsync(CancellationToken.None));
        Assert.Null(await _plans.ActiveBoxAsync(CancellationToken.None));

        SignIn();
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");

        Assert.Empty(await _plans.TodayAsync(CancellationToken.None));
    }

    [Fact]
    public async Task JoiningSendsTheMonday_AndWhatTheServerRefusesComesBackWithItsCode()
    {
        SignIn();
        Guid planId = Guid.NewGuid();
        DateOnly monday = TrainingPlans.MondayOf(new DateOnly(2026, 12, 13));

        CloudReply<CloudTrainingPlan> joined = await _plans.JoinAsync(planId, monday, CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Rejected, "invalid_plan", "No.", details: ["start"]);
        CloudReply<CloudTrainingPlan> refused = await _plans.JoinAsync(planId, monday.AddDays(1), CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 12, 7), monday);
        Assert.Equal((planId, monday), (joined.Value!.Id, joined.Value.MyStart));
        Assert.Equal(("invalid_plan", "start"), (refused.Code, Assert.Single(refused.Details)));
    }

    public void Dispose() => _cloud.Dispose();

    private void SignIn() => _store.Session = new CloudSession(
        new Uri("https://box.splitbox.com/"),
        new CloudTokens("access", _clock.GetUtcNow().AddDays(7), "refresh", Guid.NewGuid(), false),
        new CloudAccount(Guid.NewGuid(), "ana@box.com", "Ana", [new CloudBox(s_box, "Splitbox", false, false, false)]))
    {
        LinkedAt = _clock.GetUtcNow(),
    };

    private sealed class Plans : ICloudTrainingPlans
    {
        public IReadOnlyList<CloudPlanToday> Today { get; set; } = [];

        public CloudApiException? Failure { get; set; }

        public Guid AskedBox { get; private set; }

        public Task<IReadOnlyList<CloudTrainingPlanSummary>> TrainingPlansAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
            => Failure is null ? Task.FromResult<IReadOnlyList<CloudTrainingPlanSummary>>([]) : throw Failure;

        public Task<CloudTrainingPlan> TrainingPlanAsync(Uri server, string accessToken, Guid boxId, Guid planId, CancellationToken cancellationToken)
            => Failure is null ? Task.FromResult(Plan(planId, null)) : throw Failure;

        public Task<IReadOnlyList<CloudPlanToday>> PlansTodayAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        {
            AskedBox = boxId;
            return Failure is null ? Task.FromResult(Today) : throw Failure;
        }

        public Task<CloudTrainingPlan> JoinPlanAsync(Uri server, string accessToken, Guid planId, DateOnly startMonday, CancellationToken cancellationToken)
            => Failure is null ? Task.FromResult(Plan(planId, startMonday)) : throw Failure;

        public Task LeavePlanAsync(Uri server, string accessToken, Guid planId, CancellationToken cancellationToken)
            => Failure is null ? Task.CompletedTask : throw Failure;

        private static CloudTrainingPlan Plan(Guid id, DateOnly? start) => new(id, s_box, "Base", null, 4, [], 1, start, start is null ? null : 1);
    }
}
