using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// The sign-in of the coach's web panel. Only coaches and managers of a box in use, or platform admins, get in. The
/// long session lives in a cookie the page's code cannot read (HttpOnly, Secure, SameSite=Strict); the page keeps only
/// the short access token, in memory. Renewing or leaving needs the web's own header, which only the panel's origin
/// may send (CORS), so another site cannot do it for the user.
/// </summary>
internal static class WebEndpoints
{
    public const string CookieName = "__Host-splitbox-web";
    public const string HeaderName = "X-Splitbox-Web";
    public const string CorsPolicy = "web";
    private const string Device = "Web";

    public static IEndpointRouteBuilder MapWebEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder web = endpoints.MapGroup("/v1/web").WithTags("Web").RequireCors(CorsPolicy);

        web.MapPost("/sign-in", async (Contracts.V1.Accounts.WebSignInRequest request, HttpContext context, SignIn signIn, MyAccount account, MySessions sessions, CancellationToken cancellationToken) =>
            {
                if (!FromThePanel(context))
                {
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }

                Outcome<SignedIn> outcome = await signIn.ExecuteAsync(request.Email, request.Password, context.Client(Device), cancellationToken);
                return await AnswerAsync(outcome, context, account, sessions, cancellationToken);
            })
            .AllowAnonymous()
            .RequireRateLimiting(AccountEndpoints.CredentialsLimit);

        web.MapPost("/refresh", async (HttpContext context, RefreshSession refresh, MyAccount account, MySessions sessions, CancellationToken cancellationToken) =>
            {
                if (!FromThePanel(context) || !context.Request.Cookies.TryGetValue(CookieName, out string? token) || string.IsNullOrEmpty(token))
                {
                    Forget(context);
                    return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Not signed in.", extensions: new Dictionary<string, object?> { ["code"] = Contracts.V1.Accounts.ErrorCodes.InvalidRefreshToken });
                }

                Outcome<SignedIn> outcome = await refresh.ExecuteAsync(token, context.Client(Device), cancellationToken);
                return await AnswerAsync(outcome, context, account, sessions, cancellationToken);
            })
            .AllowAnonymous()
            .RequireRateLimiting(AccountEndpoints.RefreshLimit);

        // Changing the password (the temporary one too) closes every session and opens a new one: its cookie, here.
        web.MapPut("/password", async (Contracts.V1.Accounts.ChangePasswordRequest request, HttpContext context, ChangePassword change, MyAccount account, MySessions sessions, CancellationToken cancellationToken) =>
            {
                if (!FromThePanel(context))
                {
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }

                Outcome<SignedIn> outcome = await change.ExecuteAsync(context.Caller(), request.CurrentPassword, request.NewPassword, cancellationToken);
                return await AnswerAsync(outcome, context, account, sessions, cancellationToken);
            })
            .RequireRateLimiting(AccountEndpoints.CredentialsLimit);

        web.MapPost("/sign-out", async (HttpContext context, MySessions sessions, CancellationToken cancellationToken) =>
            {
                if (!FromThePanel(context))
                {
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }

                Caller caller = context.Caller();
                await sessions.RevokeAsync(caller, caller.SessionId, cancellationToken);
                Forget(context);
                return Results.NoContent();
            });

        return endpoints;
    }

    /// <summary>Only the panel sends this header, and a browser lets only the panel's origin send it to the API.</summary>
    private static bool FromThePanel(HttpContext context) => context.Request.Headers[HeaderName] == "1";

    private static async Task<IResult> AnswerAsync(Outcome<SignedIn> outcome, HttpContext context, MyAccount account, MySessions sessions, CancellationToken cancellationToken)
    {
        if (!outcome.Succeeded)
        {
            Forget(context);
            return Problems.For(outcome.Error!.Value, outcome.Details);
        }

        SignedIn signedIn = outcome.Value!;
        Caller caller = new(signedIn.UserId, signedIn.SessionId, context.Client(Device));
        Outcome<AccountView> who = await account.ExecuteAsync(caller, cancellationToken);
        if (!who.Succeeded || !IsStaff(who.Value!))
        {
            await sessions.RevokeAsync(caller, signedIn.SessionId, cancellationToken);
            Forget(context);
            return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The web panel is for coaches and managers.", extensions: new Dictionary<string, object?> { ["code"] = Contracts.V1.Accounts.ErrorCodes.WebStaffOnly });
        }

        context.Response.Cookies.Append(CookieName, signedIn.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
            MaxAge = TimeSpan.FromDays(14),
        });
        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new Contracts.V1.Accounts.WebSessionResponse(signedIn.AccessToken, signedIn.AccessTokenExpiresAt, signedIn.MustChangePassword));
    }

    /// <summary>Coaches or manages a box that is in use, or keeps the platform.</summary>
    internal static bool IsStaff(AccountView account)
        => account.IsPlatformAdmin || account.Boxes.Any(box => !box.IsSuspended && !box.BoxIsSuspended && !box.IsPending
            && (box.Permissions.HasFlag(BoxPermissions.Coach) || box.Permissions.HasFlag(BoxPermissions.Manage)));

    private static void Forget(HttpContext context)
        => context.Response.Cookies.Delete(CookieName, new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/" });
}
