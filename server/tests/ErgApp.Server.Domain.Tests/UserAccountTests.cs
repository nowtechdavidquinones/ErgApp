using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Domain.Tests;

public sealed class UserAccountTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FourWrongPasswords_DoNotLockTheAccount()
    {
        UserAccount account = Account();

        for (int attempt = 0; attempt < 4; attempt++)
        {
            account.RecordFailedSignIn(s_now);
        }

        Assert.False(account.IsLockedOut(s_now));
    }

    [Fact]
    public void FromTheFifthWrongPassword_TheWaitDoublesUpToAnHour()
    {
        UserAccount account = Account();
        List<TimeSpan> waits = [];

        for (int attempt = 1; attempt <= 12; attempt++)
        {
            account.RecordFailedSignIn(s_now);
            if (account.LockedUntil is DateTimeOffset until)
            {
                waits.Add(until - s_now);
            }
        }

        Assert.Equal(TimeSpan.FromMinutes(1), waits[0]);
        Assert.Equal(TimeSpan.FromMinutes(2), waits[1]);
        Assert.Equal(TimeSpan.FromMinutes(4), waits[2]);
        Assert.Equal(TimeSpan.FromHours(1), waits[^1]);
        Assert.True(account.IsLockedOut(s_now.AddSeconds(59)));
        Assert.False(account.IsLockedOut(s_now.AddHours(1)));
    }

    [Fact]
    public void ASuccessfulSignIn_ForgetsTheFailures()
    {
        UserAccount account = Account();
        for (int attempt = 0; attempt < 5; attempt++)
        {
            account.RecordFailedSignIn(s_now);
        }

        account.RecordSignIn();

        Assert.Equal(0, account.FailedSignIns);
        Assert.False(account.IsLockedOut(s_now));
    }

    [Fact]
    public void ANewPassword_EndsEverySessionAndIsNoLongerTemporary()
    {
        UserAccount account = UserAccount.Create(EmailAddress.Create("ana@box.com"), "Ana", "hash-1", s_now, mustChangePassword: true);
        string stamp = account.SecurityStamp;

        account.ChangePassword("hash-2");

        Assert.NotEqual(stamp, account.SecurityStamp);
        Assert.False(account.MustChangePassword);
        Assert.Equal("hash-2", account.PasswordHash);
    }

    [Fact]
    public void UpgradingTheHash_KeepsTheSessions()
    {
        UserAccount account = Account();
        string stamp = account.SecurityStamp;

        account.UpgradePasswordHash("stronger");

        Assert.Equal(stamp, account.SecurityStamp);
    }

    [Fact]
    public void Blocking_EndsEverySession()
    {
        UserAccount account = Account();
        string stamp = account.SecurityStamp;

        account.Block();

        Assert.True(account.IsBlocked);
        Assert.NotEqual(stamp, account.SecurityStamp);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutAName_Fails(string name)
    {
        Assert.Throws<ArgumentException>(() => UserAccount.Create(EmailAddress.Create("ana@box.com"), name, "hash", s_now, mustChangePassword: false));
    }

    private static UserAccount Account() => UserAccount.Create(EmailAddress.Create("ana@box.com"), "Ana", "hash", s_now, mustChangePassword: false);
}

public sealed class UserAccountResetTests
{
    [Fact]
    public void AResetPassword_IsTemporaryEndsSessionsAndClearsALockout()
    {
        DateTimeOffset now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        UserAccount account = UserAccount.Create(EmailAddress.Create("ana@box.com"), "Ana", "hash", now, mustChangePassword: false);
        for (int attempt = 0; attempt < 6; attempt++)
        {
            account.RecordFailedSignIn(now);
        }

        string stamp = account.SecurityStamp;
        account.ResetPassword("temporary");

        Assert.True(account.MustChangePassword);
        Assert.NotEqual(stamp, account.SecurityStamp);
        Assert.False(account.IsLockedOut(now));
    }
}
