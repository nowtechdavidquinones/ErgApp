using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.Application.Ergs;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Workout;

public sealed partial class WorkoutViewModel : ObservableObject
{
    private static readonly TimeSpan s_scanDuration = TimeSpan.FromSeconds(15);

    private readonly IErgScanner _scanner;
    private readonly RunWorkout _runWorkout;
    private readonly List<WorkoutSegment> _segments = [];

    public WorkoutViewModel(IErgScanner scanner, RunWorkout runWorkout)
    {
        _scanner = scanner;
        _runWorkout = runWorkout;
        MetersText = "500";
        SecondsText = "60";
        CountTransitions = true;
        Status = "Añade los tramos del entreno.";
        ProgressText = string.Empty;
        LastResultText = string.Empty;
        SummaryText = string.Empty;
    }

    public IReadOnlyList<MachineType> MachineOptions { get; } = Enum.GetValues<MachineType>();

    public ObservableCollection<string> SegmentDescriptions { get; } = [];

    public ObservableCollection<DiscoveredErg> FoundErgs { get; } = [];

    public ObservableCollection<MachineAssignmentViewModel> Assignments { get; } = [];

    [ObservableProperty]
    public partial int SelectedMachineIndex { get; set; }

    [ObservableProperty]
    public partial string MetersText { get; set; }

    [ObservableProperty]
    public partial string SecondsText { get; set; }

