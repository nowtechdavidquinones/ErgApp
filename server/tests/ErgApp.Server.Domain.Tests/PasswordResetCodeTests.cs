using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Domain.Tests;

public sealed class PasswordResetCodeTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly string s_hash = new('A', PasswordResetCode.HashLength);

    [Fact]
    public void ACode_WorksUntilItExpires()
    {
        PasswordResetCode code = PasswordResetCode.Issue(Guid.NewGuid(), s_hash, s_now, TimeSpan.FromMinutes(15));

        Assert.True(code.IsUsable(s_now.AddMinutes(14)));
        Assert.False(code.IsUsable(s_now.AddMinutes(15)));
    }

    [Fact]
    public void FiveWrongTries_CloseIt()
    {
        PasswordResetCode code = PasswordResetCode.Issue(Guid.NewGuid(), s_hash, s_now, TimeSpan.FromMinutes(15));

        for (int attempt = 1; attempt < PasswordResetCode.MaximumAttempts; attempt++)
        {
            code.RecordWrongAttempt(s_now);
            Assert.True(code.IsUsable(s_now));
        }

        code.RecordWrongAttempt(s_now);
        Assert.False(code.IsUsable(s_now));
        Assert.Equal(s_now, code.ClosedAt);
    }

    [Fact]
    public void Closed_ItNeverWorksAgain()
    {
        PasswordResetCode code = PasswordResetCode.Issue(Guid.NewGuid(), s_hash, s_now, TimeSpan.FromMinutes(15));

        code.Close(s_now);
        code.Close(s_now.AddMinutes(1));

        Assert.False(code.IsUsable(s_now));
        Assert.Equal(s_now, code.ClosedAt);
    }

    [Theory]
    [InlineData("short", 15)]
    [InlineData(null, 0)]
    public void OnlyAHashWithALifetime_IsAccepted(string? hash, int minutes)
        => Assert.ThrowsAny<ArgumentException>(() => PasswordResetCode.Issue(Guid.NewGuid(), hash ?? s_hash, s_now, TimeSpan.FromMinutes(minutes)));
}
