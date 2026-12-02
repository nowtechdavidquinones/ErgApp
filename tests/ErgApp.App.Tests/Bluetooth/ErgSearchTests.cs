using System.Runtime.CompilerServices;

using ErgApp.App.Bluetooth;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.Application.Ergs;

namespace ErgApp.App.Tests.Bluetooth;

public sealed class ErgSearchTests
{
    private static readonly DiscoveredErg s_first = new("device-1", "430000001");
    private static readonly DiscoveredErg s_second = new("device-2", "430000002");

    public ErgSearchTests() => TestCulture.Use();

    private static async IAsyncEnumerable<DiscoveredErg> Found([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        yield return s_first;
        yield return s_second;
    }

    private static async IAsyncEnumerable<DiscoveredErg> Failing([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        yield return s_first;
        throw new InvalidOperationException("radio off");
    }

    [Fact]
    public async Task TheMonitorsFound_FillTheList_AndTheOutcomeIsLeftToTheScreen()
    {
        List<DiscoveredErg> found = [new DiscoveredErg("old", "430000009")];
        List<string> said = [];

        string? stopped = await new ErgSearch(new FakeScanner(Found), new FakeReadiness()).SearchAsync(found, said.Add);

        Assert.Null(stopped);
        Assert.Equal([s_first, s_second], found);
        Assert.Equal([AppResources.Searching], said);
    }

    [Fact]
    public async Task BluetoothOff_StopsItBeforeSearching()
    {
        List<DiscoveredErg> found = [s_first];

        string? stopped = await new ErgSearch(new FakeScanner(Found), new FakeReadiness("Bluetooth is off")).SearchAsync(found, _ => { });

        Assert.Equal("Bluetooth is off", stopped);
        Assert.Equal([s_first], found);
    }

    [Fact]
    public async Task ASearchThatFails_SaysWhy_AndKeepsWhatItFound()
    {
        List<DiscoveredErg> found = [];

        string? stopped = await new ErgSearch(new FakeScanner(Failing), new FakeReadiness()).SearchAsync(found, _ => { });

        Assert.Equal(Localized.Format(AppResources.SearchFailed, "radio off"), stopped);
        Assert.Equal([s_first], found);
    }
}
