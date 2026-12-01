using System.Security.Cryptography;

using ErgApp.Server.Infrastructure.Persistence;
using ErgApp.Server.Infrastructure.Security;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Tests.Security;

/// <summary>Secrets the installation keeps by itself, so nobody has to make one up, paste it or see it.</summary>
public sealed class KeptSecretsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"thre3ways-{Guid.NewGuid():N}");

    [Fact]
    public void TheServer_MakesItsOwnTokenKeyOnce_AndKeepsUsingIt()
    {
        TokenOptions options = new() { KeyDirectory = _folder };

        byte[] first = PublicKeyOf(options);
        byte[] second = PublicKeyOf(options);

        Assert.Equal(first, second);
        string file = Path.Combine(_folder, SigningKeys.KeptKeyFile);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }
    }

    [Fact]
    public void AKeyThatIsConfigured_WinsOverTheKeptOne()
    {
        using ECDsa configured = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        TokenOptions options = new() { KeyDirectory = _folder };
        options.SigningKeys.Add(new SigningKeyOptions { KeyId = "key-1", PrivateKeyPem = configured.ExportECPrivateKeyPem() });

        using SigningKeys keys = new(Options.Create(options), allowTemporaryKey: false, NullLogger<SigningKeys>.Instance);

        Assert.Equal("key-1", keys.Signing.Key.KeyId);
        Assert.False(Directory.Exists(_folder));
    }

    [Theory]
    [InlineData(DatabaseProvider.PostgreSql, "Host=database;Database=thre3ways;Username=thre3ways", "Password=clave-generada")]
    [InlineData(DatabaseProvider.SqlServer, "Server=cenit-sqlserver;Database=Thre3ways;User Id=thre3ways", "Password=clave-generada")]
    public void ThePasswordFile_FillsTheConnectionString(DatabaseProvider provider, string connectionString, string expected)
    {
        Directory.CreateDirectory(_folder);
        string file = Path.Combine(_folder, "db-password");
        File.WriteAllText(file, "clave-generada\n");

        string effective = new DatabaseOptions { Provider = provider, ConnectionString = connectionString, PasswordFile = file }.EffectiveConnectionString();

        Assert.Contains(expected, effective, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static byte[] PublicKeyOf(TokenOptions options)
    {
        using SigningKeys keys = new(Options.Create(options), allowTemporaryKey: false, NullLogger<SigningKeys>.Instance);
        return ((Microsoft.IdentityModel.Tokens.ECDsaSecurityKey)keys.Signing.Key).ECDsa.ExportSubjectPublicKeyInfo();
    }
}
