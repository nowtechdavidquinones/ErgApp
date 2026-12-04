using System.Net;

using ErgApp.Contracts.V1.Contests;
using ErgApp.Server.Application.Contests;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// The page a shared workout's link opens in a browser: the workout's title while the link lets people in, and a
/// button that opens it in the app (which signs in and joins). It names nobody and shows no result; without the app,
/// or once the link has run out, it says what to do. No script: a link and some style.
/// </summary>
internal static class SharedLinkPage
{
    public const string Path = "/s";

    private const string Package = "com.codetersolutions.splitbox";

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{SharedLinks.Path}{{invite}}", async (string invite, HttpContext context, FriendContests contests, CancellationToken cancellationToken) =>
        {
            string? title = await contests.TitleOfInviteAsync(invite, cancellationToken);
            Texts texts = Texts.For(context.Request.Headers.AcceptLanguage.ToString());
            return Results.Content(Html(texts, title, invite), "text/html; charset=utf-8", statusCode: title is null ? StatusCodes.Status404NotFound : StatusCodes.Status200OK);
        })
            .AllowAnonymous()
            .RequireRateLimiting(AccountEndpoints.CredentialsLimit)
            .ExcludeFromDescription();
    }

    private static string Html(Texts texts, string? title, string invite)
    {
        string body;
        if (title is null)
        {
            body = $"<h1>{texts.Gone}</h1><p>{texts.GoneHint}</p>";
        }
        else
        {
            string letters = WebUtility.UrlEncode(invite.Trim().ToUpperInvariant());
            string open = $"intent://share/{letters}#Intent;scheme=splitbox;package={Package};end";
            body = $"<p class=\"kicker\">{texts.Kicker}</p><h1>{WebUtility.HtmlEncode(title)}</h1><p>{texts.Hint}</p>"
                + $"<a class=\"button\" href=\"{WebUtility.HtmlEncode(open)}\">{texts.Open}</a><p class=\"small\">{texts.NoApp}</p>";
        }

        return "<!doctype html><html lang=\"" + texts.Language + "\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">"
            + "<meta name=\"robots\" content=\"noindex\"><title>Splitbox</title><style>"
            + "body{margin:0;font-family:system-ui,sans-serif;background:#101418;color:#f2f4f6;display:flex;min-height:100vh;align-items:center;justify-content:center}"
            + "main{max-width:420px;padding:32px 20px}h1{font-size:30px;line-height:1.1;margin:8px 0 16px}p{font-size:17px;line-height:1.45;color:#c9d1d9}"
            + ".kicker{font-size:13px;letter-spacing:.08em;text-transform:uppercase;color:#ff5a36}.small{font-size:14px;color:#8b949e}"
            + ".button{display:block;text-align:center;background:#ff5a36;color:#fff;text-decoration:none;font-weight:600;font-size:18px;padding:16px;border-radius:12px;margin:24px 0}"
            + "</style></head><body><main><p class=\"kicker\">Splitbox</p>" + body + "</main></body></html>";
    }

    private sealed record Texts(string Language, string Kicker, string Hint, string Open, string NoApp, string Gone, string GoneHint)
    {
        public static Texts For(string acceptLanguage)
        {
            string first = acceptLanguage.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
            return first.Length >= 2 ? first[..2].ToLowerInvariant() switch
            {
                "en" => s_english,
                "ca" => s_catalan,
                "fr" => s_french,
                _ => s_spanish,
            } : s_spanish;
        }

        private static readonly Texts s_spanish = new("es", "Entreno compartido", "Te han invitado a hacer este entreno y salir en su clasificación. Se hace cuando quieras durante 7 días.",
            "Abrir en Splitbox", "¿No tienes la app? Pídesela a tu box o a quien te ha pasado el enlace, y vuelve a abrirlo.",
            "Este enlace ya no sirve", "Ha caducado o lo han cambiado. Pide uno nuevo a quien te lo pasó.");

        private static readonly Texts s_catalan = new("ca", "Entrenament compartit", "T'han convidat a fer aquest entrenament i sortir a la seva classificació. Es fa quan vulguis durant 7 dies.",
            "Obrir a Splitbox", "No tens l'app? Demana-la al teu box o a qui t'ha passat l'enllaç, i torna a obrir-lo.",
            "Aquest enllaç ja no serveix", "Ha caducat o l'han canviat. Demana'n un de nou a qui te'l va passar.");

        private static readonly Texts s_english = new("en", "Shared workout", "You've been invited to do this workout and appear in its ranking. Do it whenever you like within 7 days.",
            "Open in Splitbox", "Don't have the app? Ask your box or whoever sent you the link, then open it again.",
            "This link no longer works", "It has expired or been replaced. Ask whoever sent it for a new one.");

        private static readonly Texts s_french = new("fr", "Entraînement partagé", "On t'invite à faire cet entraînement et à figurer dans son classement. À faire quand tu veux pendant 7 jours.",
            "Ouvrir dans Splitbox", "Pas l'app ? Demande-la à ta box ou à qui t'a envoyé le lien, puis rouvre-le.",
            "Ce lien ne marche plus", "Il a expiré ou a été remplacé. Demande-en un nouveau à qui te l'a envoyé.");
    }
}
