using Android.Content;
using Android.Locations;

namespace ErgApp.App;

internal static class AndroidLocation
{
    public static bool IsOn()
    {
        if (global::Android.App.Application.Context.GetSystemService(Context.LocationService) is not LocationManager location)
        {
            return true;
        }

        return OperatingSystem.IsAndroidVersionAtLeast(28)
            ? location.IsLocationEnabled
            : location.IsProviderEnabled(LocationManager.GpsProvider) || location.IsProviderEnabled(LocationManager.NetworkProvider);
    }
}
