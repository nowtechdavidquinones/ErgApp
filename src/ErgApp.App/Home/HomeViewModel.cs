using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.History;
using ErgApp.App.Navigation;
using ErgApp.App.Workout;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.App.Home;

public sealed partial class HomeViewModel : ObservableObject
{
    private static readonly TimeSpan s_week = TimeSpan.FromDays(7);

    private readonly ICompletedWorkoutRepository _repository;
    private readonly IFileSystem _fileSystem;
    private readonly WorkoutViewModel _session;
    private readonly INavigator _navigator;
    private readonly TimeProvider _timeProvider;

    public HomeViewModel(ICompletedWorkoutRepository repository, WorkoutViewModel session, INavigator navigator, TimeProvider timeProvider, IFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
        _repository = repository;
        _session = session;
        _navigator = navigator;
        _timeProvider = timeProvider;
        Templates = [.. WorkoutTemplates.All.Select(template => new TemplateViewModel(template, UseTemplateAsync))];
        Greeting = string.Empty;
        WeekWorkouts = "0";
        WeekMeters = "0";
        WeekTime = WorkoutFormat.Time(TimeSpan.Zero);
    }

    public IReadOnlyList<TemplateViewModel> Templates { get; }

    public ObservableCollection<HistoryItemViewModel> LastWorkout { get; } = [];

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
    }

    [RelayCommand]
    private Task FreeWorkoutAsync() => _navigator.GoToAsync(Routes.Free);

    [RelayCommand]
    private Task CreateWorkoutAsync()
    {
        _session.NewWorkout();
        return _navigator.GoToAsync(Routes.Train);
    }

    private Task UseTemplateAsync(WorkoutTemplate template)
    {
        _session.StartFrom(template.Plan);
        return _navigator.GoToAsync(Routes.Train);
    }
}
