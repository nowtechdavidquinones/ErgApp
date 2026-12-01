using ErgApp.Server.Application.Accounts;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Server.Application;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddServerApplication(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddOptions<AccountOptions>().Bind(configuration.GetSection(AccountOptions.Section));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<PasswordPolicy>();
        services.AddScoped<SessionStarter>();
        services.AddScoped<SignIn>();
        services.AddScoped<RefreshSession>();
        services.AddScoped<MySessions>();
        services.AddScoped<ChangePassword>();
        services.AddScoped<CreateBoxAccount>();
        services.AddScoped<Register>();
        services.AddScoped<MyAccount>();
        services.AddScoped<CreateBoxWithAdmin>();
        return services;
    }
}
