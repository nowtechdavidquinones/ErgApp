using ErgApp.Contracts.V1.Inbox;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Inbox;
using ErgApp.Server.Domain.Inbox;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>My inbox: what happened that concerns me (a new WOD, someone got ahead of me, a like, someone joined my contest, a coach decided on my result).</summary>
internal static class NoticeEndpoints
{
    private const int DefaultPage = 30;

    public static IEndpointRouteBuilder MapNoticeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder notices = endpoints.MapGroup("/v1/me/notices").WithTags("Me");

        notices.MapGet("/", async (DateTimeOffset? before, int? take, HttpContext context, MyNotices mine, CancellationToken cancellationToken) =>
        {
            Outcome<NoticePage> outcome = await mine.ListAsync(context.Caller(), before, take ?? DefaultPage, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            NoticePage page = outcome.Value!;
            return Http.Ok(new NoticesPageResponse([.. page.Items.Select(ToResponse)], page.Unread, page.Next));
        });

        notices.MapPost("/read", async (HttpContext context, MyNotices mine, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await mine.ReadAllAsync(context.Caller(), cancellationToken)));

        return endpoints;
    }

    private static NoticeResponse ToResponse(NoticeEntry entry) => new(
        entry.Notice.Id,
        entry.Notice.Kind switch
        {
            NoticeKind.WodPublished => NoticeKinds.WodPublished,
            NoticeKind.Beaten => NoticeKinds.Beaten,
            NoticeKind.Liked => NoticeKinds.Liked,
            NoticeKind.ContestJoined => NoticeKinds.ContestJoined,
            NoticeKind.ResultArchived => NoticeKinds.ResultArchived,
            NoticeKind.ResultReceived => NoticeKinds.ResultReceived,
            NoticeKind.ResultGivenAway => NoticeKinds.ResultGivenAway,
            NoticeKind.Announcement => NoticeKinds.Announcement,
            _ => NoticeKinds.ResultReviewed,
        },
        entry.Notice.CreatedAt,
        entry.Notice.IsRead,
        entry.ActorName,
        entry.Notice.Title,
        entry.Notice.BoxId,
        entry.Notice.SubjectId,
        entry.Notice.Approved);
}
