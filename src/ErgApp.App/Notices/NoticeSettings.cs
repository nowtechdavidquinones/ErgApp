namespace ErgApp.App.Notices;

/// <summary>Whether a new notice also shows as a notification on the phone, and up to when the athlete has been told.</summary>
public interface INoticeSettings
{
    bool ShowOnPhone { get; set; }

    /// <summary>The newest notice already told; empty until the first look at the inbox.</summary>
    DateTimeOffset? LastToldAt { get; set; }
}

public sealed class NoticeSettings(IPreferences preferences) : INoticeSettings, ErgApp.Application.Cloud.IPushPreferences
{
    private const string ShowKey = "notices-on-phone";
    private const string LastToldKey = "notices-last-told";
    private const string PushKey = "notices-push-active";

    public bool Wanted => ShowOnPhone;

    public bool Active
    {
        get => preferences.Get(PushKey, false);
        set => preferences.Set(PushKey, value);
    }

    public bool ShowOnPhone
    {
        get => preferences.Get(ShowKey, true);
        set => preferences.Set(ShowKey, value);
    }

    public DateTimeOffset? LastToldAt
    {
        get
        {
            long told = preferences.Get(LastToldKey, 0L);
            return told > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(told) : null;
        }

        set => preferences.Set(LastToldKey, value?.ToUnixTimeMilliseconds() ?? 0L);
    }
}

/// <summary>Notifications on the phone itself, without any push service: shown while the app is open or comes back.</summary>
public interface ILocalNotifier
{
    /// <summary>Asks the phone for permission to show notifications (Android 13 and later); true when it may.</summary>
    Task<bool> AskAsync();

    void Show(int id, string title, string text);
}

/// <summary>For platforms where the app does not show its own notifications yet.</summary>
public sealed class NoLocalNotifier : ILocalNotifier
{
    public Task<bool> AskAsync() => Task.FromResult(false);

    public void Show(int id, string title, string text)
    {
    }
}
