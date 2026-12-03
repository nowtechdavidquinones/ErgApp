using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Home;
using ErgApp.App.ManualEntry;
using ErgApp.App.MyWorkouts;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Wods;

/// <summary>
/// A WOD as the coach planned it: read-only. The athlete can start it (the result counts for it if done while open) or
/// save a copy as their own workout, which they can change but which no longer competes. Its ranking with filters.
/// </summary>
public sealed partial class WodViewModel : ObservableObject
{
    private readonly WodSelection _selection;
    private readonly BoxToday _box;
    private readonly WorkoutViewModel _session;
    private readonly PlanCopies _copies;
    private readonly ManualTarget _manual;
    private readonly INavigator _navigator;
    private readonly TimeProvider _timeProvider;
    private readonly ResultLiking _liking;
    private readonly LiveSelection _live;
    private CloudWod? _wod;

    public WodViewModel(WodSelection selection, BoxToday box, WorkoutViewModel session, PlanCopies copies, ManualTarget manual, INavigator navigator, TimeProvider timeProvider, ResultLiking liking, LiveSelection live)
    {
        _live = live;
        _manual = manual;
        _liking = liking;
        _selection = selection;
        _box = box;
        _session = session;
        _copies = copies;
        _navigator = navigator;
        _timeProvider = timeProvider;
        Title = KindText = WindowText = AttemptsText = Description = Standing = Notice = RankingStatus = string.Empty;
        Sexes =
        [
            new(() => AppResources.RankingEverybody, 0, ChooseSex),
            new(() => AppResources.RankingWomen, 1, ChooseSex),
            new(() => AppResources.RankingMen, 2, ChooseSex),
        ];
        Sexes[0].IsSelected = true;
        Origins =
        [
            new(() => AppResources.RankingAllOrigins, 0, ChooseOrigin),
            new(() => AppResources.RankingMonitor, 1, ChooseOrigin),
            new(() => AppResources.RankingByHand, 2, ChooseOrigin),
        ];
        Origins[0].IsSelected = true;
        Divisions =
        [
            new(() => AppResources.RankingAllDivisions, 0, ChooseDivision),
            new(() => AppResources.RankingRx, 1, ChooseDivision),
            new(() => AppResources.RankingScaled, 2, ChooseDivision),
        ];
        Divisions[0].IsSelected = true;
        Ages = new AgeFilter(() => _ = LoadStandingAsync(CancellationToken.None));
    }

    /// <summary>All ages or one of the box's age groups.</summary>
    public AgeFilter Ages { get; }

    [ObservableProperty]
    public partial string Title { get; private set; }

    [ObservableProperty]
    public partial string KindText { get; private set; }

    [ObservableProperty]
    public partial string WindowText { get; private set; }

