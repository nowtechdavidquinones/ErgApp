using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Concept2;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>The athlete's Concept2 Logbook.</summary>
public sealed partial class HttpCloudApi : ICloudConcept2
{
    public Task<CloudConcept2Status> Concept2StatusAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => SendAsync<object, Concept2StatusResponse, CloudConcept2Status>(
            server, HttpMethod.Get, "v1/me/concept2", accessToken, null, null, ContractsJsonContext.Default.Concept2StatusResponse, ToStatus, cancellationToken);

    public Task<Uri> Concept2ConnectAsync(Uri server, string accessToken, string timeZone, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Post, "v1/me/concept2/connect", accessToken,
            new Concept2ConnectRequest(timeZone), ContractsJsonContext.Default.Concept2ConnectRequest,
            ContractsJsonContext.Default.Concept2ConnectResponse, response => response.AuthorizeUrl, cancellationToken);

    public Task<CloudConcept2Status> Concept2ChooseAsync(Uri server, string accessToken, bool automatic, CancellationToken cancellationToken)
        => SendAsync(
            server, HttpMethod.Put, "v1/me/concept2", accessToken,
            new Concept2SettingsRequest(automatic), ContractsJsonContext.Default.Concept2SettingsRequest,
            ContractsJsonContext.Default.Concept2StatusResponse, ToStatus, cancellationToken);

    public Task Concept2DisconnectAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Delete, "v1/me/concept2", accessToken, null, cancellationToken);

    public Task<string> Concept2SendAsync(Uri server, string accessToken, Guid resultId, CancellationToken cancellationToken)
        => SendAsync<object, Concept2UploadResponse, string>(
            server, HttpMethod.Post, $"v1/me/concept2/results/{resultId}", accessToken, null, null,
            ContractsJsonContext.Default.Concept2UploadResponse, response => response.State, cancellationToken);

    private static CloudConcept2Status ToStatus(Concept2StatusResponse status) => new(
        status.Available, status.Connected, status.Username, status.UploadsAutomatically, status.NeedsReconnect, status.Uploaded, status.Pending, status.NotUploaded);
}
