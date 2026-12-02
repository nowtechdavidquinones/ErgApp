using ErgApp.App.Bluetooth;
using ErgApp.Application.Ergs;
using ErgApp.App.Settings;
using ErgApp.Infrastructure.Bluetooth;
using ErgApp.Infrastructure.Simulation;

using Plugin.BLE;
using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.App.Composition;

public static class BluetoothServiceCollectionExtensions
{
    public static IServiceCollection AddErgBluetooth(this IServiceCollection services)
    {
        services.AddSingleton<IBluetoothLE>(_ => CrossBluetoothLE.Current);
        services.AddSingleton<IAdapter>(provider => provider.GetRequiredService<IBluetoothLE>().Adapter);
        services.AddSingleton<IBluetoothReadiness, BluetoothReadiness>();
        services.AddSingleton<ErgSearch>();
        services.AddSingleton(Pm5ReconnectionOptions.Default);
        services.AddSingleton<Pm5ErgScanner>();
        services.AddSingleton<Pm5ErgConnector>();
        services.AddSingleton<ErgApp.Application.HeartRate.IHeartRateMonitors, BleHeartRateMonitors>();
        services.AddSingleton<ErgApp.Application.HeartRate.HeartRateSource>();
        services.AddSingleton<IHeartRateSettings, HeartRateSettings>();
        services.AddSingleton<SimulatedErgScanner>();
        services.AddSingleton<SimulatedErgConnector>();
        services.AddSingleton<ISimulationSettings, SimulationSettings>();
        services.AddSingleton<ISimulationSwitch>(provider => provider.GetRequiredService<ISimulationSettings>());
        services.AddSingleton<IErgScanner, SwitchableErgScanner>();
        services.AddSingleton<IErgConnector, SwitchableErgConnector>();
        return services;
    }
}
