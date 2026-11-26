using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Bluetooth;
using ErgApp.Application.Ergs;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.ErgTest;

public sealed partial class ErgTestViewModel : ObservableObject
{
    private static readonly TimeSpan s_scanDuration = TimeSpan.FromSeconds(15);

    private readonly IErgScanner _scanner;
    private readonly IBluetoothReadiness _bluetoothReadiness;
    private readonly IErgConnector _connector;

    private readonly ILogger<ErgTestViewModel> _logger;

    public ErgTestViewModel(IErgScanner scanner, IErgConnector connector, IBluetoothReadiness bluetoothReadiness, ILogger<ErgTestViewModel> logger)
    {
        _logger = logger;
        _scanner = scanner;
        _bluetoothReadiness = bluetoothReadiness;
        _connector = connector;
        Status = AppResources.ErgTestInitialStatus;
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
            ? AppResources.NoPm5FoundSingle
            : AppResources.TapPm5ToConnect;
    }

    private async Task ConnectAsync(DiscoveredErg erg)
    {
        if (ConnectedErgs.Any(connectedErg => connectedErg.SerialNumber == erg.SerialNumber))
        {
            Status = Localized.Format(AppResources.AlreadyConnected, erg.SerialNumber);
            return;
        }

        Status = Localized.Format(AppResources.ConnectingTo, erg.SerialNumber);
        IErgConnection connection;
        try
        {
            connection = await _connector.ConnectAsync(erg, expectedMachine: null, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogTestConnectionFailed(_logger, erg.SerialNumber, exception);
            Status = Localized.Format(AppResources.CouldNotConnectTo, erg.SerialNumber, exception.Message);
            return;
        }

        ConnectedErgViewModel connectedErg = new(connection, OnErgClosed, _logger);
        ConnectedErgs.Add(connectedErg);
        connectedErg.StartShowingSamples();
        Status = ConnectedErgs.Count == 1 ? AppResources.MachinesConnectedOne : Localized.Format(AppResources.MachinesConnected, ConnectedErgs.Count);
    }

    private void OnErgClosed(ConnectedErgViewModel connectedErg, string reason)
    {
        ConnectedErgs.Remove(connectedErg);
        Status = reason;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PM5 test: could not connect PM5 {SerialNumber}.")]
    private static partial void LogTestConnectionFailed(ILogger logger, string serialNumber, Exception exception);
}
