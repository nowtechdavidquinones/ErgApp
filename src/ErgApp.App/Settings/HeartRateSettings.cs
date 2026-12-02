using ErgApp.Domain.Measures;

namespace ErgApp.App.Settings;

/// <summary>
/// The athlete's heart rate: the maximum for the zones (typed, or estimated from the birth year of their profile) and
/// the strap or watch the app connects to when a workout starts.
/// </summary>
public interface IHeartRateSettings
{
    int? MaximumHeartRate { get; set; }

    /// <summary>From the athlete's profile, kept on the phone to estimate the maximum.</summary>
    int? BirthYear { get; set; }

    string? MonitorId { get; set; }

    string? MonitorName { get; set; }

    /// <summary>The maximum to use: the one typed, or 220 minus the age; none without either.</summary>
    int? EffectiveMaximum(DateOnly today);
}

public sealed class HeartRateSettings(IPreferences preferences) : IHeartRateSettings
{
    private const string MaximumKey = "heart-rate-maximum";
    private const string BirthYearKey = "heart-rate-birth-year";
    private const string MonitorIdKey = "heart-rate-monitor-id";
    private const string MonitorNameKey = "heart-rate-monitor-name";

    public int? MaximumHeartRate
    {
        get => preferences.Get(MaximumKey, 0) is int maximum && HeartRateZones.IsSensibleMaximum(maximum) ? maximum : null;
        set => preferences.Set(MaximumKey, value ?? 0);
    }

    public int? BirthYear
    {
        get => preferences.Get(BirthYearKey, 0) is int year and > 1900 ? year : null;
        set => preferences.Set(BirthYearKey, value ?? 0);
    }

    public string? MonitorId
    {
        get => preferences.Get(MonitorIdKey, string.Empty) is { Length: > 0 } id ? id : null;
        set => preferences.Set(MonitorIdKey, value ?? string.Empty);
    }

    public string? MonitorName
    {
        get => preferences.Get(MonitorNameKey, string.Empty) is { Length: > 0 } name ? name : null;
        set => preferences.Set(MonitorNameKey, value ?? string.Empty);
    }

    public int? EffectiveMaximum(DateOnly today)
        => MaximumHeartRate ?? (BirthYear is int year && today.Year - year is > 10 and < 100 ? HeartRateZones.EstimatedMaximum(today.Year - year) : null);
}
