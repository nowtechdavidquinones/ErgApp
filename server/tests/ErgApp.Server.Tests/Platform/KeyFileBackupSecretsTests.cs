using ErgApp.Server.Infrastructure.Security;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Tests.Platform;

public sealed class KeyFileBackupSecretsTests
{
    [Fact]
    public void TheSecret_IsKeptEncrypted_AndOnlyThatKeyOpensIt()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"thre3ways-keys-{Guid.NewGuid():N}");
        try
        {
            IOptions<TokenOptions> options = Options.Create(new TokenOptions { KeyDirectory = folder });
            KeyFileBackupSecrets secrets = new(options, NullLogger<KeyFileBackupSecrets>.Instance);
            string kept = secrets.Protect("contraseña-de-la-nube");

            KeyFileBackupSecrets afterRestart = new(options, NullLogger<KeyFileBackupSecrets>.Instance);
            KeyFileBackupSecrets otherServer = new(Options.Create(new TokenOptions()), NullLogger<KeyFileBackupSecrets>.Instance);

            Assert.DoesNotContain("contraseña", kept, StringComparison.Ordinal);
            Assert.Equal("contraseña-de-la-nube", afterRestart.Unprotect(kept));
            Assert.Null(otherServer.Unprotect(kept));
            Assert.Null(afterRestart.Unprotect(kept[..^4] + "AAAA"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
