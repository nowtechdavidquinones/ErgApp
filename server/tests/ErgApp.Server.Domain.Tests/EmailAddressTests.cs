using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Domain.Tests;

public sealed class EmailAddressTests
{
    [Fact]
    public void Create_KeepsItTrimmedAndInLowerCase()
    {
        Assert.Equal("david@box.com", EmailAddress.Create("  David@Box.COM ").Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("david")]
    [InlineData("@box.com")]
    [InlineData("david@")]
    [InlineData("david@box")]
    [InlineData("da vid@box.com")]
    [InlineData("a@b@box.com")]
    public void TryCreate_NotAnAddress_Fails(string text)
    {
        Assert.False(EmailAddress.TryCreate(text, out _));
    }

    [Fact]
    public void TwoAddressesDifferingOnlyInCapitals_AreTheSame()
    {
        Assert.Equal(EmailAddress.Create("Ana@Box.com"), EmailAddress.Create("ana@box.com"));
    }
}
