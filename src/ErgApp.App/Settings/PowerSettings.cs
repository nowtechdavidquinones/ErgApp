using ErgApp.Domain.Machines;

using FtpLimits = ErgApp.Application.Workouts.Ftps;

namespace ErgApp.App.Settings;

/// <summary>The athlete's FTP on each machine: the watts they could hold for about an hour, for targets as a % of it.</summary>
public interface IPowerSettings
{
    /// <summary>The FTP given for that machine; none when it was left empty.</summary>
    int? FtpFor(MachineType machine);

    /// <summary>Keeps the FTP for that machine; none, or one out of reason, clears it.</summary>
    void SetFtp(MachineType machine, int? watts);

    /// <summary>The FTPs given, per machine.</summary>
    IReadOnlyDictionary<MachineType, int> Ftps { get; }
}

public sealed class PowerSettings(IPreferences preferences) : IPowerSettings
{
    public static IReadOnlyList<MachineType> Machines { get; } = [MachineType.RowErg, MachineType.SkiErg, MachineType.BikeErg];

    public int? FtpFor(MachineType machine)
        => preferences.Get(Key(machine), 0) is int watts and >= FtpLimits.Lowest and <= FtpLimits.Highest ? watts : null;

    public void SetFtp(MachineType machine, int? watts)
        => preferences.Set(Key(machine), watts is int value and >= FtpLimits.Lowest and <= FtpLimits.Highest ? value : 0);

    public IReadOnlyDictionary<MachineType, int> Ftps
        => Machines.Select(machine => (Machine: machine, Ftp: FtpFor(machine))).Where(pair => pair.Ftp is not null).ToDictionary(pair => pair.Machine, pair => pair.Ftp!.Value);

    private static string Key(MachineType machine) => machine switch
    {
        MachineType.RowErg => "ftp-row",
        MachineType.SkiErg => "ftp-ski",
        MachineType.BikeErg => "ftp-bike",
        _ => $"ftp-{machine}".ToLowerInvariant(),
    };
}

/// <summary>The FTP of one machine in Settings: typed in watts, kept as soon as it makes sense, cleared when emptied.</summary>
public sealed partial class FtpEntryViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    private readonly IPowerSettings _settings;

    public FtpEntryViewModel(MachineType machine, string name, IPowerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Machine = machine;
        Name = name;
        _settings = settings;
        Text = settings.FtpFor(machine)?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty;
    }

    public MachineType Machine { get; }

    public string Name { get; }

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    public partial string Text { get; set; }

    partial void OnTextChanged(string value)
    {
        string text = value.Trim();
        if (text.Length == 0)
        {
            _settings.SetFtp(Machine, null);
        }
        else if (int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.CurrentCulture, out int watts)
            && watts is >= FtpLimits.Lowest and <= FtpLimits.Highest)
        {
            _settings.SetFtp(Machine, watts);
        }
    }
}
