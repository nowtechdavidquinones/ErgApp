using ErgApp.App.ManualEntry;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.App.Tests.ManualEntry;

public sealed class ManualResultViewModelTests : IDisposable
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 2, 19, 0, 0, TimeSpan.Zero);
    private readonly FakeHistory _history = new();
    private readonly TempFolder _folder = new();
    private readonly ManualTarget _target = new();

    public ManualResultViewModelTests() => TestCulture.Use();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task ForAWodOfOnePiece_ItsFigureIsTyped_ThePhotoIsRequired_AndTheResultGoesToTheWod()
    {
        WorkoutPlan twoK = new(WorkoutPlanId.New(), "2000 m", [new WorkoutBlock([new WorkoutSegment(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(2000)))], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
        CloudWod wod = new(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 12, 2), "2000 m", null, CloudWodKind.Daily, CloudWodAttempts.Best, s_now.AddHours(-2), s_now.AddHours(2), twoK);
        _target.Set(wod, scaled: false);
        ManualResultViewModel form = Form();
        form.TimeText = "7:11.2";

        Assert.True(form.IsForWod && !form.ChoosesMachine);
        Assert.Equal("2000", form.MetersText);

        await form.SaveCommand.ExecuteAsync(null);
        Assert.Equal(AppResources.ProblemWodPhoto, form.Problem);
        Assert.Empty(await _history.ListAsync(CancellationToken.None));

        await form.PickPhotoCommand.ExecuteAsync(null);
        await form.SaveCommand.ExecuteAsync(null);

        CompletedWorkout saved = Assert.Single(await _history.ListAsync(CancellationToken.None));
        Assert.Equal((wod.Id, true, false), (saved.Wod!.WodId, saved.IsManualEntry, saved.IsScaled));
        Assert.Same(twoK, saved.Plan);
        Assert.Null(_target.Take());
    }

    [Fact]
    public void FromTheHistory_ItIsTheAthletesOwn_WithTheMachineToChoose()
    {
        ManualResultViewModel form = Form();

        Assert.False(form.IsForWod);
        Assert.True(form.ChoosesMachine);
        Assert.Empty(form.MetersText);
    }

    private ManualResultViewModel Form()
        => new(new AddManualResult(_history), _target, new OnePhoto(), _folder, new NoNavigation(), new FakeTimeProvider(s_now), NullLogger<ManualResultViewModel>.Instance);

    private sealed class OnePhoto : IMediaPicker
    {
        public bool IsCaptureSupported => false;

        public Task<FileResult?> CapturePhotoAsync(MediaPickerOptions? options = null) => Task.FromResult<FileResult?>(null);

        public Task<FileResult?> PickPhotoAsync(MediaPickerOptions? options = null) => Task.FromResult<FileResult?>(new FileResult { FileName = "pm5.jpg" });
    }

    private sealed class NoNavigation : INavigator
    {
        public Task GoToAsync(string route) => Task.CompletedTask;
    }

    private sealed class TempFolder : IFileSystem, IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("splitbox-tests-").FullName;

        public string AppDataDirectory => _root;

        public string CacheDirectory => _root;

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
