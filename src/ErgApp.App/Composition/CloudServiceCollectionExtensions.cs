using ErgApp.App.Account;
using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Workouts;
using ErgApp.Infrastructure.Cloud;
using ErgApp.Infrastructure.Persistence;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.Composition;

/// <summary>The optional link to the box's Splitbox server. The app works the same without it.</summary>
public static class CloudServiceCollectionExtensions
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20);

    public static IServiceCollection AddCloud(this IServiceCollection services)
    {
        services.AddSingleton(new CloudOptions($"{DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}".Trim()));
        services.AddSingleton<ISecretStore>(_ => new SecureStorageSecrets(SecureStorage.Default));
        services.AddSingleton<ICloudSessionStore, SecretCloudSessionStore>();
        services.AddSingleton(provider => new DeviceSigner(provider.GetRequiredService<ISecretStore>()));
        services.AddSingleton(provider => new HttpCloudApi(new HttpClient { Timeout = s_timeout }, provider.GetRequiredService<DeviceSigner>()));
        services.AddSingleton<ICloudApi>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddSingleton<ICloudResults>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddSingleton<ICloudWods>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddSingleton<IWodCache, SqliteWodCache>();
        services.AddTransient<BoxToday>();
        services.AddSingleton<ICloudLive>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddTransient<BoxLive>();
        services.AddTransient<LiveBroadcast>();
        services.AddSingleton<ICloudLiveControl>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddTransient<BoxLiveControl>();
        services.AddSingleton<ICloudChallenges>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddTransient<BoxChallenges>();
        services.AddSingleton<ICloudAnnouncements>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddTransient<BoxAnnouncements>();
        services.AddSingleton<ICloudTrainingPlans>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddTransient<TrainingPlans>();
        services.AddSingleton<ICloudConcept2>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddTransient<Concept2Logbook>();
        services.AddTransient<ResultLiking>();
        services.AddSingleton<ICloudContests>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddSingleton<IContestCache, SqliteContestCache>();
        services.AddTransient<FriendContests>();
        services.AddSingleton<ICloudNotices>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddSingleton<INoticeCache, SqliteNoticeCache>();
        services.AddTransient<Inbox>();
        services.AddSingleton<ICloudBoxAdmin>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddSingleton<ICloudGlobalEvents>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddTransient<GlobalEvents>();
        services.AddSingleton<ICloudPlatform>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddSingleton<ICloudPush>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddSingleton<PushRegistration>();
        services.AddTransient<PlatformAdmin>();
        services.AddSingleton<ICloudAccountApi>(provider => provider.GetRequiredService<HttpCloudApi>());
        services.AddTransient<AccountData>();
        services.AddTransient<CloudHistory>(provider => new CloudHistory(
            provider.GetRequiredService<CloudConnection>(),
            provider.GetRequiredService<ICloudResults>(),
            provider.GetRequiredService<SqliteCompletedWorkoutRepository>(),
            provider.GetRequiredService<IResultUploadLog>(),
            provider.GetRequiredService<TimeProvider>()));
        services.AddTransient<BoxAdmin>();
        services.AddSingleton<CloudConnection>();
        services.AddSingleton<IResultUploadLog, SqliteResultUploadLog>();
        services.AddSingleton<IResultPhotoFiles, FileResultPhotoFiles>();
        services.AddSingleton(Connectivity.Current);

        // The sender reads the store itself; everybody else gets the store that asks to send after each save.
        services.AddSingleton(provider => new ResultSync(
            provider.GetRequiredService<CloudConnection>(),
            provider.GetRequiredService<SqliteCompletedWorkoutRepository>(),
            provider.GetRequiredService<RunningWorkouts>(),
            provider.GetRequiredService<IResultUploadLog>(),
            provider.GetRequiredService<ICloudResults>(),
            provider.GetRequiredService<IResultPhotoFiles>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<ResultSync>>()));
        services.AddSingleton<ResultUploadTrigger>();
        services.AddSingleton<IResultUploadTrigger>(provider => provider.GetRequiredService<ResultUploadTrigger>());
        services.AddSingleton<ICompletedWorkoutRepository>(provider => new UploadingCompletedWorkoutRepository(
            provider.GetRequiredService<SqliteCompletedWorkoutRepository>(),
            provider.GetRequiredService<IResultUploadTrigger>()));
        return services;
    }
}
