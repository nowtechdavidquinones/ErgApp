using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.Application.Ergs;

namespace ErgApp.App.ErgTest;

public sealed partial class ErgTestViewModel : ObservableObject
{
    private static readonly TimeSpan s_scanDuration = TimeSpan.FromSeconds(15);

    private readonly IErgScanner _scanner;
    private readonly IErgConnector _connector;
    private IErgConnection? _connection;
    private CancellationTokenSource? _readingSamples;

    public ErgTestViewModel(IErgScanner scanner, IErgConnector connector)
    {
        _scanner = scanner;
        _connector = connector;
        Status = "Pulsa «Buscar» para encontrar los PM5 cercanos.";
        ConnectedErg = string.Empty;
        ElapsedTime = "--:--.-";
        Distance = "-- m";
        StrokeRate = "-- spm";
        Watts = "-- W";
        HeartRate = "-- ppm";
    }

    public ObservableCollection<DiscoveredErg> FoundErgs { get; } = [];

    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDisconnected))]
    public partial bool IsConnected { get; set; }

    [ObservableProperty]
    public partial string ConnectedErg { get; set; }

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

    public bool IsDisconnected => !IsConnected;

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
            ? "No se ha encontrado ningún PM5. Comprueba que está encendido y cerca."
            : "Toca un PM5 para conectarte.";
    }

    [RelayCommand]
    private async Task ConnectAsync(DiscoveredErg? erg)
    {
        if (erg is null || IsConnected)
        {
            return;
        }

        Status = $"Conectando con {erg.SerialNumber}…";
        try
        {
            _connection = await _connector.ConnectAsync(erg, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Status = $"No se ha podido conectar: {exception.Message}";
            return;
        }

        ConnectedErg = $"{_connection.Machine} · {_connection.SerialNumber}";
        IsConnected = true;
        Status = "Conectado. ¡Dale!";
        _readingSamples = new CancellationTokenSource();
        _ = ShowSamplesAsync(_connection, _readingSamples.Token);
    }

    [RelayCommand]
    public async Task DisconnectAsync()
    {
        if (_readingSamples is not null)
        {
            await _readingSamples.CancelAsync();
            _readingSamples.Dispose();
            _readingSamples = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }

        IsConnected = false;
        ConnectedErg = string.Empty;
        Status = "Desconectado.";
    }

    private async Task ShowSamplesAsync(IErgConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (ErgSample sample in connection.ReadSamplesAsync(cancellationToken))
            {
                ElapsedTime = sample.ElapsedTime.ToString(@"mm\:ss\.f", CultureInfo.InvariantCulture);
                Distance = $"{sample.Distance.Meters} m";
                StrokeRate = $"{sample.StrokeRate} spm";
                Watts = $"{sample.Watts} W";
                HeartRate = sample.HeartRate is int heartRate ? $"{heartRate} ppm" : "-- ppm";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (ErgConnectionLostException)
        {
            await DisconnectAsync();
            Status = "Se ha perdido la conexión con el PM5.";
        }
    }
}
