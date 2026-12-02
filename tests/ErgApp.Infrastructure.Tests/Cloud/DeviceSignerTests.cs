using System.Security.Cryptography;

using ErgApp.Infrastructure.Cloud;

namespace ErgApp.Infrastructure.Tests.Cloud;

public sealed class DeviceSignerTests
{
    [Fact]
    public async Task ThePhonesKey_SignsWhatTheServerCanCheck_AndStaysTheSameAfterARestart()
    {
        MemorySecrets secrets = new();
        byte[] content = "resultado"u8.ToArray();
        string publicKey;
        string signature;
        using (DeviceSigner first = new(secrets))
        {
            publicKey = await first.PublicKeyAsync();
            signature = await first.SignAsync(content);
        }

        using DeviceSigner afterRestart = new(secrets);
        using ECDsa server = ECDsa.Create();
        server.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);

        Assert.Equal(publicKey, await afterRestart.PublicKeyAsync());
        Assert.True(server.VerifyData(content, Convert.FromBase64String(signature), HashAlgorithmName.SHA256));
        Assert.False(server.VerifyData("otro"u8.ToArray(), Convert.FromBase64String(signature), HashAlgorithmName.SHA256));
    }

    [Fact]
    public async Task ItRemembersWhichSessionHasTheKey()
    {
        using DeviceSigner signer = new(new MemorySecrets());
        Guid session = Guid.NewGuid();

        bool before = await signer.IsRegisteredForAsync(session);
        await signer.RegisteredForAsync(session);

        Assert.False(before);
        Assert.True(await signer.IsRegisteredForAsync(session));
        Assert.False(await signer.IsRegisteredForAsync(Guid.NewGuid()));
    }

    private sealed class MemorySecrets : ISecretStore
    {
        private readonly Dictionary<string, string> _values = [];

        public Task<string?> GetAsync(string key) => Task.FromResult(_values.GetValueOrDefault(key));

        public Task SetAsync(string key, string value)
        {
            _values[key] = value;
            return Task.CompletedTask;
        }

        public void Remove(string key) => _values.Remove(key);
    }
}
