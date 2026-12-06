using System.Net;

using ErgApp.Contracts.V1.Concept2;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Concept2;
using ErgApp.Server.Domain.Concept2;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// The caller's Concept2 Logbook (<c>/v1/me/concept2</c>) and the page the Logbook sends the athlete back to. That page
/// is open (the browser that comes back has no Splitbox session): it trusts only the one-time state it carries.
/// </summary>
internal static class Concept2Endpoints
{
    public const string CallbackPath = "/v1/concept2/callback";
    public const string LinkLimit = "concept2-link";

    public static IEndpointRouteBuilder MapConcept2Endpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder mine = endpoints.MapGroup("/v1/me/concept2").WithTags("Concept2");

        mine.MapGet("/", async (HttpContext context, MyConcept2 logbook, CancellationToken cancellationToken)
            => Http.Ok(ToResponse(await logbook.StatusAsync(context.Caller(), cancellationToken))));

        mine.MapPost("/connect", async (Concept2ConnectRequest request, HttpContext context, MyConcept2 logbook, CancellationToken cancellationToken) =>
        {
            Outcome<Uri> outcome = await logbook.StartAsync(context.Caller(), request.TimeZone, cancellationToken);
            return outcome.Succeeded ? Http.Ok(new Concept2ConnectResponse(outcome.Value!)) : Problems.For(outcome.Error!.Value);
        }).RequireRateLimiting(LinkLimit);

        mine.MapPut("/", async (Concept2SettingsRequest request, HttpContext context, MyConcept2 logbook, CancellationToken cancellationToken) =>
        {
            Outcome<Concept2Status> outcome = await logbook.ChooseAsync(context.Caller(), request.UploadsAutomatically, cancellationToken);
            return outcome.Succeeded ? Http.Ok(ToResponse(outcome.Value!)) : Problems.For(outcome.Error!.Value);
        });

        mine.MapDelete("/", async (HttpContext context, MyConcept2 logbook, CancellationToken cancellationToken)
            => AccountEndpoints.Done(await logbook.UnlinkAsync(context.Caller(), cancellationToken)));

        mine.MapPost("/results/{resultId:guid}", async (Guid resultId, HttpContext context, MyConcept2 logbook, CancellationToken cancellationToken) =>
        {
            Outcome<Concept2Upload> outcome = await logbook.SendAsync(context.Caller(), resultId, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok(new Concept2UploadResponse(resultId, StateOf(outcome.Value!.State), outcome.Value.Error))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        endpoints.MapGet(CallbackPath, async (string? code, string? state, string? error, HttpContext context, MyConcept2 logbook, CancellationToken cancellationToken) =>
            {
                Outcome<Concept2Link>? outcome = string.IsNullOrEmpty(error) ? await logbook.CompleteAsync(code, state, context.Client("Concept2"), cancellationToken) : null;
                return Page(context, outcome?.Succeeded == true, outcome?.Value?.Username);
            })
            .AllowAnonymous()
            .RequireRateLimiting(LinkLimit)
            .ExcludeFromDescription();

        return endpoints;
    }

    internal static string StateOf(Concept2UploadState state) => state switch
    {
        Concept2UploadState.Uploaded => Concept2UploadStates.Uploaded,
        Concept2UploadState.AlreadyThere => Concept2UploadStates.AlreadyThere,
        Concept2UploadState.Refused => Concept2UploadStates.Refused,
        Concept2UploadState.GaveUp => Concept2UploadStates.GaveUp,
        Concept2UploadState.Skipped => Concept2UploadStates.Skipped,
        _ => Concept2UploadStates.Pending,
    };

    private static Concept2StatusResponse ToResponse(Concept2Status status) => new(
        status.IsAvailable,
        status.Link is not null,
        status.Link?.Username,
        status.Link?.UploadsAutomatically ?? false,
        status.Link?.NeedsReconnect ?? false,
        status.Link?.LinkedAt,
        status.Counts.Uploaded,
        status.Counts.Pending,
        status.Counts.NotUploaded);

    /// <summary>A small page in the browser's language: it says how it went and to go back to the app. Nothing on it comes from the request but the Logbook name.</summary>
    private static IResult Page(HttpContext context, bool connected, string? username)
    {
        string language = (context.Request.Headers.AcceptLanguage.ToString() is { Length: >= 2 } accepted ? accepted[..2] : "en").ToLowerInvariant();
        (string title, string done, string failed, string back) = language switch
        {
            "es" => ("Logbook de Concept2", "Tu Logbook está conectado a Splitbox{0}. Tus entrenos en PM5 se subirán solos.", "No se ha podido conectar. Vuelve a Splitbox y pulsa Conectar otra vez.", "Ya puedes cerrar esta página y volver a Splitbox."),
            "ca" => ("Logbook de Concept2", "El teu Logbook està connectat a Splitbox{0}. Els teus entrenaments al PM5 es pujaran sols.", "No s'ha pogut connectar. Torna a Splitbox i prem Connectar de nou.", "Ja pots tancar aquesta pàgina i tornar a Splitbox."),
            "fr" => ("Logbook Concept2", "Ton Logbook est connecté à Splitbox{0}. Tes séances sur PM5 seront envoyées toutes seules.", "La connexion n'a pas abouti. Reviens dans Splitbox et appuie encore sur Connecter.", "Tu peux fermer cette page et revenir dans Splitbox."),
            _ => ("Concept2 Logbook", "Your Logbook is connected to Splitbox{0}. Your PM5 workouts will go up by themselves.", "It could not be connected. Go back to Splitbox and tap Connect again.", "You can close this page and go back to Splitbox."),
        };
        string who = connected && !string.IsNullOrWhiteSpace(username) ? $" ({WebUtility.HtmlEncode(username)})" : string.Empty;
        string message = connected ? string.Format(System.Globalization.CultureInfo.InvariantCulture, WebUtility.HtmlEncode(done), who) : WebUtility.HtmlEncode(failed);
        string html = $$"""
            <!doctype html><html lang="{{language}}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>{{WebUtility.HtmlEncode(title)}}</title>
            <style>body{margin:0;min-height:100vh;display:grid;place-items:center;background:#0b0b0c;color:#fff;font:17px/1.5 system-ui,sans-serif;padding:24px}
            main{max-width:420px}h1{font:italic 900 34px/1 system-ui,sans-serif;text-transform:uppercase;margin:0 0 14px;color:{{(connected ? "#fff" : "#e10600")}}}p{margin:0 0 10px}.soft{color:#a3a3ab}</style></head>
            <body><main><h1>{{WebUtility.HtmlEncode(title)}}</h1><p>{{message}}</p><p class="soft">{{WebUtility.HtmlEncode(back)}}</p></main></body></html>
            """;
        context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers.CacheControl = "no-store";
        return Http.Content(html, "text/html; charset=utf-8", statusCode: connected ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest);
    }
}
