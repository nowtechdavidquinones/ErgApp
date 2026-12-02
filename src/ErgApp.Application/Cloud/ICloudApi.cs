namespace ErgApp.Application.Cloud;

/// <summary>The calls the app makes to a Splitbox server. Every failure is a <see cref="CloudApiException"/>.</summary>
public interface ICloudApi
{
    Task<CloudTokens> SignInAsync(Uri server, string email, string password, string device, CancellationToken cancellationToken);

    Task<CloudTokens> RefreshAsync(Uri server, string refreshToken, CancellationToken cancellationToken);

    /// <summary>A new account with a box's join code; it waits for a manager of that box.</summary>
    Task<CloudTokens> JoinSignUpAsync(Uri server, string code, string email, string displayName, string password, string device, CancellationToken cancellationToken);

    Task<CloudAccount> MeAsync(Uri server, string accessToken, CancellationToken cancellationToken);

    Task<CloudTokens> ChangePasswordAsync(Uri server, string accessToken, string currentPassword, string newPassword, CancellationToken cancellationToken);

    Task SignOutAsync(Uri server, string accessToken, CancellationToken cancellationToken);
}

public enum CloudFailure
{
    /// <summary>No answer: no network, the server is down or too slow. Try again later; nothing is lost.</summary>
    Unreachable,

    /// <summary>The server does not accept who is calling (expired or ended session, wrong password).</summary>
    Unauthorized,

    /// <summary>The server understood and said no, with a <see cref="CloudApiException.Code"/>.</summary>
    Rejected,
}

public sealed class CloudApiException : Exception
{
    public CloudApiException()
    {
    }

    public CloudApiException(string message)
        : base(message)
    {
    }

    public CloudApiException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public CloudApiException(CloudFailure failure, string? code, string message, Exception? innerException = null, IReadOnlyList<string>? details = null)
        : base(message, innerException)
    {
        Failure = failure;
        Code = code;
        Details = details ?? [];
    }

    public CloudFailure Failure { get; }

    /// <summary>The server's stable code (<c>invalid_credentials</c>, <c>blocked</c>…), when it gave one.</summary>
    public string? Code { get; }

    /// <summary>What exactly was wrong, when the server says (<c>impossible_pace</c>, <c>wod_closed</c>…).</summary>
    public IReadOnlyList<string> Details { get; } = [];
}

/// <summary>Where the session lives on the phone: secure storage, never a plain file.</summary>
public interface ICloudSessionStore
{
    Task<CloudSession?> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(CloudSession session, CancellationToken cancellationToken);

    Task ClearAsync(CancellationToken cancellationToken);
}
