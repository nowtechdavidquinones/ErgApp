using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.MyWorkouts;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Wods;
using ErgApp.App.Workout;
using ErgApp.Application.Cloud;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Contests;

/// <summary>
/// A contest between friends: its workout (read-only unless it is yours), when it is open, the code to share, and the
/// ranking among those in it. Only its creator changes or removes it; anyone else can leave it.
/// </summary>
public sealed partial class ContestViewModel : ObservableObject
{
    private readonly ContestSelection _selection;
    private readonly FriendContests _contests;
    private readonly WorkoutViewModel _session;
    private readonly PlanCopies _copies;
    private readonly INavigator _navigator;
    private readonly IDialogs _dialogs;
    private readonly IShare _share;
    private readonly IClipboard _clipboard;
    private readonly TimeProvider _timeProvider;
    private readonly ResultLiking _liking;
    private readonly WorkoutShare _workoutShare;
    private CloudContest? _contest;

    public ContestViewModel(
        ContestSelection selection,
        FriendContests contests,
        WorkoutViewModel session,
        PlanCopies copies,
        INavigator navigator,
        IDialogs dialogs,
        IShare share,
        IClipboard clipboard,
        TimeProvider timeProvider,
        ResultLiking liking,
        WorkoutShare workoutShare)
    {
        _workoutShare = workoutShare;
        _liking = liking;
        _selection = selection;
        _contests = contests;
        _session = session;
        _copies = copies;
        _navigator = navigator;
        _dialogs = dialogs;
        _share = share;
        _clipboard = clipboard;
        _timeProvider = timeProvider;
        Title = WindowText = AttemptsText = Description = Code = Standing = Notice = RankingStatus = WaitingText = PeopleText = LinkText = string.Empty;
    }

    [ObservableProperty]
    public partial string Title { get; private set; }

    [ObservableProperty]
    public partial string WindowText { get; private set; }

