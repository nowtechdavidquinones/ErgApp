using System.Security.Cryptography;

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Results;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Accounts;

/// <summary>
/// The key of the phone that signed in. The app makes its own key pair, keeps the private key in the phone's secure
/// storage and sends the public one once per session; from then on its results come signed. A result sent with that
/// session's token but not signed with its key (a token used from somewhere else) is flagged for the coaches.
/// </summary>
public sealed class DeviceKeys(IAccountStore accounts, ResultAccess access)
{
    private const string P256 = "1.2.840.10045.3.1.7";

    public async Task<Outcome<bool>> UseAsync(Caller caller, string? publicKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<bool>(problem);
        }

        if (publicKey is null || publicKey.Length > Session.MaximumDevicePublicKeyLength || !IsP256(publicKey))
        {
            return Outcome.Fail<bool>(AccountError.InvalidDeviceKey);
        }

        Session? session = await accounts.FindSessionAsync(caller.SessionId, cancellationToken);
        if (session is null || session.UserId != caller.UserId)
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (!session.UseDeviceKey(publicKey))
        {
            return Outcome.Fail<bool>(AccountError.DeviceKeyTaken);
        }

        await accounts.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>How a result came signed for that session.</summary>
    public async Task<ResultSigning> SigningOfAsync(Caller caller, ResultSignature? signature, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Session? session = await accounts.FindSessionAsync(caller.SessionId, cancellationToken);
        if (session?.DevicePublicKey is not string key)
        {
            return ResultSigning.None;
        }

        if (string.IsNullOrWhiteSpace(signature?.Signature))
        {
            return ResultSigning.Missing;
        }

        return Verifies(key, signature.Content, signature.Signature) ? ResultSigning.Valid : ResultSigning.Invalid;
    }

    private static bool IsP256(string publicKey)
    {
        try
        {
            using ECDsa key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.ExportParameters(includePrivateParameters: false).Curve.Oid.Value == P256;
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return false;
        }
    }

    private static bool Verifies(string publicKey, byte[] content, string signature)
    {
        try
        {
            using ECDsa key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(content, Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return false;
        }
    }
}
