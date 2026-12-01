using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.ManualEntry;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Account;
using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.App.History;

public sealed partial class HistoryViewModel(ICompletedWorkoutRepository repository, INavigator navigator, IFileSystem fileSystem, CloudConnection cloud, IResultUploadLog uploads) : ObservableObject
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
            IReadOnlyDictionary<CompletedWorkoutId, ResultUpload> sent = signedIn ? await uploads.ListAsync(cancellationToken) : new Dictionary<CompletedWorkoutId, ResultUpload>();
            Items.Clear();
            foreach (CompletedWorkout workout in workouts)
            {
                string upload = signedIn ? UploadFormat.Describe(sent.GetValueOrDefault(workout.Id)) : string.Empty;
                Items.Add(new HistoryItemViewModel(workout, fileSystem, upload));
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
}
