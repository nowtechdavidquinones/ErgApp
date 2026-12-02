using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Admin;
using ErgApp.App.Challenges;
using ErgApp.App.Contests;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Events;

/// <summary>
/// The platform's WODs and challenges for every box. The athlete signs up when they want to (their name then reaches
/// people of other boxes) and only results read from the monitor and signed by the phone count. A platform admin also
/// sets them up, changes and removes them here, each time with a reason for the audit.
/// </summary>
public sealed partial class GlobalEventsViewModel(
    GlobalEvents events,
    ContestSelection contests,
    ChallengeSelection challenges,
    AdminSelection admin,
    INavigator navigator,
    IDialogs dialogs,
    TimeProvider timeProvider) : ObservableObject
{
    public ObservableCollection<GlobalWodCardViewModel> Wods { get; } = [];

    public ObservableCollection<GlobalChallengeCardViewModel> Challenges { get; } = [];

    [ObservableProperty]
    public partial bool IsAdmin { get; private set; }

    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsAdmin = await events.IsPlatformAdminAsync(cancellationToken);
        Status = AppResources.RankingLoading;
        CloudReply<CloudGlobalEvents> reply = await events.RunAsync((api, server, token, call) => api.GlobalEventsAsync(server, token, call), cancellationToken);
        Wods.Clear();
        Challenges.Clear();
        DateTimeOffset now = timeProvider.GetUtcNow();
        foreach (CloudContest wod in reply.Value?.Wods ?? [])
        {
            Wods.Add(new GlobalWodCardViewModel(wod, now, IsAdmin, this));
        }

        foreach (CloudChallenge challenge in reply.Value?.Challenges ?? [])
        {
            Challenges.Add(new GlobalChallengeCardViewModel(challenge, DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime), IsAdmin, this));
        }

        Status = !reply.Succeeded ? ContestText.Of(reply) : Wods.Count + Challenges.Count == 0 ? AppResources.GlobalEventsNone : string.Empty;
    }

    [RelayCommand]
    private Task NewWodAsync()
    {
        contests.Editing = null;
        contests.EditsGlobal = true;
        return navigator.GoToAsync(Routes.ContestEdit);
    }

    [RelayCommand]
    private Task NewChallengeAsync()
    {
        admin.Challenge = null;
        admin.EditsGlobalChallenge = true;
        return navigator.GoToAsync(Routes.ChallengeEdit);
    }

    internal async Task<string?> JoinWodAsync(GlobalWodCardViewModel card, CancellationToken cancellationToken)
    {
        if (!await dialogs.ConfirmAsync(card.Title, AppResources.GlobalJoinQuestion, AppResources.GlobalJoin, AppResources.Cancel))
        {
            return null;
        }

        Guid id = card.Contest.Id;
        CloudReply<CloudContest> joined = await events.RunAsync((api, server, token, call) => api.JoinGlobalWodAsync(server, token, id, call), cancellationToken);
        if (joined.Value is not { } wod)
        {
            return ContestText.Of(joined);
        }

        await OpenWodAsync(wod);
        return null;
    }

    internal Task OpenWodAsync(CloudContest wod)
    {
        contests.Current = wod;
        return navigator.GoToAsync(Routes.Contest);
    }

    internal Task EditWodAsync(CloudContest wod)
    {
        contests.Editing = wod;
        contests.EditsGlobal = true;
        return navigator.GoToAsync(Routes.ContestEdit);
    }

    internal async Task<string?> DeleteWodAsync(GlobalWodCardViewModel card, CancellationToken cancellationToken)
    {
        if (await ReasonAsync(card.Title) is not string reason)
        {
            return null;
        }

        Guid id = card.Contest.Id;
        CloudReply<bool> deleted = await events.RunAsync((api, server, token, call) => api.DeleteGlobalWodAsync(server, token, id, reason, call), cancellationToken);
        if (!deleted.Succeeded)
        {
            return ContestText.Of(deleted);
        }

        Wods.Remove(card);
        return null;
    }

    internal async Task<string?> JoinChallengeAsync(GlobalChallengeCardViewModel card, bool join, CancellationToken cancellationToken)
    {
        if (join && !await dialogs.ConfirmAsync(card.Name, AppResources.GlobalJoinQuestion, AppResources.GlobalJoin, AppResources.Cancel))
        {
            return null;
        }

        Guid id = card.Challenge.Id;
        CloudReply<bool> done = await events.RunAsync((api, server, token, call) => api.JoinGlobalChallengeAsync(server, token, id, join, call), cancellationToken);
        if (!done.Succeeded)
        {
            return done.Code == "challenge_ended" ? AppResources.GlobalChallengeEnded : ContestText.Of(done);
        }

        await LoadCommand.ExecuteAsync(null);
        return null;
    }

    internal Task OpenChallengeAsync(CloudChallenge challenge)
    {
        challenges.Current = challenge;
        return navigator.GoToAsync(Routes.Challenge);
    }

    internal Task EditChallengeAsync(CloudChallenge challenge)
    {
        admin.Challenge = challenge;
        admin.EditsGlobalChallenge = true;
        return navigator.GoToAsync(Routes.ChallengeEdit);
    }

    private async Task<string?> ReasonAsync(string what)
    {
        if (!await dialogs.ConfirmAsync(what, AppResources.GlobalDeleteQuestion, AppResources.Delete, AppResources.Cancel))
        {
            return null;
        }

        string? reason = await dialogs.PromptAsync(AppResources.PlatformReasonTitle, AppResources.PlatformReasonMessage, AppResources.PlatformReasonGo, AppResources.Cancel, 200);
        return string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }
}

