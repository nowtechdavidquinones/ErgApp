using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Ergs;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.ErgTest;

public sealed partial class ConnectedErgViewModel : ObservableObject
{
    private readonly IErgConnection _connection;
    private readonly Action<ConnectedErgViewModel, string> _onClosed;
    private bool _isClosed;

    private readonly ILogger _logger;

    public ConnectedErgViewModel(IErgConnection connection, Action<ConnectedErgViewModel, string> onClosed, ILogger logger)
    {
        _logger = logger;
        _connection = connection;
        _onClosed = onClosed;
        Title = $"{connection.Machine} · {connection.SerialNumber}";
        ElapsedTime = "--:--.-";
        Distance = "-- m";
        StrokeRate = "-- spm";
        Watts = "-- W";
        HeartRate = "-- ppm";
        SegmentStatus = AppResources.NoSegmentProgrammed;
    }

    public string Title { get; }

    public string SerialNumber => _connection.SerialNumber;

    [ObservableProperty]
    public partial string ElapsedTime { get; set; }

    [ObservableProperty]
    public partial string Distance { get; set; }

    [ObservableProperty]
    public partial string StrokeRate { get; set; }

    [ObservableProperty]
    public partial string Watts { get; set; }

    [ObservableProperty]
    public partial string HeartRate { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ProgramFiveHundredMetersCommand), nameof(ProgramOneMinuteCommand))]
    public partial bool IsSegmentRunning { get; set; }

    [ObservableProperty]
    public partial string SegmentStatus { get; set; }

    public void StartShowingSamples()
    {
        _ = ShowSamplesAsync();
    }

    [RelayCommand]
    public Task DisconnectAsync()
    {
        return CloseAsync(Localized.Format(AppResources.Disconnected, Title));
    }

    [RelayCommand(CanExecute = nameof(CanProgramSegment))]
    private Task ProgramFiveHundredMetersAsync()
    {
        return RunSegmentAsync(new DistanceTarget(Domain.Measures.Distance.FromMeters(500)), "500 m");
    }

    [RelayCommand(CanExecute = nameof(CanProgramSegment))]
    private Task ProgramOneMinuteAsync()
    {
        return RunSegmentAsync(new TimeTarget(TimeSpan.FromMinutes(1)), AppResources.OneMinute);
    }

    private bool CanProgramSegment()
    {
        return !IsSegmentRunning;
    }

    private async Task RunSegmentAsync(SegmentTarget target, string description)
    {
        IsSegmentRunning = true;
        try
        {
            await _connection.ProgramSegmentAsync(target, CancellationToken.None);
            SegmentStatus = Localized.Format(AppResources.SegmentReady, description);
            SegmentMeasurement measurement = await _connection.WaitForSegmentMeasurementAsync(CancellationToken.None);
            SegmentStatus = Describe(measurement);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogTestFailed(_logger, _connection.SerialNumber, "segment", exception);
            SegmentStatus = Localized.Format(AppResources.SegmentFailed, exception.Message);
        }
        finally
        {
            IsSegmentRunning = false;
        }
    }

    private static string Describe(SegmentMeasurement measurement)
    {
        string time = measurement.ElapsedTime.ToString(@"m\:ss\.f", CultureInfo.InvariantCulture);
        return Localized.Format(AppResources.ErgTestResult, measurement.Distance.Meters, time, measurement.AverageStrokeRate, measurement.AverageWatts, measurement.Calories);
    }

    private async Task CloseAsync(string reason)
    {
        if (_isClosed)
        {
            return;
        }

        _isClosed = true;
        await _connection.DisposeAsync();
        _onClosed(this, reason);
    }

    private async Task ShowSamplesAsync()
    {
        try
        {
            await foreach (ErgSample sample in _connection.ReadSamplesAsync(CancellationToken.None))
            {
                ElapsedTime = sample.ElapsedTime.ToString(@"mm\:ss\.f", CultureInfo.InvariantCulture);
                Distance = $"{sample.Distance.Meters} m";
                StrokeRate = $"{sample.StrokeRate} spm";
                Watts = $"{sample.Watts} W";
                HeartRate = sample.HeartRate is int heartRate ? $"{heartRate} ppm" : "-- ppm";
            }
        }
        catch (ErgConnectionLostException)
        {
            await CloseAsync(Localized.Format(AppResources.ConnectionLostWith, Title));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogTestFailed(_logger, _connection.SerialNumber, "reading", exception);
            await CloseAsync(Localized.Format(AppResources.ErrorReading, Title, exception.Message));
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 test on {SerialNumber} failed while {Step}.")]
    private static partial void LogTestFailed(ILogger logger, string serialNumber, string step, Exception exception);
}
