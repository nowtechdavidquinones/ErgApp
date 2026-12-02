using ErgApp.Contracts.V1.Platform;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Platform;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Platform;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// The copies' destination: platform admins see it (never its secret) and change it; the copies' container fetches it
/// and reports each copy through routes that answer only on the stack's internal port and with its token. Anyone else,
/// on any port, finds nothing there.
/// </summary>
internal static class BackupEndpoints
{
    public const string TokenHeader = "X-Backup-Token";

    public static IEndpointRouteBuilder MapBackupEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder platform = endpoints.MapGroup("/v1/platform/backup").WithTags("Platform");

        platform.MapGet("/", async (HttpContext context, BackupConfiguration backups, CancellationToken cancellationToken) =>
        {
            Outcome<BackupSettings> outcome = await backups.GetAsync(context.Caller(), cancellationToken);
            return outcome.Succeeded ? Http.Ok(ToResponse(outcome.Value!)) : Problems.For(outcome.Error!.Value);
        });

        platform.MapPut("/", async (BackupSettingsRequest? request, HttpContext context, PlatformAccess access, BackupConfiguration backups, CancellationToken cancellationToken) =>
        {
            Outcome<UserAccount> admin = await access.RequireAsync(context.Caller(), cancellationToken);
            if (!admin.Succeeded)
            {
                return Problems.For(admin.Error!.Value);
            }

            if (request is null)
            {
                return Problems.For(AccountError.InvalidBackupSettings);
            }

            BackupSettingsInput input = new(request.Enabled, ToDestination(request.Destination), request.Address, request.User, request.Path, request.Region, request.KeepDays);
            Outcome<BackupSettings> outcome = await backups.SaveAsync(context.Caller(), input, request.Secret, request.Reason, cancellationToken);
            return outcome.Succeeded ? Http.Ok(ToResponse(outcome.Value!)) : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        RouteGroupBuilder internalRoutes = endpoints.MapGroup("/internal/backup").AllowAnonymous().DisableRateLimiting().ExcludeFromDescription().AddEndpointFilter(OnlyTheCopiesContainer);

        internalRoutes.MapGet("/", async (BackupConfiguration backups, CancellationToken cancellationToken) =>
            await backups.ForBackupAsync(cancellationToken) is BackupRemote remote
                ? Http.Ok(new BackupRemoteResponse(FromDestination(remote.Destination), remote.Address, remote.User, remote.Secret, remote.Path, remote.Region, remote.KeepDays))
                : Http.NoContent());

        internalRoutes.MapPost("/report", async (BackupReportRequest request, BackupConfiguration backups, CancellationToken cancellationToken) =>
        {
            await backups.ReportAsync(request.Succeeded, request.Bytes, request.Message, cancellationToken);
            return Http.NoContent();
        });

        return endpoints;
    }

    /// <summary>The internal routes exist only on the internal port, and only for the token the stack made.</summary>
    private static async ValueTask<object?> OnlyTheCopiesContainer(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        HttpContext context = invocation.HttpContext;
        BackupGate gate = context.RequestServices.GetRequiredService<BackupGate>();
        return await gate.LetsInAsync(context.Connection.LocalPort, context.Request.Headers[TokenHeader].ToString(), context.RequestAborted)
            ? await next(invocation)
            : Http.NotFound();
    }

    private static BackupSettingsResponse ToResponse(BackupSettings settings) => new(
        settings.IsEnabled,
        FromDestination(settings.Destination),
        settings.Address,
        settings.User,
        settings.ProtectedSecret is not null,
        settings.Path,
        settings.Region,
        settings.KeepDays,
        settings.UpdatedAt,
        settings.LastAttemptAt,
        settings.LastSuccessAt,
        settings.LastMessage,
        settings.LastBytes);

    private static BackupDestination ToDestination(string? destination) => destination switch
    {
        BackupDestinations.WebDav => BackupDestination.WebDav,
        BackupDestinations.S3 => BackupDestination.S3,
        BackupDestinations.Sftp => BackupDestination.Sftp,
        _ => (BackupDestination)(-1),
    };

    private static string FromDestination(BackupDestination destination) => destination switch
    {
        BackupDestination.S3 => BackupDestinations.S3,
        BackupDestination.Sftp => BackupDestinations.Sftp,
        _ => BackupDestinations.WebDav,
    };
}