/// <summary>A global WOD in the list: when it is open, how many are in, and what the athlete (or admin) can do.</summary>
public sealed partial class GlobalWodCardViewModel : ObservableObject
{
    private readonly GlobalEventsViewModel _list;

    public GlobalWodCardViewModel(CloudContest contest, DateTimeOffset now, bool isAdmin, GlobalEventsViewModel list)
    {
        ArgumentNullException.ThrowIfNull(contest);
        Contest = contest;
        _list = list;
        Title = contest.Title;
        WindowText = ContestText.Window(contest, now);
        MembersText = Localized.Format(AppResources.GlobalMembers, contest.MemberCount);
        CanJoin = !contest.IsMember && !contest.IsClosedAt(now);
        CanOpen = contest.IsMember;
        IsAdmin = isAdmin;
        Status = string.Empty;
    }

    public CloudContest Contest { get; }

    public string Title { get; }

    public string WindowText { get; }

    public string MembersText { get; }

    public bool CanJoin { get; }

    public bool CanOpen { get; }

    public bool IsAdmin { get; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private async Task JoinAsync(CancellationToken cancellationToken) => Status = await _list.JoinWodAsync(this, cancellationToken) ?? string.Empty;

    [RelayCommand]
    private Task OpenAsync() => _list.OpenWodAsync(Contest);

    [RelayCommand]
    private Task EditAsync() => _list.EditWodAsync(Contest);

    [RelayCommand]
    private async Task DeleteAsync(CancellationToken cancellationToken) => Status = await _list.DeleteWodAsync(this, cancellationToken) ?? string.Empty;
}

/// <summary>A global challenge in the list: its days, what it counts, how many are in, and signing up or leaving.</summary>
public sealed partial class GlobalChallengeCardViewModel : ObservableObject
{
    private readonly GlobalEventsViewModel _list;

    public GlobalChallengeCardViewModel(CloudChallenge challenge, DateOnly today, bool isAdmin, GlobalEventsViewModel list)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        Challenge = challenge;
        _list = list;
        Name = challenge.Name;
        PeriodText = ChallengeFormat.Period(challenge, today);
        MachinesText = ChallengeFormat.Machines(challenge);
        MembersText = Localized.Format(AppResources.GlobalMembers, challenge.MemberCount);
        bool ended = today > challenge.LastDay;
        CanJoin = !challenge.IsMember && !ended;
        IsMember = challenge.IsMember;
        IsAdmin = isAdmin;
        GoalText = challenge.Goal is long goal ? Localized.Format(AppResources.GlobalGoal, ChallengeFormat.Total(goal, challenge.Metric)) : string.Empty;
        Status = string.Empty;
    }

    public CloudChallenge Challenge { get; }

    public string Name { get; }

    public string PeriodText { get; }

    public string MachinesText { get; }

    public string MembersText { get; }

    public string GoalText { get; }

    public bool CanJoin { get; }

    public bool IsMember { get; }

    public bool IsAdmin { get; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private async Task JoinAsync(CancellationToken cancellationToken) => Status = await _list.JoinChallengeAsync(this, join: true, cancellationToken) ?? string.Empty;

    [RelayCommand]
    private async Task LeaveAsync(CancellationToken cancellationToken) => Status = await _list.JoinChallengeAsync(this, join: false, cancellationToken) ?? string.Empty;

    [RelayCommand]
    private Task OpenAsync() => _list.OpenChallengeAsync(Challenge);

    [RelayCommand]
    private Task EditAsync() => _list.EditChallengeAsync(Challenge);
}
