using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.Application.Ergs;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.ErgTest;

public sealed partial class ConnectedErgViewModel : ObservableObject
{
    private readonly IErgConnection _connection;
    private readonly Action<ConnectedErgViewModel, string> _onClosed;
    private bool _isClosed;

    public ConnectedErgViewModel(IErgConnection connection, Action<ConnectedErgViewModel, string> onClosed)
    {
        _connection = connection;
        _onClosed = onClosed;
        Title = $"{connection.Machine} · {connection.SerialNumber}";
        ElapsedTime = "--:--.-";
        Distance = "-- m";
        StrokeRate = "-- spm";
        Watts = "-- W";
        HeartRate = "-- ppm";
        SegmentStatus = "Sin tramo programado.";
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
        return CloseAsync($"{Title} desconectado.");
    }

    [RelayCommand(CanExecute = nameof(CanProgramSegment))]
    private Task ProgramFiveHundredMetersAsync()
    {
        return RunSegmentAsync(new DistanceTarget(Domain.Measures.Distance.FromMeters(500)), "500 m");
    }

    [RelayCommand(CanExecute = nameof(CanProgramSegment))]
    private Task ProgramOneMinuteAsync()
    {
        return RunSegmentAsync(new TimeTarget(TimeSpan.FromMinutes(1)), "1 minuto");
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
            SegmentStatus = $"Tramo de {description} listo: ¡empieza cuando quieras!";
            SegmentMeasurement measurement = await _connection.WaitForSegmentMeasurementAsync(CancellationToken.None);
            SegmentStatus = Describe(measurement);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SegmentStatus = $"El tramo ha fallado: {exception.Message}";
        }
        finally
        {
            IsSegmentRunning = false;
        }
    }

    private static string Describe(SegmentMeasurement measurement)
    {
        string time = measurement.ElapsedTime.ToString(@"m\:ss\.f", CultureInfo.InvariantCulture);
        return $"Resultado: {measurement.Distance.Meters} m en {time} · {measurement.AverageStrokeRate} spm · {measurement.AverageWatts} W · {measurement.Calories} cal";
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
            await CloseAsync($"Se ha perdido la conexión con {Title}.");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            await CloseAsync($"Error leyendo {Title}: {exception.Message}");
        }
    }
}
