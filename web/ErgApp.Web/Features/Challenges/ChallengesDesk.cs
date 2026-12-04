using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Challenges;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Challenges;

/// <summary>
/// The box's challenges for its coaches: the list (newest first), each one's ranking, writing them and deleting them
/// (asked first on the page). The same requests the app sends; the server keeps a started challenge from changing.
/// </summary>
public sealed class ChallengesDesk(Api api, Session session) : Desk
{
    public IReadOnlyList<ChallengeResponse> Challenges { get; private set; } = [];

    public ChallengeRankingResponse? Ranking { get; private set; }

    public Guid? Confirming { get; set; }

    public string Sex { get; set; } = string.Empty;

    public string Age { get; set; } = string.Empty;

    public bool CanEdit => session.Box is not null && session.CanCoach;

    private string Base => $"v1/boxes/{session.Box!.BoxId}/challenges";

    public Task LoadAsync() => session.Box is null ? Task.CompletedTask : RunAsync(async ()
        => Challenges = [.. (await api.GetAsync(Base, ContractsJsonContext.Default.IReadOnlyListChallengeResponse) ?? []).OrderByDescending(challenge => challenge.FirstDay)]);

    public async Task<ChallengeDraft?> OpenAsync(Guid id)
    {
        ChallengeResponse? found = null;
        await RunAsync(async () => found = (await api.GetAsync(Base, ContractsJsonContext.Default.IReadOnlyListChallengeResponse) ?? []).FirstOrDefault(challenge => challenge.Id == id));
        return found is null ? null : ChallengeDraft.From(found);
    }

    /// <summary>Saves the draft; false with <see cref="Desk.Problem"/> said when something is wrong.</summary>
    public async Task<bool> SaveAsync(ChallengeDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!draft.TryBuild(out ChallengeRequest? request, out string? problem))
        {
            Refuse(problem!);
            return false;
        }

        return await RunAsync(() => draft.Id is Guid id
            ? api.SendAsync(HttpMethod.Put, $"{Base}/{id}", request!, ContractsJsonContext.Default.ChallengeRequest)
            : api.SendAsync(HttpMethod.Post, Base, request!, ContractsJsonContext.Default.ChallengeRequest));
    }

    public async Task DeleteAsync(ChallengeResponse challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        Confirming = null;
        if (await RunAsync(() => api.SendAsync(HttpMethod.Delete, $"{Base}/{challenge.Id}")))
        {
            Challenges = [.. Challenges.Where(other => other.Id != challenge.Id)];
        }
    }

    public Task RankingAsync(Guid id) => RunAsync(async () =>
    {
        List<string> query = [];
        if (Sex.Length > 0)
        {
            query.Add($"sex={Uri.EscapeDataString(Sex)}");
        }

        if (Age.Length > 0)
        {
            query.Add($"age={Uri.EscapeDataString(Age)}");
        }

        Ranking = await api.GetAsync($"{Base}/{id}/ranking" + (query.Count == 0 ? string.Empty : "?" + string.Join('&', query)), ContractsJsonContext.Default.ChallengeRankingResponse);
    });
}
