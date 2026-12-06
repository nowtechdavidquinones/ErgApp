using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Infrastructure.Notifications;
using ErgApp.Server.Infrastructure.Persistence;
using ErgApp.Server.Infrastructure.Security;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Database, password hashing, tokens, session checks and the notification sender with its channels. A temporary
    /// signing key, and messages written to the log instead of sent, are only allowed in development.
    /// </summary>
    public static IServiceCollection AddServerInfrastructure(this IServiceCollection services, IConfiguration configuration, bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddServerPersistence(configuration);
        services.AddScoped<IAccountStore, EfAccountStore>();
        services.AddScoped<IResultStore, EfResultStore>();
        services.AddScoped<IWodStore, EfWodStore>();
        services.AddScoped<IContestStore, EfContestStore>();
        services.AddScoped<IChallengeStore, EfChallengeStore>();
        services.AddScoped<IAnnouncementStore, EfAnnouncementStore>();
        services.AddScoped<IPlanStore, EfPlanStore>();
        services.AddScoped<INoticeStore, EfNoticeStore>();
        services.AddScoped<Application.Push.IPushDeviceStore, EfPushDeviceStore>();
        services.AddOptions<Push.PushOptions>().Bind(configuration.GetSection(Push.PushOptions.Section));
        services.AddHttpClient(Push.FcmPushGateway.HttpClientName, http => http.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<Application.Push.IPushGateway, Push.FcmPushGateway>();
        services.AddSingleton<Push.PushQueue>();
        services.AddSingleton<Push.NoticePushInterceptor>();
        services.AddHostedService<Push.PushSender>();
        services.AddScoped<Application.Platform.IBackupSettingsStore, EfBackupSettingsStore>();
        services.AddSingleton<KeyFileBackupSecrets>();
        services.AddSingleton<Application.Platform.IBackupSecrets>(provider => provider.GetRequiredService<KeyFileBackupSecrets>());
        services.AddSingleton<Application.Concept2.ISecretProtector>(provider => provider.GetRequiredService<KeyFileBackupSecrets>());
        services.AddScoped<Application.Concept2.IConcept2Store, EfConcept2Store>();
        services.AddOptions<Application.Concept2.Concept2Options>().Bind(configuration.GetSection(Application.Concept2.Concept2Options.Section));
        services.AddHttpClient<Application.Concept2.IConcept2Logbook, Concept2.Concept2LogbookClient>(http => http.Timeout = TimeSpan.FromSeconds(20));
        services.AddHostedService<Concept2.Concept2Uploader>();
        services.AddOptions<Application.Platform.BackupOptions>().Bind(configuration.GetSection(Application.Platform.BackupOptions.Section));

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

        services.AddScoped<INotificationStore, EfNotificationStore>();
        services.AddSingleton<NotificationSignal>();
        services.AddSingleton<INotificationSignal>(provider => provider.GetRequiredService<NotificationSignal>());
        services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();
        if (configuration.GetSection(EmailOptions.Section).GetValue<bool>(nameof(EmailOptions.Enabled)))
        {
            services.AddSingleton<INotificationChannel, SmtpEmailChannel>();
        }
        else if (isDevelopment)
        {
            services.AddSingleton<INotificationChannel, DevelopmentLogChannel>();
        }

        services.AddHostedService<NotificationSender>();
        return services;
    }
}
