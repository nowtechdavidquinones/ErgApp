using ErgApp.Domain.Machines;

namespace ErgApp.Application.Ergs;

public sealed class ErgConnectionLostException : Exception
{
    public ErgConnectionLostException(MachineType machine, string serialNumber, Exception? innerException = null)
        : base($"The connection with {machine} {serialNumber} was lost and could not be recovered.", innerException)
    {
        Machine = machine;
        SerialNumber = serialNumber;
    }

    public MachineType Machine { get; }

    public string SerialNumber { get; }
}
