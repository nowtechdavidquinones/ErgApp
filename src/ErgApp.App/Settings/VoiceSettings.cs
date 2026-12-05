namespace ErgApp.App.Settings;

/// <summary>Whether the phone speaks during the workout (each segment's figures and the rests).</summary>
public interface IVoiceSettings
{
    bool Speaks { get; set; }
}

public sealed class VoiceSettings(IPreferences preferences) : IVoiceSettings
{
    private const string Key = "voice-coach";

    public bool Speaks
    {
        get => preferences.Get(Key, false);
        set => preferences.Set(Key, value);
    }
}
