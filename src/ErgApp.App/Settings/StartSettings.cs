namespace ErgApp.App.Settings;

public sealed class StartSettings(IPreferences preferences) : IStartSettings
{
    /// <summary>The choices offered; 10 s by default, enough to get on the machine and strap in after pressing Start.</summary>
    public static readonly IReadOnlyList<int> Choices = [0, 3, 5, 10, 15];

    public const int DefaultCountdownSeconds = 10;

    private const string CountdownKey = "start-countdown";

    public int CountdownSeconds
    {
        get
        {
            int seconds = preferences.Get(CountdownKey, DefaultCountdownSeconds);
            return Choices.Contains(seconds) ? seconds : DefaultCountdownSeconds;
        }
    }

    public void Choose(int countdownSeconds)
    {
        if (!Choices.Contains(countdownSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(countdownSeconds), countdownSeconds, "Not one of the countdowns offered.");
        }

        preferences.Set(CountdownKey, countdownSeconds);
    }
}
