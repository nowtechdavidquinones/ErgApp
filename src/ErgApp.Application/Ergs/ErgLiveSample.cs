using ErgApp.Domain.Machines;

namespace ErgApp.Application.Ergs;

public sealed record ErgLiveSample(MachineType Machine, string SerialNumber, ErgSample Sample);
