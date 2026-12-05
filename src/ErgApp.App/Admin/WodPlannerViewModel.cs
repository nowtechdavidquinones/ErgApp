using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Wods;
using ErgApp.Application.Cloud;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>The coach's week: each day with its daily WOD and extras, to plan the week at once.</summary>
public sealed partial class WodPlannerViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private readonly INavigator _navigator;
    private readonly TimeProvider _timeProvider;
    private readonly IDialogs _dialogs;
    private DateOnly _monday;

    public WodPlannerViewModel(BoxAdminService admin, AdminSelection selection, INavigator navigator, TimeProvider timeProvider, IDialogs dialogs)
    {
        _dialogs = dialogs;
        _admin = admin;
        _selection = selection;
        _navigator = navigator;
        _timeProvider = timeProvider;
        WeekText = Status = string.Empty;
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        _monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
    }

    public ObservableCollection<PlannerDayViewModel> Days { get; } = [];

    [ObservableProperty]
    public partial string WeekText { get; private set; }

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
        DateOnly sunday = _monday.AddDays(6);
        WeekText = $"{_monday.ToString("d MMM", CultureInfo.CurrentCulture)} – {sunday.ToString("d MMM", CultureInfo.CurrentCulture)}";
        Status = AppResources.RankingLoading;
        CloudReply<IReadOnlyList<CloudWod>> week = await _admin.RunAsync((api, server, token, call) => api.WodsAsync(server, token, box.BoxId, _monday, sunday, call), cancellationToken);
        Days.Clear();
        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        DateTimeOffset now = _timeProvider.GetUtcNow();
        for (int offset = 0; offset < 7; offset++)
        {
            DateOnly day = _monday.AddDays(offset);
            List<CloudWod> wods = [.. (week.Value ?? []).Where(wod => wod.Day == day).OrderBy(wod => wod.Kind).ThenBy(wod => wod.OpensAt)];
            Days.Add(new PlannerDayViewModel(day, day == today, day >= today && day <= today.AddDays(1), [.. wods.Select(wod => new PlannedWodViewModel(wod, now, EditAsync))], NewAsync));
        }

        Status = AdminText.Of(week);
    }

    /// <summary>Copies the week shown to the next one (asked first) and shows it, saying what was copied.</summary>
    [RelayCommand]
    private async Task CopyWeekAsync(CancellationToken cancellationToken)
    {
        DateOnly next = _monday.AddDays(7);
        if (!await _dialogs.ConfirmAsync(AppResources.WodCopyWeek, Localized.Format(AppResources.WodCopyWeekQuestion, next.ToString("d MMM", CultureInfo.CurrentCulture)), AppResources.WodCopyWeekYes, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        DateOnly from = _monday;
        CloudReply<CloudWeekCopy> copy = await _admin.RunAsync((api, server, token, call) => api.CopyWeekAsync(server, token, boxId, from, next, call), cancellationToken);
        if (!copy.Succeeded)
        {
            Status = AdminText.Of(copy);
            return;
        }

        _monday = next;
        await LoadAsync(cancellationToken);
        Status = copy.Value!.Skipped == 0
            ? Localized.Format(AppResources.WodCopied, copy.Value.Copied)
            : Localized.Format(AppResources.WodCopiedSkipped, copy.Value.Copied, copy.Value.Skipped);
    }

    [RelayCommand]
    private Task PreviousWeekAsync()
    {
        _monday = _monday.AddDays(-7);
        return LoadAsync(CancellationToken.None);
    }

    [RelayCommand]
    private Task NextWeekAsync()
    {
        _monday = _monday.AddDays(7);
        return LoadAsync(CancellationToken.None);
    }

    private Task NewAsync(DateOnly day)
    {
        _selection.Wod = null;
        _selection.Day = day;
        return _navigator.GoToAsync(Routes.WodEdit);
    }

    private Task EditAsync(CloudWod wod)
    {
        _selection.Wod = wod;
        _selection.Day = wod.Day;
        return _navigator.GoToAsync(Routes.WodEdit);
    }
}

/// <summary>A day of the week being planned: its WODs, and a warning only when a day close at hand still lacks the daily one.</summary>
public sealed partial class PlannerDayViewModel(DateOnly day, bool isToday, bool isSoon, IReadOnlyList<PlannedWodViewModel> wods, Func<DateOnly, Task> add)
{
    public string DayText { get; } = day.ToString("ddd d", CultureInfo.CurrentCulture).ToUpper(CultureInfo.CurrentCulture);

    public bool IsToday { get; } = isToday;

    public IReadOnlyList<PlannedWodViewModel> Wods { get; } = wods;

    public bool HasNoDaily { get; } = !wods.Any(wod => wod.IsDaily);

    /// <summary>Today or tomorrow with no daily WOD: the one case worth the amber.</summary>
    public bool NeedsDaily { get; } = isSoon && !wods.Any(wod => wod.IsDaily);

    public bool IsEmpty { get; } = wods.Count == 0;

    [RelayCommand]
    private Task AddAsync() => add(day);
}

public sealed partial class PlannedWodViewModel(CloudWod wod, DateTimeOffset now, Func<CloudWod, Task> edit)
{
    public string Title { get; } = wod.Title;

    public bool IsDaily { get; } = wod.Kind == CloudWodKind.Daily;

    public string KindText { get; } = wod.Kind == CloudWodKind.Daily ? AppResources.WodDaily : AppResources.WodExtra;

    public string WindowText { get; } = wod.ClosesAt <= now ? AppResources.WodClosed : WodFormat.Closes(wod.ClosesAt, now);

    [RelayCommand]
    private Task EditAsync() => edit(wod);
}
