namespace ErgApp.App.Composition;

public static class BluetoothAccess
{
    public static async Task<bool> RequestAsync()
    {
#if ANDROID
        PermissionStatus status = await Permissions.RequestAsync<NearbyDevicesPermission>();
#else
        PermissionStatus status = await Permissions.RequestAsync<Permissions.Bluetooth>();
#endif
        return status == PermissionStatus.Granted;
    }
}
