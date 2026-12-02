using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;
using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Contests;

/// <summary>
/// Setting up a contest between friends from one of the athlete's own workouts: when it opens and closes (with quick
/// lengths) and whether only the first attempt counts. Once somebody has done it the server takes only a new title,
/// notes or a later close.
/// </summary>
public sealed partial class ContestEditViewModel : ObservableObject
{
    private readonly ContestSelection _selection;
    private readonly FriendContests _contests;
    private readonly WorkoutLibrary _library;
    private readonly INavigator _navigator;
    private readonly TimeProvider _timeProvider;
    private readonly GlobalEvents _global;
    private readonly IDialogs _dialogs;
    private CloudContest? _contest;
    private List<WorkoutPlan> _plans = [];

    public ContestEditViewModel(ContestSelection selection, FriendContests contests, WorkoutLibrary library, INavigator navigator, TimeProvider timeProvider, GlobalEvents global, IDialogs dialogs)
    {
        _global = global;
        _dialogs = dialogs;
        _selection = selection;
        _contests = contests;
        _library = library;
        _navigator = navigator;
        _timeProvider = timeProvider;
        TitleText = DescriptionText = CurrentPlanText = Status = string.Empty;
        AttemptRules =
        [
            new(() => AppResources.WodAttemptsBest, 0, option => Pick(AttemptRules!, option)),
            new(() => AppResources.WodAttemptsFirst, 1, option => Pick(AttemptRules!, option)),
        ];
        Lengths =
        [
            new(() => AppResources.ContestLengthHour, 1, ChooseLength),
            new(() => AppResources.ContestLengthDay, 24, ChooseLength),
            new(() => AppResources.ContestLengthThreeDays, 72, ChooseLength),
            new(() => AppResources.ContestLengthWeek, 168, ChooseLength),
            new(() => AppResources.ContestLengthMonth, 720, ChooseLength),
        ];
    }

    [ObservableProperty]
    public partial string TitleText { get; set; }

    [ObservableProperty]
    public partial string DescriptionText { get; set; }

    public ObservableCollection<string> PlanNames { get; } = [];

    [ObservableProperty]
    public partial int PlanIndex { get; set; } = -1;

    [ObservableProperty]
    public partial string CurrentPlanText { get; private set; }

    public IReadOnlyList<OptionViewModel> AttemptRules { get; }

    /// <summary>Quick lengths from the opening: an hour, a day, three days, a week, a month.</summary>
    public IReadOnlyList<OptionViewModel> Lengths { get; }

    [ObservableProperty]
    public partial DateTime? OpensDay { get; set; }

    [ObservableProperty]
    public partial TimeSpan? OpensTime { get; set; }

    [ObservableProperty]
    public partial DateTime? ClosesDay { get; set; }

