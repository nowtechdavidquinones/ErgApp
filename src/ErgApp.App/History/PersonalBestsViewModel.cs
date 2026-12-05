using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.App.History;

/// <summary>
/// How the athlete is doing over time: the metres of the last twelve weeks and their bests in the standard Concept2
/// tests, each with every attempt that led to it, from the phone's history.
/// </summary>
public sealed partial class PersonalBestsViewModel(ICompletedWorkoutRepository repository, TimeProvider timeProvider) : ObservableObject
{
    private const int Weeks = 12;

    public ObservableCollection<PersonalBestRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWeekly))]
    public partial WeeklyBarsDrawing? Weekly { get; private set; }

    public bool HasWeekly => Weekly is not null;

    [ObservableProperty]
    public partial string WeeklySummary { get; private set; } = string.Empty;

    public bool HasBests => Rows.Count > 0;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<CompletedWorkout> workouts = await repository.ListAsync(cancellationToken);
        ShowWeeks(workouts);
        IReadOnlyList<PersonalBest> bests = PersonalBests.Of(workouts);
        Rows.Clear();
        string? machine = null;
        foreach (PersonalBest best in bests)
        {
            string name = WorkoutFormat.MachineName(best.Machine);
            Rows.Add(new PersonalBestRowViewModel(best, name != machine ? name : null, PersonalBests.Attempts(workouts, best.Machine, best.Event)));
            machine = name;
        }

        OnPropertyChanged(nameof(HasBests));
        Status = Rows.Count == 0 ? AppResources.PersonalBestsEmpty : string.Empty;
    }

    private void ShowWeeks(IReadOnlyList<CompletedWorkout> workouts)
    {
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        IReadOnlyList<TrainingWeek> weeks = TrainingVolume.Weekly(workouts, today, Weeks, timeProvider.LocalTimeZone);
        if (weeks.All(week => week.Meters == 0))
        {
            Weekly = null;
            WeeklySummary = string.Empty;
            return;
        }

        // A date every four weeks, so the labels fit on a phone.
        string[] labels = [.. weeks.Select((week, index) => index % 4 == 3 || index == weeks.Count - 1 ? week.Monday.ToString("d MMM", CultureInfo.CurrentCulture) : string.Empty)];
        Weekly = new WeeklyBarsDrawing([.. weeks.Select(week => week.Meters)], labels);
        int average = (int)Math.Round(weeks.Average(week => week.Meters));
        WeeklySummary = Localized.Format(AppResources.ProgressWeeklySummary, weeks[^1].Meters.ToString("N0", CultureInfo.CurrentCulture), average.ToString("N0", CultureInfo.CurrentCulture));
    }
}

/// <summary>A best in one test, opened to see every attempt that led to it.</summary>
public sealed partial class PersonalBestRowViewModel : ObservableObject
{
    public PersonalBestRowViewModel(PersonalBest best, string? machineHeader, IReadOnlyList<PersonalBest> attempts)
    {
        ArgumentNullException.ThrowIfNull(best);
        ArgumentNullException.ThrowIfNull(attempts);
        MachineHeader = machineHeader;
        Test = best.Event.IsDistance
            ? $"{best.Event.Meters.ToString("N0", CultureInfo.CurrentCulture)} m"
            : $"{(int)best.Event.Time.TotalMinutes} min";
        Value = best.Event.IsDistance ? WorkoutFormat.Time(best.Time) : $"{best.Meters.ToString("N0", CultureInfo.CurrentCulture)} m";
        When = best.DoneAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture);
        if (attempts.Count < 2)
        {
            Progress = AppResources.ProgressAttemptsOne;
            return;
        }

        bool byTime = best.Event.IsDistance;
        Trend = new TrendDrawing([.. attempts.Select(attempt => byTime ? attempt.Time.TotalSeconds : attempt.Meters)], lowerIsBetter: byTime);
        string change = byTime
            ? WorkoutFormat.Seconds(best.Time - attempts[0].Time) + " s"
            : (best.Meters - attempts[0].Meters).ToString("+#,0;-#,0;0", CultureInfo.CurrentCulture) + " m";
        Progress = Localized.Format(AppResources.ProgressAttempts, attempts.Count, change);
    }

    public string? MachineHeader { get; }

    public bool HasHeader => MachineHeader is not null;

    public string Test { get; }

    public string Value { get; }

    public string When { get; }

    /// <summary>How many times, and how much better than the first.</summary>
    public string Progress { get; }

    public TrendDrawing? Trend { get; }

    public bool HasTrend => Trend is not null;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;
}
