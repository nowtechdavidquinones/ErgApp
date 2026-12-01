using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.FreeWorkouts;
using ErgApp.Application.SavedWorkouts;
using ErgApp.Application.Workouts;
using ErgApp.Infrastructure.Persistence;

namespace ErgApp.App.Composition;

public static class WorkoutServiceCollectionExtensions
{
    public static IServiceCollection AddErgWorkouts(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(ErgConnectionRetryOptions.Default);
        services.AddSingleton(new SqliteDatabaseOptions(Path.Combine(FileSystem.AppDataDirectory, "ergapp.db")));
        services.AddSingleton<SqliteDatabase>();
        services.AddSingleton<SqliteCompletedWorkoutRepository>();
        services.AddSingleton<ISavedWorkoutRepository, SqliteSavedWorkoutRepository>();
        services.AddTransient<WorkoutLibrary>();
        services.AddTransient<ErgConnectionRetry>();
        services.AddTransient<WorkoutPreparer>();
        services.AddTransient<WorkoutRunner>();
        services.AddSingleton<RunningWorkouts>();
        services.AddTransient<RunWorkout>();
        services.AddTransient<AddManualResult>();
        services.AddTransient<FreeWorkout>();
        return services;
    }
}
