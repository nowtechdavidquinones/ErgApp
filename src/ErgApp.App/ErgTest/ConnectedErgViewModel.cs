using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.Application.Ergs;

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

    public void StartShowingSamples()
    {
        _ = ShowSamplesAsync();
    }

    [RelayCommand]
    public Task DisconnectAsync()
    {
        return CloseAsync($"{Title} desconectado.");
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
