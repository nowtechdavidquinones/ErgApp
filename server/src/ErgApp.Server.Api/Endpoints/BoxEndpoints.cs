using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// A box's own management. The endpoints only translate: who may do what is decided by the use cases, from the
/// database, on every request (a box the caller is not in does not exist for them).
/// </summary>
internal static class BoxEndpoints
{
    public static IEndpointRouteBuilder MapBoxEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder box = endpoints.MapGroup("/v1/boxes/{boxId:guid}").WithTags("Boxes");

        box.MapGet("/", async (Guid boxId, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
        {
            Outcome<BoxView> outcome = await manage.DetailsAsync(context.Caller(), boxId, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            BoxView view = outcome.Value!;
            return Results.Ok(new BoxResponse(view.Id, view.Name, view.MyPermissions.HasFlag(BoxPermissions.Manage), view.MyPermissions.HasFlag(BoxPermissions.Coach), view.MemberCount, view.CreatedAt, view.TimeZone, view.HidesRankingsByDefault, view.AgeLimits));
        });

        box.MapPut("/", async (Guid boxId, RenameBoxRequest request, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.RenameAsync(context.Caller(), boxId, request.Name, cancellationToken)));

        box.MapPut("/time-zone", async (Guid boxId, ChangeTimeZoneRequest request, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.ChangeTimeZoneAsync(context.Caller(), boxId, request.TimeZone, cancellationToken)));

        box.MapPut("/ranking-default", async (Guid boxId, RankingDefaultRequest request, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.ChangeRankingDefaultAsync(context.Caller(), boxId, request.HideRankings, cancellationToken)));

        box.MapPut("/age-groups", async (Guid boxId, AgeGroupsRequest request, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.ChangeAgeBandsAsync(context.Caller(), boxId, request.Limits, cancellationToken)));

        box.MapGet("/members", async (Guid boxId, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<MemberView>> outcome = await manage.MembersAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded
                ? Results.Ok<IReadOnlyList<MemberResponse>>([.. outcome.Value!.Select(member => new MemberResponse(
                    member.UserId,
                    member.DisplayName,
                    member.Email,
                    member.Permissions.HasFlag(BoxPermissions.Manage),
                    member.Permissions.HasFlag(BoxPermissions.Coach),
                    member.IsSuspended,
                    member.JoinedAt,
                    member.IsPending))])
                : Problems.For(outcome.Error!.Value);
        });

        box.MapPost("/members", async (Guid boxId, CreateMemberRequest request, HttpContext context, CreateBoxAccount create, CancellationToken cancellationToken) =>
        {
            Outcome<CreatedAccount> outcome = await create.ExecuteAsync(context.Caller(), boxId, request.Email, request.DisplayName, Permissions(request.CanManage, request.IsCoach), cancellationToken);
            return outcome.Succeeded
                ? Results.Ok(new CreatedMemberResponse(outcome.Value!.UserId, outcome.Value.Email, outcome.Value.TemporaryPassword))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        box.MapGet("/join-code", async (Guid boxId, HttpContext context, BoxJoining joining, CancellationToken cancellationToken) =>
        {
            Outcome<string?> outcome = await joining.CodeAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded ? Results.Ok(new JoinCodeResponse(outcome.Value)) : Problems.For(outcome.Error!.Value);
        });

        box.MapPost("/join-code", async (Guid boxId, HttpContext context, BoxJoining joining, CancellationToken cancellationToken) =>
        {
            Outcome<string> outcome = await joining.NewCodeAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded ? Results.Ok(new JoinCodeResponse(outcome.Value)) : Problems.For(outcome.Error!.Value);
        });

        box.MapDelete("/join-code", async (Guid boxId, HttpContext context, BoxJoining joining, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await joining.CloseAsync(context.Caller(), boxId, cancellationToken)));

        box.MapPost("/members/{userId:guid}/accept", async (Guid boxId, Guid userId, HttpContext context, BoxJoining joining, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await joining.AcceptAsync(context.Caller(), boxId, userId, cancellationToken)));

        box.MapPut("/members/{userId:guid}/permissions", async (Guid boxId, Guid userId, ChangePermissionsRequest request, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.ChangePermissionsAsync(context.Caller(), boxId, userId, Permissions(request.CanManage, request.IsCoach), cancellationToken)));

        box.MapPost("/members/{userId:guid}/suspend", async (Guid boxId, Guid userId, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.SuspendAsync(context.Caller(), boxId, userId, cancellationToken)));

        box.MapPost("/members/{userId:guid}/reactivate", async (Guid boxId, Guid userId, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.ReactivateAsync(context.Caller(), boxId, userId, cancellationToken)));

        box.MapPost("/members/{userId:guid}/reset-password", async (Guid boxId, Guid userId, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
        {
            Outcome<string> outcome = await manage.ResetPasswordAsync(context.Caller(), boxId, userId, cancellationToken);
            return outcome.Succeeded ? Results.Ok(new TemporaryPasswordResponse(outcome.Value!)) : Problems.For(outcome.Error!.Value);
        }).RequireRateLimiting(AccountEndpoints.CredentialsLimit);

        box.MapDelete("/members/{userId:guid}", async (Guid boxId, Guid userId, HttpContext context, ManageBox manage, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await manage.RemoveAsync(context.Caller(), boxId, userId, cancellationToken)));

        return endpoints;
    }

    private static BoxPermissions Permissions(bool canManage, bool isCoach)
        => (canManage ? BoxPermissions.Manage : BoxPermissions.None) | (isCoach ? BoxPermissions.Coach : BoxPermissions.None);
}
