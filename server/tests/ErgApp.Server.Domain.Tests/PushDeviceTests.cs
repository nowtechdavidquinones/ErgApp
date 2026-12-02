using ErgApp.Server.Domain.Inbox;

namespace ErgApp.Server.Domain.Tests;

public sealed class PushDeviceTests
{
    [Theory]
    [InlineData("dQw4w9WgXcQ:APA91bH-abc_def.ghi")]
    [InlineData("a")]
    public void ATokenAsThePushServicesHandThem_Fits(string token) => Assert.True(PushDevice.LooksLikeToken(token));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("con espacio")]
    [InlineData("<script>")]
    [InlineData("ñandú")]
    public void AnythingElse_DoesNot(string? token) => Assert.False(PushDevice.LooksLikeToken(token));

    [Fact]
    public void ATooLongToken_DoesNot() => Assert.False(PushDevice.LooksLikeToken(new string('a', PushDevice.MaximumTokenLength + 1)));

    [Fact]
    public void Registering_KeepsTheSession_AndRenewingChangesTokenAndLanguage()
    {
        Guid session = Guid.NewGuid();
        DateTimeOffset now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
        PushDevice device = PushDevice.Register(Guid.NewGuid(), session, "uno", PushPlatform.Android, "ca", now);

        device.Renew("dos", PushPlatform.Android, "es", now.AddDays(1));

        Assert.Equal((session, "dos", "es", now.AddDays(1)), (device.SessionId, device.Token, device.Language, device.RegisteredAt));
        Assert.Throws<ArgumentException>(() => device.Renew("no vale", PushPlatform.Ios, "es", now));
        Assert.Throws<ArgumentException>(() => PushDevice.Register(Guid.NewGuid(), session, "", PushPlatform.Ios, "es", now));
    }
}
