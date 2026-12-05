using System.Globalization;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Stats;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Stats;

/// <summary>
/// The box's numbers for its coaches (the last 12 weeks, who is active, this month's metres and each WOD's turnout),
/// and one athlete's history in the box, fifty results at a time.
/// </summary>
public sealed class StatsDesk(Api api, Session session) : Desk
{
    public const int PageSize = 50;

    private readonly List<ResultSummaryResponse> _history = [];

    public BoxStatsResponse? Stats { get; private set; }

    public IReadOnlyList<MemberResponse> Members { get; private set; } = [];

    public IReadOnlyList<ResultSummaryResponse> History => _history;

    public DateTimeOffset? Next { get; private set; }

    public bool CanSee => session.Box is not null && session.CanCoach;

    private string Box => $"v1/boxes/{session.Box!.BoxId}";

    public Task LoadAsync() => !CanSee ? Task.CompletedTask : RunAsync(async () =>
    {
        Stats = await api.GetAsync($"{Box}/stats", ContractsJsonContext.Default.BoxStatsResponse);
        await LoadMembersAsync();
    });

    /// <summary>One athlete's history in the box, newest first.</summary>
    public Task HistoryAsync(Guid athleteId) => !CanSee ? Task.CompletedTask : RunAsync(async () =>
    {
        _history.Clear();
        Next = null;
        await LoadMembersAsync();
        await PageAsync(athleteId, null);
    });

    public Task MoreAsync(Guid athleteId) => Next is DateTimeOffset before ? RunAsync(() => PageAsync(athleteId, before)) : Task.CompletedTask;

    public string NameOf(Guid athleteId) => Members.FirstOrDefault(member => member.UserId == athleteId)?.DisplayName ?? string.Empty;

    /// <summary>The tallest week, for scaling the bars (at least 1 so an empty box draws flat).</summary>
    public long HighestMeters => Math.Max(1, Stats?.Weeks.Max(week => week.Meters) ?? 1);

    public static string Meters(long meters) => meters.ToString("N0", CultureInfo.CurrentCulture) + " m";

    private async Task LoadMembersAsync()
        => Members = [.. (await api.GetAsync($"{Box}/members", ContractsJsonContext.Default.IReadOnlyListMemberResponse) ?? [])
            .Where(member => !member.IsPending)
            .OrderBy(member => member.DisplayName, StringComparer.CurrentCulture)];

    private async Task PageAsync(Guid athleteId, DateTimeOffset? before)
    {
        string page = before is DateTimeOffset until ? $"&before={Uri.EscapeDataString(until.ToString("O", CultureInfo.InvariantCulture))}" : string.Empty;
        ResultsPageResponse? read = await api.GetAsync($"{Box}/results?athlete={athleteId}&take={PageSize}{page}", ContractsJsonContext.Default.ResultsPageResponse);
        _history.AddRange(read?.Items ?? []);
        Next = read?.Next;
    }
}
