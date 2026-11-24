using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Bluetooth;
using ErgApp.Application.Ergs;

namespace ErgApp.App.ErgTest;

public sealed partial class ErgTestViewModel : ObservableObject
{
    private static readonly TimeSpan s_scanDuration = TimeSpan.FromSeconds(15);

    private readonly IErgScanner _scanner;
    private readonly IBluetoothReadiness _bluetoothReadiness;
    private readonly IErgConnector _connector;

    public ErgTestViewModel(IErgScanner scanner, IErgConnector connector, IBluetoothReadiness bluetoothReadiness)
    {
        _scanner = scanner;
        _bluetoothReadiness = bluetoothReadiness;
        _connector = connector;
        Status = "Pulsa «Buscar» para encontrar los PM5 cercanos.";
    }

    public ObservableCollection<DiscoveredErg> FoundErgs { get; } = [];

    public ObservableCollection<ConnectedErgViewModel> ConnectedErgs { get; } = [];

    [ObservableProperty]
    public partial string Status { get; set; }

    [ObservableProperty]
    public partial DiscoveredErg? SelectedErg { get; set; }

    public async Task DisconnectAllAsync()
    {
        foreach (ConnectedErgViewModel connectedErg in ConnectedErgs.ToList())
        {
            await connectedErg.DisconnectAsync();
        }
    }

    partial void OnSelectedErgChanged(DiscoveredErg? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedErg = null;
        _ = ConnectAsync(value);
    }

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
            ? "No se ha encontrado ningún PM5. Comprueba que está despierto, que no está conectado a otro móvil y que el Bluetooth (y en Android antiguos, la ubicación) está activado."
            : "Toca los PM5 a los que te quieras conectar.";
    }

    private async Task ConnectAsync(DiscoveredErg erg)
    {
        if (ConnectedErgs.Any(connectedErg => connectedErg.SerialNumber == erg.SerialNumber))
        {
            Status = $"Ya estás conectado a {erg.SerialNumber}.";
            return;
        }

        Status = $"Conectando con {erg.SerialNumber}…";
        IErgConnection connection;
        try
        {
            connection = await _connector.ConnectAsync(erg, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Status = $"No se ha podido conectar con {erg.SerialNumber}: {exception.Message}";
            return;
        }

        ConnectedErgViewModel connectedErg = new(connection, OnErgClosed);
        ConnectedErgs.Add(connectedErg);
        connectedErg.StartShowingSamples();
        Status = $"{ConnectedErgs.Count} máquina(s) conectada(s).";
    }

    private void OnErgClosed(ConnectedErgViewModel connectedErg, string reason)
    {
        ConnectedErgs.Remove(connectedErg);
        Status = reason;
    }
}