    [ObservableProperty]
    public partial TimeSpan? ClosesTime { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(SavesWithCode), nameof(SavesPlain))]
    public partial bool IsNew { get; private set; }

    public bool IsEditing => !IsNew;

    /// <summary>A global WOD of the platform, not a contest between friends: no code to share.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SavesWithCode), nameof(SavesPlain), nameof(Kicker), nameof(Hint))]
    public partial bool IsGlobal { get; private set; }

    /// <summary>A new contest between friends is saved and its code shown; anything else is just saved.</summary>
    public bool SavesWithCode => IsNew && !IsGlobal;

    public bool SavesPlain => !SavesWithCode;

    public string Kicker => IsGlobal ? AppResources.GlobalEventsKicker : AppResources.ContestsTitle;

    public string Hint => IsGlobal ? AppResources.GlobalWodEditHint : AppResources.ContestEditHint;

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        _contest = _selection.Editing;
        IsNew = _contest is null;
        IsGlobal = _selection.EditsGlobal;
        IReadOnlyList<SavedWorkoutEntry> saved = await _library.ListAsync(cancellationToken);
        _plans = [.. saved.Select(entry => entry.Workout.Plan)];
        PlanNames.Clear();
        foreach (WorkoutPlan plan in _plans)
        {
            PlanNames.Add(plan.Name);
        }

        if (_contest is null)
        {
            Pick(AttemptRules, AttemptRules[0]);
            OpensNow();
            ChooseLength(Lengths[1]);
            CurrentPlanText = AppResources.ContestPickWorkout;
            return;
        }

        TitleText = _contest.Title;
        DescriptionText = _contest.Description ?? string.Empty;
        Pick(AttemptRules, AttemptRules[_contest.Attempts == CloudWodAttempts.First ? 1 : 0]);
        SetOpens(_contest.OpensAt.ToLocalTime());
        SetCloses(_contest.ClosesAt.ToLocalTime());
        CurrentPlanText = Localized.Format(AppResources.AdminCurrentPlan, _contest.Plan?.Name ?? _contest.Title);
    }

    [RelayCommand]
    private void OpensNow()
    {
        DateTimeOffset now = _timeProvider.GetLocalNow();
        TimeSpan length = Closes() - Opens();
        SetOpens(now.AddSeconds(-now.Second));
        SetCloses(Opens() + (length > TimeSpan.Zero ? length : TimeSpan.FromDays(1)));
    }

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        WorkoutPlan? plan = PlanIndex >= 0 && PlanIndex < _plans.Count ? _plans[PlanIndex] : _contest?.Plan;
        if (plan is null)
        {
            Status = AppResources.ContestPickWorkout;
            return;
        }

        string title = TitleText.Trim().Length > 0 ? TitleText.Trim() : plan.Name;
        DateTimeOffset opens = Opens();
        DateTimeOffset closes = Closes();
        if (closes <= opens)
        {
            Status = AppResources.AdminBadWindow;
            return;
        }

        ContestDraft draft = new(
            title,
            string.IsNullOrWhiteSpace(DescriptionText) ? null : DescriptionText.Trim(),
            AttemptRules[1].IsSelected ? CloudWodAttempts.First : CloudWodAttempts.Best,
            opens,
            closes,
            plan);
        Guid? id = _contest?.Id;
        if (_selection.EditsGlobal)
        {
            string? reason = await _dialogs.PromptAsync(AppResources.PlatformReasonTitle, AppResources.PlatformReasonMessage, AppResources.PlatformReasonGo, AppResources.Cancel, 200);
            if (string.IsNullOrWhiteSpace(reason))
            {
                Status = AppResources.PlatformReasonRequired;
                return;
            }

            Status = AppResources.AccountBusy;
            CloudReply<CloudContest> global = await _global.RunAsync((api, server, token, call) => api.SaveGlobalWodAsync(server, token, id, draft, reason.Trim(), call), cancellationToken);
            Status = global.Succeeded ? string.Empty : ContestText.Of(global);
            if (global.Succeeded)
            {
                _selection.Editing = null;
                _selection.EditsGlobal = false;
                await _navigator.GoToAsync("..");
            }

            return;
        }

        Status = AppResources.AccountBusy;
        CloudReply<CloudContest> saved = await _contests.RunAsync((api, server, token, call) => api.SaveContestAsync(server, token, id, draft, call), cancellationToken);
        if (saved.Value is { } contest)
        {
            _selection.Current = contest;
            _selection.Editing = null;
            Status = string.Empty;
            await _navigator.GoToAsync(_contest is null ? $"../{Routes.Contest}" : "..");
            return;
        }

        Status = ContestText.Of(saved);
    }

    private void ChooseLength(OptionViewModel option)
    {
        Pick(Lengths, option);
        SetCloses(Opens() + TimeSpan.FromHours(option.Value));
    }

    private DateTimeOffset Opens() => Local(OpensDay, OpensTime);

    private DateTimeOffset Closes() => Local(ClosesDay, ClosesTime);

    private void SetOpens(DateTimeOffset moment)
    {
        OpensDay = moment.Date;
        OpensTime = new TimeSpan(moment.Hour, moment.Minute, 0);
    }

    private void SetCloses(DateTimeOffset moment)
    {
        DateTimeOffset local = moment.ToLocalTime();
        ClosesDay = local.Date;
        ClosesTime = new TimeSpan(local.Hour, local.Minute, 0);
    }

    private DateTimeOffset Local(DateTime? day, TimeSpan? time)
    {
        DateTime moment = (day ?? _timeProvider.GetLocalNow().Date).Date + (time ?? TimeSpan.Zero);
        return new DateTimeOffset(moment, TimeZoneInfo.Local.GetUtcOffset(moment));
    }

    private static void Pick(IReadOnlyList<OptionViewModel> options, OptionViewModel chosen)
    {
        foreach (OptionViewModel option in options)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }
    }
}
