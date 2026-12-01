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
        AddReverseProxy(builder);
        AddRequestLimits(builder);
        builder.Services.AddHsts(hsts =>
        {
            hsts.MaxAge = TimeSpan.FromDays(365);
            hsts.IncludeSubDomains = true;
        });

        return builder;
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
        app.MapChallengeEndpoints();

        return app;
    }

    private static void AddReverseProxy(WebApplicationBuilder builder)
    {
        ReverseProxyOptions proxy = new();
        builder.Configuration.GetSection(ReverseProxyOptions.Section).Bind(proxy);
        builder.Services.Configure<ForwardedHeadersOptions>(forwarded =>
        {
            forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            forwarded.ForwardLimit = 1;
            forwarded.KnownProxies.Clear();
            forwarded.KnownIPNetworks.Clear();
            forwarded.KnownProxies.Add(IPAddress.Loopback);
            forwarded.KnownProxies.Add(IPAddress.IPv6Loopback);
            foreach (string address in proxy.KnownProxies)
            {
                forwarded.KnownProxies.Add(IPAddress.Parse(address));
            }
        });
    }

    /// <summary>Signed-in callers are counted per user, everybody else per address.</summary>
    private static string CallerKey(HttpContext context)
    {
        string? user = context.User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value;
        return user is null ? $"ip:{AddressOf(context)}" : $"user:{user}";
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

    private static void AddRequestLimits(WebApplicationBuilder builder)
    {
        RequestLimitOptions limits = new();
        builder.Configuration.GetSection(RequestLimitOptions.Section).Bind(limits);
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                PerMinute(CallerKey(context), limits.PermitsPerMinute));
            limiter.AddPolicy(AccountEndpoints.CredentialsLimit, context => PerMinute(AddressOf(context), limits.CredentialAttemptsPerMinute));
            limiter.AddPolicy(AccountEndpoints.RefreshLimit, context => PerMinute(AddressOf(context), limits.RefreshesPerMinute));
        });
    }
}
