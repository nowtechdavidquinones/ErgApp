using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Logbook;

public static class LogbookText
{
    /// <summary>What the server said about the Logbook, in the athlete's words.</summary>
    public static string Of<T>(CloudReply<T> reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        return reply.Unreachable ? AppResources.AdminOffline : reply.Code switch
        {
            null => string.Empty,
            "concept2_unavailable" => AppResources.LogbookUnavailable,
            "concept2_not_linked" => AppResources.LogbookNotLinked,
            "concept2_not_eligible" => AppResources.LogbookNotEligible,
            "not_found" => AppResources.LogbookNotOnServer,
            "signed_out" or "blocked" or "not_signed_in" => AppResources.LogbookSignIn,
            _ => Localized.Format(AppResources.AdminRejected, reply.Code),
        };
    }
}
