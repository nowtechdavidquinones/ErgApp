using System.Text.Json.Serialization;

namespace ErgApp.Infrastructure.Persistence.Documents;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(CompletedWorkoutDocument))]
internal sealed partial class PersistenceJsonContext : JsonSerializerContext;
