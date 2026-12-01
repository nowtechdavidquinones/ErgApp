using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Api.Endpoints;

internal static class BoxEndpoints
{
    public static IEndpointRouteBuilder MapBoxEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder box = endpoints.MapGroup("/v1/boxes/{boxId:guid}").WithTags("Boxes");

        box.MapGet("/", async (Guid boxId, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
        {
            Outcome<BoxView> outcome = await manage.DetailsAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded
                ? Results.Ok(new BoxResponse(outcome.Value!.Id, outcome.Value.Name, RoleNames.Of(outcome.Value.MyRole), outcome.Value.MemberCount, outcome.Value.CreatedAt))
                : Problems.For(outcome.Error!.Value);
        });

        box.MapPut("/", async (Guid boxId, RenameBoxRequest request, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.RenameAsync(context.Caller(), boxId, request.Name, cancellationToken)));

        box.MapGet("/members", async (Guid boxId, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<MemberView>> outcome = await manage.MembersAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded
                ? Results.Ok<IReadOnlyList<MemberResponse>>([.. outcome.Value!.Select(member =>
                    new MemberResponse(member.UserId, member.DisplayName, member.Email, RoleNames.Of(member.Role), member.JoinedAt))])
                : Problems.For(outcome.Error!.Value);
        });

        box.MapPut("/members/{userId:guid}/role", async (Guid boxId, Guid userId, ChangeRoleRequest request, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            RoleNames.TryParse(request.Role, out BoxRole role)
                ? AccountEndpoints.Done(await manage.ChangeRoleAsync(context.Caller(), boxId, userId, role, cancellationToken))
                : Problems.Code(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRole));

        box.MapDelete("/members/{userId:guid}", async (Guid boxId, Guid userId, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.RemoveAsync(context.Caller(), boxId, userId, cancellationToken)));

        return endpoints;
    }
}
