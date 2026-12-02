namespace ErgApp.Server.Infrastructure.Push;

/// <summary>
/// The Firebase service account that sends the pushes (its JSON key), as a file or in base64. Neither set: pushes are
/// off and the app works as before. It lives in the stack's variables, never in the repository.
/// </summary>
public sealed class PushOptions
{
    public const string Section = "Push";

    public string? ServiceAccountFile { get; set; }

    public string? ServiceAccountBase64 { get; set; }
}
