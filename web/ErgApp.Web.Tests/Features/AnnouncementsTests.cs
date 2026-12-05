using ErgApp.Contracts.V1.Announcements;
using ErgApp.Web.Features.Announcements;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Features;

public sealed class AnnouncementsTests
{
    [Fact]
    public void AnAnnouncement_IsShownUntilTheEndOfItsLastDay()
    {
        using Panel panel = new();
        DateOnly lastDay = DateOnly.FromDateTime(DateTime.Today).AddDays(3);
        AnnouncementDraft draft = new() { Title = " Sábado: open box ", Text = "  ", LastDay = lastDay };

        Assert.True(draft.TryBuild(out AnnouncementRequest? request, out string? problem), problem);
        Assert.Equal(("Sábado: open box", (string?)null), (request!.Title, request.Text));
        Assert.Equal(lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue), request.ExpiresAt.LocalDateTime);
    }

    [Fact]
    public void NoTitle_OrADayInThePast_IsSaidBeforeSending()
    {
        using Panel panel = new();
        AnnouncementDraft untitled = new() { Title = " " };
        AnnouncementDraft past = new() { Title = "Ayer", LastDay = DateOnly.FromDateTime(DateTime.Today).AddDays(-1) };

        Assert.False(untitled.TryBuild(out _, out string? noTitle));
        Assert.False(past.TryBuild(out _, out string? noDays));
        Assert.Equal("Ponle un título al anuncio.", noTitle);
        Assert.Equal("El último día tiene que estar entre hoy y dentro de 59 días.", noDays);
    }

    [Fact]
    public void AnExpiredOne_OpensForAnotherWeek_ToPutItUpAgain()
    {
        using Panel panel = new();
        AnnouncementResponse old = new(Guid.NewGuid(), Panel.BoxId, "Cerrado en Navidad", "Volvemos el 27", DateTimeOffset.Now.AddDays(-2), DateTimeOffset.Now.AddDays(-9), false);

        AnnouncementDraft draft = AnnouncementDraft.From(old);

        Assert.Equal(("Cerrado en Navidad", "Volvemos el 27"), (draft.Title, draft.Text));
        Assert.Equal(DateOnly.FromDateTime(DateTime.Today).AddDays(7), draft.LastDay);
    }
}
