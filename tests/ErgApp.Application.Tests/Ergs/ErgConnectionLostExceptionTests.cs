using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

namespace ErgApp.Application.Tests.Ergs;

public sealed class ErgConnectionLostExceptionTests
{
    [Fact]
    public void Constructor_IdentifiesTheLostMachine()
    {
        TimeoutException cause = new();

        ErgConnectionLostException exception = new(MachineType.RowErg, "430000001", cause);

        Assert.Equal(MachineType.RowErg, exception.Machine);
        Assert.Equal("430000001", exception.SerialNumber);
        Assert.Same(cause, exception.InnerException);
        Assert.Contains("430000001", exception.Message, StringComparison.Ordinal);
    }
}
