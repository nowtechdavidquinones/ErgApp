using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Bluetooth;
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
    private readonly IBluetoothReadiness _bluetoothReadiness;
    private readonly RunWorkout _runWorkout;
    private readonly Dictionary<MachineType, DiscoveredErg> _chosenErgs = [];
    private readonly SortedSet<string> _reconnectingErgs = [];

    public WorkoutViewModel(IErgScanner scanner, RunWorkout runWorkout, IBluetoothReadiness bluetoothReadiness)
    {
        _scanner = scanner;
        _bluetoothReadiness = bluetoothReadiness;
        _runWorkout = runWorkout;
        Editor = new WorkoutEditorViewModel();
        Editor.PlanChanged += OnPlanChanged;
        Status = "Prepara el entreno y elige las máquinas.";
        ProgressText = string.Empty;
        LastResultText = string.Empty;
        SummaryText = string.Empty;
        ConnectionNotice = string.Empty;
    }

    public WorkoutEditorViewModel Editor { get; }

    public ObservableCollection<DiscoveredErg> FoundErgs { get; } = [];

    public ObservableCollection<MachineAssignmentViewModel> Assignments { get; } = [];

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

    [ObservableProperty]
    public partial string ConnectionNotice { get; set; }

    public bool IsNotRunning => !IsRunning;

    [RelayCommand]
    private async Task ScanAsync()
    {
        string? bluetoothProblem = await _bluetoothReadiness.FindProblemAsync();
        if (bluetoothProblem is not null)
        {
            Status = bluetoothProblem;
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
            ? "No se ha encontrado ningún PM5. Comprueba que están despiertos, que no están conectados a otro móvil y que el Bluetooth (y en Android antiguos, la ubicación) está activado."
            : "Elige qué PM5 usar para cada máquina.";
    }

    [RelayCommand(CanExecute = nameof(CanStart), IncludeCancelCommand = true)]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        WorkoutPlan plan = Editor.Plan!;
        Dictionary<MachineType, DiscoveredErg> selectedErgs = Assignments.ToDictionary(assignment => assignment.Machine, assignment => assignment.SelectedErg!);
        Progress<WorkoutProgress> progress = new(ShowProgress);
        Progress<ErgConnectionChange> connectionChanges = new(ShowConnectionChange);

        IsRunning = true;
        LastResultText = string.Empty;
        SummaryText = string.Empty;
        ConnectionNotice = string.Empty;
        _reconnectingErgs.Clear();
        Status = "Conectando con las máquinas…";
        try
        {
            CompletedWorkout workout = await _runWorkout.ExecuteAsync(plan, selectedErgs, new WorkoutObservers(progress, connectionChanges), cancellationToken);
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
            string lost = $"Se ha perdido {exception.ConnectionLost.Machine} {exception.ConnectionLost.SerialNumber}.";
            Status = exception.IncompleteWorkout is CompletedWorkout incomplete
                ? $"{lost} Guardado como incompleto: hiciste {incomplete.Results.Count} de {exception.Plan.Segments.Count} tramos."
                : $"{lost} No llegaste a terminar ningún tramo, así que no se ha guardado nada.";
            SummaryText = exception.IncompleteWorkout is CompletedWorkout done ? WorkoutFormat.Summary(done) : string.Empty;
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
            ConnectionNotice = string.Empty;
        }
    }

    private bool CanStart()
    {
        return !IsRunning && Editor.Plan is not null && Assignments.All(assignment => assignment.SelectedErg is not null);
    }

    private void OnPlanChanged(object? sender, EventArgs args)
    {
        RefreshAssignments();
        StartCommand.NotifyCanExecuteChanged();
    }

    private void RefreshAssignments()
    {
        foreach (MachineAssignmentViewModel assignment in Assignments)
        {
            assignment.PropertyChanged -= OnAssignmentChanged;
        }

        Assignments.Clear();
        foreach (MachineType machine in Editor.Plan?.RequiredMachines ?? [])
        {
            MachineAssignmentViewModel assignment = new(machine, FoundErgs)
            {
                SelectedErg = _chosenErgs.GetValueOrDefault(machine),
            };
            assignment.PropertyChanged += OnAssignmentChanged;
            Assignments.Add(assignment);
        }
    }

    private void OnAssignmentChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is MachineAssignmentViewModel { SelectedErg: DiscoveredErg erg } assignment)
        {
            _chosenErgs[assignment.Machine] = erg;
        }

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

    private void ShowConnectionChange(ErgConnectionChange change)
    {
        string erg = $"{change.Machine} {change.SerialNumber}";
        if (change.State == ErgConnectionState.Reconnecting)
        {
            _reconnectingErgs.Add(erg);
        }
        else
        {
            _reconnectingErgs.Remove(erg);
        }

        ConnectionNotice = _reconnectingErgs.Count > 0
            ? $"Reconectando con {string.Join(", ", _reconnectingErgs)}… Sigue: el monitor guarda el tramo."
            : change.State == ErgConnectionState.Connected ? $"{erg} reconectada." : string.Empty;
    }
}
