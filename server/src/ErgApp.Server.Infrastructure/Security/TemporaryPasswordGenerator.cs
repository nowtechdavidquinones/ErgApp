using System.Security.Cryptography;

using ErgApp.Server.Application.Abstractions;

namespace ErgApp.Server.Infrastructure.Security;

/// <summary>16 random characters without the ones easily confused when read aloud or copied by hand (0/O, 1/l/I).</summary>
internal sealed class TemporaryPasswordGenerator : ITemporaryPasswords
{
    private const string Alphabet = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public string Generate() => RandomNumberGenerator.GetString(Alphabet, 16);
}
