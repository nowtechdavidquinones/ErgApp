using ErgApp.Application.Ergs;
using ErgApp.Infrastructure.Bluetooth;

using Plugin.BLE;
using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.App.Composition;

public static class BluetoothServiceCollectionExtensions
{
    public static IServiceCollection AddErgBluetooth(this IServiceCollection services)
    {
        services.AddSingleton<IAdapter>(_ => CrossBluetoothLE.Current.Adapter);
        services.AddSingleton(Pm5ReconnectionOptions.Default);
        services.AddSingleton<IErgScanner, Pm5ErgScanner>();
        services.AddSingleton<IErgConnector, Pm5ErgConnector>();
        return services;
    }
}
