namespace ErgApp.Application.Cloud;

/// <summary>How an action that needs the server went: its value, or the server's code and details, or no network.</summary>
public sealed record CloudReply<T>(T? Value, string? Code, IReadOnlyList<string> Details, bool Unreachable)
{
    public bool Succeeded => Code is null && !Unreachable;
}

/// <summary>Runs an action against the server and tells how it went, without throwing at the screens.</summary>
public static class CloudReplies
{
    public static async Task<CloudReply<T>> RunAsync<T>(CloudConnection cloud, Func<Uri, string, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cloud);
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            T value = await cloud.CallAsync(action, cancellationToken);
            return new CloudReply<T>(value, null, [], false);
        }
        catch (CloudSignedOutException signedOut)
        {
            return new CloudReply<T>(default, signedOut.Reason == CloudProblem.Blocked ? "blocked" : "signed_out", [], false);
        }
        catch (CloudApiException exception)
        {
            return exception.Failure == CloudFailure.Unreachable
                ? new CloudReply<T>(default, null, [], true)
                : new CloudReply<T>(default, exception.Code ?? "rejected", exception.Details, false);
        }
    }

    public static Task<CloudReply<bool>> RunAsync(CloudConnection cloud, Func<Uri, string, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return RunAsync(
            cloud,
            async (server, token, call) =>
            {
                await action(server, token, call);
                return true;
            },
            cancellationToken);
    }
}
