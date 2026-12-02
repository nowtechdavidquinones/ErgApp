namespace ErgApp.Server.Application.Results;

/// <summary>What the phone signed of a result, and its signature (base64), as they arrived.</summary>
public sealed record ResultSignature(byte[] Content, string? Signature);
