using ErgApp.Contracts.V1.Announcements;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Announcements;
using ErgApp.Server.Domain.Announcements;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>A box's announcements. Members read the ones still up; coaches put them up, change them and take them down.</summary>
internal static class AnnouncementEndpoints
{
    public static IEndpointRouteBuilder MapAnnouncementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder announcements = endpoints.MapGroup("/v1/boxes/{boxId:guid}/announcements").WithTags("Announcements");

        announcements.MapGet("/", async (Guid boxId, bool? all, HttpContext context, BoxAnnouncements box, TimeProvider timeProvider, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<Announcement>> outcome = await box.ListAsync(context.Caller(), boxId, all == true, cancellationToken);
            DateTimeOffset now = timeProvider.GetUtcNow();
            return outcome.Succeeded
                ? Http.Ok<IReadOnlyList<AnnouncementResponse>>([.. outcome.Value!.Select(announcement => ToResponse(announcement, now))])
                : Problems.For(outcome.Error!.Value);
        });

        announcements.MapPost("/", async (Guid boxId, AnnouncementRequest request, HttpContext context, BoxAnnouncements box, TimeProvider timeProvider, CancellationToken cancellationToken) =>
        {
            Outcome<Announcement> outcome = await box.PostAsync(context.Caller(), boxId, ToInput(request), cancellationToken);
            return outcome.Succeeded
                ? Http.Created($"/v1/boxes/{boxId}/announcements/{outcome.Value!.Id}", ToResponse(outcome.Value, timeProvider.GetUtcNow()))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        announcements.MapPut("/{announcementId:guid}", async (Guid boxId, Guid announcementId, AnnouncementRequest request, HttpContext context, BoxAnnouncements box, TimeProvider timeProvider, CancellationToken cancellationToken) =>
        {
            Outcome<Announcement> outcome = await box.ChangeAsync(context.Caller(), boxId, announcementId, ToInput(request), cancellationToken);
            return outcome.Succeeded ? Http.Ok(ToResponse(outcome.Value!, timeProvider.GetUtcNow())) : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        announcements.MapDelete("/{announcementId:guid}", async (Guid boxId, Guid announcementId, HttpContext context, BoxAnnouncements box, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await box.DeleteAsync(context.Caller(), boxId, announcementId, cancellationToken)));

        return endpoints;
    }

    private static AnnouncementInput ToInput(AnnouncementRequest request) => new(request.Title ?? string.Empty, request.Text, request.ExpiresAt);

    private static AnnouncementResponse ToResponse(Announcement announcement, DateTimeOffset now) => new(
        announcement.Id,
        announcement.BoxId,
        announcement.Title,
        announcement.Text,
        announcement.ExpiresAt,
        announcement.CreatedAt,
        announcement.IsShownAt(now));
}
