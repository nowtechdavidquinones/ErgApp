using System.Text;

using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;

namespace ErgApp.Infrastructure.Bluetooth;

internal static class AdvertisedDeviceName
{
    public static string? Of(IDevice device)
    {
        if (!string.IsNullOrWhiteSpace(device.Name))
        {
            return device.Name;
        }

        AdvertisementRecord? nameRecord = device.AdvertisementRecords?
            .FirstOrDefault(record => record.Type is AdvertisementRecordType.CompleteLocalName or AdvertisementRecordType.ShortLocalName);
        return nameRecord?.Data is { Length: > 0 } name ? Encoding.UTF8.GetString(name).TrimEnd('\0') : null;
    }
}
