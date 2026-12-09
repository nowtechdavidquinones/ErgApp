using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Account;
using ErgApp.App.MyWorkouts;
using ErgApp.App.Navigation;
using ErgApp.App.Sharing;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;
using ErgApp.Domain.Machines;

namespace ErgApp.App.History;

public sealed partial class HistoryViewModel(
    ICompletedWorkoutRepository repository,
    INavigator navigator,
    IFileSystem fileSystem,
    CloudConnection cloud,
    IResultUploadLog uploads,
    WorkoutViewModel session,
    PlanCopies copies,
    BoxToday box,
    ResultSharing sharing,
    CloudHistory cloudHistory,
    HistorySelection selection,
    HistoryCalendarViewModel calendar,
    IShare share,
    Contests.WorkoutShare workoutShare,
    IDialogs dialogs,
    Settings.IHeartRateSettings heartRateSettings,
    TimeProvider timeProvider,
    Concept2Logbook? logbook = null) : ObservableObject, IHistoryActions
{
    private readonly List<HistoryItemViewModel> _all = [];
    private bool _listening;

    public ObservableCollection<HistoryItemViewModel> Items { get; } = [];

    /// <summary>Which machine: all, row, ski or bike.</summary>
    public IReadOnlyList<OptionViewModel> Machines { get; } = BuildOptions(
        [() => AppResources.MyWorkoutsAll, () => AppResources.ActivityRow, () => AppResources.ActivitySki, () => AppResources.ActivityBike]);

    /// <summary>Which period: the last week, month, year or everything.</summary>
    public IReadOnlyList<OptionViewModel> Periods { get; } = BuildOptions(
        [() => AppResources.HistoryAllTime, () => AppResources.HistoryWeek, () => AppResources.HistoryMonth, () => AppResources.HistoryYear]);

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Month by month, which days had a workout; a day chosen there narrows the list.</summary>
    public HistoryCalendarViewModel Calendar { get; } = calendar;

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

    /// <summary>Nothing done yet (not just nothing for the filters): the page shows the way to a first workout instead of a calendar and filters.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWorkouts))]
    public partial bool IsEmpty { get; private set; }

    public bool HasWorkouts => !IsEmpty;

    [RelayCommand]
    private Task StartFirstAsync() => navigator.GoToAsync(Routes.Workouts);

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
            int? maximumHeartRate = heartRateSettings.EffectiveMaximum(DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime));
            foreach (CompletedWorkout workout in workouts)
            {
                string upload = signedIn ? UploadFormat.Describe(sent.GetValueOrDefault(workout.Id)) : string.Empty;
                _all.Add(new HistoryItemViewModel(workout, fileSystem, upload, this, maximumHeartRate));
            }

            Calendar.Show(workouts.Select(workout => workout.StartedAt));
            if (!_listening)
            {
                _listening = true;
                Calendar.ChosenDayChanged += (_, _) => Filter();
                foreach (OptionViewModel option in Machines.Concat(Periods))
                {
                    option.PropertyChanged += OnOptionChanged;
                }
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
        if (e.PropertyName == nameof(OptionViewModel.IsSelected) && sender is OptionViewModel { IsSelected: true } chosen)
        {
            if (Periods.Contains(chosen) && Calendar.HasChosenDay)
            {
                // A period replaces the day: filtering ends up below.
                Calendar.ClearDayCommand.Execute(null);
                return;
            }

            Filter();
        }
    }

    /// <summary>Only what matches the machine, the period (or the day chosen in the calendar) and the words searched.</summary>
    private void Filter()
    {
        int machine = Machines.FirstOrDefault(option => option.IsSelected)?.Value ?? 0;
        int period = Calendar.HasChosenDay ? 0 : Periods.FirstOrDefault(option => option.IsSelected)?.Value ?? 0;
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
            && Calendar.Includes(item.Workout.StartedAt)
            && (machine == 0 || item.Workout.Plan.RequiredMachines.Contains(machine switch { 1 => MachineType.RowErg, 2 => MachineType.SkiErg, _ => MachineType.BikeErg }))
            && (words.Length == 0 || item.Workout.Plan.Name.Contains(words, StringComparison.CurrentCultureIgnoreCase))))
        {
            Items.Add(item);
        }

        IsEmpty = _all.Count == 0;
        Status = _all.Count == 0 ? string.Empty
            : Items.Count == _all.Count ? (Items.Count == 1 ? AppResources.HistoryCountOne : Localized.Format(AppResources.HistoryCount, Items.Count))
            : Localized.Format(AppResources.HistoryFiltered, Items.Count, _all.Count);
    }

    public Task OpenSameAsync(CompletedWorkout workout)
    {
        selection.Current = workout;
        return navigator.GoToAsync(Routes.SameWorkout);
    }

    [RelayCommand]
    private Task AddManualResultAsync() => navigator.GoToAsync(Routes.ManualResult);

    /// <summary>What is not done every day, out of the way: a result by hand, the spreadsheet, the history from the server.</summary>
    [RelayCommand]
    private async Task MoreAsync()
    {
        List<string> choices = [AppResources.ManualResultAdd, AppResources.HistoryExport];
        if (IsSignedIn)
        {
            choices.Add(AppResources.HistoryImport);
        }

        string? chosen = await dialogs.ChooseAsync(AppResources.MoreOptions, AppResources.Cancel, choices);
        if (chosen == AppResources.ManualResultAdd)
        {
            await AddManualResultAsync();
        }
        else if (chosen == AppResources.HistoryExport)
        {
            await ExportCsvCommand.ExecuteAsync(null);
        }
        else if (chosen == AppResources.HistoryImport)
        {
            await ImportFromCloudCommand.ExecuteAsync(null);
        }
    }

    public Task<string?> ChooseAsync(IReadOnlyList<string> choices) => dialogs.ChooseAsync(AppResources.MoreOptions, AppResources.Cancel, choices);

    public bool CanSendToLogbook => IsSignedIn && logbook is not null;

    public async Task SendToLogbookAsync(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        if (logbook is null)
        {
            return;
        }

        CloudReply<string> sent = await logbook.SendAsync(workout.Id.Value, CancellationToken.None);
        string message = sent.Value switch
        {
            "uploaded" or "already_there" => AppResources.LogbookAlreadyThere,
            "pending" => AppResources.LogbookQueued,
            "refused" or "gave_up" => AppResources.LogbookRefused,
            _ => Logbook.LogbookText.Of(sent),
        };
        await dialogs.AlertAsync(AppResources.LogbookTitle, message, AppResources.Close);
    }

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

        string path = Path.Combine(fileSystem.CacheDirectory, $"splitbox-historial-{DateTime.Now:yyyyMMdd-HHmm}.csv");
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

    public Task ShareWorkoutAsync(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        return workoutShare.ShareAsync(workout.Plan, workout, CancellationToken.None);
    }

    public async Task SaveAsMineAsync(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        if (await copies.SaveAsMineAsync(workout.Plan, CancellationToken.None, borrowed: !WorkoutSharing.CanShare(workout.Plan, workout)) is string name)
        {
            Status = Localized.Format(AppResources.HistorySavedAsMine, name);
        }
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
