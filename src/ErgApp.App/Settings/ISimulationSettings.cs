using ErgApp.Infrastructure.Simulation;

namespace ErgApp.App.Settings;

public interface ISimulationSettings : ISimulationSwitch
{
    void Choose(bool isSimulating);
}
