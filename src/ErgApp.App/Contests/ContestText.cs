using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Wods;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Contests;

/// <summary>How a contest between friends reads: when it is open, and what the server said about an action on it.</summary>
public static class ContestText
{
    public static string Window(CloudContest contest, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(contest);
        if (contest.IsClosedAt(now))
        {
            return AppResources.WodClosed;
        }

        return contest.IsOpenAt(now)
            ? WodFormat.Closes(contest.ClosesAt, now)
            : Localized.Format(AppResources.ContestOpensAt, contest.OpensAt.ToLocalTime().ToString("ddd d MMM HH:mm", CultureInfo.CurrentCulture));
    }

    /// <summary>The code in two halves, easier to read out: ABCD-2345.</summary>
    public static string Code(string code) => code is { Length: 8 } ? $"{code[..4]}-{code[4..]}" : code;

    public static string Of<T>(CloudReply<T> reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (reply.Unreachable)
        {
            return AppResources.ContestOffline;
        }

        string details = string.Join(",", reply.Details);
        return reply.Code switch
        {
            null => string.Empty,
            "not_found" => AppResources.ContestNotFound,
            "contest_full" => AppResources.ContestFull,
            "contest_closed" => AppResources.ContestClosedToJoin,
            "contest_has_results" => AppResources.ContestHasResults,
            "invalid_contest" when details.Contains("too_many", StringComparison.Ordinal) => AppResources.ContestTooMany,
            "invalid_contest" when details.Contains("window", StringComparison.Ordinal) => AppResources.ContestBadWindow,
            "invalid_contest" => Localized.Format(AppResources.ContestInvalid, details),
            "forbidden" => AppResources.ContestOnlyCreator,
            "signed_out" or "blocked" => AppResources.AccountEndedByServer,
            _ => Localized.Format(AppResources.AdminRejected, reply.Code),
        };
    }
}
