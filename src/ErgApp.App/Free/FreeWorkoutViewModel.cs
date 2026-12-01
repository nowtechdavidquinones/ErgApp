using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Bluetooth;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.Ergs;
using ErgApp.Application.FreeWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.Free;

/// <summary>Connect to one monitor and row, ski or ride as long as you like; change machine and it keeps adding up.</summary>
public sealed partial class FreeWorkoutViewModel : ObservableObject, IDisposable
{
    private const string NoFigure = "--";
    private static readonly TimeSpan s_scanDuration = TimeSpan.FromSeconds(15);

    private readonly IErgScanner _scanner;
    private readonly IBluetoothReadiness _bluetoothReadiness;
    private readonly FreeWorkout _freeWorkout;
    private readonly INavigator _navigator;
    private readonly IWorkoutKeepAlive _keepAlive;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<FreeWorkoutViewModel> _logger;
    private FreeWorkoutTally _tally;
    private IErgConnection? _connection;
    private CancellationTokenSource? _reading;
    private bool _isHeld;

    public FreeWorkoutViewModel(
        IErgScanner scanner,
        IBluetoothReadiness bluetoothReadiness,
        FreeWorkout freeWorkout,
        INavigator navigator,
        IWorkoutKeepAlive keepAlive,
        TimeProvider timeProvider,
        ILogger<FreeWorkoutViewModel> logger)
    {
        _scanner = scanner;
        _bluetoothReadiness = bluetoothReadiness;
        _freeWorkout = freeWorkout;
        _navigator = navigator;
        _keepAlive = keepAlive;
        _timeProvider = timeProvider;
        _logger = logger;
        _tally = new FreeWorkoutTally(timeProvider);
        Status = string.Empty;
        MachineText = string.Empty;
        SavedText = string.Empty;
        IsChoosing = true;
        ResetFigures();
    }

    public ObservableCollection<DiscoveredErg> FoundErgs { get; } = [];

