using ErgApp.Server.Domain.Athletes;

namespace ErgApp.Server.Domain.Tests;

public sealed class AthleteProfileTests
{
    [Theory]
    [InlineData(1986, 2026, "40-49")]
    [InlineData(1997, 2026, "19-29")]
    [InlineData(2010, 2026, "u19")]
    [InlineData(1950, 2026, "70+")]
    public void TheAgeGroup_IsTheConcept2One_ForThatYear_ByDefault(int born, int year, string expected)
    {
        AthleteProfile profile = AthleteProfile.For(Guid.NewGuid());
        profile.Change(Sex.Male, born, WeightClass.Heavy, 2026);

        Assert.Equal(expected, AgeBands.Concept2.CodeOf(profile.AgeIn(year)!.Value));
    }

    [Fact]
    public void NothingIsRequired_ButWhatIsGivenMustMakeSense()
    {
        Assert.Empty(AthleteProfile.Problems(null, null, null, 2026));
        Assert.Equal(["sex", "birth_year", "weight_class"], AthleteProfile.Problems((Sex)7, 2025, (WeightClass)9, 2026));
        Assert.Null(AthleteProfile.For(Guid.NewGuid()).AgeIn(2026));
    }

    [Fact]
    public void TheNickname_IsTidied_StaysWhenNotSent_GoesWhenSentEmpty_AndCannotBeLong()
    {
        AthleteProfile profile = AthleteProfile.For(Guid.NewGuid());

        profile.Change(null, null, null, 2026, "  La   Rayo ");
        string? tidied = profile.Nickname;
        profile.Change(Sex.Female, 1990, null, 2026);
        string? kept = profile.Nickname;
        profile.Change(Sex.Female, 1990, null, 2026, "   ");

        Assert.Equal("La Rayo", tidied);
        Assert.Equal("La Rayo", kept);
        Assert.Null(profile.Nickname);
        Assert.Equal(["nickname"], AthleteProfile.Problems(null, null, null, 2026, new string('x', AthleteProfile.MaximumNicknameLength + 1)));
        Assert.Equal(["nickname"], AthleteProfile.Problems(null, null, null, 2026, "Ana\u0007"));
    }
}