    [ObservableProperty]
    public partial string AttemptsText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDescription))]
    public partial string Description { get; private set; }

    public bool HasDescription => Description.Length > 0;

    [ObservableProperty]
    public partial string Code { get; private set; }

    [ObservableProperty]
    public partial string PeopleText { get; private set; }

    public ObservableCollection<string> Segments { get; } = [];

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

    /// <summary>Its creator: changes or removes it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotMine))]
    public partial bool IsMine { get; private set; }

    public bool IsNotMine => !IsMine;

    /// <summary>A shared workout: no code, only its link, which only its creator sends.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotShared))]
    public partial bool IsShared { get; private set; }

    public bool IsNotShared => !IsShared;

    /// <summary>Until when the link sent lets people in, or that a new one will be made.</summary>
    [ObservableProperty]
    public partial string LinkText { get; private set; }

    public ObservableCollection<ContestRowViewModel> Ranking { get; } = [];

    [ObservableProperty]
    public partial string RankingStatus { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWaiting))]
    public partial string WaitingText { get; private set; }

    public bool HasWaiting => WaitingText.Length > 0;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        _contest = _selection.Current;
        if (_contest is null)
        {
            await _navigator.GoToAsync("..");
            return;
        }

        Show(_contest);
        await LoadStandingAsync(cancellationToken);
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private Task StartAsync()
    {
        _session.StartContest(_contest!);
        return _navigator.GoToAsync(Routes.Machines);
    }

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task SaveAsMineAsync(CancellationToken cancellationToken)
    {
        if (await _copies.SaveAsMineAsync(_contest!.Plan!, cancellationToken) is string name)
        {
            Notice = Localized.Format(AppResources.HistorySavedAsMine, name);
        }
    }

    [RelayCommand]
    private Task ShareCodeAsync()
        => _contest is null ? Task.CompletedTask : _share.RequestAsync(new ShareTextRequest
        {
            Title = _contest.Title,
            Text = Localized.Format(AppResources.ContestShareText, _contest.Title, ContestText.Code(_contest.Code), ContestText.Window(_contest, _timeProvider.GetUtcNow())),
        });

    /// <summary>Sends the shared workout's link: the same one while it lasts, a new one once it has run out.</summary>
    [RelayCommand]
    private async Task SendLinkAsync(CancellationToken cancellationToken)
    {
        if (_contest is not null && await _workoutShare.SendLinkAsync(_contest, cancellationToken) is CloudContest renewed)
        {
            _contest = renewed;
            _selection.Current = renewed;
            Show(renewed);
        }
    }

    [RelayCommand]
    private async Task CopyCodeAsync()
    {
        if (_contest is not null)
        {
            await _clipboard.SetTextAsync(_contest.Code);
            Notice = AppResources.ContestCodeCopied;
        }
    }

    [RelayCommand]
    private Task EditAsync()
    {
        _selection.Editing = _contest;
        _selection.EditsGlobal = false;
        return _navigator.GoToAsync(Routes.ContestEdit);
    }

    [RelayCommand]
    private async Task LeaveAsync(CancellationToken cancellationToken)
    {
        if (_contest is null || !await _dialogs.ConfirmAsync(_contest.Title, AppResources.ContestLeaveQuestion, AppResources.ContestLeave, AppResources.Cancel))
        {
            return;
        }

        Guid id = _contest.Id;
        CloudReply<bool> left = await _contests.RunAsync((api, server, token, call) => api.LeaveContestAsync(server, token, id, call), cancellationToken);
        if (left.Succeeded)
        {
            await _navigator.GoToAsync("..");
            return;
        }

        Notice = ContestText.Of(left);
    }

    [RelayCommand]
    private async Task DeleteAsync(CancellationToken cancellationToken)
    {
        if (_contest is null || !await _dialogs.ConfirmAsync(_contest.Title, AppResources.ContestDeleteQuestion, AppResources.Delete, AppResources.Cancel))
        {
            return;
        }

        Guid id = _contest.Id;
        CloudReply<bool> deleted = await _contests.RunAsync((api, server, token, call) => api.DeleteContestAsync(server, token, id, call), cancellationToken);
        if (deleted.Succeeded)
        {
            await _navigator.GoToAsync("..");
            return;
        }

        Notice = ContestText.Of(deleted);
    }

    private void Show(CloudContest contest)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        Title = contest.Title;
        WindowText = ContestText.Window(contest, now);
        AttemptsText = contest.Attempts == CloudWodAttempts.First ? AppResources.WodAttemptsFirstLong : AppResources.WodAttemptsBestLong;
        Description = contest.Description ?? string.Empty;
        Code = ContestText.Code(contest.Code);
        PeopleText = Localized.Format(AppResources.ContestPeople, contest.MemberCount);
        IsMine = contest.IsMine;
        IsShared = contest.IsShared;
        LinkText = contest.InviteExpiresAt is DateTimeOffset expires && now < expires
            ? Localized.Format(AppResources.SharedLinkUntil, expires.ToLocalTime().ToString("ddd HH:mm", CultureInfo.CurrentCulture))
            : AppResources.SharedLinkExpired;
        Segments.Clear();
        foreach (PlannedSegment planned in contest.Plan?.OneRound ?? [])
        {
            string line = $"{planned.Position}. {WorkoutFormat.Segment(planned.Segment)}";
            Segments.Add(string.IsNullOrWhiteSpace(planned.Segment.Notes) ? line : $"{line}\n    {planned.Segment.Notes}");
        }

        CanStart = contest.Plan is not null && contest.IsOpenAt(now);
        CanCopy = contest.Plan is not null;
        Notice = contest.Plan is null ? AppResources.WodCannotRun : string.Empty;
    }

    private async Task LoadStandingAsync(CancellationToken cancellationToken)
    {
        RankingStatus = AppResources.RankingLoading;
        ContestStandingNow now = await _contests.StandingAsync(_contest!, cancellationToken);
        if (now.Standing is { } standing)
        {
            // The server's copy is newer: who joined, a later close.
            _contest = standing.Contest;
            _selection.Current = standing.Contest;
            Show(standing.Contest);
        }

        Ranking.Clear();
        foreach (CloudRankingRow row in now.Standing?.Rows ?? [])
        {
            Ranking.Add(new ContestRowViewModel(row, now.Standing!.Mine?.UserId == row.UserId, _liking));
        }

        WaitingText = now.Standing is { Waiting.Count: > 0 } waiting ? Localized.Format(AppResources.ContestWaiting, string.Join(", ", waiting.Waiting)) : string.Empty;
        RankingStatus = now.Standing is null
            ? (now.Problem == CloudProblem.Unreachable ? AppResources.RankingOffline : AppResources.RankingUnavailable)
            : Ranking.Count == 0 ? AppResources.ContestNobodyYet : string.Empty;
        Standing = Describe(now);
    }

    private string Describe(ContestStandingNow now)
    {
        CloudRankingRow? mine = now.Standing?.Mine;
        if (now.DoneOnPhone == 0 && mine is null)
        {
            return AppResources.WodNotDoneYet;
        }

        string done = now.DoneOnPhone <= 1 ? AppResources.WodDoneOnce : Localized.Format(AppResources.WodDoneTimes, now.DoneOnPhone.ToString(CultureInfo.CurrentCulture));
        string place = mine is null ? string.Empty : $" · {Localized.Format(AppResources.WodYourPlace, ContestRowViewModel.ScoreOf(mine), mine.Position)}";
        string rule = _contest!.Attempts == CloudWodAttempts.First ? $" {AppResources.WodAgainDoesNotCount}" : $" {AppResources.WodAgainBestCounts}";
        return done + place + (_contest.IsOpenAt(_timeProvider.GetUtcNow()) ? rule : string.Empty);
    }
}

/// <summary>One line of a contest's ranking.</summary>
public sealed class ContestRowViewModel(CloudRankingRow row, bool isMine, ResultLiking? liking = null)
{
    public LikeViewModel Like { get; } = new(row, isMine, liking);

    public string Position { get; } = row.Position.ToString(CultureInfo.CurrentCulture);

    public string Name { get; } = row.DisplayName;

    public string Score { get; } = ScoreOf(row);

    public bool IsMine { get; } = isMine;

    public static string ScoreOf(CloudRankingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.IsFinished)
        {
            return WorkoutFormat.Time(row.TotalTime);
        }

        string segments = Localized.Format(AppResources.RankingSegments, row.CompletedSegments);
        return row.PartialWork > 0 ? $"{segments} + {row.PartialWork}" : segments;
    }
}
