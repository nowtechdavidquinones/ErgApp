namespace ErgApp.App.Settings;

/// <summary>How a workout starts: a countdown after pressing Start, or none and the clock starts with the first stroke.</summary>
public interface IStartSettings
{
    /// <summary>Seconds of countdown; 0 means none.</summary>
    int CountdownSeconds { get; }

    void Choose(int countdownSeconds);
}
