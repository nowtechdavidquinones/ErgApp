using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.ManualEntry;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.App.History;

public sealed partial class HistoryViewModel(ICompletedWorkoutRepository repository, INavigator navigator, IFileSystem fileSystem) : ObservableObject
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
            Items.Clear();
            foreach (CompletedWorkout workout in workouts)
            {
                Items.Add(new HistoryItemViewModel(workout, fileSystem));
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
