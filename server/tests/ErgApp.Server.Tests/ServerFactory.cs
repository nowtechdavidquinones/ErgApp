using System.Security.Cryptography;

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Tests.Notifications;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ErgApp.Server.Tests;

/// <summary>The whole server in memory, on a SQLite file of its own unless a test gives it other settings.</summary>
internal sealed class ServerFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseFile;
    private readonly bool _ownsDatabase;
    private readonly TimeProvider? _clock;
    private readonly Dictionary<string, string?> _settings;

    public ServerFactory(Dictionary<string, string?>? settings = null, TimeProvider? clock = null)
        : this(Path.Combine(Path.GetTempPath(), $"ergapp-server-{Guid.NewGuid():N}.db"), ownsDatabase: true, settings, clock)
    {
    }

    private ServerFactory(string databaseFile, bool ownsDatabase, Dictionary<string, string?>? settings, TimeProvider? clock)
    {
        _databaseFile = databaseFile;
        _ownsDatabase = ownsDatabase;
        _clock = clock;
        _settings = new Dictionary<string, string?>
        {
            ["Database:Provider"] = "Sqlite",
            ["Database:ConnectionString"] = $"Data Source={_databaseFile};Pooling=False",
            ["Tokens:SigningKeys:0:KeyId"] = "test-key",
            ["Tokens:SigningKeys:0:PrivateKeyPem"] = SigningKeyPem,
            ["PasswordHashing:MemoryKiB"] = "1024",
            ["PasswordHashing:Iterations"] = "1",
            ["BreachedPasswords:Enabled"] = "false",
        };
        foreach ((string key, string? value) in settings ?? [])
        {
            _settings[key] = value;
        }
    }

    /// <summary>A P-256 key made for each test run; real keys come from a secret store.</summary>
    public static string SigningKeyPem { get; } = NewKeyPem();

    public static string NewKeyPem()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportECPrivateKeyPem();
    }

    /// <summary>The same database seen by a server started with other settings, as after a restart.</summary>
    public ServerFactory WithSettings(Dictionary<string, string?> settings)
    {
        Dictionary<string, string?> merged = new(_settings);
        foreach (string key in merged.Keys.Where(key => key.StartsWith("Tokens:SigningKeys:", StringComparison.Ordinal)).ToList())
        {
            merged.Remove(key);
        }

        foreach ((string key, string? value) in settings)
        {
            merged[key] = value;
        }

        return new ServerFactory(_databaseFile, ownsDatabase: false, merged, _clock);
    }

    /// <summary>What the server would have sent by email.</summary>
    public TestInbox Inbox { get; } = new();

    /// <summary>What the server would have pushed to phones.</summary>
    public TestPushGateway Pushes { get; } = new();

    /// <summary>The Concept2 Logbook as this server sees it.</summary>
    public Concept2.TestConcept2Logbook Logbook { get; } = new();

    /// <summary>Errors the server logged, to explain a failing test.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<string> Errors { get; } = new();

    public async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using AsyncServiceScope scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        foreach ((string key, string? value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureLogging(logging => logging.AddProvider(new ErrorCapture(Errors)));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<INotificationChannel>();
            services.AddSingleton<INotificationChannel>(Inbox);
            services.Replace(ServiceDescriptor.Singleton<ErgApp.Server.Application.Push.IPushGateway>(Pushes));
            services.RemoveAll<ErgApp.Server.Application.Concept2.IConcept2Logbook>();
            services.AddSingleton<ErgApp.Server.Application.Concept2.IConcept2Logbook>(Logbook);
        });
        if (_clock is not null)
        {
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton(_clock)));
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && _ownsDatabase)
        {
            File.Delete(_databaseFile);
        }
    }
}

internal sealed class ErrorCapture(System.Collections.Concurrent.ConcurrentQueue<string> errors) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Logger(errors);

    public void Dispose()
    {
    }

    private sealed class Logger(System.Collections.Concurrent.ConcurrentQueue<string> errors) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                errors.Enqueue($"{formatter(state, exception)} {exception}");
            }
        }
    }
}
