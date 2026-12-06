using System.Net;
using System.Threading.RateLimiting;

using ErgApp.Contracts.V1;
using ErgApp.Server.Api.Endpoints;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application;
using ErgApp.Server.Infrastructure;
using ErgApp.Server.Infrastructure.Persistence;

using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;

namespace ErgApp.Server.Api.Hosting;

/// <summary>How the server is put together: the same in development, in Docker, as a Linux or Windows service, or behind IIS.</summary>
internal static class ServerHosting
{
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    public static WebApplicationBuilder ConfigureServer(this WebApplicationBuilder builder)
    {
        builder.Host.UseSystemd();
        builder.Host.UseWindowsService();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = 1024 * 1024;
        });

        if (!builder.Environment.IsDevelopment())
        {
            builder.Logging.ClearProviders();
            builder.Logging.AddJsonConsole(json => json.UseUtcTimestamp = true);
        }

        builder.Services.AddProblemDetails();
        builder.Services.AddOpenApi();
        builder.Services.ConfigureHttpJsonOptions(json => json.SerializerOptions.TypeInfoResolverChain.Insert(0, ContractsJsonContext.Default));
        builder.Services.AddServerApplication(builder.Configuration);
        builder.Services.AddServerInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());
        builder.Services.AddServerAuthentication();
        builder.Services.AddSingleton<Microsoft.Extensions.Options.IPostConfigureOptions<ErgApp.Server.Application.Setup.BootstrapOptions>, SecretFiles>();
        builder.Services.AddSingleton<BackupGate>();
        AddReverseProxy(builder);
        AddRequestLimits(builder);
        AddWebPanel(builder);
        builder.Services.AddHsts(hsts =>
        {
            hsts.MaxAge = TimeSpan.FromDays(365);
            hsts.IncludeSubDomains = true;
        });

        return builder;
    }

    /// <summary>
    /// The coach's web panel lives on its own origin (Web:Origin, e.g. https://coach.splitbox.example.com): only that
    /// origin may call the API from a browser, with its cookie and its header. Without it, no browser origin may.
    /// </summary>
    private static void AddWebPanel(WebApplicationBuilder builder)
    {
        string? origin = builder.Configuration["Web:Origin"]?.Trim().TrimEnd('/');
        bool valid = Uri.TryCreate(origin, UriKind.Absolute, out Uri? parsed) && parsed.AbsolutePath == "/"
            && (parsed.Scheme == Uri.UriSchemeHttps || (builder.Environment.IsDevelopment() && parsed.IsLoopback));
        builder.Services.AddCors(cors => cors.AddPolicy(Endpoints.WebEndpoints.CorsPolicy, policy =>
        {
            if (valid)
            {
                policy.WithOrigins(origin!)
                    .AllowCredentials()
                    .WithHeaders("Authorization", "Content-Type", Endpoints.WebEndpoints.HeaderName, "Accept-Language")
                    .WithMethods("GET", "POST", "PUT", "DELETE")
                    .SetPreflightMaxAge(TimeSpan.FromMinutes(10));
            }
            else
            {
                policy.WithOrigins("https://web-panel.invalid");
            }
        }));
        builder.Services.Configure<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>(options => options.DefaultPolicyName = Endpoints.WebEndpoints.CorsPolicy);
    }

    public static WebApplication UseServer(this WebApplication app)
    {
        // Fails now, not at the first sign-in, when no signing key is configured.
        _ = app.Services.GetRequiredService<ErgApp.Server.Infrastructure.Security.SigningKeys>();

        app.UseForwardedHeaders();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseCors();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
        }

        app.MapHealthChecks(LivePath, new HealthCheckOptions { Predicate = _ => false }).DisableRateLimiting().AllowAnonymous();
        app.MapHealthChecks(ReadyPath, new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(PersistenceServiceCollectionExtensions.ReadinessTag),
        }).DisableRateLimiting().AllowAnonymous();
        app.MapAccountEndpoints();
        app.MapBoxEndpoints();
        app.MapPlatformEndpoints();
        app.MapResultEndpoints();
        app.MapWodEndpoints();
        app.MapContestEndpoints();
        Endpoints.SharedLinkPage.Map(app);
        app.MapGlobalEndpoints();
        app.MapBackupEndpoints();
        app.MapNoticeEndpoints();
        app.MapChallengeEndpoints();
        app.MapAnnouncementEndpoints();
        app.MapPlanEndpoints();
        app.MapConcept2Endpoints();
        app.MapStatsEndpoints();
        app.MapLiveEndpoints();
        app.MapWebEndpoints();

        return app;
    }

    private static void AddReverseProxy(WebApplicationBuilder builder)
    {
        ReverseProxyOptions proxy = new();
        builder.Configuration.GetSection(ReverseProxyOptions.Section).Bind(proxy);
        builder.Services.Configure<ForwardedHeadersOptions>(proxy.ApplyTo);
    }

    /// <summary>Signed-in callers are counted per user, everybody else per address.</summary>
    private static string CallerKey(HttpContext context)
    {
        string? user = context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        return user is null ? $"ip:{AddressOf(context)}" : $"user:{user}";
    }

    /// <summary>
    /// Which count a request goes to: the box's screens and live sessions ask every second, so they are counted apart
    /// and never use up what the rest of the app needs.
    /// </summary>
    private static Traffic TrafficOf(PathString path)
    {
        if (path.StartsWithSegments("/v1/tv", StringComparison.Ordinal))
        {
            return Traffic.Screen;
        }

        if (path.StartsWithSegments("/v1/live", StringComparison.Ordinal))
        {
            return Traffic.Live;
        }

        // /v1/boxes/{boxId}/live...
        string[] segments = (path.Value ?? string.Empty).Split('/', 6);
        return segments.Length >= 5 && segments[1] == "v1" && segments[2] == "boxes" && segments[4] == "live" ? Traffic.Live : Traffic.Other;
    }

    private static string AddressOf(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static RateLimitPartition<string> PerMinute(string key, int permits)
    {
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });
    }

    private enum Traffic
    {
        Other,
        Live,
        Screen,
    }

    private static void AddRequestLimits(WebApplicationBuilder builder)
    {
        RequestLimitOptions limits = new();
        builder.Configuration.GetSection(RequestLimitOptions.Section).Bind(limits);
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => TrafficOf(context.Request.Path) switch
            {
                Traffic.Screen => PerMinute($"screen:{AddressOf(context)}", limits.ScreenRequestsPerMinute),
                Traffic.Live => PerMinute($"live:{CallerKey(context)}", limits.LivePermitsPerMinute),
                _ => PerMinute(CallerKey(context), limits.PermitsPerMinute),
            });
            limiter.AddPolicy(AccountEndpoints.CredentialsLimit, context => PerMinute(AddressOf(context), limits.CredentialAttemptsPerMinute));
            limiter.AddPolicy(AccountEndpoints.RefreshLimit, context => PerMinute(AddressOf(context), limits.RefreshesPerMinute));
            limiter.AddPolicy(LiveEndpoints.ScreenStartLimit, context => PerMinute(AddressOf(context), limits.ScreenStartsPerMinute));
            limiter.AddPolicy(LiveEndpoints.ScreenPairLimit, context => PerMinute(CallerKey(context), limits.ScreenPairingsPerMinute));
            limiter.AddPolicy(Concept2Endpoints.LinkLimit, context => PerMinute(AddressOf(context), limits.Concept2LinksPerMinute));
        });
    }
}
