using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Challenges;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;
using ErgApp.Domain.Machines;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>The box's challenges for its coaches: every one, past included, to set up new ones or change them.</summary>
public sealed partial class ChallengesAdminViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private readonly INavigator _navigator;
    private readonly TimeProvider _timeProvider;

    public ChallengesAdminViewModel(BoxAdminService admin, AdminSelection selection, INavigator navigator, TimeProvider timeProvider)
    {
        _admin = admin;
        _selection = selection;
        _navigator = navigator;
        _timeProvider = timeProvider;
        Status = string.Empty;
    }

    public ObservableCollection<AdminChallengeViewModel> Challenges { get; } = [];

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        CloudBox? box = await _admin.MyBoxAsync(cancellationToken);
        if (box is null)
        {
            Status = AppResources.AdminNoRole;
            return;
        }

        _selection.BoxId = box.BoxId;
        CloudReply<IReadOnlyList<CloudChallenge>> all = await _admin.RunAsync((api, server, token, call) => api.AllChallengesAsync(server, token, box.BoxId, call), cancellationToken);
        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        Challenges.Clear();
        foreach (CloudChallenge challenge in (all.Value ?? []).OrderByDescending(challenge => challenge.FirstDay))
        {
            Challenges.Add(new AdminChallengeViewModel(challenge, today, EditAsync));
        }

        Status = all.Succeeded ? (Challenges.Count == 0 ? AppResources.AdminNoChallenges : string.Empty) : AdminText.Of(all);
    }

    [RelayCommand]
    private Task NewAsync()
    {
        _selection.Challenge = null;
        _selection.EditsGlobalChallenge = false;
        return _navigator.GoToAsync(Routes.ChallengeEdit);
    }

    private Task EditAsync(CloudChallenge challenge)
    {
        _selection.Challenge = challenge;
        _selection.EditsGlobalChallenge = false;
        return _navigator.GoToAsync(Routes.ChallengeEdit);
    }
}

public sealed partial class AdminChallengeViewModel(CloudChallenge challenge, DateOnly today, Func<CloudChallenge, Task> edit)
{
    public string Name { get; } = challenge.Name;

    public string PeriodText { get; } = challenge.LastDay < today ? AppResources.AdminChallengeOver : ChallengeFormat.Period(challenge, today);

    public string Detail { get; } = $"{ChallengeFormat.Machines(challenge)} · {(challenge.Goal is long goal ? ChallengeFormat.Total(goal, challenge.Metric) : AppResources.AdminNoGoal)}";

    [RelayCommand]
    private Task EditAsync() => edit(challenge);
}

