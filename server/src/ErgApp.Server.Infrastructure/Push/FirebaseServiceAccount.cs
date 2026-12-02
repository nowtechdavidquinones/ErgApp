using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ErgApp.Server.Infrastructure.Push;

/// <summary>
/// A Firebase service account key: its project, its email and its private key. Read with suspicion: the project goes
/// into a URL, so it must look like a project id, and the key must open as RSA.
/// </summary>
internal sealed partial class FirebaseServiceAccount : IDisposable
{
    private FirebaseServiceAccount(string projectId, string clientEmail, string? keyId, RSA key)
    {
        ProjectId = projectId;
        ClientEmail = clientEmail;
        KeyId = keyId;
        Key = key;
    }

    public string ProjectId { get; }

    public string ClientEmail { get; }

    public string? KeyId { get; }

    public RSA Key { get; }

    /// <summary>The account from its JSON, or why it cannot be used (never with the key in the message).</summary>
    public static FirebaseServiceAccount? TryRead(string json, out string? problem)
    {
        problem = null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            string? type = Text(root, "type");
            string? project = Text(root, "project_id");
            string? email = Text(root, "client_email");
            string? pem = Text(root, "private_key");
            if (type != "service_account" || project is null || !ProjectPattern().IsMatch(project) || email is null || !email.Contains('@', StringComparison.Ordinal) || pem is null)
            {
                problem = "it is not a Firebase service account key (type, project_id, client_email, private_key)";
                return null;
            }

            RSA key = RSA.Create();
            try
            {
                key.ImportFromPem(pem);
            }
            catch (ArgumentException)
            {
                key.Dispose();
                problem = "its private_key is not an RSA key";
                return null;
            }

            return new FirebaseServiceAccount(project, email, Text(root, "private_key_id"), key);
        }
        catch (JsonException)
        {
            problem = "it is not JSON";
            return null;
        }
    }

    /// <summary>A signed request for an access token that can only send pushes, valid for an hour.</summary>
    public string Assertion(DateTimeOffset now, string audience, string scope)
    {
        Dictionary<string, string> header = new() { ["alg"] = "RS256", ["typ"] = "JWT" };
        if (KeyId is not null)
        {
            header["kid"] = KeyId;
        }

        Dictionary<string, object> claims = new()
        {
            ["iss"] = ClientEmail,
            ["scope"] = scope,
            ["aud"] = audience,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddHours(1).ToUnixTimeSeconds(),
        };
        string unsigned = $"{Base64Url(JsonSerializer.SerializeToUtf8Bytes(header))}.{Base64Url(JsonSerializer.SerializeToUtf8Bytes(claims))}";
        byte[] signature = Key.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{unsigned}.{Base64Url(signature)}";
    }

    public void Dispose() => Key.Dispose();

    private static string? Text(JsonElement root, string name)
        => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [GeneratedRegex("^[a-z][a-z0-9-]{3,38}[a-z0-9]$")]
    private static partial Regex ProjectPattern();
}
