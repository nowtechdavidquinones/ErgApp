using ErgApp.App.Settings;
using ErgApp.App.Tests.Fakes;
using ErgApp.Domain.Machines;

namespace ErgApp.App.Tests.Settings;

public sealed class PowerSettingsTests
{
    public PowerSettingsTests() => TestCulture.Use();

    [Fact]
    public void AnFtpIsKeptPerMachine_AndOneOutOfReasonClearsIt()
    {
        PowerSettings settings = new(new MemoryPreferences());

        settings.SetFtp(MachineType.BikeErg, 250);
        settings.SetFtp(MachineType.RowErg, 230);
        settings.SetFtp(MachineType.RowErg, 5);

        Assert.Equal(250, settings.FtpFor(MachineType.BikeErg));
        Assert.Null(settings.FtpFor(MachineType.RowErg));
        Assert.Null(settings.FtpFor(MachineType.SkiErg));
        Assert.Equal(new Dictionary<MachineType, int> { [MachineType.BikeErg] = 250 }, settings.Ftps);
    }

    [Fact]
    public void TheFieldInSettings_KeepsTheWattsAsTyped_AndEmptyingItClearsThem()
    {
        PowerSettings settings = new(new MemoryPreferences());
        settings.SetFtp(MachineType.SkiErg, 180);
        FtpEntryViewModel ski = new(MachineType.SkiErg, "Ski", settings);
        string shown = ski.Text;

        ski.Text = "19";
        int? halfTyped = settings.FtpFor(MachineType.SkiErg);
        ski.Text = "195";
        int? typed = settings.FtpFor(MachineType.SkiErg);
        ski.Text = " ";

        Assert.Equal("180", shown);
        Assert.Equal(180, halfTyped);
        Assert.Equal(195, typed);
        Assert.Null(settings.FtpFor(MachineType.SkiErg));
    }

    private sealed class MemoryPreferences : IPreferences
    {
        private readonly Dictionary<string, object?> _values = [];

        public T Get<T>(string key, T defaultValue) => _values.TryGetValue(key, out object? value) && value is T typed ? typed : defaultValue;

        public void Set<T>(string key, T value) => _values[key] = value;

        public void Remove(string key) => _values.Remove(key);
    }
}
