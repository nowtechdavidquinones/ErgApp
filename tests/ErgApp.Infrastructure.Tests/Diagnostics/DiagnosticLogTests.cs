using ErgApp.Infrastructure.Diagnostics;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Infrastructure.Tests.Diagnostics;

public sealed class DiagnosticLogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ergapp-diagnostic-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 25, 16, 30, 5, 120, TimeSpan.Zero));

    private string LogPath => Path.Combine(_directory, "diagnostic.log");

    [Fact]
    public void Format_ALineWithNestedExceptions_ShowsTimeLevelShortCategoryMessageAndEveryCause()
    {
        InvalidOperationException exception = new("Write failed", new TimeoutException("No answer"));

        string line = DiagnosticLog.Format(new DateTimeOffset(2026, 11, 25, 16, 30, 5, 120, TimeSpan.Zero), LogLevel.Warning, "ErgApp.Infrastructure.Bluetooth.Pm5ErgConnection", "Lost the link.", exception);

        Assert.Equal("2026-11-25 16:30:05.120 W Pm5ErgConnection: Lost the link. | InvalidOperationException: Write failed | TimeoutException: No answer", line);
    }

    [Fact]
    public void RecentLines_MoreLinesThanItKeeps_KeepsOnlyTheNewestOnesInOrder()
    {
        using DiagnosticLog log = new(new DiagnosticLogOptions(LogPath, RecentLineCount: 2), _timeProvider);

        log.Write(LogLevel.Information, "Test", "one", null);
        log.Write(LogLevel.Information, "Test", "two", null);
        log.Write(LogLevel.Information, "Test", "three", null);

        IReadOnlyList<string> lines = log.RecentLines();
        Assert.Equal(2, lines.Count);
        Assert.EndsWith("two", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("three", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Export_AfterWriting_GivesAFileWithEveryLine()
    {
        using DiagnosticLog log = new(new DiagnosticLogOptions(LogPath), _timeProvider);
        log.Write(LogLevel.Debug, "Test", "sent frame", null);
        log.Write(LogLevel.Error, "Test", "it failed", null);

        string exported = File.ReadAllText(log.Export(Path.Combine(_directory, "export")));

        Assert.Contains("D Test: sent frame", exported, StringComparison.Ordinal);
        Assert.Contains("E Test: it failed", exported, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_TheFileGrowsPastItsLimit_StartsANewFileAndExportStillHasBoth()
    {
        using DiagnosticLog log = new(new DiagnosticLogOptions(LogPath, MaxFileBytes: 1024), _timeProvider);
        string filler = new('x', 200);

        for (int index = 0; index < 8; index++)
        {
            log.Write(LogLevel.Information, "Test", $"{index} {filler}", null);
        }

        Assert.True(File.Exists(LogPath + ".1"));
        Assert.True(new FileInfo(LogPath).Length < 1024);
        string exported = File.ReadAllText(log.Export(Path.Combine(_directory, "export")));
        Assert.Contains("7 ", exported, StringComparison.Ordinal);
    }

    [Fact]
    public void RecentLines_AfterTheAppIsOpenedAgain_StillShowsWhatWasWrittenBefore()
    {
        using (DiagnosticLog before = new(new DiagnosticLogOptions(LogPath), _timeProvider))
        {
            before.Write(LogLevel.Information, "Test", "before closing", null);
        }

        using DiagnosticLog after = new(new DiagnosticLogOptions(LogPath), _timeProvider);

        Assert.EndsWith("before closing", Assert.Single(after.RecentLines()), StringComparison.Ordinal);
    }

    [Fact]
    public void Clear_AfterWriting_EmptiesTheLinesAndTheFiles()
    {
        using DiagnosticLog log = new(new DiagnosticLogOptions(LogPath), _timeProvider);
        log.Write(LogLevel.Warning, "Test", "something", null);

        log.Clear();

        Assert.Empty(log.RecentLines());
        Assert.Empty(File.ReadAllText(log.Export(Path.Combine(_directory, "export"))));
    }

    [Fact]
    public void CreateLogger_OwnAndForeignCategories_LetsOwnDebugThroughButOnlyForeignWarnings()
    {
        using DiagnosticLog log = new(new DiagnosticLogOptions(LogPath), _timeProvider);
        using DiagnosticLoggerProvider provider = new(log);

        ILogger own = provider.CreateLogger("ErgApp.Infrastructure.Bluetooth.Pm5ErgConnection");
        ILogger foreign = provider.CreateLogger("Microsoft.Maui.Controls");

        Assert.True(own.IsEnabled(LogLevel.Debug));
        Assert.False(foreign.IsEnabled(LogLevel.Information));
        Assert.True(foreign.IsEnabled(LogLevel.Warning));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