/// <summary>
/// Setting up or changing a challenge: a period (with quick ones: this week, this month, this year…), what counts,
/// on which machines, and an optional goal per athlete. Once it has started, only its text and a later end change.
/// </summary>
public sealed partial class ChallengeEditViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private readonly INavigator _navigator;
    private readonly IDialogs _dialogs;
    private readonly TimeProvider _timeProvider;
    private readonly GlobalEvents _global;
    private CloudChallenge? _challenge;

    public ChallengeEditViewModel(BoxAdminService admin, AdminSelection selection, INavigator navigator, IDialogs dialogs, TimeProvider timeProvider, GlobalEvents global)
    {
        _global = global;
        _admin = admin;
        _selection = selection;
        _navigator = navigator;
        _dialogs = dialogs;
        _timeProvider = timeProvider;
        NameText = DescriptionText = GoalText = Status = string.Empty;
        Metrics =
        [
            new(() => AppResources.AdminMetricMeters, (int)CloudChallengeMetric.Meters, option => Pick(Metrics!, option)),
            new(() => AppResources.AdminMetricCalories, (int)CloudChallengeMetric.Calories, option => Pick(Metrics!, option)),
            new(() => AppResources.AdminMetricTime, (int)CloudChallengeMetric.Time, option => Pick(Metrics!, option)),
        ];
        Machines =
        [
            new(() => AppResources.ActivityRow, (int)MachineType.RowErg, Toggle),
            new(() => AppResources.ActivitySki, (int)MachineType.SkiErg, Toggle),
            new(() => AppResources.ActivityBike, (int)MachineType.BikeErg, Toggle),
        ];
        FirstDay = LastDay = DateTime.Today;
    }

    [ObservableProperty]
    public partial string NameText { get; set; }

    [ObservableProperty]
    public partial string DescriptionText { get; set; }

    [ObservableProperty]
    public partial DateTime? FirstDay { get; set; }

    [ObservableProperty]
    public partial DateTime? LastDay { get; set; }

    public IReadOnlyList<OptionViewModel> Metrics { get; }

    public IReadOnlyList<OptionViewModel> Machines { get; }

    /// <summary>Meters, calories, or hours for a time challenge; empty for no goal.</summary>
    [ObservableProperty]
    public partial string GoalText { get; set; }

    /// <summary>Athletes see only their own progress until it ends; coaches see everything.</summary>
    [ObservableProperty]
    public partial bool HideRanking { get; set; }

    [ObservableProperty]
    public partial bool CanDelete { get; private set; }

    /// <summary>A challenge of the platform for every box, or one of the box.</summary>
    [ObservableProperty]
    public partial string Kicker { get; private set; } = AppResources.AdminCoachKicker;

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private void Load()
    {
        _challenge = _selection.Challenge;
        CanDelete = _challenge is not null;
        Kicker = _selection.EditsGlobalChallenge ? AppResources.GlobalEventsKicker : AppResources.AdminCoachKicker;
        if (_challenge is null)
        {
            Pick(Metrics, Metrics[0]);
            foreach (OptionViewModel machine in Machines)
            {
                machine.IsSelected = true;
            }

            HideRanking = !_selection.EditsGlobalChallenge && _selection.HidesRankingsByDefault;
            ThisMonth();
            return;
        }

        NameText = _challenge.Name;
        DescriptionText = _challenge.Description ?? string.Empty;
        FirstDay = _challenge.FirstDay.ToDateTime(TimeOnly.MinValue);
        LastDay = _challenge.LastDay.ToDateTime(TimeOnly.MinValue);
        Pick(Metrics, Metrics[(int)_challenge.Metric]);
        foreach (OptionViewModel machine in Machines)
        {
            machine.IsSelected = _challenge.Machines.Contains((MachineType)machine.Value);
        }

        HideRanking = _challenge.HidesRanking;
        GoalText = _challenge.Goal is long goal
            ? (_challenge.Metric == CloudChallengeMetric.Time ? (goal / 3_600_000d).ToString("0.#", CultureInfo.CurrentCulture) : goal.ToString(CultureInfo.CurrentCulture))
            : string.Empty;
    }

    [RelayCommand]
    private void ThisWeek()
    {
        DateOnly today = Today();
        DateOnly monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        SetPeriod(monday, monday.AddDays(6));
    }

    [RelayCommand]
    private void ThisMonth()
    {
        DateOnly today = Today();
        DateOnly first = new(today.Year, today.Month, 1);
        SetPeriod(first, first.AddMonths(1).AddDays(-1));
    }

    [RelayCommand]
    private void NextSevenDays() => SetPeriod(Today(), Today().AddDays(6));

    [RelayCommand]
    private void NextThirtyDays() => SetPeriod(Today(), Today().AddDays(29));

    [RelayCommand]
    private void ThisYear() => SetPeriod(new DateOnly(Today().Year, 1, 1), new DateOnly(Today().Year, 12, 31));

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        CloudChallengeMetric metric = (CloudChallengeMetric)Metrics.First(option => option.IsSelected).Value;
        long? goal = null;
        if (GoalText.Trim().Length > 0)
        {
            if (!double.TryParse(GoalText.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || value <= 0)
            {
                Status = AppResources.AdminBadGoal;
                return;
            }

            goal = metric == CloudChallengeMetric.Time ? (long)Math.Round(value * 3_600_000) : (long)Math.Round(value);
        }

        ChallengeDraft draft = new(
            NameText.Trim(),
            string.IsNullOrWhiteSpace(DescriptionText) ? null : DescriptionText.Trim(),
            DateOnly.FromDateTime(FirstDay ?? DateTime.Today),
            DateOnly.FromDateTime(LastDay ?? FirstDay ?? DateTime.Today),
            metric,
            [.. Machines.Where(option => option.IsSelected).Select(option => (MachineType)option.Value)],
            goal,
            HideRanking);
        Guid boxId = _selection.BoxId;
        Guid? challengeId = _challenge?.Id;
        CloudReply<CloudChallenge> saved;
        if (_selection.EditsGlobalChallenge)
        {
            if (await ReasonAsync() is not string reason)
            {
                return;
            }

            saved = await _global.RunAsync((api, server, token, call) => api.SaveGlobalChallengeAsync(server, token, challengeId, draft, reason, call), cancellationToken);
        }
        else
        {
            saved = await _admin.RunAsync((api, server, token, call) => api.SaveChallengeAsync(server, token, boxId, challengeId, draft, call), cancellationToken);
        }

        if (saved.Succeeded)
        {
            _selection.EditsGlobalChallenge = false;
            await _navigator.GoToAsync("..");
            return;
        }

        Status = AdminText.Of(saved);
    }

    [RelayCommand]
    private async Task DeleteAsync(CancellationToken cancellationToken)
    {
        if (_challenge is null || !await _dialogs.ConfirmAsync(_challenge.Name, AppResources.AdminDeleteChallengeQuestion, AppResources.Delete, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        Guid challengeId = _challenge.Id;
        CloudReply<bool> deleted;
        if (_selection.EditsGlobalChallenge)
        {
            if (await ReasonAsync() is not string reason)
            {
                return;
            }

            deleted = await _global.RunAsync((api, server, token, call) => api.DeleteGlobalChallengeAsync(server, token, challengeId, reason, call), cancellationToken);
        }
        else
        {
            deleted = await _admin.RunAsync((api, server, token, call) => api.DeleteChallengeAsync(server, token, boxId, challengeId, call), cancellationToken);
        }

        if (deleted.Succeeded)
        {
            _selection.EditsGlobalChallenge = false;
            await _navigator.GoToAsync("..");
            return;
        }

        Status = AdminText.Of(deleted);
    }

    /// <summary>A platform action needs its reason for the audit; null when the admin gives none.</summary>
    private async Task<string?> ReasonAsync()
    {
        string? reason = await _dialogs.PromptAsync(AppResources.PlatformReasonTitle, AppResources.PlatformReasonMessage, AppResources.PlatformReasonGo, AppResources.Cancel, 200);
        if (string.IsNullOrWhiteSpace(reason))
        {
            Status = AppResources.PlatformReasonRequired;
            return null;
        }

        return reason.Trim();
    }

    private DateOnly Today() => DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);

    private void SetPeriod(DateOnly first, DateOnly last)
    {
        FirstDay = first.ToDateTime(TimeOnly.MinValue);
        LastDay = last.ToDateTime(TimeOnly.MinValue);
    }

    private static void Toggle(OptionViewModel option) => option.IsSelected = !option.IsSelected;

    private static void Pick(IReadOnlyList<OptionViewModel> options, OptionViewModel chosen)
    {
        foreach (OptionViewModel option in options)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }
    }
}
