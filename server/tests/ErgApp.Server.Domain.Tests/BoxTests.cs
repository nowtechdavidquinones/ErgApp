using ErgApp.Server.Domain.Accounts;

namespace ErgApp.Server.Domain.Tests;

public sealed class BoxTests
{
    [Fact]
    public void ABox_KnowsWhatDayItIs_OnItsOwnClock()
    {
        Box box = Box.Create("Box", DateTimeOffset.UtcNow);

        Assert.Equal("Europe/Madrid", box.TimeZone);
        Assert.Equal(new DateOnly(2026, 12, 2), box.DayAt(new DateTimeOffset(2026, 12, 1, 23, 30, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 23, 0, 0, TimeSpan.Zero), box.StartOf(new DateOnly(2026, 12, 2)));
        Assert.Equal(new DateTimeOffset(2026, 6, 30, 22, 0, 0, TimeSpan.Zero), box.StartOf(new DateOnly(2026, 7, 1)));
    }

    [Fact]
    public void OnlyARealTimeZone_IsAccepted()
    {
        Box box = Box.Create("Box", DateTimeOffset.UtcNow);

        box.ChangeTimeZone("America/Mexico_City");

        Assert.Equal("America/Mexico_City", box.TimeZone);
        Assert.Throws<ArgumentException>(() => box.ChangeTimeZone("Mars/Olympus"));
        Assert.False(Box.IsKnownTimeZone(null));
    }
}
