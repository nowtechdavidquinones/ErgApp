using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Infrastructure.Persistence;
using ErgApp.Server.Infrastructure.Security;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>Database, password hashing, tokens and session checks. A temporary signing key is only allowed in development.</summary>
    public static IServiceCollection AddServerInfrastructure(this IServiceCollection services, IConfiguration configuration, bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddServerPersistence(configuration);
        services.AddScoped<IAccountStore, EfAccountStore>();

        services.AddOptions<PasswordHashingOptions>().Bind(configuration.GetSection(PasswordHashingOptions.Section));
        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
        services.AddSingleton<ITemporaryPasswords, TemporaryPasswordGenerator>();

        services.AddOptions<BreachedPasswordOptions>().Bind(configuration.GetSection(BreachedPasswordOptions.Section));
        services.AddHttpClient<IBreachedPasswords, PwnedPasswordsClient>(http => http.Timeout = TimeSpan.FromSeconds(3));

        services.AddOptions<TokenOptions>().Bind(configuration.GetSection(TokenOptions.Section));
        services.AddSingleton(provider => new SigningKeys(
            provider.GetRequiredService<IOptions<TokenOptions>>(),
            isDevelopment,
            provider.GetRequiredService<ILogger<SigningKeys>>()));
        services.AddSingleton<ITokenService, JwtTokenService>();

        services.AddMemoryCache();
        services.AddSingleton<SessionStateCache>();
        services.AddSingleton<ISessionCache>(provider => provider.GetRequiredService<SessionStateCache>());
        services.AddScoped<SessionValidator>();
        return services;
    }
}
