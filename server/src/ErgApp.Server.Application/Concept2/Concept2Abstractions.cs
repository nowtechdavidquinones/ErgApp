using ErgApp.Server.Domain.Concept2;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Concept2;

/// <summary>
/// The Splitbox app registered in the Concept2 Logbook. Without its id and secret (set in the server's environment,
/// never in the repository) the Logbook is off and nobody is offered it.
/// </summary>
public sealed class Concept2Options
{
    public const string Section = "Concept2";

    public string? ClientId { get; set; }

    public string? ClientSecret { get; set; }

    /// <summary>The Logbook: its development server until Concept2 approves the app for the real one.</summary>
    public Uri BaseUrl { get; set; } = new("https://log-dev.concept2.com/");

    /// <summary>Where the Logbook sends the athlete back; it has to be the one registered with the app.</summary>
    public Uri RedirectUri { get; set; } = new("https://splitbox.codetersolutions.com/v1/concept2/callback");

    /// <summary>How often the uploader looks for workouts to send.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(30);

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

/// <summary>Keeps secrets encrypted at rest with the server's own key.</summary>
public interface ISecretProtector
{
    string Protect(string secret);

    /// <summary>The secret, or none if it was written with another key or is damaged.</summary>
    string? Unprotect(string protectedSecret);
}

/// <summary>The Logbook's tokens for an athlete: valid for <see cref="ExpiresIn"/>, renewed with the refresh token.</summary>
public sealed record Concept2Grant(string AccessToken, string RefreshToken, TimeSpan ExpiresIn);

public sealed record Concept2Account(long Id, string? Username);

public enum Concept2AnswerKind
{
    Created,
    Duplicate,
    Refused,
    Unauthorized,
    Unavailable,
}

/// <summary>What the Logbook said to a workout: its id there when added, why not otherwise.</summary>
public sealed record Concept2Answer(Concept2AnswerKind Kind, long? Id = null, string? Error = null);

/// <summary>The Logbook's web API, as far as Splitbox uses it: connecting an athlete and adding workouts.</summary>
public interface IConcept2Logbook
{
    /// <summary>The tokens for the code the Logbook sent back; none when it refuses it.</summary>
    Task<Concept2Grant?> ExchangeAsync(string code, CancellationToken cancellationToken);

    /// <summary>New tokens; none when the refresh token is no longer good (the athlete has to connect again).</summary>
    Task<Concept2Grant?> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    Task<Concept2Account?> AccountAsync(string accessToken, CancellationToken cancellationToken);

    Task<Concept2Answer> AddAsync(string accessToken, Concept2Workout workout, CancellationToken cancellationToken);
}

public interface IConcept2Store
{
    Task<Concept2Link?> FindLinkAsync(Guid userId, CancellationToken cancellationToken);

    void Add(Concept2Link link);

    void Remove(Concept2Link link);

    Task<Concept2LinkRequest?> FindRequestAsync(string stateHash, CancellationToken cancellationToken);

    Task RemoveRequestsOfAsync(Guid userId, CancellationToken cancellationToken);

    void Add(Concept2LinkRequest request);

    void Remove(Concept2LinkRequest request);

    Task<Concept2Upload?> FindUploadAsync(Guid resultId, CancellationToken cancellationToken);

    void Add(Concept2Upload upload);

    Task<Concept2Counts> CountsAsync(Guid userId, CancellationToken cancellationToken);

    Task RemovePendingOfAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Results of athletes uploading automatically, sent to Splitbox since they connected, not yet looked at for the Logbook.</summary>
    Task<IReadOnlyList<WorkoutResult>> NewResultsAsync(int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<Concept2Upload>> DueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record Concept2Counts(int Uploaded, int Pending, int NotUploaded);
