using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Admin;

/// <summary>What the server said about a box action, in the coach's words.</summary>
public static class AdminText
{
    public static string Of<T>(CloudReply<T> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Unreachable)
        {
            return AppResources.AdminOffline;
        }

        string details = string.Join(",", result.Details);
        return result.Code switch
        {
            null => string.Empty,
            "wod_has_results" => AppResources.AdminWodHasResults,
            "challenge_started" => AppResources.AdminChallengeStarted,
            "invalid_wod" when details.Contains("daily_taken", StringComparison.Ordinal) => AppResources.AdminDailyTaken,
            "invalid_wod" when details.Contains("window", StringComparison.Ordinal) => AppResources.AdminBadWindow,
            "invalid_wod" => Localized.Format(AppResources.AdminInvalidWod, details),
            "invalid_challenge" => Localized.Format(AppResources.AdminInvalidChallenge, details),
            "invalid_announcement" => AppResources.AnnouncementInvalid,
            "invalid_plan" => AppResources.TrainingPlanInvalid,
            "last_manager" => AppResources.AdminLastManager,
            "already_member" => AppResources.AdminAlreadyMember,
            "invalid_email" => AppResources.AdminInvalidEmail,
            "forbidden" => AppResources.AdminForbidden,
            "invalid_time_zone" => AppResources.AdminInvalidTimeZone,
            "invalid_name" => AppResources.AdminInvalidName,
            "in_other_boxes" => AppResources.AdminInOtherBoxes,
            "not_found" => AppResources.AdminNotFound,
            "not_pending" => AppResources.AdminNotPending,
            "invalid_result" when details.Contains("contest", StringComparison.Ordinal) => AppResources.AdminTransferContest,
            "invalid_result" when details.Contains("athlete", StringComparison.Ordinal) => AppResources.AdminTransferAthlete,
            "signed_out" or "blocked" => AppResources.AccountEndedByServer,
            _ => Localized.Format(AppResources.AdminRejected, result.Code),
        };
    }
}
