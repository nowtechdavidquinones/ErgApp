using System.Globalization;
using System.Text;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Results;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Results;

/// <summary>
/// Every result of the box, newest first and fifty at a time, as the app's «Resultados del box»: archived (out of the
/// rankings and challenges, kept) or back, given to who really did it, and the whole list as a spreadsheet.
/// </summary>
public sealed class BoxResultsBook(Api api, Session session) : Desk
{
    public const int PageSize = 50;
    public const char Separator = ';';

    private readonly List<ResultSummaryResponse> _items = [];

    public IReadOnlyList<ResultSummaryResponse> Items => _items;

    /// <summary>Where the next, older page starts; none when everything is shown.</summary>
    public DateTimeOffset? Next { get; private set; }

    /// <summary>Who a result can be given to: the box's active members.</summary>
    public IReadOnlyList<MemberResponse> Members { get; private set; } = [];

    public Guid? Confirming { get; set; }

    public Guid? Moving { get; set; }

    public string MoveTo { get; set; } = string.Empty;

    public bool CanSee => session.Box is not null && session.CanCoach;

    private string Results => $"v1/boxes/{session.Box!.BoxId}/results";

    public Task LoadAsync() => !CanSee ? Task.CompletedTask : RunAsync(async () =>
    {
        _items.Clear();
        await PageAsync(null);
        Members = [.. (await api.GetAsync($"v1/boxes/{session.Box!.BoxId}/members", ContractsJsonContext.Default.IReadOnlyListMemberResponse) ?? [])
            .Where(member => !member.IsSuspended && !member.IsPending)
            .OrderBy(member => member.DisplayName, StringComparer.CurrentCulture)];
    });

    public Task MoreAsync() => Next is DateTimeOffset before ? RunAsync(() => PageAsync(before)) : Task.CompletedTask;

    public async Task ArchiveAsync(ResultSummaryResponse result, bool archived)
    {
        ArgumentNullException.ThrowIfNull(result);
        Confirming = null;
        if (await RunAsync(() => api.SendAsync(HttpMethod.Put, $"{Results}/{result.Id}/archived", new ArchiveResultRequest(archived), ContractsJsonContext.Default.ArchiveResultRequest)))
        {
            Replace(result with { Archived = archived });
        }
    }

    /// <summary>Gives the result to the member chosen in <see cref="MoveTo"/>; both are told.</summary>
    public async Task TransferAsync(ResultSummaryResponse result)
    {
        ArgumentNullException.ThrowIfNull(result);
        MemberResponse? to = Members.FirstOrDefault(member => member.UserId.ToString() == MoveTo);
        if (to is null)
        {
            return;
        }

        if (await RunAsync(() => api.SendAsync(HttpMethod.Put, $"{Results}/{result.Id}/athlete", new TransferResultRequest(to.UserId), ContractsJsonContext.Default.TransferResultRequest)))
        {
            Replace(result with { UserId = to.UserId, DisplayName = to.DisplayName });
            Notice = Text.Format(WebTexts.AdminTransferred, to.DisplayName);
            Moving = null;
            MoveTo = string.Empty;
        }
    }

    /// <summary>What is special about a result, in words: archived, over the cadence cap, out of the rankings, hidden, typed in.</summary>
    public static IReadOnlyList<string> FlagsOf(ResultSummaryResponse result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return [.. new[]
        {
            result.Archived ? WebTexts.AdminFlagArchived : null,
            result.BrokeRateCap ? WebTexts.AdminFlagRateCap : null,
            result.Review == ResultReviews.Disqualified ? WebTexts.AdminFlagDisqualified : null,
            result.Hidden ? WebTexts.AdminFlagHidden : null,
            result.Origin == ResultOrigins.Manual ? WebTexts.AdminFlagManual : null,
        }.OfType<string>()];
    }

    /// <summary>
    /// The results shown as a spreadsheet, as the app exports them: separated by «;», UTF-8 with its mark (accents),
    /// and no cell starting like a formula.
    /// </summary>
    public string Csv()
    {
        StringBuilder text = new("﻿");
        Line(text, [WebTexts.CsvAthlete, WebTexts.CsvDate, WebTexts.CsvWorkout, WebTexts.CsvTotalTime, WebTexts.CsvTotalMeters, WebTexts.CsvTotalCalories, WebTexts.CsvFlags]);
        foreach (ResultSummaryResponse result in _items.OrderBy(result => result.StartedAt))
        {
            Line(text,
            [
                result.DisplayName,
                result.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                result.Name,
                Format.Time(result.TotalTimeMs),
                result.TotalMeters.ToString(CultureInfo.CurrentCulture),
                result.TotalCalories.ToString(CultureInfo.CurrentCulture),
                string.Join(" · ", FlagsOf(result)),
            ]);
        }

        return text.ToString();
    }

    public static string Cell(string? value)
    {
        string text = value ?? string.Empty;
        if (text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            text = "'" + text;
        }

        return text.IndexOfAny([Separator, '"', '\n', '\r', ',']) >= 0 ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : text;
    }

    private static void Line(StringBuilder text, IReadOnlyList<string?> cells) => text.Append(string.Join(Separator, cells.Select(Cell))).Append("\r\n");

    private async Task PageAsync(DateTimeOffset? before)
    {
        string page = before is DateTimeOffset until ? $"&before={Uri.EscapeDataString(until.ToString("O", CultureInfo.InvariantCulture))}" : string.Empty;
        ResultsPageResponse? read = await api.GetAsync($"{Results}?take={PageSize}{page}", ContractsJsonContext.Default.ResultsPageResponse);
        _items.AddRange(read?.Items ?? []);
        Next = read?.Next;
    }

    private void Replace(ResultSummaryResponse changed)
    {
        int at = _items.FindIndex(result => result.Id == changed.Id);
        if (at >= 0)
        {
            _items[at] = changed;
        }
    }
}