    [ObservableProperty]
    public partial string Status { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(ChooseCommand))]
    [NotifyPropertyChangedFor(nameof(ShowsFinishWhileChoosing))]
    public partial bool IsChoosing { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(ChooseCommand))]
    public partial bool IsConnecting { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FinishCommand), nameof(ChangeMachineCommand))]
    public partial bool IsLive { get; private set; }

    [ObservableProperty]
    public partial bool IsSaved { get; private set; }

    /// <summary>Some work is already counted, from this machine or an earlier one.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FinishCommand))]
    [NotifyPropertyChangedFor(nameof(ShowsFinishWhileChoosing))]
    public partial bool HasWork { get; private set; }

    /// <summary>Between machines, what was done can already be saved.</summary>
    public bool ShowsFinishWhileChoosing => IsChoosing && HasWork;

    [ObservableProperty]
    public partial string MachineText { get; private set; }

    [ObservableProperty]
    public partial string SavedText { get; private set; }

    [ObservableProperty]
    public partial string TotalTime { get; private set; }

    [ObservableProperty]
    public partial string Meters { get; private set; }

    [ObservableProperty]
    public partial string Calories { get; private set; }

    [ObservableProperty]
    public partial string PaceLabel { get; private set; }

    [ObservableProperty]
    public partial string Pace { get; private set; }

    [ObservableProperty]
    public partial string StrokeRateLabel { get; private set; }

    [ObservableProperty]
    public partial string StrokeRate { get; private set; }

    [ObservableProperty]
    public partial string HeartRate { get; private set; }

    [ObservableProperty]
    public partial string Watts { get; private set; }

    [ObservableProperty]
    public partial string StrokeCount { get; private set; }

    [ObservableProperty]
    public partial string DragFactor { get; private set; }

    [ObservableProperty]
    public partial string PiecesText { get; private set; }

    /// <summary>Opening the screen anew starts a new free workout and looks for monitors.</summary>
    public void Open()
    {
        if (IsLive || IsConnecting || (HasWork && !IsSaved))
        {
            return;
        }

        _tally = new FreeWorkoutTally(_timeProvider);
        IsSaved = false;
        HasWork = false;
        IsChoosing = true;
        ResetFigures();
        ScanCommand.Execute(null);
    }

    private bool CanScan() => IsChoosing && !IsConnecting;

    [RelayCommand(CanExecute = nameof(CanScan))]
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

        Status = FoundErgs.Count == 0 ? AppResources.FreeNoneFound : AppResources.FreeChooseHint;
    }

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ChooseAsync(DiscoveredErg? erg)
    {
        if (erg is null)
        {
            return;
        }

        IsConnecting = true;
        Status = $"{Localized.Format(AppResources.FreeConnecting, erg.SerialNumber)} {AppResources.WakeMonitorHint}";
        try
        {
            _connection = await _freeWorkout.ConnectAsync(erg, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogConnectFailed(_logger, erg.SerialNumber, exception);
            Status = Localized.Format(AppResources.FreeConnectFailed, erg.SerialNumber);
            IsConnecting = false;
            return;
        }

        Hold();
        MachineType machine = _connection.Machine;
        MachineText = Localized.Format(AppResources.FreeMachine, WorkoutFormat.MachineName(machine), _connection.SerialNumber);
        PaceLabel = Localized.Format(AppResources.AveragePace, machine.PaceReferenceDistance().Meters);
        StrokeRateLabel = machine == MachineType.BikeErg ? AppResources.Cadence : AppResources.StrokeRate;
        Status = AppResources.FreeGoHint;
        IsConnecting = false;
        IsChoosing = false;
        IsLive = true;
        _reading = new CancellationTokenSource();
        _ = ReadAsync(_connection, new Progress<ErgSample>(sample => Show(machine, sample)), _reading.Token);
    }

    private bool CanChangeMachine() => IsLive;

    /// <summary>Stops this monitor and goes back to choosing one; what was done stays counted.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeMachine))]
    private async Task ChangeMachineAsync()
    {
        await StopMachineAsync();
        IsChoosing = true;
        ScanCommand.Execute(null);
    }

    private bool CanFinish() => IsLive || HasWork;

    [RelayCommand(CanExecute = nameof(CanFinish))]
    private async Task FinishAsync()
    {
        await StopMachineAsync();
        try
        {
            CompletedWorkout? workout = await _freeWorkout.SaveAsync(_tally, AppResources.FreeWorkoutName, CancellationToken.None);
            SavedText = workout is null
                ? AppResources.FreeNothingDone
                : Localized.Format(
                    AppResources.FreeSaved,
                    workout.TotalDistance.Meters.ToString("N0", CultureInfo.CurrentCulture),
                    WorkoutFormat.Time(workout.TotalTime));
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            LogSaveFailed(_logger, exception);
            SavedText = AppResources.FreeSaveFailed;
            return;
        }
        finally
        {
            Release();
        }

        IsChoosing = false;
        IsSaved = true;
    }

    [RelayCommand]
    private Task DoneAsync()
    {
        _tally = new FreeWorkoutTally(_timeProvider);
        HasWork = false;
        IsSaved = false;
        IsChoosing = true;
        ResetFigures();
        return _navigator.GoToAsync(Routes.Home);
    }

    [RelayCommand]
    private async Task BackAsync()
    {
        if (IsLive || (HasWork && !IsSaved))
        {
            Status = AppResources.FreeFinishFirst;
            return;
        }

        await _navigator.GoToAsync("..");
    }

    private static async Task ReadAsync(IErgConnection connection, IProgress<ErgSample> progress, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (ErgSample sample in connection.ReadSamplesAsync(cancellationToken))
            {
                progress.Report(sample);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The link is gone; what was counted stays, and Finish still saves it.
            _ = exception;
        }
    }

    private void Show(MachineType machine, ErgSample sample)
    {
        if (!IsLive)
        {
            return;
        }

        _tally.Observe(machine, sample);
        HasWork = _tally.HasWork;
        TotalTime = WorkoutFormat.Time(_tally.TotalTime);
        Meters = _tally.TotalMeters.ToString("N0", CultureInfo.CurrentCulture);
        Calories = _tally.TotalCalories.ToString(CultureInfo.CurrentCulture);
        Pace = WorkoutFormat.PaceTime(Domain.Measures.Pace.Calculate(sample.Distance, sample.ElapsedTime, machine.PaceReferenceDistance()));
        StrokeRate = sample.StrokeRate.ToString(CultureInfo.CurrentCulture);
        HeartRate = sample.HeartRate?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        Watts = sample.Watts.ToString(CultureInfo.CurrentCulture);
        StrokeCount = sample.StrokeCount?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        DragFactor = sample.DragFactor?.ToString(CultureInfo.CurrentCulture) ?? NoFigure;
        PiecesText = _tally.Pieces > 1 ? Localized.Format(AppResources.FreePieces, _tally.Pieces) : string.Empty;
    }

    private async Task StopMachineAsync()
    {
        if (_connection is not IErgConnection connection)
        {
            IsLive = false;
            return;
        }

        IsLive = false;
        if (_reading is not null)
        {
            await _reading.CancelAsync();
            _reading.Dispose();
            _reading = null;
        }

        try
        {
            await FreeWorkout.StopAsync(_tally, connection, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogStopFailed(_logger, connection.SerialNumber, exception);
            _tally.Close(connection.Machine, fromMonitor: null);
        }

        await connection.DisposeAsync();
        _connection = null;
        HasWork = _tally.HasWork;
        TotalTime = WorkoutFormat.Time(_tally.TotalTime);
        Meters = _tally.TotalMeters.ToString("N0", CultureInfo.CurrentCulture);
        Calories = _tally.TotalCalories.ToString(CultureInfo.CurrentCulture);
    }

    public void Dispose()
    {
        _reading?.Cancel();
        _reading?.Dispose();
        _reading = null;
    }

    private void Hold()
    {
        if (!_isHeld)
        {
            _keepAlive.Hold();
            _isHeld = true;
        }
    }

    private void Release()
    {
        if (_isHeld)
        {
            _keepAlive.Release();
            _isHeld = false;
        }
    }

    private void ResetFigures()
    {
        TotalTime = WorkoutFormat.Time(TimeSpan.Zero);
        Meters = "0";
        Calories = "0";
        PaceLabel = AppResources.FreePace;
        Pace = NoFigure;
        StrokeRateLabel = AppResources.StrokeRate;
        StrokeRate = NoFigure;
        HeartRate = NoFigure;
        Watts = NoFigure;
        StrokeCount = NoFigure;
        DragFactor = NoFigure;
        PiecesText = string.Empty;
        SavedText = string.Empty;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not connect to PM5 {SerialNumber} for a free workout.")]
    private static partial void LogConnectFailed(ILogger logger, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not stop PM5 {SerialNumber}; the figures already seen are kept.")]
    private static partial void LogStopFailed(ILogger logger, string serialNumber, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The free workout could not be saved.")]
    private static partial void LogSaveFailed(ILogger logger, Exception exception);
}
