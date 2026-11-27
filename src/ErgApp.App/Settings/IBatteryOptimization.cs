namespace ErgApp.App.Settings;

/// <summary>Whether the phone may pause the app to save battery, which can cut the link with the monitors mid-workout.</summary>
public interface IBatteryOptimization
{
    /// <summary>Only Android asks for this; elsewhere it is never restricted.</summary>
    bool IsSupported { get; }

    bool IsRestricted { get; }

    /// <summary>Opens the phone's battery settings so the athlete can let the app run freely.</summary>
    void OpenSettings();
}
