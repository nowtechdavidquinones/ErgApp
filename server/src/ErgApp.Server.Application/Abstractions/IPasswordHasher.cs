namespace ErgApp.Server.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);

    PasswordCheck Verify(string passwordHash, string password);
}

public enum PasswordCheck
{
    Wrong,
    Right,

    /// <summary>Right, but stored with weaker settings than today's: it is hashed again.</summary>
    RightButOutdated,
}
