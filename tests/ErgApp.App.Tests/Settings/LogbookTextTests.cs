using ErgApp.App.Logbook;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Tests.Fakes;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Tests.Settings;

public sealed class LogbookTextTests
{
    public LogbookTextTests() => TestCulture.Use();

    [Fact]
    public void WhatTheServerSays_AboutTheLogbook_IsSaidInTheAthletesWords()
    {
        Assert.Equal(AppResources.LogbookNotLinked, LogbookText.Of(new CloudReply<string>(null, "concept2_not_linked", [], false)));
        Assert.Equal(AppResources.LogbookNotEligible, LogbookText.Of(new CloudReply<string>(null, "concept2_not_eligible", ["amrap"], false)));
        Assert.Equal(AppResources.LogbookNotOnServer, LogbookText.Of(new CloudReply<string>(null, "not_found", [], false)));
        Assert.Equal(AppResources.AdminOffline, LogbookText.Of(new CloudReply<string>(null, null, [], true)));
        Assert.Equal(string.Empty, LogbookText.Of(new CloudReply<string>("pending", null, [], false)));
    }
}
