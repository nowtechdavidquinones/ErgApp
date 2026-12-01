using ErgApp.Infrastructure.Cloud;

namespace ErgApp.App.Account;

/// <summary>The platform's secure storage: Android Keystore, iOS Keychain.</summary>
public sealed class SecureStorageSecrets(ISecureStorage storage) : ISecretStore
{
    public Task<string?> GetAsync(string key) => storage.GetAsync(key);

    public Task SetAsync(string key, string value) => storage.SetAsync(key, value);

    public void Remove(string key) => storage.Remove(key);
}
