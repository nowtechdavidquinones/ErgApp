using Android;

namespace ErgApp.App;

public sealed class NearbyDevicesPermission : Permissions.BasePlatformPermission
{
    public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
        OperatingSystem.IsAndroidVersionAtLeast(31)
            ? [(Manifest.Permission.BluetoothScan, true), (Manifest.Permission.BluetoothConnect, true)]
            : [(Manifest.Permission.AccessFineLocation, true)];
}
