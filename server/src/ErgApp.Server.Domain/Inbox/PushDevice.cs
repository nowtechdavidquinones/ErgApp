namespace ErgApp.Server.Domain.Inbox;

/// <summary>Which push service delivers to the phone.</summary>
public enum PushPlatform
{
    Android = 1,
    Ios = 2,
}

/// <summary>
/// The push token of one signed-in phone. It belongs to that session: when the session ends (signing out, closing
/// every session, a blocked account) nothing is sent to it any more, and it goes with the session. A token seen on
/// another session (the phone changed account) leaves the old one.
/// </summary>
public sealed class PushDevice
{
    public const int MaximumTokenLength = 512;
    public const int MaximumLanguageLength = 16;

    private PushDevice()
    {
        Token = Language = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid SessionId { get; private set; }

    public string Token { get; private set; }

    public PushPlatform Platform { get; private set; }

    /// <summary>What the messages are written in.</summary>
    public string Language { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>A token as the push services hand them out: letters, digits and - _ : . only, and not too long.</summary>
    public static bool LooksLikeToken(string? token)
        => !string.IsNullOrWhiteSpace(token)
            && token.Length <= MaximumTokenLength
            && token.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or ':' or '.');

    public static PushDevice Register(Guid userId, Guid sessionId, string token, PushPlatform platform, string language, DateTimeOffset now)
    {
        if (!LooksLikeToken(token))
        {
            throw new ArgumentException("Not a push token.", nameof(token));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        return new PushDevice
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            SessionId = sessionId,
            Token = token,
            Platform = platform,
            Language = language.Length > MaximumLanguageLength ? language[..MaximumLanguageLength] : language,
            RegisteredAt = now,
        };
    }

    /// <summary>The phone handed a new token, or the person changed the app's language.</summary>
    public void Renew(string token, PushPlatform platform, string language, DateTimeOffset now)
    {
        if (!LooksLikeToken(token))
        {
            throw new ArgumentException("Not a push token.", nameof(token));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        Token = token;
        Platform = platform;
        Language = language.Length > MaximumLanguageLength ? language[..MaximumLanguageLength] : language;
        RegisteredAt = now;
    }
}
