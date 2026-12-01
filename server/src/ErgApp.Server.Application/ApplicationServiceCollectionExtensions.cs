using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Platform;
using ErgApp.Server.Application.Rescue;
using ErgApp.Server.Application.Setup;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Application;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddServerApplication(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddOptions<AccountOptions>().Bind(configuration.GetSection(AccountOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<AccountOptions>, AccountOptionsValidator>();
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
        services.AddScoped<CreateBoxWithManager>();
        services.AddOptions<BootstrapOptions>().Bind(configuration.GetSection(BootstrapOptions.Section));
        services.AddScoped<InitialSetup>();
        services.AddScoped<BoxAccess>();
        services.AddScoped<ManageBox>();
        services.AddScoped<PlatformAccess>();
        services.AddScoped<PlatformSecurity>();
        services.AddScoped<PlatformBoxes>();
        services.AddScoped<PlatformAdmins>();
        services.AddScoped<ConsoleRescue>();
        return services;
    }
}
