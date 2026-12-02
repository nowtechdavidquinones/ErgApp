using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Account;
using ErgApp.App.ManualEntry;
using ErgApp.App.Navigation;
using ErgApp.App.Sharing;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Results;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.History;

public sealed partial class HistoryViewModel(
    ICompletedWorkoutRepository repository,
    INavigator navigator,
    IFileSystem fileSystem,
    CloudConnection cloud,
    IResultUploadLog uploads,
    WorkoutViewModel session,
    WorkoutLibrary library,
    BoxToday box,
    ResultSharing sharing,
    CloudHistory cloudHistory,
    HistorySelection selection,
    IShare share) : ObservableObject, IHistoryActions
{
    private readonly List<HistoryItemViewModel> _all = [];

    public ObservableCollection<HistoryItemViewModel> Items { get; } = [];

    /// <summary>Which machine: all, row, ski or bike.</summary>
    public IReadOnlyList<OptionViewModel> Machines { get; } = BuildOptions(
        [() => AppResources.MyWorkoutsAll, () => AppResources.ActivityRow, () => AppResources.ActivitySki, () => AppResources.ActivityBike]);

    /// <summary>Which period: the last week, month, year or everything.</summary>
    public IReadOnlyList<OptionViewModel> Periods { get; } = BuildOptions(
        [() => AppResources.HistoryAllTime, () => AppResources.HistoryWeek, () => AppResources.HistoryMonth, () => AppResources.HistoryYear]);

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>This month, day by day: which days had a workout.</summary>
    public ObservableCollection<CalendarDayViewModel> Calendar { get; } = [];

    [ObservableProperty]
    public partial string MonthText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string StreakText { get; private set; } = string.Empty;

    partial void OnSearchTextChanged(string value) => Filter();

    private static List<OptionViewModel> BuildOptions(Func<string>[] labels)
    {
        List<OptionViewModel> options = [];
        foreach (Func<string> label in labels)
        {
            options.Add(new OptionViewModel(label, options.Count, chosen =>
            {
                foreach (OptionViewModel option in options)
                {
                    option.IsSelected = ReferenceEquals(option, chosen);
                }
            }));
        }

        options[0].IsSelected = true;
        return options;
    }

    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<CompletedWorkout> workouts = await repository.ListAsync(cancellationToken);
            bool signedIn = await cloud.CurrentAsync(cancellationToken) is not null;
            IsSignedIn = signedIn;
            IReadOnlyDictionary<CompletedWorkoutId, ResultUpload> sent = signedIn ? await uploads.ListAsync(cancellationToken) : new Dictionary<CompletedWorkoutId, ResultUpload>();
            _all.Clear();
            foreach (CompletedWorkout workout in workouts)
            {
                string upload = signedIn ? UploadFormat.Describe(sent.GetValueOrDefault(workout.Id)) : string.Empty;
                _all.Add(new HistoryItemViewModel(workout, fileSystem, upload, this));
            }

            ShowCalendar(workouts);
            foreach (OptionViewModel option in Machines.Concat(Periods))
            {
                option.PropertyChanged -= OnOptionChanged;
                option.PropertyChanged += OnOptionChanged;
            }

            Filter();
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            Status = Localized.Format(AppResources.HistoryLoadFailed, exception.Message);
        }
    }

    private void OnOptionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OptionViewModel.IsSelected) && sender is OptionViewModel { IsSelected: true })
        {
            Filter();
        }
    }

    /// <summary>Only what matches the machine, the period and the words searched.</summary>
    private void Filter()
    {
        int machine = Machines.FirstOrDefault(option => option.IsSelected)?.Value ?? 0;
        int period = Periods.FirstOrDefault(option => option.IsSelected)?.Value ?? 0;
        DateTimeOffset now = DateTimeOffset.Now;
        DateTimeOffset since = period switch
        {
            1 => now.AddDays(-7),
            2 => now.AddMonths(-1),
            3 => now.AddYears(-1),
            _ => DateTimeOffset.MinValue,
        };
        string words = SearchText.Trim();
        Items.Clear();
        foreach (HistoryItemViewModel item in _all.Where(item =>
            item.Workout.StartedAt >= since
            && (machine == 0 || item.Workout.Plan.RequiredMachines.Contains(machine switch { 1 => MachineType.RowErg, 2 => MachineType.SkiErg, _ => MachineType.BikeErg }))
            && (words.Length == 0 || item.Workout.Plan.Name.Contains(words, StringComparison.CurrentCultureIgnoreCase))))
        {
            Items.Add(item);
        }

        Status = _all.Count == 0 ? AppResources.HistoryEmpty
            : Items.Count == _all.Count ? (Items.Count == 1 ? AppResources.HistoryCountOne : Localized.Format(AppResources.HistoryCount, Items.Count))
            : Localized.Format(AppResources.HistoryFiltered, Items.Count, _all.Count);
    }

    private void ShowCalendar(IReadOnlyList<CompletedWorkout> workouts)
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        HashSet<DateOnly> active = [.. workouts.Select(workout => DateOnly.FromDateTime(workout.StartedAt.ToLocalTime().DateTime))];
        DateOnly first = new(today.Year, today.Month, 1);
        int blanks = ((int)first.DayOfWeek + 6) % 7;
        Calendar.Clear();
        for (int blank = 0; blank < blanks; blank++)
        {
            Calendar.Add(new CalendarDayViewModel(string.Empty, false, false));
        }

        for (DateOnly day = first; day.Month == today.Month; day = day.AddDays(1))
        {
            Calendar.Add(new CalendarDayViewModel(day.Day.ToString(System.Globalization.CultureInfo.CurrentCulture), active.Contains(day), day == today));
        }

        int thisMonth = active.Count(day => day.Year == today.Year && day.Month == today.Month);
        int streak = HistoryInsights.Streak(active, today);
        MonthText = first.ToString("MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture).ToUpper(System.Globalization.CultureInfo.CurrentCulture);
        StreakText = Localized.Format(AppResources.HistoryMonthStats, thisMonth, streak);
    }

    public Task OpenSameAsync(CompletedWorkout workout)
    {
        selection.Current = workout;
        return navigator.GoToAsync(Routes.SameWorkout);
    }

    [RelayCommand]
    private Task AddManualResultAsync() => navigator.GoToAsync(Routes.ManualResult);

    [RelayCommand]
    private Task OpenBestsAsync() => navigator.GoToAsync(Routes.PersonalBests);

    /// <summary>The whole history as a spreadsheet, a line per segment, through the share sheet.</summary>
    [RelayCommand]
    private async Task ExportCsvAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<CompletedWorkout> workouts = await repository.ListAsync(cancellationToken);
        if (workouts.Count == 0)
        {
            Status = AppResources.HistoryEmptyExport;
            return;
        }

        string path = Path.Combine(fileSystem.CacheDirectory, $"thre3ways-historial-{DateTime.Now:yyyyMMdd-HHmm}.csv");
        await File.WriteAllBytesAsync(path, HistoryCsv.Of(workouts), cancellationToken);
        await share.RequestAsync(new ShareFileRequest { Title = AppResources.HistoryExport, File = new ShareFile(path, "text/csv") });
    }

    /// <summary>Signed in: the history can come from the server (a new phone).</summary>
    [ObservableProperty]
    public partial bool IsSignedIn { get; private set; }

    [RelayCommand]
    private async Task ImportFromCloudAsync(CancellationToken cancellationToken)
    {
        Status = AppResources.HistoryImporting;
        CloudReply<int> brought = await cloudHistory.ImportAsync(cancellationToken);
        if (!brought.Succeeded)
        {
            Status = brought.Unreachable ? AppResources.AdminOffline : Localized.Format(AppResources.AdminRejected, brought.Code);
            return;
        }

        await LoadCommand.ExecuteAsync(null);
        Status = brought.Value == 0 ? AppResources.HistoryImportedNone : Localized.Format(AppResources.HistoryImported, brought.Value);
    }

    public async Task RepeatAsync(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        CloudWod? stillOpen = null;
        if (workout.Wod is { } link)
        {
            WodsToday today = await box.LoadAsync(CancellationToken.None);
            stillOpen = today.Wods.FirstOrDefault(wod => wod.Id == link.WodId && wod.Plan is not null);
        }

        if (stillOpen is not null)
        {
            session.StartWod(stillOpen, workout.IsScaled);
        }
        else
        {
            session.Repeat(workout.Plan);
        }

        await navigator.GoToAsync(Routes.Machines);
    }

    public async Task SaveAsMineAsync(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        WorkoutPlan plan = workout.Plan;
        await library.SaveAsync(new WorkoutPlan(WorkoutPlanId.New(), plan.Name, plan.Blocks, plan.Scoring), CancellationToken.None);
        Status = Localized.Format(AppResources.HistorySavedAsMine, plan.Name);
    }

    public Task ShareAsync(CompletedWorkout workout) => sharing.ShareAsync(workout, CancellationToken.None);

    public async Task<CompletedWorkout> SetHiddenAsync(CompletedWorkout workout, bool hidden)
    {
        ArgumentNullException.ThrowIfNull(workout);
        CompletedWorkout changed = workout.Hidden(hidden);
        await repository.SaveAsync(changed, CancellationToken.None);
        Status = hidden ? AppResources.HistoryHiddenStatus : AppResources.HistoryShownStatus;
        return changed;
    }
}
