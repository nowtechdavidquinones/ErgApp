namespace ErgApp.Concept2.Csafe;

/// <summary>
/// CSAFE_PM_GET_ERGMACHINETYPE (0xED): the way the Concept2 specification gives to ask any PM5 which machine it is.
/// </summary>
public static class Pm5MachineTypeQuery
{
    private const byte GetPmConfigurationCommand = 0x7E;
    private const byte GetErgMachineTypeCommand = 0xED;

    public static byte[] Request() => CsafeFrame.Build([GetPmConfigurationCommand, 0x01, GetErgMachineTypeCommand]);

    /// <summary>Finds the machine type in the contents of a response: status byte, then commands with their length and data.</summary>
    public static bool TryReadAnswer(ReadOnlySpan<byte> contents, out byte machineType)
    {
        machineType = 0;
        return contents.Length > 1 && TryFind(contents[1..], out machineType);
    }

    private static bool TryFind(ReadOnlySpan<byte> commands, out byte machineType)
    {
        machineType = 0;
        int index = 0;
        while (index + 1 < commands.Length)
        {
            byte command = commands[index];
            int length = commands[index + 1];
            if (index + 2 + length > commands.Length)
            {
                return false;
            }

            ReadOnlySpan<byte> data = commands.Slice(index + 2, length);
            if (command == GetErgMachineTypeCommand && length >= 1)
            {
                machineType = data[0];
                return true;
            }

            if (command == GetPmConfigurationCommand && TryFind(data, out machineType))
            {
                return true;
            }

            index += 2 + length;
        }

        return false;
    }
}
