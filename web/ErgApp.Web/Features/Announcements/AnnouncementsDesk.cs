using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Announcements;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Announcements;

/// <summary>
/// The box's announcements for its coaches: all of them, newest first (those already expired too, to put them up
/// again), a form to write a new one or change one, and taking one down (asked first on the page). Posting one tells
/// everyone in the box, with a push; changing it tells nobody again.
/// </summary>
public sealed class AnnouncementsDesk(Api api, Session session) : Desk
{
    public IReadOnlyList<AnnouncementResponse> Announcements { get; private set; } = [];

    public AnnouncementDraft Draft { get; private set; } = new();

    public Guid? Confirming { get; set; }

    public bool CanEdit => session.Box is not null && session.CanCoach;

    private string Base => $"v1/boxes/{session.Box!.BoxId}/announcements";

    public Task LoadAsync() => !CanEdit ? Task.CompletedTask : RunAsync(async ()
        => Announcements = await api.GetAsync($"{Base}?all=true", ContractsJsonContext.Default.IReadOnlyListAnnouncementResponse) ?? []);

    public void Edit(AnnouncementResponse announcement) => Draft = AnnouncementDraft.From(announcement);

    public void New() => Draft = new AnnouncementDraft();

    public async Task SaveAsync()
    {
        if (!Draft.TryBuild(out AnnouncementRequest? request, out string? problem))
        {
            Refuse(problem!);
            return;
        }

        bool isNew = Draft.Id is null;
        bool saved = await RunAsync(() => Draft.Id is Guid id
            ? api.SendAsync(HttpMethod.Put, $"{Base}/{id}", request!, ContractsJsonContext.Default.AnnouncementRequest)
            : api.SendAsync(HttpMethod.Post, Base, request!, ContractsJsonContext.Default.AnnouncementRequest));
        if (saved)
        {
            Draft = new AnnouncementDraft();
            await LoadAsync();
            Notice = isNew ? WebTexts.AnnouncementPosted : WebTexts.AnnouncementChanged;
        }
    }

    public async Task DeleteAsync(AnnouncementResponse announcement)
    {
        ArgumentNullException.ThrowIfNull(announcement);
        Confirming = null;
        if (await RunAsync(() => api.SendAsync(HttpMethod.Delete, $"{Base}/{announcement.Id}")))
        {
            Announcements = [.. Announcements.Where(other => other.Id != announcement.Id)];
            if (Draft.Id == announcement.Id)
            {
                Draft = new AnnouncementDraft();
            }
        }
    }
}

/// <summary>An announcement being written: the title, the text and the last day it is shown (until the end of that day, in this browser's time).</summary>
public sealed class AnnouncementDraft
{
    public Guid? Id { get; init; }

    public string Title { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public DateOnly LastDay { get; set; } = DateOnly.FromDateTime(DateTime.Today).AddDays(7);

    public static AnnouncementDraft From(AnnouncementResponse announcement)
    {
        ArgumentNullException.ThrowIfNull(announcement);
        DateOnly lastDay = DateOnly.FromDateTime(announcement.ExpiresAt.ToLocalTime().AddMinutes(-1).DateTime);
        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        return new AnnouncementDraft
        {
            Id = announcement.Id,
            Title = announcement.Title,
            Text = announcement.Text ?? string.Empty,
            // An expired one comes back for another week: putting it up again is why it was opened.
            LastDay = lastDay < today ? today.AddDays(7) : lastDay,
        };
    }

    public bool TryBuild(out AnnouncementRequest? request, out string? problem)
    {
        request = null;
        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        if (string.IsNullOrWhiteSpace(Title))
        {
            problem = WebTexts.AnnouncementNoTitle;
            return false;
        }

        if (LastDay < today || LastDay > today.AddDays(59))
        {
            problem = WebTexts.AnnouncementDays;
            return false;
        }

        DateTime endOfDay = LastDay.AddDays(1).ToDateTime(TimeOnly.MinValue);
        DateTimeOffset expiresAt = new(endOfDay, TimeZoneInfo.Local.GetUtcOffset(endOfDay));
        request = new AnnouncementRequest(Title.Trim(), string.IsNullOrWhiteSpace(Text) ? null : Text.Trim(), expiresAt);
        problem = null;
        return true;
    }
}
