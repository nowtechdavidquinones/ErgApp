using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

namespace ErgApp.Application.Workouts;

public sealed record ErgConnectionFailure(MachineType Machine, DiscoveredErg Erg, Exception Cause);
