using ErgApp.Web.Services;

namespace ErgApp.Web.Tests.Services;

public sealed class TextTests
{
    [Fact]
    public void ACount_TakesTheSingularForOne_AndThePluralOtherwise()
    {
        Assert.Equal("1 entreno", Text.Count("{0} entreno|{0} entrenos", 1));
        Assert.Equal("0 entrenos", Text.Count("{0} entreno|{0} entrenos", 0));
        Assert.Equal("3 entrenos", Text.Count("{0} entreno|{0} entrenos", 3));
        Assert.Equal("2 lo siguen", Text.Count("{0} lo siguen", 2));
    }
}
