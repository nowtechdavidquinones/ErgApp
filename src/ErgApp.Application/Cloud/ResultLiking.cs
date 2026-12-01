namespace ErgApp.Application.Cloud;

/// <summary>«Me gusta» on someone else's result in a ranking. It needs the server; without it nothing changes.</summary>
public sealed class ResultLiking(CloudConnection cloud, ICloudResults api)
{
    public Task<CloudReply<bool>> SetAsync(Guid resultId, bool like, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.LikeAsync(server, token, resultId, like, call), cancellationToken);
}
