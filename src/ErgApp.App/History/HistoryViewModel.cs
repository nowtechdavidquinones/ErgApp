using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.App.History;

public sealed partial class HistoryViewModel(ICompletedWorkoutRepository repository) : ObservableObject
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
                Items.Add(new HistoryItemViewModel(workout));
            }

            Status = Items.Count == 0 ? "Aún no hay entrenos guardados. Cuando acabes uno, aparecerá aquí." : $"{Items.Count} entreno(s) guardado(s).";
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            Status = $"No se han podido leer los entrenos: {exception.Message}";
        }
    }
}
