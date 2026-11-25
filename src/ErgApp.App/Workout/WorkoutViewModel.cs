using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Bluetooth;
using ErgApp.App.Navigation;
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
    private readonly TimeProvider _timeProvider;
    private readonly RunWorkout _runWorkout;
    private readonly INavigator _navigator;
    private readonly IWorkoutFeedback _feedback;
    private readonly Dictionary<MachineType, DiscoveredErg> _chosenErgs = [];
    private readonly SortedSet<string> _reconnectingErgs = [];

    public WorkoutViewModel(
        IErgScanner scanner,
        RunWorkout runWorkout,
        IBluetoothReadiness bluetoothReadiness,
        TimeProvider timeProvider,
        INavigator navigator,
        IWorkoutFeedback feedback)
    {
        _scanner = scanner;
        _bluetoothReadiness = bluetoothReadiness;
        _timeProvider = timeProvider;
        _runWorkout = runWorkout;
        _navigator = navigator;
        _feedback = feedback;
        Editor = new WorkoutEditorViewModel();
        Editor.PlanChanged += OnPlanChanged;
        Status = AppResources.MachinesInitialStatus;
        LastResultText = string.Empty;
        ConnectionNotice = string.Empty;
    }

    public WorkoutEditorViewModel Editor { get; }

    public LiveWorkoutViewModel Live { get; } = new();

    public WorkoutSummaryViewModel Summary { get; } = new();

    public ObservableCollection<DiscoveredErg> FoundErgs { get; } = [];

    public ObservableCollection<MachineAssignmentViewModel> Assignments { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRunning))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    public partial string LastResultText { get; set; }

    [ObservableProperty]
    public partial string ConnectionNotice { get; set; }

    public bool IsNotRunning => !IsRunning;

    public void LoadPlan(WorkoutPlan plan) => Editor.Load(plan);

    [RelayCommand(CanExecute = nameof(HasPlan))]
    private Task GoToMachinesAsync() => _navigator.GoToAsync(Routes.Machines);

    [RelayCommand]
    private Task FinishAsync() => _navigator.GoToAsync(Routes.Home);

    [RelayCommand]
    private Task TrainAgainAsync() => _navigator.GoToAsync(Routes.Train);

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
        Status = AppResources.Searching;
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
            Status = Localized.Format(AppResources.SearchFailed, exception.Message);
            return;
        }

        Status = FoundErgs.Count == 0
            ? AppResources.NoPm5Found
            : AppResources.ChoosePm5PerMachine;
    }

    [RelayCommand(CanExecute = nameof(CanStart), IncludeCancelCommand = true)]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        WorkoutPlan plan = Editor.Plan!;
        Dictionary<MachineType, DiscoveredErg> selectedErgs = Assignments.ToDictionary(assignment => assignment.Machine, assignment => assignment.SelectedErg!);
        Progress<WorkoutProgress> progress = new(ShowProgress);
        Progress<ErgConnectionChange> connectionChanges = new(ShowConnectionChange);
        Progress<ErgLiveSample> liveSamples = new(sample =>
        {
            if (IsRunning)
            {
                Live.ShowSample(sample);
            }
        });
        using CancellationTokenSource clock = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        Summary.Clear();
        Live.Start(plan);
        IsRunning = true;
        _feedback.KeepScreenOn(true);
        await _navigator.GoToAsync(Routes.Live);
        Task ticking = TickAsync(clock.Token);
        LastResultText = string.Empty;
        ConnectionNotice = string.Empty;
        _reconnectingErgs.Clear();
        Status = AppResources.ConnectingMachines;
        string outcome;
        try
        {
            CompletedWorkout workout = await _runWorkout.ExecuteAsync(plan, selectedErgs, new WorkoutObservers(progress, connectionChanges, liveSamples), cancellationToken);
            outcome = AppResources.WorkoutSaved;
            Summary.Show(workout);
        }
        catch (WorkoutPreparationException exception)
        {
            outcome = Localized.Format(AppResources.CouldNotConnect, string.Join(", ", exception.Failures.Select(failure => $"{failure.Machine} {failure.Erg.SerialNumber}")));
        }
        catch (WorkoutInterruptedException exception)
        {
            string lost = Localized.Format(AppResources.MachineLost, exception.ConnectionLost.Machine, exception.ConnectionLost.SerialNumber);
            outcome = exception.IncompleteWorkout is CompletedWorkout incomplete
                ? Localized.Format(AppResources.SavedIncomplete, lost, incomplete.Results.Count, exception.Plan.Segments.Count)
                : Localized.Format(AppResources.NothingSaved, lost);
            if (exception.IncompleteWorkout is CompletedWorkout done)
            {
                Summary.Show(done);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            outcome = AppResources.WorkoutCancelled;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            outcome = Localized.Format(AppResources.WorkoutFailed, exception.Message);
        }
        finally
        {
            await clock.CancelAsync();
            await ticking;
            IsRunning = false;
            Live.Clear();
            ConnectionNotice = string.Empty;
            _feedback.KeepScreenOn(false);
        }

        Status = outcome;
        if (Summary.HasResult)
        {
            _feedback.WorkoutEnded();
            await _navigator.GoToAsync($"../{Routes.Summary}");
        }
        else
        {
            await _navigator.GoToAsync("..");
        }
    }

    private bool HasPlan() => Editor.Plan is not null;

    private async Task TickAsync(CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(500), _timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                Live.Tick(_timeProvider.GetUtcNow());
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private bool CanStart()
    {
        return !IsRunning && Editor.Plan is not null && Assignments.All(assignment => assignment.SelectedErg is not null);
    }

    private void OnPlanChanged(object? sender, EventArgs args)
    {
        RefreshAssignments();
        GoToMachinesCommand.NotifyCanExecuteChanged();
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
        if (!IsRunning)
        {
            return;
        }

        Live.ShowProgress(progress, _timeProvider.GetUtcNow());
        if (!progress.IsFinished)
        {
            _feedback.SegmentStarted();
        }

        Status = progress.IsFinished ? AppResources.Saving : AppResources.Training;
        LastResultText = progress.LastResult is SegmentResult result ? Localized.Format(AppResources.LastResult, WorkoutFormat.Result(result)) : string.Empty;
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
            ? Localized.Format(AppResources.Reconnecting, string.Join(", ", _reconnectingErgs))
            : change.State == ErgConnectionState.Connected ? Localized.Format(AppResources.Reconnected, erg) : string.Empty;
    }
}
