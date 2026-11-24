namespace ErgApp.App.Settings;

public sealed class SimulationSettings(IPreferences preferences) : ISimulationSettings
{
    private const string SimulationKey = "simulated-ergs";

    public bool IsSimulating => preferences.Get(SimulationKey, false);

    public void Choose(bool isSimulating) => preferences.Set(SimulationKey, isSimulating);
}
