using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Workouts;
using ErgApp.Infrastructure.Persistence;

namespace ErgApp.App.Composition;

public static class WorkoutServiceCollectionExtensions
{
    public static IServiceCollection AddErgWorkouts(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(ErgConnectionRetryOptions.Default);
        services.AddSingleton<ICompletedWorkoutRepository, InMemoryCompletedWorkoutRepository>();
        services.AddTransient<WorkoutPreparer>();
        services.AddTransient<WorkoutRunner>();
        services.AddTransient<RunWorkout>();
        return services;
    }
}
