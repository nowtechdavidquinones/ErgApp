using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.App.History;

/// <summary>
/// Every time the athlete did this same workout, oldest first: the score, the change from the time before, the best
/// marked, and a bar per attempt that grows the better it was.
/// </summary>
public sealed partial class SameWorkoutViewModel(HistorySelection selection, ICompletedWorkoutRepository repository, INavigator navigator) : ObservableObject
{
    public ObservableCollection<AttemptRowViewModel> Attempts { get; } = [];

    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (selection.Current is not CompletedWorkout workout)
        {
            await navigator.GoToAsync("..");
            return;
        }

        IReadOnlyList<Attempt> attempts = HistoryInsights.SameWorkout(workout, await repository.ListAsync(cancellationToken));
        Title = workout.Plan.Name;
        List<TimeSpan> times = [.. attempts.Where(attempt => attempt.Workout.Score.IsFinished).Select(attempt => attempt.Workout.Score.Time)];
        TimeSpan fastest = times.Count > 0 ? times.Min() : TimeSpan.Zero;
        TimeSpan slowest = times.Count > 0 ? times.Max() : TimeSpan.Zero;
        Attempts.Clear();
        foreach (Attempt attempt in attempts.Reverse())
        {
            Attempts.Add(new AttemptRowViewModel(attempt, fastest, slowest));
        }

        Attempt? best = attempts.FirstOrDefault(attempt => attempt.IsBest);
        Summary = Localized.Format(AppResources.SameWorkoutSummary, attempts.Count, best is null ? "—" : AttemptRowViewModel.ScoreOf(best.Workout));
    }
}

public sealed class AttemptRowViewModel(Attempt attempt, TimeSpan fastest, TimeSpan slowest)
{
    public string Date { get; } = attempt.Workout.StartedAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    public string Score { get; } = ScoreOf(attempt.Workout);

    public bool IsBest { get; } = attempt.IsBest;

    public string Change { get; } = attempt.ChangeFromPrevious is TimeSpan change
        ? $"{(change <= TimeSpan.Zero ? "−" : "+")}{WorkoutFormat.Time(change.Duration())}"
        : string.Empty;

    public bool IsBetter { get; } = attempt.ChangeFromPrevious is TimeSpan change && change < TimeSpan.Zero;

    /// <summary>From 0.3 (the slowest) to 1 (the fastest); 0.3 for one that did not finish.</summary>
    public double Bar { get; } = !attempt.Workout.Score.IsFinished || slowest == fastest
        ? (attempt.Workout.Score.IsFinished ? 1 : 0.3)
        : 0.3 + (0.7 * (slowest - attempt.Workout.Score.Time).TotalSeconds / (slowest - fastest).TotalSeconds);

    public static string ScoreOf(CompletedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        return workout.Score.IsFinished ? WorkoutFormat.Time(workout.Score.Time) : Localized.Format(AppResources.HeadlineSegments, workout.Score.CompletedSegments);
    }
}
