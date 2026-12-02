using ErgApp.Server.Domain.Platform;

namespace ErgApp.Server.Domain.Tests;

public sealed class BackupSettingsTests
{
    private static readonly BackupSettingsInput s_s3 = new(true, BackupDestination.S3, "https://s3.eu-central-003.backblazeb2.com", "KEYID", "thre3ways-copias/servidor", "eu-central-003", 30);

    [Fact]
    public void AnEnabledDestination_NeedsItsAddressUserAndSecret()
    {
        Assert.Empty(BackupSettings.Problems(s_s3, hasSecret: true));
        Assert.Contains("credentials", BackupSettings.Problems(s_s3, hasSecret: false));
        Assert.Contains("address", BackupSettings.Problems(s_s3 with { Address = null }, hasSecret: true));
        Assert.Empty(BackupSettings.Problems(s_s3 with { Enabled = false, Address = null, User = null }, hasSecret: false));
    }

    [Theory]
    [InlineData(BackupDestination.WebDav, "https://user:pass@nube.example.com")]
    [InlineData(BackupDestination.WebDav, "ftp://nube.example.com")]
    [InlineData(BackupDestination.Sftp, "host; rm -rf /")]
    [InlineData(BackupDestination.Sftp, "https://host")]
    public void AnAddressThatCannotBeTrusted_IsRefused(BackupDestination destination, string address)
        => Assert.Contains("address", BackupSettings.Problems(s_s3 with { Destination = destination, Address = address }, hasSecret: true));

    [Fact]
    public void ThePath_TheRegionAndTheDays_KeepToPlainValues()
    {
        Assert.Contains("path", BackupSettings.Problems(s_s3 with { Path = "copias/$(whoami)" }, hasSecret: true));
        Assert.Contains("region", BackupSettings.Problems(s_s3 with { Region = "EU Central" }, hasSecret: true));
        Assert.Contains("keep_days", BackupSettings.Problems(s_s3 with { KeepDays = 0 }, hasSecret: true));
        Assert.Empty(BackupSettings.Problems(s_s3 with { Destination = BackupDestination.Sftp, Address = "copias.example.com:2222" }, hasSecret: true));
    }

    [Fact]
    public void AReport_KeepsWhenTheLastCopyWorked_AndItsMessageWithoutControlCharacters()
    {
        BackupSettings settings = BackupSettings.Empty();
        DateTimeOffset now = new(2026, 12, 2, 3, 30, 0, TimeSpan.Zero);

        settings.Report(true, 1234, "ok", now);
        settings.Report(false, null, "falló\u001b[31m la subida", now.AddDays(1));

        Assert.Equal((now, now.AddDays(1), 1234L), (settings.LastSuccessAt!.Value, settings.LastAttemptAt!.Value, settings.LastBytes!.Value));
        Assert.Equal("falló[31m la subida", settings.LastMessage);
    }
}
