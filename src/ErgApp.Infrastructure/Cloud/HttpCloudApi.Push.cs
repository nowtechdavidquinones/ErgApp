using System.Net.Http.Json;

using ErgApp.Application.Cloud;
using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;

namespace ErgApp.Infrastructure.Cloud;

public sealed partial class HttpCloudApi : ICloudPush
{
    public Task RegisterPushAsync(Uri server, string accessToken, string pushToken, string platform, string language, CancellationToken cancellationToken)
        => SendBodyAsync(
            server,
            HttpMethod.Put,
            "v1/me/push",
            accessToken,
            JsonContent.Create(new PushDeviceRequest(pushToken, platform, language), ContractsJsonContext.Default.PushDeviceRequest),
            cancellationToken);

    public Task ForgetPushAsync(Uri server, string accessToken, CancellationToken cancellationToken)
        => SendBodyAsync(server, HttpMethod.Post, "v1/me/push/delete", accessToken, null, cancellationToken);
}
