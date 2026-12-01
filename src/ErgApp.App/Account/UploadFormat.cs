using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Account;

/// <summary>A result's standing with the server, in the athlete's words.</summary>
public static class UploadFormat
{
    public static string Describe(ResultUpload? upload) => upload?.State switch
    {
        UploadState.Uploaded when upload.Problem?.StartsWith("wod:", StringComparison.Ordinal) == true
            => Localized.Format(AppResources.UploadNotForWod, Reason(upload.Problem)),
        UploadState.Uploaded => AppResources.UploadDone,
        UploadState.Rejected => Localized.Format(AppResources.UploadRefused, Reason(upload.Problem)),
        _ => AppResources.UploadWaiting,
    };

    /// <summary>The server's code and details, said plainly; an unknown one is shown as it came.</summary>
    public static string Reason(string? problem)
    {
        string text = problem ?? string.Empty;
        return text switch
        {
            _ when text.Contains("impossible_pace", StringComparison.Ordinal) => AppResources.UploadReasonImpossible,
            _ when text.Contains("wod_closed", StringComparison.Ordinal) => AppResources.UploadReasonWodClosed,
            _ when text.Contains("wod_plan", StringComparison.Ordinal) => AppResources.UploadReasonWodPlan,
            _ when text.Contains("too_long", StringComparison.Ordinal) => AppResources.UploadReasonTooLong,
            _ when text.StartsWith("invalid_result", StringComparison.Ordinal) => AppResources.UploadReasonInvalid,
            _ => text,
        };
    }
}
