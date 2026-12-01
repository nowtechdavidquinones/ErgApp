using ErgApp.App.Account;
using ErgApp.Application.Cloud;
using ErgApp.Infrastructure.Cloud;

namespace ErgApp.App.Composition;

/// <summary>The optional link to the box's Thre3ways server. The app works the same without it.</summary>
public static class CloudServiceCollectionExtensions
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20);

    public static IServiceCollection AddCloud(this IServiceCollection services)
    {
        services.AddSingleton(new CloudOptions($"{DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}".Trim()));
        services.AddSingleton<ISecretStore>(_ => new SecureStorageSecrets(SecureStorage.Default));
        services.AddSingleton<ICloudSessionStore, SecretCloudSessionStore>();
        services.AddSingleton<ICloudApi>(_ => new HttpCloudApi(new HttpClient { Timeout = s_timeout }));
        services.AddSingleton<CloudConnection>();
        return services;
    }
}
