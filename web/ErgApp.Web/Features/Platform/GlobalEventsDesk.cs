using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Contests;
using ErgApp.Contracts.V1.GlobalEvents;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Web.Features.Challenges;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Platform;

/// <summary>
/// The events every box can join, for the platform's admins: global WODs (a workout open between two moments) and
/// global challenges. Creating or deleting one carries a reason; athletes keep their results when one is deleted.
/// </summary>
public sealed class GlobalEventsDesk(Api api, Session session) : Desk
{
    public GlobalEventsResponse? Events { get; private set; }

    public string Reason { get; set; } = string.Empty;

    /// <summary>The event waiting for the admin to confirm its deletion.</summary>
    public Guid? Confirming { get; set; }

    public bool IsAdmin => session.IsPlatformAdmin;

    public Task LoadAsync() => !IsAdmin ? Task.CompletedTask : RunAsync(async () => Events = await api.GetAsync("v1/global", ContractsJsonContext.Default.GlobalEventsResponse));

    /// <summary>A global WOD from a WOD written in the editor: its workout, open from its opening to its close.</summary>
    public async Task<bool> SaveWodAsync(WodDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        draft.AllDay = false;
        if (!draft.TryBuild(out WodRequest? wod, out string? problem))
        {
            Refuse(problem!);
            return false;
        }

        if (!HasReason(out string reason))
        {
            return false;
        }

        ContestRequest contest = new(wod!.Title, wod.Description, wod.Scoring, wod.TransitionsIncluded, wod.TimeCapMs, wod.Segments, wod.OpensAt!.Value, wod.ClosesAt!.Value, wod.Attempts);
        return await RunAsync(() => api.SendAsync(HttpMethod.Post, "v1/platform/global/wods", new GlobalWodRequest(contest, reason), ContractsJsonContext.Default.GlobalWodRequest));
    }

    public async Task<bool> SaveChallengeAsync(ChallengeDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!draft.TryBuild(out ChallengeRequest? challenge, out string? problem))
        {
            Refuse(problem!);
            return false;
        }

        return HasReason(out string reason)
            && await RunAsync(() => api.SendAsync(HttpMethod.Post, "v1/platform/global/challenges", new GlobalChallengeRequest(challenge!, reason), ContractsJsonContext.Default.GlobalChallengeRequest));
    }

    public Task DeleteWodAsync(Guid id) => DeleteAsync($"v1/platform/global/wods/{id}/delete");

    public Task DeleteChallengeAsync(Guid id) => DeleteAsync($"v1/platform/global/challenges/{id}/delete");

    private async Task DeleteAsync(string path)
    {
        Confirming = null;
        if (HasReason(out string reason) && await RunAsync(() => api.SendAsync(HttpMethod.Post, path, new PlatformActionRequest(reason), ContractsJsonContext.Default.PlatformActionRequest)))
        {
            Reason = string.Empty;
            await LoadAsync();
        }
    }

    private bool HasReason(out string reason)
    {
        reason = Reason.Trim();
        if (reason.Length > 0)
        {
            return true;
        }

        Refuse(WebTexts.PlatformReasonRequired);
        return false;
    }
}
