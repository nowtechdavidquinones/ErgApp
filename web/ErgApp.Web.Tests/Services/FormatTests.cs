using ErgApp.Web.Services;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Services;

public sealed class FormatTests
{
    [Theory]
    [InlineData(95_000, "1:35")]
    [InlineData(3_725_000, "1:02:05")]
    [InlineData(0, "0:00")]
    public void Times_AreWrittenAsTheBoxWritesThem(int milliseconds, string expected)
        => Assert.Equal(expected, Format.Time(milliseconds));

    [Fact]
    public void APace_KeepsItsTenths() => Assert.Equal("1:55.4", Format.Pace(115_400));

    [Theory]
    [InlineData("1:30", 90_000)]
    [InlineData("12:00", 720_000)]
    [InlineData("1:02:03", 3_723_000)]
    [InlineData("45", 45_000)]
    [InlineData("1:55.4", 115_400)]
    [InlineData("1:55,4", 115_400)]
    public void Times_AreRead_InEveryWayACoachTypesThem(string text, int expected)
    {
        Assert.True(Format.TryReadTime(text, out int milliseconds));
        Assert.Equal(expected, milliseconds);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("1:60")]
    [InlineData("1.5:00")]
    [InlineData("1::00")]
    [InlineData("-1:00")]
    [InlineData("0")]
    [InlineData("un minuto")]
    public void Nonsense_IsNotATime(string text) => Assert.False(Format.TryReadTime(text, out _));

    [Fact]
    public void ADay_IsWrittenInThePanelsLanguage()
    {
        using Panel spanish = new(language: Language.Spanish);
        Assert.Equal("viernes 4 de diciembre", Format.Day(new DateOnly(2026, 12, 4)));
        Language.Apply(Language.English);
        Assert.Equal("Friday, 4 December", Format.Day(new DateOnly(2026, 12, 4)));
        Language.Apply(Language.Spanish);
    }
}
