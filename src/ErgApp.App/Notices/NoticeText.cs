using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Notices;

/// <summary>What a notice says, in the app's language: a short title and a line.</summary>
public static class NoticeText
{
    public static (string Title, string Text) Of(CloudNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        string who = string.IsNullOrWhiteSpace(notice.Actor) ? AppResources.NoticeSomeone : notice.Actor;
        string what = notice.Title ?? string.Empty;
        return notice.Kind switch
        {
            CloudNoticeKind.WodPublished => (AppResources.NoticeWodTitle, Localized.Format(AppResources.NoticeWodText, who, what)),
            CloudNoticeKind.Beaten => (AppResources.NoticeBeatenTitle, Localized.Format(AppResources.NoticeBeatenText, who, what)),
            CloudNoticeKind.Liked => (AppResources.NoticeLikedTitle, Localized.Format(AppResources.NoticeLikedText, who, what)),
            CloudNoticeKind.ContestJoined => (AppResources.NoticeJoinedTitle, Localized.Format(AppResources.NoticeJoinedText, who, what)),
            CloudNoticeKind.ResultReviewed when notice.Approved == true => (AppResources.NoticeApprovedTitle, Localized.Format(AppResources.NoticeApprovedText, what)),
            CloudNoticeKind.ResultReviewed => (AppResources.NoticeRejectedTitle, Localized.Format(AppResources.NoticeRejectedText, what)),
            CloudNoticeKind.ResultArchived => (AppResources.NoticeArchivedTitle, Localized.Format(AppResources.NoticeArchivedText, who, what)),
            CloudNoticeKind.ResultReceived => (AppResources.NoticeReceivedTitle, Localized.Format(AppResources.NoticeReceivedText, who, what)),
            CloudNoticeKind.ResultGivenAway => (AppResources.NoticeGivenAwayTitle, Localized.Format(AppResources.NoticeGivenAwayText, who, what)),
            CloudNoticeKind.Announcement => (AppResources.NoticeAnnouncementTitle, Localized.Format(AppResources.NoticeAnnouncementText, who, what)),
            _ => (AppResources.NoticeOtherTitle, AppResources.NoticeOtherText),
        };
    }

    /// <summary>A mark for each kind, so the list can be scanned at a glance.</summary>
    public static string IconOf(CloudNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        return notice.Kind switch
        {
            CloudNoticeKind.WodPublished => "📋",
            CloudNoticeKind.Beaten => "⚡",
            CloudNoticeKind.Liked => "♥",
            CloudNoticeKind.ContestJoined => "🤝",
            CloudNoticeKind.ResultReviewed => notice.Approved == true ? "✔" : "✖",
            CloudNoticeKind.ResultArchived => "🗄",
            CloudNoticeKind.ResultReceived or CloudNoticeKind.ResultGivenAway => "⇄",
            CloudNoticeKind.Announcement => "📣",
            _ => "•",
        };
    }

    /// <summary>How long ago, in a few characters: minutes, hours, yesterday or the date.</summary>
    public static string When(DateTimeOffset at, DateTimeOffset now)
    {
        TimeSpan ago = now - at;
        if (ago < TimeSpan.FromMinutes(1))
        {
            return AppResources.NoticeJustNow;
        }

        if (ago < TimeSpan.FromHours(1))
        {
            return Localized.Format(AppResources.NoticeMinutesAgo, (int)ago.TotalMinutes);
        }

        if (ago < TimeSpan.FromHours(24))
        {
            return Localized.Format(AppResources.NoticeHoursAgo, (int)ago.TotalHours);
        }

        return at.ToLocalTime().ToString(AppResources.DateFormat, CultureInfo.CurrentCulture);
    }
}
