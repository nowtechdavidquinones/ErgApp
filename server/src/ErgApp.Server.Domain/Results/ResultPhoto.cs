namespace ErgApp.Server.Domain.Results;

/// <summary>The photo of the monitor's screen behind a result typed in by hand, without the metadata the camera adds.</summary>
public sealed class ResultPhoto
{
    /// <summary>A photo of the monitor needs little: the app sends one of about 200–300 KB.</summary>
    public const int MaximumBytes = 1024 * 1024;

    /// <summary>The column's size: photos taken before the 1 MB limit can be up to 2 MB.</summary>
    public const int LargestStoredBytes = 2 * 1024 * 1024;

    private ResultPhoto(Guid resultId, string contentType, byte[] content, DateTimeOffset uploadedAt)
    {
        ResultId = resultId;
        ContentType = contentType;
        Content = content;
        UploadedAt = uploadedAt;
    }

    public Guid ResultId { get; private set; }

    public string ContentType { get; private set; }

#pragma warning disable CA1819 // The stored bytes, read and written whole.
    public byte[] Content { get; private set; }
#pragma warning restore CA1819

    public DateTimeOffset UploadedAt { get; private set; }

    public static ResultPhoto Create(Guid resultId, string contentType, byte[] content, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(content);
        return content.Length is 0 or > MaximumBytes
            ? throw new ArgumentException("The photo is empty or too large.", nameof(content))
            : new ResultPhoto(resultId, contentType, content, now);
    }

    public void Replace(string contentType, byte[] content, DateTimeOffset now)
    {
        ResultPhoto replacement = Create(ResultId, contentType, content, now);
        ContentType = replacement.ContentType;
        Content = replacement.Content;
        UploadedAt = now;
    }
}
