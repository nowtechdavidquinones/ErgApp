using ErgApp.Domain.Machines;

namespace ErgApp.Application.Ergs;

public sealed record ErgConnectionChange(MachineType Machine, string SerialNumber, ErgConnectionState State);
