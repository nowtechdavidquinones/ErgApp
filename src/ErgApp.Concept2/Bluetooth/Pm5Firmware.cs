using System.Globalization;

namespace ErgApp.Concept2.Bluetooth;

/// <summary>
/// Concept2 numbers each machine's firmware in its own hundreds (RowErg 150–178, BikeErg 300–336, SkiErg 850–878…),
/// so the firmware revision tells the machine even when the monitor does not report its machine type.
/// </summary>
public static class Pm5Firmware
{
    public static Pm5MachineFamily Family(string? revision)
    {
        if (!TryReadMajorVersion(revision, out int major))
        {
            return Pm5MachineFamily.Unknown;
        }

        return major switch
        {
            < 300 => Pm5MachineFamily.Rower,
            < 450 => Pm5MachineFamily.BikeErg,
            < 500 => Pm5MachineFamily.Rower,
            < 550 => Pm5MachineFamily.SkiErg,
            < 600 => Pm5MachineFamily.BikeErg,
            < 700 => Pm5MachineFamily.Unknown,
            < 1000 => Pm5MachineFamily.SkiErg,
            _ => Pm5MachineFamily.Unknown,
        };
    }

    private static bool TryReadMajorVersion(string? revision, out int major)
    {
        major = 0;
        if (string.IsNullOrWhiteSpace(revision))
        {
            return false;
        }

        ReadOnlySpan<char> text = revision.AsSpan().Trim();
        int digits = 0;
        while (digits < text.Length && char.IsAsciiDigit(text[digits]))
        {
            digits++;
        }

        return digits > 0 && int.TryParse(text[..digits], NumberStyles.None, CultureInfo.InvariantCulture, out major);
    }
}
