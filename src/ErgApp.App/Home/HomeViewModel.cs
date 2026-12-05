using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.History;
using ErgApp.App.Account;
using ErgApp.App.Navigation;
using ErgApp.App.Notices;
using ErgApp.App.Workout;
using ErgApp.App.Challenges;
using ErgApp.App.Contests;
using ErgApp.App.Wods;
using ErgApp.App.Plans;
using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Home;

public sealed partial class HomeViewModel : ObservableObject
{
    private static readonly TimeSpan s_week = TimeSpan.FromDays(7);

    private readonly ErgApp.Application.SavedWorkouts.WorkoutLibrary _library;
    private readonly WorkoutShare _workoutShare;
    private readonly NoticeWatcher _notices;
    private readonly ICompletedWorkoutRepository _repository;
    private readonly IFileSystem _fileSystem;
    private readonly WorkoutViewModel _session;
    private readonly INavigator _navigator;
    private readonly TimeProvider _timeProvider;
    private readonly BoxToday _box;
    private readonly WodSelection _selection;
    private readonly BoxChallenges _challenges;
    private readonly ChallengeSelection _challengeSelection;
    private readonly FriendContests _contests;
    private readonly ContestSelection _contestSelection;
    private readonly IDialogs _dialogs;
    private readonly CloudConnection _cloud;
    private readonly IResultUploadTrigger _uploads;
    private readonly BoxLive _live;
    private readonly LiveSelection _liveSelection;
    private readonly BoxAnnouncements? _announcements;
    private readonly TrainingPlans? _plans;
    private readonly TrainingPlanSelection? _planSelection;
    private CloudLiveSession? _liveSession;

    public HomeViewModel(
        ICompletedWorkoutRepository repository,
        WorkoutViewModel session,
        INavigator navigator,
        TimeProvider timeProvider,
        IFileSystem fileSystem,
        BoxToday box,
        WodSelection selection,
        BoxChallenges challenges,
        ChallengeSelection challengeSelection,
        FriendContests contests,
        ContestSelection contestSelection,
        IDialogs dialogs,
        NoticeWatcher notices,
        CloudConnection cloud,
        IResultUploadTrigger uploads,
        BoxLive live,
        LiveSelection liveSelection,
        ErgApp.Application.SavedWorkouts.WorkoutLibrary library,
        WorkoutShare workoutShare,
        BoxAnnouncements? announcements = null,
        TrainingPlans? plans = null,
        TrainingPlanSelection? planSelection = null)
    {
        _announcements = announcements;
        _plans = plans;
        _planSelection = planSelection;
        ArgumentNullException.ThrowIfNull(notices);
        _library = library;
        _workoutShare = workoutShare;
        _live = live;
        _liveSelection = liveSelection;
        LiveText = LiveStatus = string.Empty;
        LiveButtonText = AppResources.HomeLiveJoin;
        _cloud = cloud;
        _uploads = uploads;
        _notices = notices;
        notices.UnreadChanged += (_, _) => MainThread.BeginInvokeOnMainThread(ShowUnread);
        BellText = "🔔";
        ShowUnread();
        _contests = contests;
        _contestSelection = contestSelection;
        _dialogs = dialogs;
        ContestsStatus = string.Empty;
        _challenges = challenges;
        _challengeSelection = challengeSelection;
        _box = box;
        _selection = selection;
        WodsStatus = string.Empty;
        WodsTitle = AppResources.HomeWodTitle;
        _fileSystem = fileSystem;
        _repository = repository;
        _session = session;
        _navigator = navigator;
        _timeProvider = timeProvider;
        Greeting = string.Empty;
        WeekWorkouts = "0";
        WeekMeters = "0";
        WeekTime = WorkoutFormat.Time(TimeSpan.Zero);
    }

    public ObservableCollection<HistoryItemViewModel> LastWorkout { get; } = [];

