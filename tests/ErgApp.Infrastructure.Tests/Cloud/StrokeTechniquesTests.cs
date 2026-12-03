using ErgApp.Contracts.V1.Results;

namespace ErgApp.Infrastructure.Tests.Cloud;

public sealed class StrokeTechniquesTests
{
    private static readonly StrokeTechniqueValues s_technique = new(42, 1430, 520, 900, 990, 800, 1920, 745, [.. Enumerable.Range(0, StrokeTechniques.CurvePoints).Select(index => index * 31)]);

    [Fact]
    public void ATechnique_TravelsAsOneLine_AndReadsBackTheSame()
    {
        string line = StrokeTechniques.Encode(s_technique);

        Assert.True(StrokeTechniques.TryDecode(line, out StrokeTechniqueValues back));
        Assert.StartsWith("1|42|1430|520|900|990|800|1920|745|0,31,62", line, StringComparison.Ordinal);
        Assert.Equal(s_technique with { CurveThousandths = [] }, back with { CurveThousandths = [] });
        Assert.Equal(s_technique.CurveThousandths, back.CurveThousandths);
        Assert.True(line.Length < StrokeTechniques.LongestText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2|42|1430|520|900|990|800|1920|745|")]
    [InlineData("1|42|1430|520|900|990|800|1920|")]
    [InlineData("1|0|1430|520|900|990|800|1920|745|")]
    [InlineData("1|42|9999|520|900|990|800|1920|745|")]
    [InlineData("1|42|1430|-5|900|990|800|1920|745|")]
    [InlineData("1|42|1430|520|900|990|800|1920|745|1,2,3")]
    [InlineData("1|42|1430|520|900|990|800|1920|745|1001,0")]
    public void ALineThatIsNotATechnique_OrHasImpossibleNumbers_IsNotOne(string? line)
        => Assert.False(StrokeTechniques.TryDecode(line, out _));

    [Fact]
    public void ATechniqueWithoutCurve_IsStillOne()
        => Assert.True(StrokeTechniques.TryDecode("1|42|1430|520|900|990|800|1920|745|", out StrokeTechniqueValues back) && back.CurveThousandths.Count == 0);
}
