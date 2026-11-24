using ErgApp.Domain.Machines;

namespace ErgApp.Application.Workouts;

public sealed class ErgMachineMismatchException : Exception
{
    public ErgMachineMismatchException(MachineType expected, MachineType actual, string serialNumber)
        : base($"The erg {serialNumber} is a {actual}, not a {expected}.")
    {
        Expected = expected;
        Actual = actual;
        SerialNumber = serialNumber;
    }

    public MachineType Expected { get; }

    public MachineType Actual { get; }

    public string SerialNumber { get; }
}
