using System.Globalization;
using System.Text;

namespace ErgApp.Contracts.V1.Results;

/// <summary>
/// What the phone signs of a result: its id, when it started, how it is scored and every segment's numbers, one line
/// each, in a fixed format. The app and the server build it with this same code from the same request, so a result
/// changed on the way, or made up without the phone's key, does not match.
/// </summary>
public static class ResultSignatures
{
    // A segment's technique is left out on purpose: no score depends on it, and an app that sends it signs the same
    // content as one that does not.
    public static byte[] ContentOf(UploadResultRequest result)
    {
        ArgumentNullException.ThrowIfNull(result);
        StringBuilder text = new();
        text.Append(CultureInfo.InvariantCulture, $"{result.Id:D}|{result.StartedAt.ToUniversalTime().ToUnixTimeMilliseconds()}|{result.Origin}|{result.Scoring}|{result.TransitionsIncluded}|{result.PlannedSegments}|{result.IsInterrupted}\n");
        foreach (ResultSegmentDto segment in result.Segments ?? [])
        {
            text.Append(CultureInfo.InvariantCulture, $"{segment.Machine}|{segment.Activity}|{segment.Target}|{segment.TargetValue}|{segment.ElapsedMs}|{segment.Meters}|{segment.Calories}|{segment.AverageStrokeRate}|{segment.AverageWatts}|{segment.AverageHeartRate}|{segment.StrokeCount}|{segment.DragFactor}|{segment.MaximumWatts}|{segment.MaximumHeartRate}|{segment.IsPartial}{(segment.Trace is null ? string.Empty : "|" + segment.Trace)}\n");
        }

        return Encoding.UTF8.GetBytes(text.ToString());
    }
}
