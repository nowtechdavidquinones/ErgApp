using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Platform;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Tests.Platform;

public sealed class BackupGateTests : IDisposable
{
    private const string Token = "b3f1c6a0d9e84f2a9c7b5e1d3f6a8c0e2b4d6f8a";
    private readonly string _folder = Directory.CreateTempSubdirectory("backup-gate-").FullName;

    [Fact]
    public async Task OnlyTheInternalPortWithTheStacksToken_GetsIn()
    {
        string tokenFile = Path.Combine(_folder, "backup-token");
        await File.WriteAllTextAsync(tokenFile, Token + "\n");
        BackupGate gate = Gate(8081, tokenFile);

        Assert.True(await gate.LetsInAsync(8081, Token, CancellationToken.None));
        Assert.False(await gate.LetsInAsync(8080, Token, CancellationToken.None));
        Assert.False(await gate.LetsInAsync(8081, Token[..^1] + "0", CancellationToken.None));
        Assert.False(await gate.LetsInAsync(8081, Token + "x", CancellationToken.None));
        Assert.False(await gate.LetsInAsync(8081, null, CancellationToken.None));
        Assert.False(await gate.LetsInAsync(8081, string.Empty, CancellationToken.None));
    }

    [Fact]
    public async Task WithoutPortFileOrALongEnoughToken_NobodyGetsIn()
    {
        string shortFile = Path.Combine(_folder, "short-token");
        await File.WriteAllTextAsync(shortFile, "corto");
        string emptyFile = Path.Combine(_folder, "empty-token");
        await File.WriteAllTextAsync(emptyFile, "  \n");

        Assert.False(await Gate(0, shortFile).LetsInAsync(0, "corto", CancellationToken.None));
        Assert.False(await Gate(8081, Path.Combine(_folder, "missing")).LetsInAsync(8081, Token, CancellationToken.None));
        Assert.False(await Gate(8081, null).LetsInAsync(8081, Token, CancellationToken.None));
        Assert.False(await Gate(8081, shortFile).LetsInAsync(8081, "corto", CancellationToken.None));
        Assert.False(await Gate(8081, emptyFile).LetsInAsync(8081, string.Empty, CancellationToken.None));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static BackupGate Gate(int port, string? tokenFile) => new(Options.Create(new BackupOptions { InternalPort = port, TokenFile = tokenFile }));
}