    [ObservableProperty]
    public partial string AttemptsText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDescription))]
    public partial string Description { get; private set; }

    public bool HasDescription => Description.Length > 0;

    public ObservableCollection<string> Segments { get; } = [];

    /// <summary>Where the athlete stands: done or not, their best, their place.</summary>
    [ObservableProperty]
    public partial string Standing { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; }

    public bool HasNotice => Notice.Length > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool CanStart { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveAsMineCommand))]
    public partial bool CanCopy { get; private set; }

    /// <summary>Open, and a single piece on one machine: the result can be typed in by hand if Bluetooth fails.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TypeInCommand))]
    public partial bool CanTypeIn { get; private set; }

    public IReadOnlyList<OptionViewModel> Sexes { get; }

    public IReadOnlyList<OptionViewModel> Origins { get; }

    /// <summary>Rx and scaled together (Rx first), or one of them.</summary>
    public IReadOnlyList<OptionViewModel> Divisions { get; }

    /// <summary>The athlete does it scaled, not as prescribed: the result ranks after the Rx ones.</summary>
    [ObservableProperty]
    public partial bool DoScaled { get; set; }

    public ObservableCollection<RankingRowViewModel> Ranking { get; } = [];

    [ObservableProperty]
    public partial string RankingStatus { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        _wod = _selection.Current;
        if (_wod is null)
        {
            await _navigator.GoToAsync("..");
            return;
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        Title = _wod.Title;
        KindText = _wod.Kind == CloudWodKind.Daily ? AppResources.WodDaily : AppResources.WodExtra;
        WindowText = _wod.IsOpenAt(now) ? WodFormat.Closes(_wod.ClosesAt, now) : AppResources.WodClosed;
        AttemptsText = _wod.Attempts == CloudWodAttempts.First ? AppResources.WodAttemptsFirstLong : AppResources.WodAttemptsBestLong;
        Description = _wod.Description ?? string.Empty;
        Segments.Clear();
        foreach (PlannedSegment planned in _wod.Plan?.OneRound ?? [])
        {
            string line = $"{planned.Position}. {WorkoutFormat.Segment(planned.Segment)}";
            Segments.Add(string.IsNullOrWhiteSpace(planned.Segment.Notes) ? line : $"{line}\n    {planned.Segment.Notes}");
        }

        CanStart = _wod.Plan is not null && _wod.IsOpenAt(now);
        CanCopy = _wod.Plan is not null;
        CanTypeIn = CanStart && ManualWod.TakesTypedResult(_wod.Plan!);
        Notice = _wod.Plan is null ? AppResources.WodCannotRun
            : _live.For(_wod.Id) is not null && CanStart ? AppResources.WodInLive
            : string.Empty;
        await LoadStandingAsync(cancellationToken);
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync()
    {
        _session.StartWod(_wod!, DoScaled);
        if (_live.For(_wod!.Id) is CloudLiveState joined)
        {
            _session.UseLive(joined);
        }

        return _navigator.GoToAsync(Routes.Machines);
    }

    [RelayCommand(CanExecute = nameof(CanTypeIn))]
    private Task TypeInAsync()
    {
        _manual.Set(_wod!, DoScaled);
        return _navigator.GoToAsync(Routes.ManualResult);
    }

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task SaveAsMineAsync(CancellationToken cancellationToken)
    {
        if (await _copies.SaveAsMineAsync(_wod!.Plan!, cancellationToken) is string name)
        {
            Notice = Localized.Format(AppResources.HistorySavedAsMine, name);
        }
    }

    private void ChooseSex(OptionViewModel option) => Choose(Sexes, option);

    private void ChooseOrigin(OptionViewModel option) => Choose(Origins, option);

    private void ChooseDivision(OptionViewModel option) => Choose(Divisions, option);

    private void Choose(IReadOnlyList<OptionViewModel> options, OptionViewModel chosen)
    {
        foreach (OptionViewModel option in options)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }

        _ = LoadStandingAsync(CancellationToken.None);
    }

    private async Task LoadStandingAsync(CancellationToken cancellationToken)
    {
        if (_wod is null)
        {
            return;
        }

        int sex = Sexes.First(option => option.IsSelected).Value;
        int origin = Origins.First(option => option.IsSelected).Value;
        int division = Divisions.First(option => option.IsSelected).Value;
        CloudRankingFilter filter = new(
            sex switch { 1 => "female", 2 => "male", _ => null },
            AgeGroup: Ages.Selected,
            Origin: origin switch { 1 => "monitor", 2 => "manual", _ => null },
            Division: division switch { 1 => "rx", 2 => "scaled", _ => null });
        RankingStatus = AppResources.RankingLoading;
        WodStanding standing = await _box.StandingAsync(_wod, filter, cancellationToken);
        Ages.Use(standing.Ranking?.AgeGroups);
        Ranking.Clear();
        foreach (CloudRankingRow row in standing.Ranking?.Rows ?? [])
        {
            Ranking.Add(new RankingRowViewModel(row, standing.Ranking!.Mine?.UserId == row.UserId, _wod, _liking));
        }

        RankingStatus = standing.Ranking is null
            ? (standing.Problem == CloudProblem.Unreachable ? AppResources.RankingOffline : AppResources.RankingUnavailable)
            : standing.Ranking.Hidden ? AppResources.WodRankingHidden
            : Ranking.Count == 0 ? AppResources.RankingEmpty : string.Empty;
        Standing = DescribeStanding(standing);
    }

    private string DescribeStanding(WodStanding standing)
    {
        CloudRankingRow? mine = standing.Ranking?.Mine;
        if (standing.DoneOnPhone == 0 && mine is null)
        {
            return AppResources.WodNotDoneYet;
        }

        string done = standing.DoneOnPhone == 1
            ? AppResources.WodDoneOnce
            : Localized.Format(AppResources.WodDoneTimes, standing.DoneOnPhone.ToString(CultureInfo.CurrentCulture));
        string place = mine is null ? string.Empty
            : mine.Position > 0 ? $" · {Localized.Format(AppResources.WodYourPlace, RankingRowViewModel.ScoreOf(mine, _wod!), mine.Position)}"
            : $" · {Localized.Format(AppResources.WodYourResult, RankingRowViewModel.ScoreOf(mine, _wod!))}";
        string rule = _wod!.Attempts == CloudWodAttempts.First ? $" {AppResources.WodAgainDoesNotCount}" : $" {AppResources.WodAgainBestCounts}";
        return done + place + (_wod.IsOpenAt(_timeProvider.GetUtcNow()) ? rule : string.Empty);
    }
}

/// <summary>One line of a ranking: place, name and the score as the WOD counts it.</summary>
public sealed class RankingRowViewModel(CloudRankingRow row, bool isMine, CloudWod wod, ResultLiking? liking = null)
{
    public LikeViewModel Like { get; } = new(row, isMine, liking);

    /// <summary>A dash while the ranking is hidden (position 0).</summary>
    public string Position { get; } = row.Position > 0 ? row.Position.ToString(CultureInfo.CurrentCulture) : "–";

    public string Name { get; } = NameOf(row);

    public string Score { get; } = ScoreOf(row, wod);

    public bool IsMine { get; } = isMine;

    /// <summary>The name, marked when it was typed in by hand (✎) or done scaled.</summary>
    public static string NameOf(CloudRankingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        string name = row.IsManual ? $"{row.DisplayName} ✎" : row.DisplayName;
        return row.IsScaled ? $"{name} {AppResources.RankingScaledTag}" : name;
    }

    public static string ScoreOf(CloudRankingRow row, CloudWod wod)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(wod);
        if (row.IsFinished)
        {
            return WorkoutFormat.Time(row.TotalTime);
        }

        string segments = Localized.Format(AppResources.RankingSegments, row.CompletedSegments);
        return row.PartialWork > 0 ? $"{segments} + {row.PartialWork}" : segments;
    }
}
