using ErgApp.Contracts.V1.Platform;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Platform;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>The platform admin's security actions. To anyone else these addresses do not exist.</summary>
internal static class PlatformEndpoints
{
    public static IEndpointRouteBuilder MapPlatformEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder platform = endpoints.MapGroup("/v1/platform/accounts").WithTags("Platform");

        platform.MapGet("/", async (string? email, HttpContext context, PlatformSecurity security, CancellationToken cancellationToken) =>
        {
            Outcome<PlatformAccountView> outcome = await security.FindAsync(context.Caller(), email, cancellationToken);
            return outcome.Succeeded
                ? Results.Ok(new PlatformAccountResponse(outcome.Value!.Id, outcome.Value.Email, outcome.Value.DisplayName, outcome.Value.IsBlocked, outcome.Value.LockedUntil, outcome.Value.CreatedAt))
                : Problems.For(outcome.Error!.Value);
        });

        platform.MapPost("/{userId:guid}/block", async (Guid userId, PlatformActionRequest request, HttpContext context, PlatformSecurity security, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await security.BlockAsync(context.Caller(), userId, request.Reason, cancellationToken)));

        platform.MapPost("/{userId:guid}/unblock", async (Guid userId, PlatformActionRequest request, HttpContext context, PlatformSecurity security, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await security.UnblockAsync(context.Caller(), userId, request.Reason, cancellationToken)));

        platform.MapPost("/{userId:guid}/revoke-sessions", async (Guid userId, PlatformActionRequest request, HttpContext context, PlatformSecurity security, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await security.RevokeSessionsAsync(context.Caller(), userId, request.Reason, cancellationToken)));

        return endpoints;
    }
}
