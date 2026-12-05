using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Inbox;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The athlete's inbox.</summary>
public sealed partial class HttpCloudApi : ICloudNotices
{
    public Task<CloudNoticePage> NoticesAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => SendAsync<object, NoticesPageResponse, CloudNoticePage>(
            server, HttpMethod.Get, "v1/me/notices?take=50", accessToken, null, null, ContractsJsonContext.Default.NoticesPageResponse,
            page => new CloudNoticePage([.. page.Items.Select(ToNotice)], page.Unread), cancellationToken);

    public Task ReadAllAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, "v1/me/notices/read", accessToken, null, cancellationToken);

    internal static CloudNotice ToNotice(NoticeResponse notice) => new(
        notice.Id,
        notice.Kind switch
        {
            NoticeKinds.WodPublished => CloudNoticeKind.WodPublished,
            NoticeKinds.Beaten => CloudNoticeKind.Beaten,
            NoticeKinds.Liked => CloudNoticeKind.Liked,
            NoticeKinds.ContestJoined => CloudNoticeKind.ContestJoined,
            NoticeKinds.ResultReviewed => CloudNoticeKind.ResultReviewed,
            NoticeKinds.ResultArchived => CloudNoticeKind.ResultArchived,
            NoticeKinds.ResultReceived => CloudNoticeKind.ResultReceived,
            NoticeKinds.ResultGivenAway => CloudNoticeKind.ResultGivenAway,
            NoticeKinds.Announcement => CloudNoticeKind.Announcement,
            _ => CloudNoticeKind.Other,
        },
        notice.CreatedAt,
        notice.Read,
        notice.Actor,
        notice.Title,
        notice.SubjectId,
        notice.Approved);
}
