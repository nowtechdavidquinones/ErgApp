using System.Globalization;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Wods;

/// <summary>
/// The box's WODs week by week, Monday to Sunday, as the app's planner: each day's WODs (the daily one first) and
/// whether a day still has no daily WOD. Deleting asks first, on the page.
/// </summary>
public sealed class WeekPlanner(Api api, Session session)
{
    public DateOnly Monday { get; private set; } = MondayOf(DateOnly.FromDateTime(DateTime.Today));

    public IReadOnlyList<WodResponse> Wods { get; private set; } = [];

    public string? Problem { get; private set; }

    /// <summary>The WOD waiting for the coach to confirm its deletion, if any.</summary>
    public Guid? Confirming { get; set; }

    public IEnumerable<DateOnly> Days => Enumerable.Range(0, 7).Select(Monday.AddDays);

    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The week of a day written as yyyy-MM-dd (the page's address), or this week.</summary>
    public void ShowWeekOf(string? day)
        => Monday = MondayOf(DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly asked) ? asked : DateOnly.FromDateTime(DateTime.Today));

    public IReadOnlyList<WodResponse> On(DateOnly day)
        => [.. Wods.Where(wod => wod.Day == day).OrderBy(wod => wod.Kind == WodKinds.Daily ? 0 : 1).ThenBy(wod => wod.OpensAt)];

    public bool HasDaily(DateOnly day) => Wods.Any(wod => wod.Day == day && wod.Kind == WodKinds.Daily);

    public async Task MoveAsync(int weeks)
    {
        Monday = Monday.AddDays(7 * weeks);
        await LoadAsync();
    }

    public async Task LoadAsync()
    {
        Problem = null;
        if (session.Box is null)
        {
            Wods = [];
            return;
        }

        try
        {
            string from = Monday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string to = Monday.AddDays(6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            Wods = [.. await api.GetAsync($"v1/boxes/{session.Box.BoxId}/wods?from={from}&to={to}", ContractsJsonContext.Default.IReadOnlyListWodResponse) ?? []];
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            Problem = Problems.Of(exception);
        }
    }

    public async Task DeleteAsync(WodResponse wod)
    {
        ArgumentNullException.ThrowIfNull(wod);
        Confirming = null;
        try
        {
            await api.SendAsync(HttpMethod.Delete, $"v1/boxes/{wod.BoxId}/wods/{wod.Id}");
            await LoadAsync();
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            Problem = Problems.Of(exception);
        }
    }
}
