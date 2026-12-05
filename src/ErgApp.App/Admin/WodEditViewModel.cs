using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;
using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Workouts;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>How long a WOD stays open.</summary>
public enum WodWindowChoice
{
    WholeDay = 0,
    Hours = 1,
    DayAndHalf = 2,
    TwoDays = 3,
}

/// <summary>
/// Planning or changing one WOD. The workout is one the coach made in the editor and saved in My workouts. Once
/// somebody has done the WOD the server only takes a new title, notes or a later close, and says so.
/// </summary>
public sealed partial class WodEditViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private readonly WorkoutLibrary _library;
    private readonly INavigator _navigator;
    private readonly IDialogs _dialogs;
    private CloudWod? _wod;
    private WorkoutPlan? _copiedPlan;
    private List<WorkoutPlan> _plans = [];

    public WodEditViewModel(BoxAdminService admin, AdminSelection selection, WorkoutLibrary library, INavigator navigator, IDialogs dialogs)
    {
        _admin = admin;
        _selection = selection;
        _library = library;
        _navigator = navigator;
        _dialogs = dialogs;
        TitleText = DescriptionText = Status = CurrentPlanText = string.Empty;
        Kinds =
        [
            new(() => AppResources.WodDaily, 0, option => Pick(Kinds!, option)),
            new(() => AppResources.WodExtra, 1, option => Pick(Kinds!, option)),
        ];
        AttemptRules =
        [
            new(() => AppResources.WodAttemptsBest, 0, option => Pick(AttemptRules!, option)),
            new(() => AppResources.WodAttemptsFirst, 1, option => Pick(AttemptRules!, option)),
        ];
        Windows =
        [
            new(() => AppResources.AdminWindowDay, (int)WodWindowChoice.WholeDay, ChooseWindow),
            new(() => AppResources.AdminWindowHours, (int)WodWindowChoice.Hours, ChooseWindow),
            new(() => AppResources.AdminWindowDayAndHalf, (int)WodWindowChoice.DayAndHalf, ChooseWindow),
            new(() => AppResources.AdminWindowTwoDays, (int)WodWindowChoice.TwoDays, ChooseWindow),
        ];
        OpensTime = new TimeSpan(18, 0, 0);
        ClosesTime = new TimeSpan(21, 0, 0);
        Day = DateTime.Today;
    }

    public bool IsNew => _wod is null;

    [ObservableProperty]
    public partial string TitleText { get; set; }

    [ObservableProperty]
    public partial string DescriptionText { get; set; }

    [ObservableProperty]
    public partial DateTime? Day { get; set; }

    public IReadOnlyList<OptionViewModel> Kinds { get; }

    public IReadOnlyList<OptionViewModel> AttemptRules { get; }

    public IReadOnlyList<OptionViewModel> Windows { get; }

    [ObservableProperty]
    public partial bool UsesHours { get; private set; }

    [ObservableProperty]
    public partial TimeSpan? OpensTime { get; set; }

    [ObservableProperty]
    public partial TimeSpan? ClosesTime { get; set; }

    /// <summary>The coach's saved workouts the WOD can be.</summary>
    public ObservableCollection<string> PlanNames { get; } = [];

    [ObservableProperty]
    public partial int PlanIndex { get; set; } = -1;

    [ObservableProperty]
    public partial string CurrentPlanText { get; private set; }

    /// <summary>Athletes see only their own result until it closes; coaches see everything.</summary>
    [ObservableProperty]
    public partial bool HideRanking { get; set; }

    [ObservableProperty]
    public partial bool CanDelete { get; private set; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        _wod = _selection.Wod;
        _copiedPlan = null;
        OnPropertyChanged(nameof(IsNew));
        CanDelete = _wod is not null;
        IReadOnlyList<SavedWorkoutEntry> saved = await _library.ListAsync(cancellationToken);
        _plans = [.. saved.Select(entry => entry.Workout.Plan)];
        PlanNames.Clear();
        foreach (WorkoutPlan plan in _plans)
        {
            PlanNames.Add(plan.Name);
        }

        Day = _selection.Day.ToDateTime(TimeOnly.MinValue);
        if (_wod is null)
        {
            Pick(Kinds, Kinds[0]);
            Pick(AttemptRules, AttemptRules[0]);
            HideRanking = _selection.HidesRankingsByDefault;
            ChooseWindow(Windows[0]);
            CurrentPlanText = AppResources.AdminPickPlan;
            return;
        }

        TitleText = _wod.Title;
        DescriptionText = _wod.Description ?? string.Empty;
        Pick(Kinds, Kinds[_wod.Kind == CloudWodKind.Extra ? 1 : 0]);
        Pick(AttemptRules, AttemptRules[_wod.Attempts == CloudWodAttempts.First ? 1 : 0]);
        HideRanking = _wod.HidesRanking;
        TimeSpan length = _wod.ClosesAt - _wod.OpensAt;
        WodWindowChoice window = _wod.OpensAt.ToLocalTime().TimeOfDay == TimeSpan.Zero
            ? length == TimeSpan.FromDays(1) ? WodWindowChoice.WholeDay : length == TimeSpan.FromHours(36) ? WodWindowChoice.DayAndHalf : length == TimeSpan.FromDays(2) ? WodWindowChoice.TwoDays : WodWindowChoice.Hours
            : WodWindowChoice.Hours;
        ChooseWindow(Windows[(int)window]);
        OpensTime = _wod.OpensAt.ToLocalTime().TimeOfDay;
        ClosesTime = _wod.ClosesAt.ToLocalTime().TimeOfDay;
        CurrentPlanText = Localized.Format(AppResources.AdminCurrentPlan, _wod.Plan?.Name ?? _wod.Title);
    }

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        WorkoutPlan? plan = PlanIndex >= 0 && PlanIndex < _plans.Count ? _plans[PlanIndex] : _wod?.Plan ?? _copiedPlan;
        if (plan is null)
        {
            Status = AppResources.AdminPickPlan;
            return;
        }

        if (TitleText.Trim().Length == 0)
        {
            Status = AppResources.AdminNeedTitle;
            return;
        }

        DateOnly day = DateOnly.FromDateTime(Day ?? DateTime.Today);
        (DateTimeOffset? opens, DateTimeOffset? closes) = WindowOf(day);
        WodDraft draft = new(
            day,
            TitleText.Trim(),
            string.IsNullOrWhiteSpace(DescriptionText) ? null : DescriptionText.Trim(),
            Kinds[1].IsSelected ? CloudWodKind.Extra : CloudWodKind.Daily,
            AttemptRules[1].IsSelected ? CloudWodAttempts.First : CloudWodAttempts.Best,
            opens,
            closes,
            plan,
            HideRanking);
        Status = AppResources.AccountBusy;
        Guid boxId = _selection.BoxId;
        Guid? wodId = _wod?.Id;
        CloudReply<CloudWod> saved = await _admin.RunAsync((api, server, token, call) => api.SaveWodAsync(server, token, boxId, wodId, draft, call), cancellationToken);
        if (saved.Succeeded)
        {
            await _navigator.GoToAsync("..");
            return;
        }

        Status = AdminText.Of(saved);
    }

    /// <summary>
    /// The WOD being looked at becomes a new one with the same plan, a week later: the coach changes the day if they
    /// like and saves it; the original stays as it was.
    /// </summary>
    [RelayCommand]
    private void Duplicate()
    {
        if (_wod is null)
        {
            return;
        }

        UseAsCopy(_wod, DateOnly.FromDateTime(Day ?? DateTime.Today).AddDays(7));
        Status = AppResources.WodCopyHint;
    }

    /// <summary>A WOD the box did before, chosen by its title, becomes this new one (on the day already chosen).</summary>
    [RelayCommand]
    private async Task FromLibraryAsync(CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        CloudReply<IReadOnlyList<CloudWod>> found = await _admin.RunAsync((api, server, token, call) => api.WodLibraryAsync(server, token, boxId, null, call), cancellationToken);
        if (!found.Succeeded)
        {
            Status = AdminText.Of(found);
            return;
        }

        IReadOnlyList<CloudWod> library = found.Value ?? [];
        if (library.Count == 0)
        {
            Status = AppResources.WodLibraryEmpty;
            return;
        }

        List<string> titles = [.. library.Take(30).Select(wod => $"{wod.Title} · {wod.Day.ToString("d MMM", CultureInfo.CurrentCulture)}")];
        string? chosen = await _dialogs.ChooseAsync(AppResources.WodFromLibrary, AppResources.Cancel, titles);
        int index = chosen is null ? -1 : titles.IndexOf(chosen);
        if (index >= 0)
        {
            UseAsCopy(library[index], DateOnly.FromDateTime(Day ?? DateTime.Today));
            Status = string.Empty;
        }
    }

    private void UseAsCopy(CloudWod source, DateOnly day)
    {
        _copiedPlan = source.Plan;
        _wod = null;
        OnPropertyChanged(nameof(IsNew));
        CanDelete = false;
        PlanIndex = -1;
        TitleText = source.Title;
        DescriptionText = source.Description ?? string.Empty;
        Day = day.ToDateTime(TimeOnly.MinValue);
        Pick(Kinds, Kinds[source.Kind == CloudWodKind.Extra ? 1 : 0]);
        Pick(AttemptRules, AttemptRules[source.Attempts == CloudWodAttempts.First ? 1 : 0]);
        HideRanking = source.HidesRanking;
        CurrentPlanText = Localized.Format(AppResources.AdminCurrentPlan, source.Plan?.Name ?? source.Title);
    }

    [RelayCommand]
    private async Task DeleteAsync(CancellationToken cancellationToken)
    {
        if (_wod is null || !await _dialogs.ConfirmAsync(_wod.Title, AppResources.AdminDeleteWodQuestion, AppResources.Delete, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        Guid wodId = _wod.Id;
        CloudReply<bool> deleted = await _admin.RunAsync((api, server, token, call) => api.DeleteWodAsync(server, token, boxId, wodId, call), cancellationToken);
        if (deleted.Succeeded)
        {
            await _navigator.GoToAsync("..");
            return;
        }

        Status = AdminText.Of(deleted);
    }

    private (DateTimeOffset? Opens, DateTimeOffset? Closes) WindowOf(DateOnly day)
    {
        WodWindowChoice choice = (WodWindowChoice)Windows.First(option => option.IsSelected).Value;
        static DateTimeOffset Local(DateOnly date, TimeSpan time)
        {
            DateTime local = date.ToDateTime(TimeOnly.FromTimeSpan(time));
            return new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
        }

        TimeSpan opens = OpensTime ?? TimeSpan.Zero;
        TimeSpan closes = ClosesTime ?? opens;
        return choice switch
        {
            WodWindowChoice.Hours => (Local(day, opens), closes > opens ? Local(day, closes) : Local(day.AddDays(1), closes)),
            WodWindowChoice.DayAndHalf => (Local(day, TimeSpan.Zero), Local(day.AddDays(1), TimeSpan.FromHours(12))),
            WodWindowChoice.TwoDays => (Local(day, TimeSpan.Zero), Local(day.AddDays(2), TimeSpan.Zero)),
            _ => (null, null),
        };
    }

    private void ChooseWindow(OptionViewModel option)
    {
        Pick(Windows, option);
        UsesHours = option.Value == (int)WodWindowChoice.Hours;
    }

    private static void Pick(IReadOnlyList<OptionViewModel> options, OptionViewModel chosen)
    {
        foreach (OptionViewModel option in options)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }
    }
}
