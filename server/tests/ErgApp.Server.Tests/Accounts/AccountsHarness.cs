using ErgApp.Server.Application;
using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Application.Rescue;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Infrastructure;
using ErgApp.Server.Infrastructure.Persistence;
using ErgApp.Server.Tests.Notifications;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Server.Tests.Accounts;

/// <summary>The account use cases with the real store on a SQLite file, real Argon2id (light settings) and real tokens.</summary>
internal sealed class AccountsHarness : IAsyncDisposable
{
    public const string GoodPassword = "una-contraseña-larga";

    private readonly string _databaseFile = Path.Combine(Path.GetTempPath(), $"ergapp-accounts-{Guid.NewGuid():N}.db");
    private readonly ServiceProvider _services;

    public AccountsHarness(bool registrationEnabled = false, Dictionary<string, string?>? settings = null)
    {
        Dictionary<string, string?> values = new()
        {
            ["Database:Provider"] = "Sqlite",
            ["Database:ConnectionString"] = $"Data Source={_databaseFile};Pooling=False",
            ["PasswordHashing:MemoryKiB"] = "1024",
            ["PasswordHashing:Iterations"] = "1",
            ["Accounts:RegistrationEnabled"] = registrationEnabled.ToString(),
        };
        foreach ((string key, string? value) in settings ?? [])
        {
            values[key] = value;
        }

        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        ServiceCollection services = new();
        services.AddLogging();
        services.AddServerApplication(configuration);
        services.AddServerInfrastructure(configuration, isDevelopment: true);
        services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
        services.Replace(ServiceDescriptor.Singleton<IBreachedPasswords>(Breached));
        services.RemoveAll<INotificationChannel>();
        services.AddSingleton<INotificationChannel>(Inbox);
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        using IServiceScope scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ErgAppDbContext>().Database.EnsureCreated();
    }

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));

    public FakeBreachedPasswords Breached { get; } = new();

    public TestInbox Inbox { get; } = new();

    public IServiceProvider Services => _services;

    /// <summary>One round of the background sender, run here so the test decides when.</summary>
    public Task<int> SendNotificationsAsync() => RunAsync<NotificationDispatcher, int>(dispatcher => dispatcher.DispatchDueAsync(CancellationToken.None));

    public static ClientInfo Phone { get; } = new("203.0.113.7", "Pixel 8");

    /// <summary>Runs a use case in its own scope, as one request would.</summary>
    public async Task<TResult> RunAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task<T> WithStoreAsync<T>(Func<IAccountStore, Task<T>> action)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IAccountStore>());
    }

    /// <summary>A box and its admin, already past the temporary password.</summary>
    public async Task<(Guid BoxId, Guid AdminId)> BoxWithAdminAsync(string boxName = "Box Thre3ways", string email = "admin@box.com")
    {
        Outcome<CreatedBox> box = await RunAsync<ConsoleRescue, Outcome<CreatedBox>>(rescue => rescue.CreateBoxAsync(boxName, email, "Admin", CancellationToken.None));
        UserAccount admin = (await WithStoreAsync(store => store.FindUserByEmailAsync(EmailAddress.Create(email), CancellationToken.None)))!;
        if (box.Value!.TemporaryPassword is string temporary)
        {
            Outcome<SignedIn> signedIn = await SignInAsync(email, temporary);
            await RunAsync<ChangePassword, Outcome<SignedIn>>(change => change.ExecuteAsync(CallerOf(signedIn.Value!, admin.Id), temporary, GoodPassword, CancellationToken.None));
        }

        return (box.Value.BoxId, admin.Id);
    }

    public async Task<Caller> SignedInCallerAsync(string email, string password = GoodPassword)
    {
        Outcome<SignedIn> signedIn = await SignInAsync(email, password);
        UserAccount user = (await WithStoreAsync(store => store.FindUserByEmailAsync(EmailAddress.Create(email), CancellationToken.None)))!;
        return CallerOf(signedIn.Value ?? throw new InvalidOperationException($"{email} could not sign in: {signedIn.Error}"), user.Id);
    }

    /// <summary>Signs in with a temporary password and replaces it, as a new member does the first time.</summary>
    public async Task<Caller> FirstSignInAsync(string email, string temporaryPassword)
    {
        Caller first = await SignedInCallerAsync(email, temporaryPassword);
        Outcome<SignedIn> renewed = await RunAsync<ChangePassword, Outcome<SignedIn>>(change => change.ExecuteAsync(first, temporaryPassword, GoodPassword, CancellationToken.None));
        return CallerOf(renewed.Value!, first.UserId);
    }

    public Task<Outcome<SignedIn>> SignInAsync(string email, string password)
        => RunAsync<SignIn, Outcome<SignedIn>>(signIn => signIn.ExecuteAsync(email, password, Phone, CancellationToken.None));

    public static Caller CallerOf(SignedIn signedIn, Guid userId) => new(userId, signedIn.SessionId, Phone);

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        File.Delete(_databaseFile);
    }
}

internal sealed class FakeBreachedPasswords : IBreachedPasswords
{
    public HashSet<string> Leaked { get; } = ["contraseña-filtrada"];

    public Task<bool> IsBreachedAsync(string password, CancellationToken cancellationToken) => Task.FromResult(Leaked.Contains(password));
}
