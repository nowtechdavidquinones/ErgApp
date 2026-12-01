namespace ErgApp.Server.Application.Abstractions;

/// <summary>Whether a password appears in known leaks. Only a fragment of its hash ever leaves the server.</summary>
public interface IBreachedPasswords
{
    Task<bool> IsBreachedAsync(string password, CancellationToken cancellationToken);
}
