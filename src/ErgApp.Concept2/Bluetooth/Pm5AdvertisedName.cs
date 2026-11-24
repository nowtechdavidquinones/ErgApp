using System.Diagnostics.CodeAnalysis;

namespace ErgApp.Concept2.Bluetooth;

public static class Pm5AdvertisedName
{
    private const string Prefix = "PM5 ";

    public static bool TryReadSerialNumber(string? advertisedName, [NotNullWhen(true)] out string? serialNumber)
    {
        serialNumber = null;
        if (advertisedName is null || !advertisedName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        string candidate = advertisedName[Prefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (candidate.Length == 0 || !candidate.All(char.IsAsciiDigit))
        {
            return false;
        }

        serialNumber = candidate;
        return true;
    }
}
