using ErgApp.Infrastructure.Simulation;

using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.App.Bluetooth;

public sealed class BluetoothReadiness(IBluetoothLE bluetooth, ISimulationSwitch simulation) : IBluetoothReadiness
{
    public async Task<string?> FindProblemAsync()
    {
        if (simulation.IsSimulating)
        {
            return null;
        }

        if (!await IsPermissionGrantedAsync())
        {
            return "Sin permiso de Bluetooth no se pueden buscar PM5. Actívalo en los ajustes de la app (Dispositivos cercanos, o Ubicación en Android antiguos).";
        }

        if (bluetooth.State is BluetoothState.Off or BluetoothState.TurningOff)
        {
            return "Activa el Bluetooth del móvil para buscar los PM5.";
        }

        if (bluetooth.State is BluetoothState.Unavailable)
        {
            return "Este móvil no tiene Bluetooth de bajo consumo.";
        }

        if (!IsLocationReadyForBluetoothScan())
        {
            return "En esta versión de Android hay que activar la ubicación del móvil para que la búsqueda Bluetooth encuentre algo.";
        }

        return null;
    }

    private static async Task<bool> IsPermissionGrantedAsync()
    {
#if ANDROID
        PermissionStatus status = await Permissions.RequestAsync<NearbyDevicesPermission>();
#else
        PermissionStatus status = await Permissions.RequestAsync<Permissions.Bluetooth>();
#endif
        return status == PermissionStatus.Granted;
    }

    private static bool IsLocationReadyForBluetoothScan()
    {
#if ANDROID
        return OperatingSystem.IsAndroidVersionAtLeast(31) || AndroidLocation.IsOn();
#else
        return true;
#endif
    }
}
