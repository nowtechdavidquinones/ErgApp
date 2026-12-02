using ErgApp.Server.Domain.Athletes;

namespace ErgApp.Server.Domain.Tests;

public sealed class AgeBandsTests
{
    [Fact]
    public void Concept2s_AreTheDefault_WithTheCodesTheRankingsUse()
    {
        Assert.Equal(["u19", "19-29", "30-39", "40-49", "50-59", "60-69", "70+"], AgeBands.Concept2.Codes);
        Assert.Same(AgeBands.Concept2, AgeBands.Parse(null));
        Assert.Same(AgeBands.Concept2, AgeBands.Parse("19,banana"));
    }

    [Fact]
    public void ABox_ChoosesItsOwn_LikeErgZones()
    {
        AgeBands ergZone = AgeBands.Of([20, 30, 40, 50, 60]);

        Assert.Equal(["u20", "20-29", "30-39", "40-49", "50-59", "60+"], ergZone.Codes);
        Assert.Equal(("u20", "20-29", "60+"), (ergZone.CodeOf(19), ergZone.CodeOf(20), ergZone.CodeOf(84)));
        Assert.Equal(ergZone, AgeBands.Parse(ergZone.Stored));
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 30, 20 })]
    [InlineData(new[] { 20, 20 })]
    [InlineData(new[] { 9, 20 })]
    [InlineData(new[] { 20, 100 })]
    [InlineData(new[] { 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21 })]
    public void GroupsThatCannotBe_AreRefused(int[] limits)
    {
        Assert.False(AgeBands.AreValid(limits));
        Assert.Throws<ArgumentException>(() => AgeBands.Of(limits));
    }

    [Theory]
    [InlineData("u19", true)]
    [InlineData("30-39", true)]
    [InlineData("70+", true)]
    [InlineData("30_39", false)]
    [InlineData("' OR 1=1", false)]
    public void AFiltersCode_IsCheckedForItsShape(string code, bool looksRight)
        => Assert.Equal(looksRight, AgeBands.LooksLikeCode(code));
}
