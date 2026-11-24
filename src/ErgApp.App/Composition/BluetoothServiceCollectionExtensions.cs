using ErgApp.App.Bluetooth;
using ErgApp.Application.Ergs;
using ErgApp.Infrastructure.Bluetooth;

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
        services.AddSingleton(Pm5ReconnectionOptions.Default);
        services.AddSingleton<IErgScanner, Pm5ErgScanner>();
        services.AddSingleton<IErgConnector, Pm5ErgConnector>();
        return services;
    }
}
