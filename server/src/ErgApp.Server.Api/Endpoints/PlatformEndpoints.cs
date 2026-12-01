using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Platform;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// The platform admin's actions: accounts, boxes and platform admins, never what happens inside a box. To anyone else
/// these addresses do not exist (not found), checked from the database on every request.
/// </summary>
internal static class PlatformEndpoints
{
    public static IEndpointRouteBuilder MapPlatformEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder platform = endpoints.MapGroup("/v1/platform").WithTags("Platform");
        MapAccounts(platform.MapGroup("/accounts"));
        MapBoxes(platform.MapGroup("/boxes"));
        MapAdmins(platform.MapGroup("/admins"));
        return endpoints;
    }

    private static void MapAccounts(RouteGroupBuilder accounts)
    {
        accounts.MapGet("/", async (string? email, HttpContext context, PlatformSecurity security, CancellationToken cancellationToken) =>
        {
            Outcome<PlatformAccountView> outcome = await security.FindAsync(context.Caller(), email, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            PlatformAccountView view = outcome.Value!;
            return Results.Ok(new PlatformAccountResponse(view.Id, view.Email, view.DisplayName, view.IsBlocked, view.IsPlatformAdmin, view.LockedUntil, view.CreatedAt));
        });

        accounts.MapPost("/{userId:guid}/block", async (Guid userId, PlatformActionRequest request, HttpContext context, PlatformSecurity security, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await security.BlockAsync(context.Caller(), userId, request.Reason, cancellationToken)));

        accounts.MapPost("/{userId:guid}/unblock", async (Guid userId, PlatformActionRequest request, HttpContext context, PlatformSecurity security, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await security.UnblockAsync(context.Caller(), userId, request.Reason, cancellationToken)));

        accounts.MapPost("/{userId:guid}/revoke-sessions", async (Guid userId, PlatformActionRequest request, HttpContext context, PlatformSecurity security, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await security.RevokeSessionsAsync(context.Caller(), userId, request.Reason, cancellationToken)));

        accounts.MapPost("/{userId:guid}/reset-password", async (Guid userId, PlatformActionRequest request, HttpContext context, PlatformSecurity security, CancellationToken cancellationToken) =>
        {
            Outcome<string> outcome = await security.ResetPasswordAsync(context.Caller(), userId, request.Reason, cancellationToken);
            return outcome.Succeeded ? Results.Ok(new TemporaryPasswordResponse(outcome.Value!)) : Problems.For(outcome.Error!.Value);
        }).RequireRateLimiting(AccountEndpoints.CredentialsLimit);
    }

    private static void MapBoxes(RouteGroupBuilder boxes)
    {
        boxes.MapGet("/", async (HttpContext context, PlatformBoxes platformBoxes, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<PlatformBoxView>> outcome = await platformBoxes.ListAsync(context.Caller(), cancellationToken);
            return outcome.Succeeded
                ? Results.Ok<IReadOnlyList<PlatformBoxResponse>>([.. outcome.Value!.Select(box =>
                    new PlatformBoxResponse(box.Id, box.Name, box.MemberCount, box.ManagerEmails, box.IsSuspended, box.CreatedAt))])
                : Problems.For(outcome.Error!.Value);
        });

        boxes.MapPost("/", async (CreatePlatformBoxRequest request, HttpContext context, PlatformBoxes platformBoxes, CancellationToken cancellationToken) =>
        {
            Outcome<CreatedBox> outcome = await platformBoxes.CreateAsync(context.Caller(), request.Name, request.ManagerEmail, request.ManagerName, request.Reason, cancellationToken);
            return outcome.Succeeded
                ? Results.Ok(new CreatedPlatformBoxResponse(outcome.Value!.BoxId, outcome.Value.Name, outcome.Value.ManagerEmail, outcome.Value.TemporaryPassword))
                : Problems.For(outcome.Error!.Value);
        });

        boxes.MapPost("/{boxId:guid}/managers", async (Guid boxId, AssignManagerRequest request, HttpContext context, PlatformBoxes platformBoxes, CancellationToken cancellationToken) =>
        {
            Outcome<NewOrExisting> outcome = await platformBoxes.AssignManagerAsync(context.Caller(), boxId, request.Email, request.DisplayName, request.Reason, cancellationToken);
            return outcome.Succeeded
                ? Results.Ok(new AssignedManagerResponse(outcome.Value!.Account.Id, outcome.Value.Account.Email.Value, outcome.Value.TemporaryPassword))
                : Problems.For(outcome.Error!.Value);
        });

        boxes.MapPost("/{boxId:guid}/suspend", async (Guid boxId, PlatformActionRequest request, HttpContext context, PlatformBoxes platformBoxes, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await platformBoxes.SuspendAsync(context.Caller(), boxId, request.Reason, cancellationToken)));

        boxes.MapPost("/{boxId:guid}/reactivate", async (Guid boxId, PlatformActionRequest request, HttpContext context, PlatformBoxes platformBoxes, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await platformBoxes.ReactivateAsync(context.Caller(), boxId, request.Reason, cancellationToken)));
    }

    private static void MapAdmins(RouteGroupBuilder admins)
    {
        admins.MapGet("/", async (HttpContext context, PlatformAdmins platformAdmins, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<PlatformAdminView>> outcome = await platformAdmins.ListAsync(context.Caller(), cancellationToken);
            return outcome.Succeeded
                ? Results.Ok<IReadOnlyList<PlatformAdminResponse>>([.. outcome.Value!.Select(admin => new PlatformAdminResponse(admin.Id, admin.Email, admin.DisplayName))])
                : Problems.For(outcome.Error!.Value);
        });

        admins.MapPost("/", async (GrantPlatformAdminRequest request, HttpContext context, PlatformAdmins platformAdmins, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await platformAdmins.GrantAsync(context.Caller(), request.Email, request.Reason, cancellationToken)));

        admins.MapPost("/{userId:guid}/revoke", async (Guid userId, PlatformActionRequest request, HttpContext context, PlatformAdmins platformAdmins, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await platformAdmins.RevokeAsync(context.Caller(), userId, request.Reason, cancellationToken)));
    }
}
