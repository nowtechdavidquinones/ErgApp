using ErgApp.App.Resources.Strings;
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
            return AppResources.BluetoothNoPermission;
        }

        if (bluetooth.State is BluetoothState.Off or BluetoothState.TurningOff)
        {
            return AppResources.BluetoothOff;
        }

        if (bluetooth.State is BluetoothState.Unavailable)
        {
            return AppResources.BluetoothUnavailable;
        }

        if (!IsLocationReadyForBluetoothScan())
        {
            return AppResources.LocationOff;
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
