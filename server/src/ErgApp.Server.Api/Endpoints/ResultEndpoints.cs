using ErgApp.Contracts.V1.Results;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Results;

using Microsoft.AspNetCore.Http.Features;

using Http = Microsoft.AspNetCore.Http.Results;
using UseCases = ErgApp.Server.Application.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>
/// Results: the app uploads them, each person sees theirs and can keep them out of the rankings, the coaches of a box
/// list the ones shared with it and review the ones typed in by hand. Who may do what is decided by the use cases, from the database.
/// </summary>
internal static class ResultEndpoints
{
    private const int DefaultPage = 20;

    public static IEndpointRouteBuilder MapResultEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder results = endpoints.MapGroup("/v1/results").WithTags("Results");

        results.MapPost("/", async (UploadResultRequest request, HttpContext context, UseCases.UploadResult upload, CancellationToken cancellationToken) =>
        {
            UseCases.ResultSignature signature = new(ResultSignatures.ContentOf(request), request.Signature);
            Outcome<UseCases.UploadedResult> outcome = await upload.ExecuteAsync(context.Caller(), request.Id, request.BoxId, ResultMapping.ToInput(request), cancellationToken, request.WodId, request.ContestId, signature);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value, outcome.Details);
            }

            ResultResponse response = ResultMapping.ToResponse(outcome.Value!.Result, displayName: null);
            return outcome.Value.Created ? Http.Created($"/v1/results/{response.Summary.Id}", response) : Http.Ok(response);
        });

        results.MapGet("/{resultId:guid}", async (Guid resultId, HttpContext context, UseCases.MyResults mine, CancellationToken cancellationToken) =>
        {
            Outcome<WorkoutResult> outcome = await mine.DetailsAsync(context.Caller(), resultId, cancellationToken);
            return outcome.Succeeded ? Http.Ok(ResultMapping.ToResponse(outcome.Value!, displayName: null)) : Problems.For(outcome.Error!.Value);
        });

        results.MapPut("/{resultId:guid}/box", async (Guid resultId, ShareResultRequest request, HttpContext context, UseCases.MyResults mine, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await mine.ShareAsync(context.Caller(), resultId, request.BoxId, cancellationToken)));

        results.MapDelete("/{resultId:guid}", async (Guid resultId, HttpContext context, UseCases.MyResults mine, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await mine.DeleteAsync(context.Caller(), resultId, cancellationToken)));

        results.MapPut("/{resultId:guid}/hidden", async (Guid resultId, HideResultRequest request, HttpContext context, UseCases.MyResults mine, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await mine.HideAsync(context.Caller(), resultId, request.Hidden, cancellationToken)));

        results.MapPut("/{resultId:guid}/like", async (Guid resultId, HttpContext context, UseCases.ResultLikes likes, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await likes.LikeAsync(context.Caller(), resultId, like: true, cancellationToken)));

        results.MapDelete("/{resultId:guid}/like", async (Guid resultId, HttpContext context, UseCases.ResultLikes likes, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await likes.LikeAsync(context.Caller(), resultId, like: false, cancellationToken)));

        results.MapPut("/{resultId:guid}/photo", async (Guid resultId, HttpContext context, UseCases.ResultPhotos photos, CancellationToken cancellationToken) =>
        {
            byte[]? photo = await ReadPhotoAsync(context, cancellationToken);
            return photo is null
                ? Problems.For(AccountError.InvalidPhoto)
                : AccountEndpoints.Done(await photos.SetAsync(context.Caller(), resultId, photo, cancellationToken));
        });

        results.MapGet("/{resultId:guid}/photo", async (Guid resultId, HttpContext context, UseCases.ResultPhotos photos, CancellationToken cancellationToken) =>
        {
            Outcome<ResultPhoto> outcome = await photos.GetAsync(context.Caller(), resultId, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            context.Response.Headers.CacheControl = "private, no-store";
            return Http.File(outcome.Value!.Content, outcome.Value.ContentType);
        });

        endpoints.MapGet("/v1/me/results", async (DateTimeOffset? before, int? take, HttpContext context, UseCases.MyResults mine, CancellationToken cancellationToken) =>
        {
            int size = take ?? DefaultPage;
            Outcome<IReadOnlyList<WorkoutResult>> outcome = await mine.ListAsync(context.Caller(), before, size, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok(ResultMapping.ToPage([.. outcome.Value!.Select(result => (result, (string?)null))], size))
                : Problems.For(outcome.Error!.Value);
        }).WithTags("Results");

        endpoints.MapGet("/v1/me/results/full", async (DateTimeOffset? before, int? take, HttpContext context, UseCases.MyResults mine, CancellationToken cancellationToken) =>
        {
            int size = Math.Clamp(take ?? DefaultPage, 1, UseCases.MyResults.LargestPage);
            Outcome<IReadOnlyList<WorkoutResult>> outcome = await mine.ListWithSegmentsAsync(context.Caller(), before, size, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            IReadOnlyList<WorkoutResult> page = outcome.Value!;
            return Http.Ok(new ResultsDetailPageResponse(
                [.. page.Select(result => ResultMapping.ToResponse(result, displayName: null))],
                page.Count == size && page.Count > 0 ? page[^1].StartedAt : null));
        }).WithTags("Results");

        RouteGroupBuilder box = endpoints.MapGroup("/v1/boxes/{boxId:guid}/results").WithTags("Results");

        box.MapGet("/", async (Guid boxId, bool? pending, bool? flagged, Guid? athlete, DateTimeOffset? before, int? take, HttpContext context, UseCases.BoxResults boxResults, CancellationToken cancellationToken) =>
        {
            int size = take ?? DefaultPage;
            BoxResultFilter filter = flagged == true ? BoxResultFilter.Flagged : pending == true ? BoxResultFilter.Pending : BoxResultFilter.All;
            Outcome<IReadOnlyList<BoxResult>> outcome = await boxResults.ListAsync(context.Caller(), boxId, filter, before, size, cancellationToken, athlete);
            return outcome.Succeeded
                ? Http.Ok(ResultMapping.ToPage([.. outcome.Value!.Select(row => (row.Result, (string?)row.DisplayName))], size))
                : Problems.For(outcome.Error!.Value);
        });

        box.MapPost("/{resultId:guid}/verdict", async (Guid boxId, Guid resultId, ResultVerdictRequest request, HttpContext context, UseCases.BoxResults boxResults, CancellationToken cancellationToken) =>
        {
            Outcome<bool> outcome = await boxResults.JudgeAsync(context.Caller(), boxId, resultId, request.Valid, request.Note, cancellationToken);
            return outcome.Succeeded ? Http.NoContent() : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        box.MapPut("/{resultId:guid}/archived", async (Guid boxId, Guid resultId, ArchiveResultRequest request, HttpContext context, UseCases.BoxResults boxResults, CancellationToken cancellationToken) =>
        {
            Outcome<bool> outcome = await boxResults.ArchiveAsync(context.Caller(), boxId, resultId, request.Archived, cancellationToken);
            return outcome.Succeeded ? Http.NoContent() : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        box.MapPut("/{resultId:guid}/athlete", async (Guid boxId, Guid resultId, TransferResultRequest request, HttpContext context, UseCases.BoxResults boxResults, CancellationToken cancellationToken) =>
        {
            Outcome<bool> outcome = await boxResults.TransferAsync(context.Caller(), boxId, resultId, request.UserId, cancellationToken);
            return outcome.Succeeded ? Http.NoContent() : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        endpoints.MapPut("/v1/me/device-key", async (DeviceKeyRequest request, HttpContext context, DeviceKeys keys, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await keys.UseAsync(context.Caller(), request.PublicKey, cancellationToken))).WithTags("Me");

        box.MapPost("/{resultId:guid}/review", async (Guid boxId, Guid resultId, ReviewResultRequest request, HttpContext context, UseCases.BoxResults boxResults, CancellationToken cancellationToken) =>
        {
            Outcome<bool> outcome = await boxResults.ReviewAsync(context.Caller(), boxId, resultId, request.Approve, request.Note, cancellationToken);
            return outcome.Succeeded ? Http.NoContent() : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        return endpoints;
    }

    /// <summary>The photo as sent, up to its limit (above the server's usual 1 MB); null when it is larger or missing.</summary>
    private static async Task<byte[]?> ReadPhotoAsync(HttpContext context, CancellationToken cancellationToken)
    {
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = ResultPhoto.MaximumBytes;
        }

        if (context.Request.ContentLength > ResultPhoto.MaximumBytes)
        {
            return null;
        }

        using MemoryStream buffer = new();
        byte[] chunk = new byte[64 * 1024];
        int read;
        while ((read = await context.Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > ResultPhoto.MaximumBytes)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return buffer.Length == 0 ? null : buffer.ToArray();
    }
}
