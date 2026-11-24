using ErgApp.Domain.Results;

namespace ErgApp.Domain.Tests.Results;

public sealed class CompletedWorkoutIdTests
{
    [Fact]
    public void Constructor_WithEmptyGuid_Throws()
    {
        Assert.Throws<ArgumentException>(() => new CompletedWorkoutId(Guid.Empty));
    }

    [Fact]
    public void New_CreatesDifferentIds()
    {
        Assert.NotEqual(CompletedWorkoutId.New(), CompletedWorkoutId.New());
    }
}
