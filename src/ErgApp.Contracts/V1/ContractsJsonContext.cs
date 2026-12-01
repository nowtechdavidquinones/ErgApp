using System.Text.Json;
using System.Text.Json.Serialization;

using ErgApp.Contracts.V1.Accounts;

namespace ErgApp.Contracts.V1;

/// <summary>The JSON of the v1 API, generated at compile time, shared by the server and the app.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(SignInRequest))]
[JsonSerializable(typeof(RefreshRequest))]
[JsonSerializable(typeof(RegisterRequest))]
[JsonSerializable(typeof(TokensResponse))]
[JsonSerializable(typeof(RevokeAllSessionsRequest))]
[JsonSerializable(typeof(ChangePasswordRequest))]
[JsonSerializable(typeof(IReadOnlyList<SessionResponse>))]
[JsonSerializable(typeof(AccountResponse))]
[JsonSerializable(typeof(CreateMemberRequest))]
[JsonSerializable(typeof(CreatedMemberResponse))]
public sealed partial class ContractsJsonContext : JsonSerializerContext;
