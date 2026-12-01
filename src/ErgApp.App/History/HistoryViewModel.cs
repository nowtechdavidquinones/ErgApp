using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Account;
using ErgApp.App.ManualEntry;
using ErgApp.App.Navigation;
using ErgApp.App.Sharing;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Results;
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
    CloudHistory cloudHistory) : ObservableObject, IHistoryActions
{
    public ObservableCollection<HistoryItemViewModel> Items { get; } = [];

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
            Items.Clear();
            foreach (CompletedWorkout workout in workouts)
            {
                string upload = signedIn ? UploadFormat.Describe(sent.GetValueOrDefault(workout.Id)) : string.Empty;
                Items.Add(new HistoryItemViewModel(workout, fileSystem, upload, this));
            }

            Status = Items.Count == 0 ? AppResources.HistoryEmpty : Items.Count == 1 ? AppResources.HistoryCountOne : Localized.Format(AppResources.HistoryCount, Items.Count);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            Status = Localized.Format(AppResources.HistoryLoadFailed, exception.Message);
        }
    }

    [RelayCommand]
    private Task AddManualResultAsync() => navigator.GoToAsync(Routes.ManualResult);

    [RelayCommand]
    private Task OpenBestsAsync() => navigator.GoToAsync(Routes.PersonalBests);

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
            session.StartWod(stillOpen);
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
}
