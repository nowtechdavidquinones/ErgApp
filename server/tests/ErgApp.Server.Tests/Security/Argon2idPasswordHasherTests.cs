using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Infrastructure.Security;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Tests.Security;

public sealed class Argon2idPasswordHasherTests
{
    [Fact]
    public void AHash_IsTheStandardArgon2idFormAndChecksOnlyTheRightPassword()
    {
        Argon2idPasswordHasher hasher = Hasher(memory: 1024, iterations: 1);

        string hash = hasher.Hash("una-contraseña-larga");

        Assert.StartsWith("$argon2id$v=19$m=1024,t=1,p=1$", hash, StringComparison.Ordinal);
        Assert.Equal(PasswordCheck.Right, hasher.Verify(hash, "una-contraseña-larga"));
        Assert.Equal(PasswordCheck.Wrong, hasher.Verify(hash, "una-contraseña-larg"));
    }

    [Fact]
    public void TheSamePasswordTwice_GivesDifferentHashes()
    {
        Argon2idPasswordHasher hasher = Hasher(memory: 1024, iterations: 1);

        Assert.NotEqual(hasher.Hash("una-contraseña-larga"), hasher.Hash("una-contraseña-larga"));
    }

    [Fact]
    public void AHashWithWeakerSettingsThanTodays_IsRightButOutdated()
    {
        string old = Hasher(memory: 1024, iterations: 1).Hash("una-contraseña-larga");

        Assert.Equal(PasswordCheck.RightButOutdated, Hasher(memory: 2048, iterations: 1).Verify(old, "una-contraseña-larga"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("$argon2id$v=19$m=1024,t=1,p=1$nada")]
    [InlineData("$argon2id$v=19$m=x,t=1,p=1$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void SomethingThatIsNotAHash_IsWrong(string notAHash)
    {
        Assert.Equal(PasswordCheck.Wrong, Hasher(memory: 1024, iterations: 1).Verify(notAHash, "una-contraseña-larga"));
    }

    private static Argon2idPasswordHasher Hasher(int memory, int iterations)
        => new(Options.Create(new PasswordHashingOptions { MemoryKiB = memory, Iterations = iterations }));
}
