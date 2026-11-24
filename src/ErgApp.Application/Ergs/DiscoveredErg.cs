namespace ErgApp.Application.Ergs;

public sealed record DiscoveredErg
{
    public DiscoveredErg(string deviceId, string serialNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(serialNumber);
        DeviceId = deviceId;
        SerialNumber = serialNumber;
    }

    public string DeviceId { get; }

    public string SerialNumber { get; }
}