    [ObservableProperty]
    public partial bool CountTransitions { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRunning))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; }

    [ObservableProperty]
    public partial string LastResultText { get; set; }

    [ObservableProperty]
    public partial string SummaryText { get; set; }

    public bool IsNotRunning => !IsRunning;

    private MachineType SelectedMachine => MachineOptions[Math.Clamp(SelectedMachineIndex, 0, MachineOptions.Count - 1)];

    [RelayCommand]
    private void AddDistanceSegment()
    {
        if (!int.TryParse(MetersText, NumberStyles.Integer, CultureInfo.CurrentCulture, out int meters) || meters <= 0)
        {
            Status = "Escribe una distancia en metros mayor que cero.";
            return;
        }

        AddSegment(new WorkoutSegment(SelectedMachine, new DistanceTarget(Distance.FromMeters(meters))));
    }

    [RelayCommand]
    private void AddTimeSegment()
    {
        if (!int.TryParse(SecondsText, NumberStyles.Integer, CultureInfo.CurrentCulture, out int seconds) || seconds <= 0)
        {
            Status = "Escribe un tiempo en segundos mayor que cero.";
            return;
        }

        AddSegment(new WorkoutSegment(SelectedMachine, new TimeTarget(TimeSpan.FromSeconds(seconds))));
    }

    [RelayCommand]
    private void RemoveLastSegment()
    {
        if (_segments.Count == 0)
        {
            return;
        }

        _segments.RemoveAt(_segments.Count - 1);
        RefreshSegments();
    }

    [RelayCommand]
    private async Task ScanAsync()
    {
        if (await Permissions.RequestAsync<Permissions.Bluetooth>() != PermissionStatus.Granted)
        {
            Status = "Sin permiso de Bluetooth no se pueden buscar PM5.";
            return;
        }

        FoundErgs.Clear();
        Status = "Buscando PM5…";
        using CancellationTokenSource scanTimeout = new(s_scanDuration);
        try
        {
            await foreach (DiscoveredErg erg in _scanner.ScanAsync(scanTimeout.Token))
            {
                FoundErgs.Add(erg);
            }
        }
        catch (OperationCanceledException) when (scanTimeout.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Status = $"La búsqueda ha fallado: {exception.Message}";
            return;
        }

        Status = FoundErgs.Count == 0
            ? "No se ha encontrado ningún PM5. Comprueba que están encendidos y cerca."
            : "Elige qué PM5 usar para cada máquina.";
    }

    [RelayCommand(CanExecute = nameof(CanStart), IncludeCancelCommand = true)]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        WorkoutPlan plan = new("Entreno de prueba", _segments, CountTransitions ? TransitionTiming.Included : TransitionTiming.Excluded);
        Dictionary<MachineType, DiscoveredErg> selectedErgs = Assignments.ToDictionary(assignment => assignment.Machine, assignment => assignment.SelectedErg!);
        Progress<WorkoutProgress> progress = new(ShowProgress);

        IsRunning = true;
        LastResultText = string.Empty;
        SummaryText = string.Empty;
        Status = "Conectando con las máquinas…";
        try
        {
            CompletedWorkout workout = await _runWorkout.ExecuteAsync(plan, selectedErgs, progress, cancellationToken);
            Status = "¡Entreno terminado y guardado!";
            ProgressText = string.Empty;
            SummaryText = WorkoutFormat.Summary(workout);
        }
        catch (WorkoutPreparationException exception)
        {
            Status = $"No se han podido conectar: {string.Join(", ", exception.Failures.Select(failure => $"{failure.Machine} {failure.Erg.SerialNumber}"))}. Revisa esas máquinas o elige otras.";
        }
        catch (WorkoutInterruptedException exception)
        {
            Status = $"Se ha perdido {exception.ConnectionLost.Machine} {exception.ConnectionLost.SerialNumber}. Hiciste {exception.CompletedResults.Count} de {exception.Plan.Segments.Count} tramos.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Status = "Entreno cancelado.";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Status = $"El entreno ha fallado: {exception.Message}";
        }
        finally
        {
            IsRunning = false;
        }
    }

    private bool CanStart()
    {
        return !IsRunning && _segments.Count > 0 && Assignments.All(assignment => assignment.SelectedErg is not null);
    }

    private void AddSegment(WorkoutSegment segment)
    {
        _segments.Add(segment);
        RefreshSegments();
        Status = $"{_segments.Count} tramo(s) en el entreno.";
    }

    private void RefreshSegments()
    {
        SegmentDescriptions.Clear();
        for (int index = 0; index < _segments.Count; index++)
        {
            SegmentDescriptions.Add($"{index + 1}. {WorkoutFormat.Segment(_segments[index])}");
        }

        RefreshAssignments();
        StartCommand.NotifyCanExecuteChanged();
    }

    private void RefreshAssignments()
    {
        Dictionary<MachineType, DiscoveredErg?> previousSelection = Assignments.ToDictionary(assignment => assignment.Machine, assignment => assignment.SelectedErg);
        foreach (MachineAssignmentViewModel assignment in Assignments)
        {
            assignment.PropertyChanged -= OnAssignmentChanged;
        }

        Assignments.Clear();
        foreach (MachineType machine in _segments.Select(segment => segment.Machine).OfType<MachineType>().Distinct())
        {
            MachineAssignmentViewModel assignment = new(machine, FoundErgs)
            {
                SelectedErg = previousSelection.GetValueOrDefault(machine),
            };
            assignment.PropertyChanged += OnAssignmentChanged;
            Assignments.Add(assignment);
        }
    }

    private void OnAssignmentChanged(object? sender, PropertyChangedEventArgs args)
    {
        StartCommand.NotifyCanExecuteChanged();
    }

    private void ShowProgress(WorkoutProgress progress)
    {
        Status = progress.IsFinished ? "Guardando…" : "¡Entrenando!";
        ProgressText = progress.Next switch
        {
            null => $"Tramos completados: {progress.CompletedSegments}",
            PlannedSegment next when progress.TotalSegments is int total => $"Tramo {next.Position} de {total} (vuelta {next.Round}): {WorkoutFormat.Segment(next.Segment)}",
            PlannedSegment next => $"Vuelta {next.Round}, tramo {next.Position}: {WorkoutFormat.Segment(next.Segment)}",
        };
        LastResultText = progress.LastResult is SegmentResult result ? $"Último: {WorkoutFormat.Result(result)}" : string.Empty;
    }
}
