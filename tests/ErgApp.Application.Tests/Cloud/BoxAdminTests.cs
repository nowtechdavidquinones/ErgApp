using ErgApp.Application.Cloud;
using ErgApp.Application.Tests.Fakes;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class BoxAdminTests : IDisposable
{
    private static readonly Guid s_coached = Guid.NewGuid();
    private static readonly Guid s_me = Guid.NewGuid();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeSessionStore _store = new();
    private readonly Admin _api = new();
    private readonly CloudConnection _cloud;
    private readonly BoxAdmin _admin;

    public BoxAdminTests()
    {
        _cloud = new CloudConnection(new NoCallsCloudApi(), _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
        _admin = new BoxAdmin(_cloud, _api);
        SignIn(
            new CloudBox(Guid.NewGuid(), "Trains here", false, false, false),
            new CloudBox(Guid.NewGuid(), "Suspended there", true, true, true),
            new CloudBox(s_coached, "Coaches here", false, true, false));
    }

    [Fact]
    public async Task TheBoxToRun_IsOneTheAccountCoachesOrManages_NeverWhereItIsSuspended()
    {
        CloudBox? box = await _admin.MyBoxAsync(CancellationToken.None);

        Assert.Equal(s_coached, box?.BoxId);
        Assert.Equal(s_me, await _admin.MeAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnAthlete_HasNoBoxToRun()
    {
        SignIn(new CloudBox(Guid.NewGuid(), "Trains here", false, false, false));

        Assert.Null(await _admin.MyBoxAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnAction_GivesItsValue_OrTheServersCodeAndDetails_OrSaysThereIsNoNetwork()
    {
        CloudReply<IReadOnlyList<CloudMember>> done = await _admin.RunAsync((api, server, token, call) => api.MembersAsync(server, token, s_coached, call), CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Rejected, "invalid_wod", "No.", details: ["daily_taken"]);
        CloudReply<bool> refused = await _admin.RunAsync((api, server, token, call) => api.DeleteWodAsync(server, token, s_coached, Guid.NewGuid(), call), CancellationToken.None);
        _api.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");
        CloudReply<bool> offline = await _admin.RunAsync((api, server, token, call) => api.DeleteWodAsync(server, token, s_coached, Guid.NewGuid(), call), CancellationToken.None);

        Assert.True(done.Succeeded);
        Assert.Equal("access", _api.Token);
        Assert.Equal(("invalid_wod", "daily_taken"), (refused.Code, Assert.Single(refused.Details)));
        Assert.False(refused.Succeeded);
        Assert.True(offline.Unreachable);
        Assert.False(offline.Succeeded);
    }

    [Fact]
    public async Task SignedOut_TheActionSaysSo_InsteadOfFailingLoudly()
    {
        _store.Session = null;

        CloudReply<bool> result = await _admin.RunAsync((api, server, token, call) => api.DeleteWodAsync(server, token, s_coached, Guid.NewGuid(), call), CancellationToken.None);

        Assert.Equal("signed_out", result.Code);
    }

    public void Dispose() => _cloud.Dispose();

    private void SignIn(params CloudBox[] boxes)
        => _store.Session = new CloudSession(
            new Uri("https://box.splitbox.com/"),
            new CloudTokens("access", _clock.GetUtcNow().AddDays(7), "refresh", Guid.NewGuid(), false),
            new CloudAccount(s_me, "ana@box.com", "Ana", boxes))
        {
            LinkedAt = _clock.GetUtcNow(),
        };

    private sealed class Admin : ICloudBoxAdmin
    {
        public CloudApiException? Failure { get; set; }

        public string? Token { get; private set; }

        public Task<IReadOnlyList<CloudMember>> MembersAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken)
        {
            Token = accessToken;
            return Failure is not null ? throw Failure : Task.FromResult<IReadOnlyList<CloudMember>>([]);
        }

        public Task DeleteWodAsync(Uri server, string accessToken, Guid boxId, Guid wodId, CancellationToken cancellationToken)
            => Failure is not null ? throw Failure : Task.CompletedTask;

        public Task<CloudBoxInfo> BoxAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RenameAsync(Uri server, string accessToken, Guid boxId, string name, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ChangeTimeZoneAsync(Uri server, string accessToken, Guid boxId, string timeZone, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CloudNewMember> AddMemberAsync(Uri server, string accessToken, Guid boxId, string email, string? name, bool canManage, bool isCoach, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ChangePermissionsAsync(Uri server, string accessToken, Guid boxId, Guid userId, bool canManage, bool isCoach, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SuspendAsync(Uri server, string accessToken, Guid boxId, Guid userId, bool suspend, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> ResetPasswordAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task RemoveMemberAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string?> JoinCodeAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> NewJoinCodeAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task CloseJoinCodeAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AcceptMemberAsync(Uri server, string accessToken, Guid boxId, Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<CloudWod>> WodsAsync(Uri server, string accessToken, Guid boxId, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CloudWod> SaveWodAsync(Uri server, string accessToken, Guid boxId, Guid? wodId, WodDraft draft, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<CloudWod>> WodLibraryAsync(Uri server, string accessToken, Guid boxId, string? search, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CloudWeekCopy> CopyWeekAsync(Uri server, string accessToken, Guid boxId, DateOnly fromMonday, DateOnly toMonday, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<CloudChallenge>> AllChallengesAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CloudChallenge> SaveChallengeAsync(Uri server, string accessToken, Guid boxId, Guid? challengeId, ChallengeDraft draft, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeleteChallengeAsync(Uri server, string accessToken, Guid boxId, Guid challengeId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<CloudPendingResult>> PendingAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ReviewAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool approve, string? note, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<CloudFlaggedResult>> FlaggedAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task JudgeAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool valid, string? note, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<byte[]?> PhotoAsync(Uri server, string accessToken, Guid resultId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ChangeRankingDefaultAsync(Uri server, string accessToken, Guid boxId, bool hidden, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ChangeAgeGroupsAsync(Uri server, string accessToken, Guid boxId, IReadOnlyList<int> limits, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CloudBoxResultsPage> BoxResultsAsync(Uri server, string accessToken, Guid boxId, DateTimeOffset? before, CancellationToken cancellationToken, Guid? athleteId = null) => throw new NotSupportedException();

        public Task<CloudBoxStats> BoxStatsAsync(Uri server, string accessToken, Guid boxId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ArchiveResultAsync(Uri server, string accessToken, Guid boxId, Guid resultId, bool archived, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task TransferResultAsync(Uri server, string accessToken, Guid boxId, Guid resultId, Guid athleteId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
