using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Home;

/// <summary>A coach's announcement on the home screen: its title, its text and until when it is up.</summary>
public sealed class AnnouncementCardViewModel(CloudAnnouncement announcement)
{
    public string Title { get; } = announcement.Title;

    public string Text { get; } = announcement.Text ?? string.Empty;

    public bool HasText => Text.Length > 0;

    /// <summary>«Hasta el sáb 12»: the last day it shows, in the phone's time.</summary>
    public string UntilText { get; } = Localized.Format(
        AppResources.AnnouncementUntil,
        announcement.ExpiresAt.ToLocalTime().AddMinutes(-1).ToString("ddd d MMM", CultureInfo.CurrentCulture));
}