    /// <summary>The bell, with the number of unread notices when there are any.</summary>
    [ObservableProperty]
    public partial string BellText { get; private set; }

    [ObservableProperty]
    public partial bool HasUnread { get; private set; }

    [RelayCommand]
    private Task OpenNoticesAsync() => _navigator.GoToAsync(Routes.Notices);

    private void ShowUnread()
    {
        int unread = _notices.Unread;
        HasUnread = unread > 0;
        BellText = unread > 0 ? $"🔔 {(unread > 99 ? "99+" : unread.ToString(System.Globalization.CultureInfo.CurrentCulture))}" : "🔔";
    }

    /// <summary>A live session is open in the box for one of today's WODs: «Directo en el box · Unirme».</summary>
    [ObservableProperty]
    public partial bool HasLive { get; private set; }

    /// <summary>The WOD, how they start and how many are in.</summary>
    [ObservableProperty]
    public partial string LiveText { get; private set; }

    [ObservableProperty]
    public partial string LiveButtonText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLiveStatus))]
    public partial string LiveStatus { get; private set; }

    public bool HasLiveStatus => LiveStatus.Length > 0;

    /// <summary>Joins the box's live session and opens its WOD, to start it from there.</summary>
    [RelayCommand]
    private async Task JoinLiveAsync(CancellationToken cancellationToken)
    {
        if (_liveSession is not CloudLiveSession live || Wods.Select(card => card.Wod).FirstOrDefault(wod => wod.Id == live.WodId) is not CloudWod wod)
        {
            return;
        }

        CloudLiveReply reply = await _live.JoinAsync(live.Id, cancellationToken);
        if (reply.State is not CloudLiveState joined)
        {
            LiveStatus = reply.Problem switch
            {
                CloudLiveProblem.Unreachable => AppResources.AccountProblemUnreachable,
                CloudLiveProblem.Full => AppResources.HomeLiveFull,
                CloudLiveProblem.Gone => AppResources.HomeLiveGone,
                _ => AppResources.HomeLiveFailed,
            };
            return;
        }

        LiveStatus = string.Empty;
        _liveSelection.Current = joined;
        await OpenWodAsync(wod);
    }

    /// <summary>The first live session open in the box whose WOD is among today's, as a card above the WODs.</summary>
    private async Task LoadLiveAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<CloudLiveSession> sessions = Wods.Count == 0 ? [] : await _live.OpenAsync(cancellationToken);
        _liveSession = sessions.FirstOrDefault(live => Wods.Any(card => card.Wod.Id == live.WodId));
        HasLive = _liveSession is not null;
        LiveStatus = string.Empty;
        if (_liveSession is not CloudLiveSession shown)
        {
            return;
        }

        string mode = shown.Mode switch
        {
            CloudLiveMode.Together => AppResources.LiveModeTogether,
            CloudLiveMode.Heats => AppResources.LiveModeHeats,
            _ => AppResources.LiveModeFree,
        };
        LiveText = Localized.Format(AppResources.HomeLiveText, shown.WodTitle, mode, shown.Participants);
        LiveButtonText = shown.Joined ? AppResources.HomeLiveEnter : AppResources.HomeLiveJoin;
    }

    /// <summary>The box's WODs open now: the daily one first, then the extras.</summary>
    public ObservableCollection<WodCardViewModel> Wods { get; } = [];

    [ObservableProperty]
    public partial string WodsTitle { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWodsStatus))]
    public partial string WodsStatus { get; private set; }

    public bool HasWodsStatus => WodsStatus.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedIn))]
    public partial bool IsSignedOut { get; private set; }

    /// <summary>Competing with friends needs an account: without one, that part of the screen is not shown.</summary>
    public bool IsSignedIn => !IsSignedOut;

    /// <summary>The box's challenges that are on or coming, with the athlete's progress.</summary>
    public ObservableCollection<ChallengeCardViewModel> Challenges { get; } = [];

    /// <summary>Contests between friends the athlete is in: open or coming first, then those closed lately.</summary>
    public ObservableCollection<ContestCardViewModel> Contests { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContestsStatus))]
    public partial string ContestsStatus { get; private set; }

    public bool HasContestsStatus => ContestsStatus.Length > 0;

    [ObservableProperty]
    public partial bool HasChallenges { get; private set; }

    /// <summary>The coaches' announcements still up in the box, newest first.</summary>
    public ObservableCollection<AnnouncementCardViewModel> Announcements { get; } = [];

    [ObservableProperty]
    public partial bool HasAnnouncements { get; private set; }

    /// <summary>The training plans the athlete follows in the box, with today's sessions.</summary>
    public ObservableCollection<PlanTodayCardViewModel> PlansToday { get; } = [];

    [ObservableProperty]
    public partial bool HasPlansToday { get; private set; }

    /// <summary>In a box: its training plans can be looked at and joined.</summary>
    [ObservableProperty]
    public partial bool IsInBox { get; private set; }

    [RelayCommand]
    private Task OpenPlansAsync() => _navigator.GoToAsync(Routes.TrainingPlans);

    [ObservableProperty]
    public partial string Greeting { get; private set; }

    [ObservableProperty]
    public partial string WeekWorkouts { get; private set; }

    [ObservableProperty]
    public partial string WeekMeters { get; private set; }

    [ObservableProperty]
    public partial string WeekTime { get; private set; }

    [ObservableProperty]
    public partial bool HasWorkouts { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _timeProvider.GetLocalNow();
        Greeting = now.Hour switch
        {
            >= 6 and < 13 => AppResources.GreetingMorning,
            >= 13 and < 20 => AppResources.GreetingAfternoon,
            _ => AppResources.GreetingEvening,
        };

        IReadOnlyList<CompletedWorkout> workouts;
        try
        {
            workouts = await _repository.ListAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            workouts = [];
        }

        List<CompletedWorkout> thisWeek = [.. workouts.Where(workout => now - workout.StartedAt <= s_week)];
        WeekWorkouts = thisWeek.Count.ToString(CultureInfo.CurrentCulture);
        WeekMeters = thisWeek.Sum(workout => workout.TotalDistance.Meters).ToString("N0", CultureInfo.CurrentCulture);
        WeekTime = WorkoutFormat.Time(TimeSpan.FromTicks(thisWeek.Sum(workout => workout.TotalTime.Ticks)));
        LastWorkout.Clear();
        if (workouts.Count > 0)
        {
            LastWorkout.Add(new HistoryItemViewModel(workouts[0], _fileSystem));
        }

        HasWorkouts = workouts.Count > 0;
        await LoadAnnouncementsAsync(cancellationToken);
        await LoadPlansTodayAsync(cancellationToken);
        await LoadWodsAsync(cancellationToken);
        await LoadLiveAsync(cancellationToken);
        await LoadChallengesAsync(cancellationToken);
        await LoadContestsAsync(cancellationToken);
    }

    private async Task LoadAnnouncementsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<CloudAnnouncement> shown = [];
        if (_announcements is not null)
        {
            try
            {
                shown = await _announcements.ShownAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                shown = [];
            }
        }

        Announcements.Clear();
        foreach (CloudAnnouncement announcement in shown)
        {
            Announcements.Add(new AnnouncementCardViewModel(announcement));
        }

        HasAnnouncements = Announcements.Count > 0;
    }

    private async Task LoadPlansTodayAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<CloudPlanToday> today = [];
        if (_plans is not null)
        {
            try
            {
                today = await _plans.TodayAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                today = [];
            }
        }

        PlansToday.Clear();
        foreach (CloudPlanToday plan in today)
        {
            PlansToday.Add(new PlanTodayCardViewModel(plan, StartPlanSessionAsync, OpenPlanAsync));
        }

        HasPlansToday = PlansToday.Count > 0;
    }

    private Task StartPlanSessionAsync(WorkoutPlan plan)
    {
        _session.StartFrom(plan);
        return _navigator.GoToAsync(Routes.Train);
    }

    private Task OpenPlanAsync(CloudPlanToday plan)
    {
        if (_planSelection is not null)
        {
            _planSelection.PlanId = plan.PlanId;
            _planSelection.Name = plan.PlanName;
        }

        return _navigator.GoToAsync(Routes.TrainingPlan);
    }

    private async Task LoadContestsAsync(CancellationToken cancellationToken)
    {
        ContestsNow now;
        try
        {
            now = await _contests.LoadAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            now = ContestsNow.None with { Problem = CloudProblem.Other };
        }

        DateTimeOffset moment = _timeProvider.GetUtcNow();
        Contests.Clear();
        foreach (CloudContest contest in now.Contests)
        {
            Contests.Add(new ContestCardViewModel(contest, moment, OpenContestAsync));
        }

        ContestsStatus = now.Problem is CloudProblem.NotSignedIn or CloudProblem.SessionEnded or CloudProblem.Blocked
            ? AppResources.ContestsSignIn
            : now.FromPhone ? AppResources.ContestsOffline
            : Contests.Count == 0 ? AppResources.ContestsNone
            : string.Empty;
    }

    private Task OpenContestAsync(CloudContest contest)
    {
        _contestSelection.Current = contest;
        return _navigator.GoToAsync(Routes.Contest);
    }

    /// <summary>
    /// A competition is a shared workout now: pick one of the athlete's own workouts and send its link. A WOD's or a
    /// contest's copy is not offered.
    /// </summary>
    [RelayCommand]
    private async Task CreateContestAsync(CancellationToken cancellationToken)
    {
        List<WorkoutPlan> mine = [.. (await _library.ListAsync(cancellationToken)).Select(entry => entry.Workout.Plan).Where(plan => WorkoutSharing.CanShare(plan))];
        if (mine.Count == 0)
        {
            await _dialogs.AlertAsync(AppResources.ShareWorkout, AppResources.ShareWorkoutNoneOfYours, AppResources.Close);
            return;
        }

        List<string> names = [.. mine.Select((plan, index) => $"{index + 1}. {plan.Name}")];
        string? chosen = await _dialogs.ChooseAsync(AppResources.ShareWorkoutPick, AppResources.Cancel, names);
        int picked = chosen is null ? -1 : names.IndexOf(chosen);
        if (picked >= 0)
        {
            await _workoutShare.ShareAsync(mine[picked], null, cancellationToken);
        }
    }

    /// <summary>The platform's WODs and challenges for every box, to sign up for.</summary>
    [RelayCommand]
    private Task GlobalEventsAsync() => _navigator.GoToAsync(Routes.GlobalEvents);

    [RelayCommand]
    private async Task JoinContestAsync(CancellationToken cancellationToken)
    {
        string? code = await _dialogs.PromptAsync(AppResources.ContestJoinTitle, AppResources.ContestJoinMessage, AppResources.ContestJoin, AppResources.Cancel, 12);
        if (string.IsNullOrWhiteSpace(code))
        {
            return;
        }

        CloudReply<CloudContest> joined = await _contests.RunAsync((api, server, token, call) => api.JoinContestAsync(server, token, code, call), cancellationToken);
        if (joined.Value is { } contest)
        {
            await OpenContestAsync(contest);
            return;
        }

        await _dialogs.AlertAsync(AppResources.ContestJoinTitle, ContestText.Of(joined), AppResources.Close);
    }

    private async Task LoadChallengesAsync(CancellationToken cancellationToken)
    {
        ChallengesToday today;
        try
        {
            today = await _challenges.LoadAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            today = ChallengesToday.None;
        }

        DateOnly day = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        Challenges.Clear();
        foreach ((CloudChallenge challenge, CloudChallengeStanding? standing) in today.Challenges)
        {
            Challenges.Add(new ChallengeCardViewModel(challenge, standing, day, OpenChallengeAsync));
        }

        HasChallenges = Challenges.Count > 0;
    }

    private Task OpenChallengeAsync(CloudChallenge challenge)
    {
        _challengeSelection.Current = challenge;
        return _navigator.GoToAsync(Routes.Challenge);
    }

    /// <summary>In more than one box: the title of today's WODs opens the list to change the box seen and shared with.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SwitchBoxCommand))]
    public partial bool CanSwitchBox { get; private set; }

    [RelayCommand(CanExecute = nameof(CanSwitchBox))]
    private async Task SwitchBoxAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await _cloud.CurrentAsync(cancellationToken);
        List<CloudBox> boxes = [.. session?.Account?.Boxes.Where(box => box.IsActive) ?? []];
        string? chosen = await _dialogs.ChooseAsync(AppResources.HomeSwitchBox, AppResources.Cancel, [.. boxes.Select(box => box.Name)]);
        if (boxes.FirstOrDefault(box => box.Name == chosen) is not CloudBox box || box.BoxId == session?.ActiveBox?.BoxId)
        {
            return;
        }

        await _cloud.ChooseBoxAsync(box.BoxId, cancellationToken);
        _uploads.Kick();
        await LoadWodsAsync(cancellationToken);
        await LoadChallengesAsync(cancellationToken);
    }

    private async Task LoadWodsAsync(CancellationToken cancellationToken)
    {
        WodsToday today;
        try
        {
            today = await _box.LoadAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            today = WodsToday.None with { Problem = CloudProblem.Other };
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        Wods.Clear();
        foreach (CloudWod wod in today.Wods)
        {
            Wods.Add(new WodCardViewModel(wod, now, OpenWodAsync));
        }

        IsInBox = today.BoxId is not null;
        IsSignedOut = today.BoxId is null && today.Problem is CloudProblem.NotSignedIn or CloudProblem.SessionEnded or CloudProblem.Blocked;
        CloudSession? session = await _cloud.CurrentAsync(cancellationToken);
        CanSwitchBox = session?.Account?.Boxes.Count(box => box.IsActive) > 1;
        string? waitingFor = session?.Account?.Boxes.FirstOrDefault(box => box.IsPending)?.Name;
        WodsTitle = today.BoxName is not string box ? AppResources.HomeWodTitle
            : CanSwitchBox ? $"{Localized.Format(AppResources.HomeWodsOfBox, box)} ▾"
            : Localized.Format(AppResources.HomeWodsOfBox, box);
        WodsStatus = IsSignedOut
            ? AppResources.HomeWodsSignIn
            : today.BoxId is null ? (waitingFor is string pending ? Localized.Format(AppResources.HomeWodsPending, pending) : AppResources.HomeWodsNoBox)
            : today.FromPhone ? (Wods.Count == 0 ? AppResources.HomeWodsOfflineNone : AppResources.HomeWodsOffline)
            : Wods.Count == 0 ? AppResources.HomeWodsNone
            : string.Empty;
    }

    private Task OpenWodAsync(CloudWod wod)
    {
        _selection.Current = wod;
        return _navigator.GoToAsync(Routes.Wod);
    }

    [RelayCommand]
    private Task OpenAccountAsync() => _navigator.GoToAsync(Routes.Account);

    [RelayCommand]
    private Task FreeWorkoutAsync() => _navigator.GoToAsync(Routes.Free);

    [RelayCommand]
    private Task MyWorkoutsAsync() => _navigator.GoToAsync(Routes.Workouts);

    [RelayCommand]
    private Task ManualResultAsync() => _navigator.GoToAsync(Routes.ManualResult);

    [RelayCommand]
    private Task CreateWorkoutAsync()
    {
        _session.NewWorkout();
        return _navigator.GoToAsync(Routes.Train);
    }
}
