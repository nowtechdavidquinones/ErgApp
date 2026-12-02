namespace ErgApp.Server.Tests.Api;

/// <summary>
/// A box clock that is in the middle of its day while the tests run, so a test that does a WOD «an hour ago» never
/// lands on the box's previous day just after its midnight.
/// </summary>
internal static class DaytimeZone
{
    private static readonly string[] s_candidates = ["Europe/Madrid", "America/New_York", "America/Los_Angeles", "Pacific/Honolulu", "Asia/Tokyo", "Asia/Kolkata", "Pacific/Kiritimati"];

    public static string Id { get; } = s_candidates.First(id => LocalNow(id).Hour is >= 4 and < 20);

    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById(Id);

    public static DateOnly Today => DateOnly.FromDateTime(LocalNow(Id).DateTime);

    private static DateTimeOffset LocalNow(string id) => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(id));
}
