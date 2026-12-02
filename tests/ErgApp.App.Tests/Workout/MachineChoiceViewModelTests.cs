using System.Runtime.CompilerServices;

using ErgApp.App.Bluetooth;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

namespace ErgApp.App.Tests.Workout;

public sealed class MachineChoiceViewModelTests
{
    private static readonly DiscoveredErg s_rower = new("device-1", "430000001");
    private static readonly DiscoveredErg s_ski = new("device-2", "430000002");

    public MachineChoiceViewModelTests() => TestCulture.Use();

    private static MachineChoiceViewModel Choice(params DiscoveredErg[] nearby)
    {
        async IAsyncEnumerable<DiscoveredErg> Scan([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (DiscoveredErg erg in nearby)
            {
                await Task.Yield();
                yield return erg;
            }
        }

        return new MachineChoiceViewModel(new ErgSearch(new FakeScanner(Scan), new FakeReadiness()));
    }

    [Fact]
    public void EachMachine_GetsAChoice_AndTheWorkoutCanStartOnceAllHaveTheirMonitor()
    {
        MachineChoiceViewModel choice = Choice();
        int changes = 0;
        choice.Changed += (_, _) => changes++;

        choice.For([MachineType.RowErg, MachineType.SkiErg]);
        Assert.Equal([MachineType.RowErg, MachineType.SkiErg], choice.Assignments.Select(assignment => assignment.Machine));
        Assert.False(choice.IsComplete);

        choice.Assignments[0].SelectedErg = s_rower;
        choice.Assignments[1].SelectedErg = s_ski;

        Assert.True(choice.IsComplete);
        Assert.Equal(2, changes);
        Assert.Equal(s_ski, choice.Selected()[MachineType.SkiErg]);
    }

    [Fact]
    public void TheMonitorPickedForAMachine_IsRememberedForTheNextWorkout()
    {
        MachineChoiceViewModel choice = Choice();
        choice.For([MachineType.RowErg]);
        choice.Assignments[0].SelectedErg = s_rower;

        choice.For([MachineType.SkiErg, MachineType.RowErg]);

        Assert.Null(choice.Assignments[0].SelectedErg);
        Assert.Equal(s_rower, choice.Assignments[1].SelectedErg);
    }

    [Fact]
    public async Task TheSearch_FillsTheListEveryChoiceOffers()
    {
        MachineChoiceViewModel choice = Choice(s_rower, s_ski);
        choice.For([MachineType.RowErg]);

        string said = await choice.SearchAsync(_ => { });

        Assert.Equal(AppResources.ChoosePm5PerMachine, said);
        Assert.Equal([s_rower, s_ski], choice.Assignments[0].AvailableErgs);
    }

    [Fact]
    public async Task ASearchThatFindsNothing_SaysSo()
        => Assert.Equal(AppResources.NoPm5Found, await Choice().SearchAsync(_ => { }));
}
