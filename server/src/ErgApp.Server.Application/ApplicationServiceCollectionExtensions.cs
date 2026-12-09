using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Athletes;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Challenges;
using ErgApp.Server.Application.Contests;
using ErgApp.Server.Application.Inbox;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Application.Platform;
using ErgApp.Server.Application.Rescue;
using ErgApp.Server.Application.Rankings;
using ErgApp.Server.Application.Results;
using ErgApp.Server.Application.Wods;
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
        services.AddScoped<PasswordResetByEmail>();
        services.AddScoped<CreateBoxAccount>();
        services.AddScoped<Register>();
        services.AddScoped<MyAccount>();
        services.AddScoped<MyProfile>();
        services.AddScoped<MyData>();
        services.AddScoped<CreateBoxWithManager>();
        services.AddOptions<BootstrapOptions>().Bind(configuration.GetSection(BootstrapOptions.Section));
        services.AddScoped<InitialSetup>();
        services.AddScoped<BoxAccess>();
        services.AddScoped<ManageBox>();
        services.AddScoped<BoxJoining>();
        services.AddScoped<PlatformAccess>();
        services.AddScoped<PlatformSecurity>();
        services.AddScoped<PlatformBoxes>();
        services.AddScoped<PlatformAdmins>();
        services.AddScoped<ConsoleRescue>();
        services.AddScoped<ResultAccess>();
        services.AddScoped<DeviceKeys>();
        services.AddScoped<UploadResult>();
        services.AddScoped<MyResults>();
        services.AddScoped<BoxResults>();
        services.AddScoped<ResultPhotos>();
        services.AddScoped<ResultLikes>();
        services.AddScoped<BoxAthletes>();
        services.AddScoped<BoxWods>();
        services.AddScoped<WodRanking>();
        services.AddSingleton<Live.LiveSessions>();
        services.AddScoped<Live.LiveBoard>();
        services.AddScoped<Live.LiveControl>();
        services.AddScoped<Live.LiveAthletes>();
        services.AddScoped<Live.LiveScreenAccess>();
        services.AddScoped<BoxChallenges>();
        services.AddScoped<Announcements.BoxAnnouncements>();
        services.AddScoped<Stats.BoxStats>();
        services.AddScoped<Plans.BoxPlans>();
        services.AddScoped<Concept2.MyConcept2>();
        services.AddScoped<Concept2.Concept2Uploads>();
        services.AddScoped<ChallengeRanking>();
        services.AddScoped<FriendContests>();
        services.AddScoped<PlatformEvents.GlobalEvents>();
        services.AddScoped<Platform.BackupConfiguration>();
        services.AddScoped<ContestRanking>();
        services.AddScoped<NoticePoster>();
        services.AddScoped<MyNotices>();
        services.AddScoped<Push.MyPushDevice>();
        services.AddScoped<Push.PushDispatcher>();

        services.AddOptions<NotificationOptions>().Bind(configuration.GetSection(NotificationOptions.Section))
            .Validate(options => options.PollInterval >= TimeSpan.FromSeconds(1) && options.MaximumAttempts is >= 1 and <= 20 && options.BatchSize is >= 1 and <= 200
                && options.ClaimFor >= TimeSpan.FromSeconds(30) && !string.IsNullOrWhiteSpace(options.ProductName),
                $"{NotificationOptions.Section}: the poll interval must be at least a second, attempts 1 to 20, batch 1 to 200, the claim at least 30 seconds and the product name set.")
            .ValidateOnStart();
        services.AddScoped<Notifier>();
        services.AddScoped<NotificationDispatcher>();
        return services;
    }
}
