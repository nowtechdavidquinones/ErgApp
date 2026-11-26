using ErgApp.Domain.Machines;

namespace ErgApp.Application.Ergs;

public sealed record ErgReadinessChange(MachineType Machine, string SerialNumber, ErgReadiness Readiness);
