using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Athletes;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Athletes;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Push;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Inbox;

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

        auth.MapPost("/join", async (JoinSignUpRequest request, HttpContext context, BoxJoining joining, CancellationToken cancellationToken) =>
                Tokens(await joining.SignUpAsync(request.Code, request.Email, request.DisplayName, request.Password, context.Client(request.Device), cancellationToken)))
            .AllowAnonymous()
            .RequireRateLimiting(CredentialsLimit);

        auth.MapPost("/forgot-password", async (ForgotPasswordRequest request, HttpContext context, PasswordResetByEmail reset, CancellationToken cancellationToken) =>
            {
                Outcome<bool> outcome = await reset.RequestCodeAsync(request.Email, context.Client(), cancellationToken);
                return outcome.Succeeded ? Results.Accepted() : Problems.For(outcome.Error!.Value);
            })
            .AllowAnonymous()
            .RequireRateLimiting(CredentialsLimit);

        auth.MapPost("/reset-password", async (ResetPasswordRequest request, HttpContext context, PasswordResetByEmail reset, CancellationToken cancellationToken) =>
                Done(await reset.ResetAsync(request.Email, request.Code, request.NewPassword, context.Client(), cancellationToken)))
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
                [.. view.Boxes.Select(box => new BoxMembershipResponse(
                    box.BoxId,
                    box.Name,
                    box.Permissions.HasFlag(BoxPermissions.Manage),
                    box.Permissions.HasFlag(BoxPermissions.Coach),
                    box.IsSuspended,
                    box.BoxIsSuspended,
                    box.IsPending))]));
        });

        me.MapPost("/boxes/join", async (JoinBoxRequest request, HttpContext context, BoxJoining joining, CancellationToken cancellationToken) =>
        {
            Outcome<JoinedBox> outcome = await joining.JoinAsync(context.Caller(), request.Code, cancellationToken);
            return outcome.Succeeded
                ? Results.Ok(new JoinedBoxResponse(outcome.Value!.BoxId, outcome.Value.Name, outcome.Value.IsPending))
                : Problems.For(outcome.Error!.Value);
        }).RequireRateLimiting(CredentialsLimit);

        me.MapGet("/export", async (HttpContext context, MyData data, CancellationToken cancellationToken) =>
        {
            Outcome<DataExport> outcome = await data.ExportAsync(context.Caller(), cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            DataExport export = outcome.Value!;
            return Results.Ok(new DataExportResponse(
                new ExportedAccountResponse(export.User.Id, export.User.Email.Value, export.User.DisplayName, export.User.CreatedAt),
                export.Profile is null ? null : AthleteMapping.ToDto(export.Profile),
                [.. export.Boxes.Select(box => new ExportedBoxResponse(
                    box.Box.Id,
                    box.Box.Name,
                    box.Membership.Has(BoxPermissions.Manage),
                    box.Membership.Has(BoxPermissions.Coach),
                    box.Membership.IsSuspended,
                    box.Membership.JoinedAt))],
                [.. export.Sessions.Select(session => new SessionResponse(session.Id, session.DeviceName, session.CreatedAt, session.LastUsedAt, session.Id == context.Caller().SessionId))],
                [.. export.Results.Select(result => ResultMapping.ToResponse(result, export.User.DisplayName))],
                export.ExportedAt));
        });

        me.MapPost("/delete", async (DeleteAccountRequest request, HttpContext context, MyData data, CancellationToken cancellationToken) =>
                Done(await data.ForgetMeAsync(context.Caller(), request.Password, cancellationToken)))
            .RequireRateLimiting(CredentialsLimit);

        me.MapGet("/profile", async (HttpContext context, MyProfile profile, CancellationToken cancellationToken) =>
        {
            Outcome<AthleteProfile> outcome = await profile.GetAsync(context.Caller(), cancellationToken);
            return outcome.Succeeded ? Results.Ok(AthleteMapping.ToDto(outcome.Value!)) : Problems.For(outcome.Error!.Value);
        });

        me.MapPut("/profile", async (AthleteProfileDto request, HttpContext context, MyProfile profile, CancellationToken cancellationToken) =>
        {
            Outcome<AthleteProfile> outcome = await profile.ChangeAsync(
                context.Caller(),
                AthleteMapping.ToSex(request.Sex),
                request.BirthYear,
                AthleteMapping.ToWeightClass(request.WeightClass),
                cancellationToken,
                request.Nickname);
            return outcome.Succeeded ? Results.Ok(AthleteMapping.ToDto(outcome.Value!)) : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        me.MapPut("/push", async (PushDeviceRequest? request, HttpContext context, MyPushDevice push, CancellationToken cancellationToken) =>
            Done(await push.RegisterAsync(context.Caller(), request?.Token, ToPushPlatform(request?.Platform), request?.Language, cancellationToken)));

        me.MapPost("/push/test", async (HttpContext context, MyPushDevice push, CancellationToken cancellationToken) =>
            {
                PushTest test = await push.TestAsync(context.Caller(), cancellationToken);
                return Results.Ok(new PushTestResponse(test.ServerReady, test.PhoneRegistered, test.Sent));
            })
            .RequireRateLimiting(LiveEndpoints.ScreenPairLimit); // A few per person and minute, like typing a screen's code.

        me.MapPost("/push/delete", async (HttpContext context, MyPushDevice push, CancellationToken cancellationToken) =>
            Done(await push.ForgetAsync(context.Caller(), cancellationToken)));

        me.MapPut("/password", async (ChangePasswordRequest request, HttpContext context, ChangePassword change, CancellationToken cancellationToken) =>
                Tokens(await change.ExecuteAsync(context.Caller(), request.CurrentPassword, request.NewPassword, cancellationToken)))
            .RequireRateLimiting(CredentialsLimit);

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

    private static PushPlatform? ToPushPlatform(string? platform) => platform switch
    {
        PushPlatforms.Android => PushPlatform.Android,
        PushPlatforms.Ios => PushPlatform.Ios,
        _ => null,
    };
}
