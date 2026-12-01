using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using ErgApp.Server.Application.Abstractions;

using Konscious.Security.Cryptography;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Infrastructure.Security;

/// <summary>
/// Passwords stored with Argon2id in the standard text form ($argon2id$v=19$m=…,t=…,p=…$salt$hash), so the settings
/// travel with each hash and can be raised later: an old hash still works and is stored again with the new settings.
/// </summary>
internal sealed class Argon2idPasswordHasher(IOptions<PasswordHashingOptions> options) : IPasswordHasher
{
    private const int SaltLength = 16;
    private const int HashLength = 32;
    private const string Prefix = "$argon2id$v=19$";

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        PasswordHashingOptions settings = options.Value;
        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] hash = Compute(password, salt, settings.MemoryKiB, settings.Iterations, settings.Parallelism, HashLength);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Prefix}m={settings.MemoryKiB},t={settings.Iterations},p={settings.Parallelism}${Encode(salt)}${Encode(hash)}");
    }

    public PasswordCheck Verify(string passwordHash, string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (!TryParse(passwordHash, out int memory, out int iterations, out int parallelism, out byte[] salt, out byte[] expected))
        {
            // Still does the work, so an unknown account takes as long as a real one.
            Compute(password, new byte[SaltLength], options.Value.MemoryKiB, options.Value.Iterations, options.Value.Parallelism, HashLength);
            return PasswordCheck.Wrong;
        }

        byte[] actual = Compute(password, salt, memory, iterations, parallelism, expected.Length);
        if (!CryptographicOperations.FixedTimeEquals(actual, expected))
        {
            return PasswordCheck.Wrong;
        }

        PasswordHashingOptions settings = options.Value;
        bool outdated = memory < settings.MemoryKiB || iterations < settings.Iterations || parallelism != settings.Parallelism;
        return outdated ? PasswordCheck.RightButOutdated : PasswordCheck.Right;
    }

    private static byte[] Compute(string password, byte[] salt, int memoryKiB, int iterations, int parallelism, int length)
    {
        using Argon2id argon = new(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memoryKiB,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        return argon.GetBytes(length);
    }

    private static bool TryParse(string text, out int memory, out int iterations, out int parallelism, out byte[] salt, out byte[] hash)
    {
        memory = iterations = parallelism = 0;
        salt = hash = [];
        if (string.IsNullOrEmpty(text) || !text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        string[] parts = text[Prefix.Length..].Split('$');
        if (parts.Length != 3)
        {
            return false;
        }

        foreach (string setting in parts[0].Split(','))
        {
            string[] pair = setting.Split('=');
            if (pair.Length != 2 || !int.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value <= 0)
            {
                return false;
            }

            switch (pair[0])
            {
                case "m": memory = value; break;
                case "t": iterations = value; break;
                case "p": parallelism = value; break;
                default: return false;
            }
        }

        try
        {
            salt = Decode(parts[1]);
            hash = Decode(parts[2]);
        }
        catch (FormatException)
        {
            return false;
        }

        return memory > 0 && iterations > 0 && parallelism > 0 && salt.Length >= 8 && hash.Length >= 16;
    }

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=');

    private static byte[] Decode(string text) => Convert.FromBase64String(text.PadRight(text.Length + ((4 - (text.Length % 4)) % 4), '='));
}
