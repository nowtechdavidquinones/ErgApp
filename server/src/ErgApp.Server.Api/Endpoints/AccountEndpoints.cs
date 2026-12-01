using ErgApp.Contracts.V1.Accounts;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Api.Endpoints;

internal static class AccountEndpoints
{
    public const string CredentialsLimit = "credentials";
    public const string RefreshLimit = "refresh";

    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder auth = endpoints.MapGroup("/v1/auth").WithTags("Auth");

        auth.MapPost("/sign-in", async (SignInRequest request, HttpContext context, SignIn signIn, CancellationToken cancellationToken) =>
                Tokens(await signIn.ExecuteAsync(request.Email, request.Password, context.Client(request.Device), cancellationToken)))
            .AllowAnonymous()
            .RequireRateLimiting(CredentialsLimit);

        auth.MapPost("/refresh", async (RefreshRequest request, HttpContext context, RefreshSession refresh, CancellationToken cancellationToken) =>
                Tokens(await refresh.ExecuteAsync(request.RefreshToken, context.Client(), cancellationToken)))
            .AllowAnonymous()
            .RequireRateLimiting(RefreshLimit);

        auth.MapPost("/register", async (RegisterRequest request, HttpContext context, Register register, CancellationToken cancellationToken) =>
                Tokens(await register.ExecuteAsync(request.Email, request.DisplayName, request.Password, context.Client(request.Device), cancellationToken)))
            .AllowAnonymous()
            .RequireRateLimiting(CredentialsLimit);

        auth.MapPost("/sign-out", async (HttpContext context, MySessions sessions, CancellationToken cancellationToken) =>
            Done(await sessions.SignOutAsync(context.Caller(), cancellationToken)));

        auth.MapGet("/sessions", async (HttpContext context, MySessions sessions, CancellationToken cancellationToken) =>
        {
            IReadOnlyList<SessionView> mine = await sessions.ListAsync(context.Caller(), cancellationToken);
            return Results.Ok<IReadOnlyList<SessionResponse>>([.. mine.Select(session =>
                new SessionResponse(session.Id, session.Device, session.CreatedAt, session.LastUsedAt, session.IsCurrent))]);
        });

        auth.MapDelete("/sessions/{sessionId:guid}", async (Guid sessionId, HttpContext context, MySessions sessions, CancellationToken cancellationToken) =>
            Done(await sessions.RevokeAsync(context.Caller(), sessionId, cancellationToken)));

        auth.MapPost("/sessions/revoke-all", async (RevokeAllSessionsRequest request, HttpContext context, MySessions sessions, CancellationToken cancellationToken) =>
                Done(await sessions.RevokeAllAsync(context.Caller(), request.Password, cancellationToken)))
            .RequireRateLimiting(CredentialsLimit);

        RouteGroupBuilder me = endpoints.MapGroup("/v1/me").WithTags("Me");

        me.MapGet("/", async (HttpContext context, MyAccount account, CancellationToken cancellationToken) =>
        {
            Outcome<AccountView> outcome = await account.ExecuteAsync(context.Caller(), cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            AccountView view = outcome.Value!;
            return Results.Ok(new AccountResponse(
                view.Id,
                view.Email,
                view.DisplayName,
                view.MustChangePassword,
                view.IsPlatformAdmin,
                [.. view.Boxes.Select(box => new BoxMembershipResponse(box.BoxId, box.Name, RoleNames.Of(box.Role)))]));
        });

        me.MapPut("/password", async (ChangePasswordRequest request, HttpContext context, ChangePassword change, CancellationToken cancellationToken) =>
                Tokens(await change.ExecuteAsync(context.Caller(), request.CurrentPassword, request.NewPassword, cancellationToken)))
            .RequireRateLimiting(CredentialsLimit);

        endpoints.MapPost("/v1/boxes/{boxId:guid}/members", async (Guid boxId, CreateMemberRequest request, HttpContext context, CreateBoxAccount create, CancellationToken cancellationToken) =>
            {
                if (!RoleNames.TryParse(request.Role, out BoxRole role))
                {
                    return Problems.Code(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRole);
                }

                Outcome<CreatedAccount> outcome = await create.ExecuteAsync(context.Caller(), boxId, request.Email, request.DisplayName, role, cancellationToken);
                return outcome.Succeeded
                    ? Results.Ok(new CreatedMemberResponse(outcome.Value!.UserId, outcome.Value.Email, outcome.Value.TemporaryPassword))
                    : Problems.For(outcome.Error!.Value, outcome.Details);
            })
            .WithTags("Boxes");

        return endpoints;
    }

    private static IResult Tokens(Outcome<SignedIn> outcome)
    {
        if (!outcome.Succeeded)
        {
            return Problems.For(outcome.Error!.Value, outcome.Details);
        }

        SignedIn signedIn = outcome.Value!;
        return Results.Ok(new TokensResponse(signedIn.AccessToken, signedIn.AccessTokenExpiresAt, signedIn.RefreshToken, signedIn.SessionId, signedIn.MustChangePassword));
    }

    internal static IResult Done(Outcome<bool> outcome) => outcome.Succeeded ? Results.NoContent() : Problems.For(outcome.Error!.Value);
}

internal static class RoleNames
{
    public static string Of(BoxRole role) => role switch
    {
        BoxRole.Coach => BoxRoles.Coach,
        BoxRole.Admin => BoxRoles.Admin,
        _ => BoxRoles.Athlete,
    };

    public static bool TryParse(string? text, out BoxRole role)
    {
        (bool known, role) = text switch
        {
            BoxRoles.Athlete => (true, BoxRole.Athlete),
            BoxRoles.Coach => (true, BoxRole.Coach),
            BoxRoles.Admin => (true, BoxRole.Admin),
            _ => (false, BoxRole.Athlete),
        };
        return known;
    }
}
