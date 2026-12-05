using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Home;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.SavedWorkouts;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.MyWorkouts;

/// <summary>The athlete's own workouts and the templates: find one, change it, or start it straight away.</summary>
public sealed partial class MyWorkoutsViewModel : ObservableObject
{
    private readonly WorkoutLibrary _library;
    private readonly WorkoutViewModel _session;
    private readonly INavigator _navigator;
    private readonly ILogger<MyWorkoutsViewModel> _logger;
    private readonly Contests.WorkoutShare _workoutShare;
    private readonly List<SavedWorkoutItemViewModel> _all = [];

    public MyWorkoutsViewModel(WorkoutLibrary library, WorkoutViewModel session, INavigator navigator, ILogger<MyWorkoutsViewModel> logger, Contests.WorkoutShare workoutShare)
    {
        _workoutShare = workoutShare;
        _library = library;
        _session = session;
        _navigator = navigator;
        _logger = logger;
        SearchText = string.Empty;
        Status = string.Empty;
        Count = string.Empty;
        Filters =
        [
            new(() => AppResources.MyWorkoutsAll, (int)MyWorkoutsFilter.All, ChooseFilter),
            new(() => AppResources.MyWorkoutsFavorites, (int)MyWorkoutsFilter.Favorites, ChooseFilter),
            new(() => AppResources.ActivityRow, (int)MyWorkoutsFilter.Row, ChooseFilter),
            new(() => AppResources.ActivitySki, (int)MyWorkoutsFilter.Ski, ChooseFilter),
            new(() => AppResources.ActivityBike, (int)MyWorkoutsFilter.Bike, ChooseFilter),
            new(() => AppResources.MyWorkoutsSeveral, (int)MyWorkoutsFilter.Several, ChooseFilter),
        ];
        Filters[0].IsSelected = true;
        Sorts =
        [
            new(() => AppResources.MyWorkoutsSortRecent, (int)MyWorkoutsSort.Recent, ChooseSort),
            new(() => AppResources.MyWorkoutsSortName, (int)MyWorkoutsSort.Name, ChooseSort),
        ];
        Sorts[0].IsSelected = true;
        Templates = [.. WorkoutTemplates.All.Select(template => new TemplateViewModel(template, UseTemplateAsync))];
    }

    public ObservableCollection<SavedWorkoutItemViewModel> Items { get; } = [];

    public IReadOnlyList<OptionViewModel> Filters { get; }

    public IReadOnlyList<TemplateViewModel> Templates { get; }

    public MyWorkoutsFilter Filter { get; private set; }

    public IReadOnlyList<OptionViewModel> Sorts { get; }

    public MyWorkoutsSort Sort { get; private set; }

    [ObservableProperty]
    public partial string Count { get; private set; }

    [ObservableProperty]
    public partial string SearchText { get; set; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    [ObservableProperty]
    public partial bool HasItems { get; private set; }

    /// <summary>None saved at all: the list explains what goes here instead of an empty search.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    partial void OnSearchTextChanged(string value) => Show();

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<SavedWorkoutEntry> entries = await _library.ListAsync(cancellationToken);
            _all.Clear();
            _all.AddRange(entries.Select(entry => new SavedWorkoutItemViewModel(entry, this)));
            Show();
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            LogLoadFailed(_logger, exception);
            Status = AppResources.MyWorkoutsLoadFailed;
        }
    }

    [RelayCommand]
    private Task FreeWorkoutAsync() => _navigator.GoToAsync(Routes.Free);

    [RelayCommand]
    private Task ManualResultAsync() => _navigator.GoToAsync(Routes.ManualResult);

    [RelayCommand]
    private Task NewWorkoutAsync()
    {
        _session.NewWorkout();
        return _navigator.GoToAsync(Routes.Train);
    }

    internal Task EditAsync(SavedWorkoutItemViewModel item)
    {
        _session.Edit(item.Plan);
        return _navigator.GoToAsync(Routes.Train);
    }

    /// <summary>Straight to choosing the machines; going back returns to the list, as nothing was being edited.</summary>
    internal Task StartAsync(SavedWorkoutItemViewModel item)
    {
        _session.Edit(item.Plan);
        return _navigator.GoToAsync(Routes.Machines);
    }

    internal async Task ToggleFavoriteAsync(SavedWorkoutItemViewModel item)
    {
        bool isFavorite = !item.IsFavorite;
        item.IsFavorite = isFavorite;
        try
        {
            await _library.SetFavoriteAsync(item.Plan.Id, isFavorite, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            LogSaveFailed(_logger, exception);
            item.IsFavorite = !isFavorite;
        }

        Show();
    }

    /// <summary>Shares one of the athlete's own workouts by link (a WOD's or a contest's copy is not offered).</summary>
    internal Task ShareAsync(SavedWorkoutItemViewModel item) => _workoutShare.ShareAsync(item.Plan, null, CancellationToken.None);

    internal async Task DeleteAsync(SavedWorkoutItemViewModel item)
    {
        try
        {
            await _library.DeleteAsync(item.Plan.Id, CancellationToken.None);
            _all.Remove(item);
            Show();
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            LogSaveFailed(_logger, exception);
        }
    }

    private Task UseTemplateAsync(WorkoutTemplate template)
    {
        _session.StartFrom(template.Plan);
        return _navigator.GoToAsync(Routes.Train);
    }

    private void ChooseFilter(OptionViewModel option)
    {
        foreach (OptionViewModel filter in Filters)
        {
            filter.IsSelected = ReferenceEquals(filter, option);
        }

        Filter = (MyWorkoutsFilter)option.Value;
        Show();
    }

    private void ChooseSort(OptionViewModel option)
    {
        foreach (OptionViewModel sort in Sorts)
        {
            sort.IsSelected = ReferenceEquals(sort, option);
        }

        Sort = (MyWorkoutsSort)option.Value;
        Show();
    }

    /// <summary>Favourites first, then in the chosen order. The page's list only draws the rows on screen, however many.</summary>
    private void Show()
    {
        string search = SearchText.Trim();
        IEnumerable<SavedWorkoutItemViewModel> matching = _all.Where(item => item.Matches(search, Filter));
        IOrderedEnumerable<SavedWorkoutItemViewModel> favouritesFirst = matching.OrderByDescending(item => item.IsFavorite);
        List<SavedWorkoutItemViewModel> shown = Sort == MyWorkoutsSort.Name
            ? [.. favouritesFirst.ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)]
            : [.. favouritesFirst.ThenByDescending(item => item.LastTouchedAt)];
        Items.Clear();
        foreach (SavedWorkoutItemViewModel item in shown)
        {
            Items.Add(item);
        }

        HasItems = Items.Count > 0;
        Count = _all.Count == 0 ? string.Empty : Localized.Format(AppResources.MyWorkoutsCount, Items.Count, _all.Count);
        IsEmpty = _all.Count == 0;
        Status = _all.Count == 0 ? string.Empty : Items.Count == 0 ? AppResources.MyWorkoutsNoMatch : string.Empty;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The saved workouts could not be read.")]
    private static partial void LogLoadFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "A saved workout could not be changed.")]
    private static partial void LogSaveFailed(ILogger logger, Exception exception);
}
