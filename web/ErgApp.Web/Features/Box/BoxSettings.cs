using System.Globalization;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Box;

/// <summary>
/// The box's own data for its managers, as in the app: its name, its time zone (when its days start and end), the
/// age groups of its rankings and whether new WODs and challenges hide their ranking until they close.
/// </summary>
public sealed class BoxSettings(Api api, Session session) : Desk
{
    public BoxResponse? Box { get; private set; }

    public string Name { get; set; } = string.Empty;

    public string TimeZone { get; set; } = string.Empty;

    public string AgeLimits { get; set; } = string.Empty;

    public bool HideRankings { get; set; }

    public bool CanManage => session.Box is not null && session.CanManage;

    private string Base => $"v1/boxes/{session.Box!.BoxId}";

    /// <summary>Every time zone this browser knows, for the list to choose from.</summary>
    public static IReadOnlyList<string> TimeZones { get; } = [.. TimeZoneInfo.GetSystemTimeZones().Select(zone => zone.Id).Where(id => id.Contains('/', StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    public Task LoadAsync() => !CanManage ? Task.CompletedTask : RunAsync(async () =>
    {
        Box = await api.GetAsync(Base, ContractsJsonContext.Default.BoxResponse);
        if (Box is not null)
        {
            Name = Box.Name;
            TimeZone = Box.TimeZone;
            AgeLimits = string.Join(", ", Box.AgeLimits ?? []);
            HideRankings = Box.HidesRankingsByDefault;
        }
    });

    /// <summary>Saves only what changed; the panel's account is read again so the new name shows everywhere.</summary>
    public async Task SaveAsync()
    {
        if (Box is null)
        {
            return;
        }

        if (!TryReadAgeLimits(AgeLimits, out IReadOnlyList<int> limits))
        {
            Refuse(WebTexts.AdminInvalidAgeGroups);
            return;
        }

        bool saved = await RunAsync(async () =>
        {
            if (Name.Trim() != Box.Name)
            {
                await api.SendAsync(HttpMethod.Put, Base, new RenameBoxRequest(Name.Trim()), ContractsJsonContext.Default.RenameBoxRequest);
            }

            if (TimeZone.Trim() != Box.TimeZone)
            {
                await api.SendAsync(HttpMethod.Put, $"{Base}/time-zone", new ChangeTimeZoneRequest(TimeZone.Trim()), ContractsJsonContext.Default.ChangeTimeZoneRequest);
            }

            if (!limits.SequenceEqual(Box.AgeLimits ?? []))
            {
                await api.SendAsync(HttpMethod.Put, $"{Base}/age-groups", new AgeGroupsRequest(limits), ContractsJsonContext.Default.AgeGroupsRequest);
            }

            if (HideRankings != Box.HidesRankingsByDefault)
            {
                await api.SendAsync(HttpMethod.Put, $"{Base}/ranking-default", new RankingDefaultRequest(HideRankings), ContractsJsonContext.Default.RankingDefaultRequest);
            }

            await api.LoadAccountAsync();
        });
        if (saved)
        {
            await LoadAsync();
            Notice = WebTexts.AdminSaved;
        }
    }

    /// <summary>The ages where each group starts, as typed (19, 30, 40…): empty is the default groups.</summary>
    public static bool TryReadAgeLimits(string text, out IReadOnlyList<int> limits)
    {
        List<int> read = [];
        limits = read;
        foreach (string part in (text ?? string.Empty).Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int age) || age is < 10 or > 99 || (read.Count > 0 && age <= read[^1]))
            {
                return false;
            }

            read.Add(age);
        }

        return read.Count <= 10;
    }
}
