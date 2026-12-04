namespace ErgApp.Server.Api.Hosting;

/// <summary>
/// Headers that keep browsers from doing anything with the API's answers beyond reading them: no framing, no sniffing,
/// no referrer, no scripts, and nothing kept in caches. The box screen's page may run its own script and style and
/// read the API, and nothing else: no other site, no inline code, no forms, no framing.
/// </summary>
internal sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    private const string ApiPolicy = "default-src 'none'; frame-ancestors 'none'";

    private const string ScreenPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self' data:; "
        + "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <summary>A shared workout's link page: its own inline style and a link, nothing else.</summary>
    private const string LinkPolicy = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            IHeaderDictionary headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers.ContentSecurityPolicy = context.Request.Path.StartsWithSegments(Endpoints.TvPage.Path, StringComparison.Ordinal) ? ScreenPolicy
                : context.Request.Path.StartsWithSegments(Endpoints.SharedLinkPage.Path, StringComparison.Ordinal) ? LinkPolicy
                : ApiPolicy;
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });

        return next(context);
    }
}
