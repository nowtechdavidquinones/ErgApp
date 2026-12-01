using ErgApp.Application.Cloud;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Cloud;

public sealed class ResultSyncTests : IDisposable
{
    private static readonly Guid s_box = Guid.NewGuid();

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero));
    private readonly FakeCompletedWorkoutRepository _workouts = new();
    private readonly MemoryLog _log = new();
    private readonly FakeResults _results = new();
    private readonly FakeSessionStore _store = new();
    private readonly RunningWorkouts _running = new();
    private readonly CloudConnection _cloud;
    private readonly ResultSync _sync;

    public ResultSyncTests()
    {
        _cloud = new CloudConnection(new NoCallsCloudApi(), _store, new CloudOptions("Pixel"), _clock, NullLogger<CloudConnection>.Instance);
        _sync = new ResultSync(_cloud, _workouts, _running, _log, _results, new Photos(), _clock, NullLogger<ResultSync>.Instance);
    }

    [Fact]
    public async Task WithoutASession_NothingLeavesThePhone_AndEverythingWaits()
    {
        await _workouts.SaveAsync(Row(_clock.GetUtcNow()), CancellationToken.None);

        SyncReport report = await _sync.SyncAsync(CancellationToken.None);

        Assert.Equal(new SyncReport(0, 1, 0, CloudProblem.NotSignedIn), report);
        Assert.Empty(_results.Sent);
    }

    [Fact]
    public async Task ResultsSinceSigningIn_GoToTheBox_OlderOnesGoUpPrivate_AndNothingGoesTwice()
    {
        CompletedWorkout before = Row(_clock.GetUtcNow().AddDays(-3));
        SignedIn();
        CompletedWorkout after = Row(_clock.GetUtcNow().AddMinutes(5));
        await _workouts.SaveAsync(before, CancellationToken.None);
        await _workouts.SaveAsync(after, CancellationToken.None);

        SyncReport first = await _sync.SyncAsync(CancellationToken.None);
        SyncReport second = await _sync.SyncAsync(CancellationToken.None);

        Assert.Equal([(before.Id, (Guid?)null), (after.Id, s_box)], _results.Sent);
        Assert.Equal(new SyncReport(2, 0, 0, CloudProblem.None), first);
        Assert.Equal(first, second);
        Assert.Equal([_store.Session!.Tokens.SessionId], _results.KeySentFor);
    }

    [Fact]
    public async Task HidingAResult_GoesUpWithItOrAfterIt_OnceForEachChange_AndWaitsForTheNetwork()
    {
        SignedIn();
        CompletedWorkout hiddenFirst = Row(_clock.GetUtcNow().AddMinutes(5)).Scaled(true).Hidden(true);
        CompletedWorkout shown = Row(_clock.GetUtcNow().AddMinutes(10));
        await _workouts.SaveAsync(hiddenFirst, CancellationToken.None);
        await _workouts.SaveAsync(shown, CancellationToken.None);
        await _sync.SyncAsync(CancellationToken.None);

        await _workouts.SaveAsync(shown.Hidden(true), CancellationToken.None);
        _results.Failure = new CloudApiException(CloudFailure.Unreachable, null, "No network.");
        SyncReport offline = await _sync.SyncAsync(CancellationToken.None);
        _results.Failure = null;
        _clock.Advance(TimeSpan.FromMinutes(2));
        await _sync.SyncAsync(CancellationToken.None);
        await _sync.SyncAsync(CancellationToken.None);

        Assert.Equal([(true, true), (false, false)], _results.Flags);
        Assert.Equal(CloudProblem.Unreachable, offline.Problem);
        Assert.Equal([(shown.Id, true)], _results.HiddenSent);
    }

    [Fact]
    public async Task WhileAWorkoutIsOn_NothingGoesUp_NotEvenWhatItKeepsAlongTheWay()
    {
        SignedIn();
        CompletedWorkout soFar = Row(_clock.GetUtcNow().AddMinutes(5));
        await _workouts.SaveAsync(soFar, CancellationToken.None);
        SyncReport during;
        using (_running.Start())
        {
            during = await _sync.SyncAsync(CancellationToken.None);
        }

        SyncReport after = await _sync.SyncAsync(CancellationToken.None);

        Assert.Equal(new SyncReport(0, 1, 0, CloudProblem.None), during);
        Assert.Equal(new SyncReport(1, 0, 0, CloudProblem.None), after);
        Assert.Equal([(soFar.Id, s_box)], _results.Sent);
    }

    [Fact]
    public async Task AWodResult_GoesToTheWodsBox_AndIfItDidNotCount_ItStillGoesUpAsOwn()
    {
        SignedIn();
        Guid otherBox = Guid.NewGuid();
        CompletedWorkout counted = Row(_clock.GetUtcNow().AddMinutes(5)).DoneFor(new WodLink(Guid.NewGuid(), otherBox, "Escalera"));
        CompletedWorkout late = Row(_clock.GetUtcNow().AddMinutes(30)).DoneFor(new WodLink(Guid.NewGuid(), s_box, "Clase"));
        await _workouts.SaveAsync(counted, CancellationToken.None);
        await _sync.SyncAsync(CancellationToken.None);
        _results.WodClosed = true;
        await _workouts.SaveAsync(late, CancellationToken.None);

        await _sync.SyncAsync(CancellationToken.None);
        IReadOnlyDictionary<CompletedWorkoutId, ResultUpload> log = await _log.ListAsync(CancellationToken.None);

        Assert.Equal([(counted.Id, (Guid?)otherBox), (late.Id, s_box)], _results.Sent);
        Assert.Equal([counted.Wod!.WodId, null], _results.Wods);
        Assert.Equal((UploadState.Uploaded, "wod:wod_closed"), (log[late.Id].State, log[late.Id].Problem));
        Assert.Null(log[counted.Id].Problem);
    }

    [Fact]
    public async Task AContestResult_GoesWithTheContest_AndIfItDidNotCount_ItStillGoesUpAsOwn()
    {
        SignedIn();
        CompletedWorkout counted = Row(_clock.GetUtcNow().AddMinutes(5)).DoneFor(new ContestLink(Guid.NewGuid(), "Duelo 2k"));
        await _workouts.SaveAsync(counted, CancellationToken.None);
        await _sync.SyncAsync(CancellationToken.None);
        _results.TypedInForContest = true;
        CompletedWorkout refused = Row(_clock.GetUtcNow().AddMinutes(30)).DoneFor(new ContestLink(Guid.NewGuid(), "Revancha"));
        await _workouts.SaveAsync(refused, CancellationToken.None);

        await _sync.SyncAsync(CancellationToken.None);
        IReadOnlyDictionary<CompletedWorkoutId, ResultUpload> log = await _log.ListAsync(CancellationToken.None);

        Assert.Equal([counted.Contest!.ContestId, null], _results.Contests);
        Assert.Equal([(counted.Id, (Guid?)s_box), (refused.Id, s_box)], _results.Sent);
        Assert.Equal((UploadState.Uploaded, "contest:contest_manual"), (log[refused.Id].State, log[refused.Id].Problem));
    }

    [Fact]
    public async Task TheHistoryOnTheServer_ComesToANewPhone_OnlyWhatItLacks_AndNeverGoesUpAgain()
    {
        SignedIn();
        CompletedWorkout alreadyHere = Row(_clock.GetUtcNow().AddDays(-2));
        CompletedWorkout onlyThere = Row(_clock.GetUtcNow().AddDays(-1));
        await _workouts.SaveAsync(alreadyHere, CancellationToken.None);
        _results.OnServer = [alreadyHere, onlyThere];
        CloudHistory history = new(_cloud, _results, _workouts, _log, _clock);

        CloudReply<int> brought = await history.ImportAsync(CancellationToken.None);
        await _sync.SyncAsync(CancellationToken.None);

        Assert.Equal(1, brought.Value);
        Assert.Equal(2, (await _workouts.ListAsync(CancellationToken.None)).Count);
        Assert.DoesNotContain(_results.Sent, sent => sent.Id == onlyThere.Id);
    }

    [Fact]
    public async Task WithoutNetwork_ItWaits_ALittleLongerEachTime()
    {
        SignedIn();
        CompletedWorkout workout = Row(_clock.GetUtcNow());
        await _workouts.SaveAsync(workout, CancellationToken.None);
        _results.Failure = new CloudApiException(CloudFailure.Unreachable, null, "Sin red.");

        SyncReport offline = await _sync.SyncAsync(CancellationToken.None);
        await _sync.SyncAsync(CancellationToken.None);
        int triedRightAway = _results.Tries;
        _clock.Advance(TimeSpan.FromMinutes(1));
        _results.Failure = null;
        SyncReport back = await _sync.SyncAsync(CancellationToken.None);

        Assert.Equal(CloudProblem.Unreachable, offline.Problem);
        Assert.Equal(1, triedRightAway);
        Assert.Equal(new SyncReport(1, 0, 0, CloudProblem.None), back);
    }

    [Fact]
    public async Task WhatTheServerRefusesForGood_IsMarkedWithWhy_AndNotSentAgain()
    {
        SignedIn();
        CompletedWorkout workout = Row(_clock.GetUtcNow());
        await _workouts.SaveAsync(workout, CancellationToken.None);
        _results.Failure = new CloudApiException(CloudFailure.Rejected, "invalid_result", "No.", details: ["impossible_pace"]);

        SyncReport report = await _sync.SyncAsync(CancellationToken.None);
        await _sync.SyncAsync(CancellationToken.None);

        Assert.Equal(new SyncReport(0, 0, 1, CloudProblem.None), report);
        Assert.Equal("invalid_result:impossible_pace", (await _log.ListAsync(CancellationToken.None))[workout.Id].Problem);
        Assert.Equal(1, _results.Tries);
    }

    [Fact]
    public async Task WhenTheBoxNoLongerTakesIt_ItGoesUpPrivate()
    {
        SignedIn();
        CompletedWorkout workout = Row(_clock.GetUtcNow().AddMinutes(1));
        await _workouts.SaveAsync(workout, CancellationToken.None);
        _results.RefuseBox = true;

        SyncReport report = await _sync.SyncAsync(CancellationToken.None);

        Assert.Equal(1, report.Uploaded);
        Assert.Equal((workout.Id, (Guid?)null), Assert.Single(_results.Sent));
    }

    public void Dispose()
    {
        _sync.Dispose();
        _cloud.Dispose();
    }

    private void SignedIn() => _store.Session = new CloudSession(
        new Uri("https://box.thre3ways.com/"),
        new CloudTokens("access", _clock.GetUtcNow().AddHours(1), "refresh", Guid.NewGuid(), false),
        new CloudAccount(Guid.NewGuid(), "ana@box.com", "Ana", [new CloudBox(s_box, "Thre3ways", false, false, false)]))
    {
        LinkedAt = _clock.GetUtcNow(),
    };

    private static CompletedWorkout Row(DateTimeOffset startedAt)
    {
        WorkoutSegment segment = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        WorkoutPlan plan = new(WorkoutPlanId.New(), "500 m", [new WorkoutBlock([segment], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        SegmentMeasurement measurement = new(Distance.FromMeters(500), TimeSpan.FromSeconds(100), 30, 28, 250, null);
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(segment, startedAt, measurement)], startedAt);
    }

    private sealed class FakeResults : ICloudResults
    {
        public List<(CompletedWorkoutId Id, Guid? Box)> Sent { get; } = [];

        public List<Guid?> Wods { get; } = [];

        public CloudApiException? Failure { get; set; }

        public bool RefuseBox { get; set; }

        public bool WodClosed { get; set; }

        public int Tries { get; private set; }

        public List<Guid?> Contests { get; } = [];

        public bool TypedInForContest { get; set; }

        public Task UploadAsync(Uri server, string accessToken, CompletedWorkout workout, Guid? boxId, Guid? wodId, Guid? contestId, CancellationToken cancellationToken)
        {
            Tries++;
            if (Failure is not null)
            {
                throw Failure;
            }

            if (WodClosed && wodId is not null)
            {
                throw new CloudApiException(CloudFailure.Rejected, "invalid_result", "No.", details: ["wod_closed"]);
            }

            if (TypedInForContest && contestId is not null)
            {
                throw new CloudApiException(CloudFailure.Rejected, "invalid_result", "No.", details: ["contest_manual"]);
            }

            Wods.Add(wodId);
            Contests.Add(contestId);

            if (RefuseBox && boxId is not null)
            {
                throw new CloudApiException(CloudFailure.Rejected, "suspended_in_box", "No.");
            }

            Sent.Add((workout.Id, boxId));
            Flags.Add((workout.IsScaled, workout.IsHidden));
            return Task.CompletedTask;
        }

        public Task UploadPhotoAsync(Uri server, string accessToken, CompletedWorkoutId workoutId, Stream photo, string contentType, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task LikeAsync(Uri server, string accessToken, Guid resultId, bool liked, CancellationToken cancellationToken) => Task.CompletedTask;

        public List<(CompletedWorkoutId Id, bool Hidden)> HiddenSent { get; } = [];

        public List<Guid> KeySentFor { get; } = [];

        public Task RegisterDeviceKeyAsync(Uri server, string accessToken, Guid sessionId, CancellationToken cancellationToken)
        {
            if (Failure is { Failure: CloudFailure.Unreachable })
            {
                Tries++;
                throw Failure;
            }

            KeySentFor.Add(sessionId);
            return Task.CompletedTask;
        }

        public List<(bool Scaled, bool Hidden)> Flags { get; } = [];

        public Task HideAsync(Uri server, string accessToken, CompletedWorkoutId workoutId, bool hidden, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            HiddenSent.Add((workoutId, hidden));
            return Task.CompletedTask;
        }

        public IReadOnlyList<CompletedWorkout> OnServer { get; set; } = [];

        public Task<CloudHistoryPage> HistoryPageAsync(Uri server, string accessToken, DateTimeOffset? before, CancellationToken cancellationToken)
            => Task.FromResult(before is null ? new CloudHistoryPage(OnServer, null) : new CloudHistoryPage([], null));
    }

    private sealed class MemoryLog : IResultUploadLog
    {
        private readonly Dictionary<CompletedWorkoutId, ResultUpload> _uploads = [];

        public Task<IReadOnlyDictionary<CompletedWorkoutId, ResultUpload>> ListAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<CompletedWorkoutId, ResultUpload>>(new Dictionary<CompletedWorkoutId, ResultUpload>(_uploads));

        public Task SaveAsync(ResultUpload upload, CancellationToken cancellationToken)
        {
            _uploads[upload.WorkoutId] = upload;
            return Task.CompletedTask;
        }
    }

    private sealed class Photos : IResultPhotoFiles
    {
        public Stream? Open(string fileName) => null;
    }
}
