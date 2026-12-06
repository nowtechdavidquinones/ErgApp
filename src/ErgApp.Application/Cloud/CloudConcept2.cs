namespace ErgApp.Application.Cloud;

/// <summary>The athlete's Concept2 Logbook as the server has it; when not <see cref="Available"/>, the server has no Logbook set up.</summary>
public sealed record CloudConcept2Status(
    bool Available,
    bool Connected,
    string? Username,
    bool UploadsAutomatically,
    bool NeedsReconnect,
    int Uploaded,
    int Pending,
    int NotUploaded);

public interface ICloudConcept2
{
    Task<CloudConcept2Status> Concept2StatusAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    /// <summary>The Logbook's page where the athlete says yes; it works once, for ten minutes.</summary>
    Task<Uri> Concept2ConnectAsync(Uri server, string accessToken, string timeZone, CancellationToken cancellationToken);

    Task<CloudConcept2Status> Concept2ChooseAsync(Uri server, string accessToken, bool automatic, CancellationToken cancellationToken);

    Task Concept2DisconnectAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    /// <summary>Sends one workout; its state after: pending, uploaded, already_there, refused or gave_up.</summary>
    Task<string> Concept2SendAsync(Uri server, string accessToken, Guid resultId, CancellationToken cancellationToken);
}

/// <summary>
/// The athlete's Concept2 Logbook, through Splitbox's server: it holds the connection and sends the workouts, so they
/// go up even with the phone off. The phone only starts the connection (in the browser) and changes the choices.
/// </summary>
public sealed class Concept2Logbook(CloudConnection cloud, ICloudConcept2 api)
{
    public Task<CloudReply<CloudConcept2Status>> StatusAsync(CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.Concept2StatusAsync(server, token, call), cancellationToken);

    public Task<CloudReply<Uri>> ConnectAsync(string timeZone, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.Concept2ConnectAsync(server, token, timeZone, call), cancellationToken);

    public Task<CloudReply<CloudConcept2Status>> ChooseAsync(bool automatic, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.Concept2ChooseAsync(server, token, automatic, call), cancellationToken);

    public Task<CloudReply<bool>> DisconnectAsync(CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.Concept2DisconnectAsync(server, token, call), cancellationToken);

    public Task<CloudReply<string>> SendAsync(Guid resultId, CancellationToken cancellationToken)
        => CloudReplies.RunAsync(cloud, (server, token, call) => api.Concept2SendAsync(server, token, resultId, call), cancellationToken);
}
