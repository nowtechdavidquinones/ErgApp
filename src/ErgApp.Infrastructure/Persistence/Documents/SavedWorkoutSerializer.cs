using System.Text.Json;

using ErgApp.Application.SavedWorkouts;

namespace ErgApp.Infrastructure.Persistence.Documents;

internal static class SavedWorkoutSerializer
{
    public const int CurrentVersion = 1;

    public static string Serialize(SavedWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);

        SavedWorkoutDocument document = new(CurrentVersion, WorkoutPlanMapper.ToDocument(workout.Plan), workout.SavedAt, workout.IsFavorite);
        return JsonSerializer.Serialize(document, PersistenceJsonContext.Default.SavedWorkoutDocument);
    }

    public static SavedWorkout Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        try
        {
            SavedWorkoutDocument document = JsonSerializer.Deserialize(json, PersistenceJsonContext.Default.SavedWorkoutDocument)
                ?? throw new InvalidWorkoutDocumentException("The saved workout is empty.");

            if (document.Version != CurrentVersion)
            {
                throw new InvalidWorkoutDocumentException($"The saved workout has version {document.Version}, but only version {CurrentVersion} can be read.");
            }

            return new SavedWorkout(WorkoutPlanMapper.ToPlan(document.Plan), document.SavedAt, document.IsFavorite);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or NotSupportedException)
        {
            throw new InvalidWorkoutDocumentException("The saved workout cannot be read.", exception);
        }
    }
}
