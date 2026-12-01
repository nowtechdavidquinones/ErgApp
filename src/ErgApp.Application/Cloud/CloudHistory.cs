using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

namespace ErgApp.Application.Cloud;

/// <summary>
/// Brings the account's results from the server into the phone's history (a new phone, a reinstalled app). Only the
/// ones the phone does not have; they count as already sent, so nothing goes up twice.
/// </summary>
public sealed class CloudHistory(CloudConnection cloud, ICloudResults api, ICompletedWorkoutRepository workouts, IResultUploadLog log, TimeProvider timeProvider)
{
    /// <summary>Stops after this many pages of 50, so a huge history comes in several goes.</summary>
    private const int MostPages = 40;

    public async Task<CloudReply<int>> ImportAsync(CancellationToken cancellationToken)
        => await CloudReplies.RunAsync(
            cloud,
            async (server, token, call) =>
            {
                HashSet<CompletedWorkoutId> have = [.. (await workouts.ListAsync(call)).Select(workout => workout.Id)];
                DateTimeOffset now = timeProvider.GetUtcNow();
                int brought = 0;
                DateTimeOffset? before = null;
                for (int page = 0; page < MostPages; page++)
                {
                    CloudHistoryPage history = await api.HistoryPageAsync(server, token, before, call);
                    foreach (CompletedWorkout workout in history.Workouts.Where(workout => !have.Contains(workout.Id)))
                    {
                        await workouts.SaveAsync(workout, call);
                        await log.SaveAsync(new ResultUpload(workout.Id, UploadState.Uploaded, UploadedAt: now, HiddenOnServer: workout.IsHidden), call);
                        have.Add(workout.Id);
                        brought++;
                    }

                    if (history.Next is not DateTimeOffset next)
                    {
                        break;
                    }

                    before = next;
                }

                return brought;
            },
            cancellationToken);
}
