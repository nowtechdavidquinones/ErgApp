using ErgApp.Application.Cloud;
using ErgApp.Infrastructure.Cloud;

namespace ErgApp.Infrastructure.Tests.Cloud;

public sealed class SecretCloudSessionStoreTests
{
    private readonly MemorySecrets _secrets = new();

    [Fact]
    public async Task TheSession_IsKeptAsOneSecret_AndComesBackTheSame()
    {
        SecretCloudSessionStore store = new(_secrets);
        CloudSession session = new(
            new Uri("https://box.thre3ways.com/"),
            new CloudTokens("access", new DateTimeOffset(2026, 12, 1, 18, 15, 0, TimeSpan.Zero), "refresh", Guid.NewGuid(), false),
            new CloudAccount(Guid.NewGuid(), "ana@box.com", "Ana", [new CloudBox(Guid.NewGuid(), "Thre3ways", false, true, false)]));

        await store.SaveAsync(session, CancellationToken.None);
        CloudSession loaded = (await store.LoadAsync(CancellationToken.None))!;

        Assert.Equal((session.Server, session.Tokens), (loaded.Server, loaded.Tokens));
        Assert.Equal(session.Account!.Boxes, loaded.Account!.Boxes);
        Assert.Single(_secrets.Values);
    }

    [Fact]
    public async Task ASecretItCannotRead_CountsAsNoSession_AndIsDropped()
    {
        _secrets.Values[SecretCloudSessionStore.Key] = "{no es json";

        Assert.Null(await new SecretCloudSessionStore(_secrets).LoadAsync(CancellationToken.None));
        Assert.Empty(_secrets.Values);
    }

    [Fact]
    public async Task Clearing_RemovesTheSecret()
    {
        SecretCloudSessionStore store = new(_secrets);
        await store.SaveAsync(new CloudSession(new Uri("https://box.thre3ways.com/"), new CloudTokens("a", DateTimeOffset.UnixEpoch, "r", Guid.NewGuid(), true), null), CancellationToken.None);

        await store.ClearAsync(CancellationToken.None);

        Assert.Null(await store.LoadAsync(CancellationToken.None));
    }

    private sealed class MemorySecrets : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = [];

        public Task<string?> GetAsync(string key) => Task.FromResult(Values.GetValueOrDefault(key));

        public Task SetAsync(string key, string value)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }

        public void Remove(string key) => Values.Remove(key);
    }
}
