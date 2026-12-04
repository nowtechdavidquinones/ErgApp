using ErgApp.App.Contests;

namespace ErgApp.App.Tests.Contests;

public sealed class SharedLinkInboxTests
{
    [Fact]
    public void OnlyASharedWorkoutsLink_IsKept_AndItIsOpenedOnce()
    {
        int arrived = 0;
        void Count(object? sender, EventArgs e) => arrived++;
        SharedLinkInbox.Arrived += Count;
        try
        {
            SharedLinkInbox.Receive(new Uri("https://evil.example.com/share/ABCDEFGHJKMN"));
            SharedLinkInbox.Receive(new Uri("splitbox://other/ABCDEFGHJKMN"));
            SharedLinkInbox.Receive(new Uri("splitbox://share/ABC%2F..%2Fx"));
            string? none = SharedLinkInbox.Take();
            SharedLinkInbox.Receive(new Uri("splitbox://share/ABCDEFGHJKMN"));

            Assert.Null(none);
            Assert.Equal(1, arrived);
            Assert.Equal("ABCDEFGHJKMN", SharedLinkInbox.Take());
            Assert.Null(SharedLinkInbox.Take());
        }
        finally
        {
            SharedLinkInbox.Arrived -= Count;
        }
    }
}
