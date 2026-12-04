using System.Globalization;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Wods;

/// <summary>
/// A WOD's ranking as the app shows it, with its filters (division, women or men, age group, how it was measured).
/// The coach sees it even while it is hidden from the athletes until the WOD closes.
/// </summary>
public sealed class RankingBoard(Api api, Session session) : Desk
{
    public WodRankingResponse? Ranking { get; private set; }

    public string Division { get; set; } = string.Empty;

    public string Sex { get; set; } = string.Empty;

    public string Age { get; set; } = string.Empty;

    public string Origin { get; set; } = string.Empty;

    public Task LoadAsync(Guid wodId) => session.Box is null ? Task.CompletedTask : RunAsync(async () =>
    {
        List<string> query = [];
        Add(query, "division", Division);
        Add(query, "sex", Sex);
        Add(query, "age", Age);
        Add(query, "origin", Origin);
        string path = $"v1/boxes/{session.Box!.BoxId}/wods/{wodId}/ranking" + (query.Count == 0 ? string.Empty : "?" + string.Join('&', query));
        Ranking = await api.GetAsync(path, ContractsJsonContext.Default.WodRankingResponse);
    });

    /// <summary>A row's score: the time when finished, otherwise the segments done and the meters of the last.</summary>
    public static string ScoreOf(WodRankingRowResponse row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.IsFinished
            ? Format.Time(row.TotalTimeMs)
            : $"{Text.Format(WebTexts.RankingSegments, row.CompletedSegments)} · {row.TotalMeters.ToString("N0", CultureInfo.CurrentCulture)} m";
    }

    public static string OriginOf(WodRankingRowResponse row)
        => row?.Origin == ResultOrigins.Manual ? WebTexts.RankingByHand : WebTexts.RankingMonitor;

    private static void Add(List<string> query, string name, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            query.Add($"{name}={Uri.EscapeDataString(value)}");
        }
    }
}
