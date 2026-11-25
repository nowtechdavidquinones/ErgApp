using System.Globalization;
using System.Text;

using Microsoft.Extensions.Logging;

namespace ErgApp.Infrastructure.Diagnostics;

public sealed class DiagnosticLog : IDisposable
{
    private const string PreviousFileSuffix = ".1";

    private readonly DiagnosticLogOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private readonly Queue<string> _recentLines = new();
    private StreamWriter? _writer;
    private bool _isDisposed;

    public DiagnosticLog(DiagnosticLogOptions options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.FilePath);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxFileBytes, 1024);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.RecentLineCount, 1);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _options = options;
        _timeProvider = timeProvider;
        LoadRecentLines();
    }

    public void Write(LogLevel level, string category, string message, Exception? exception)
    {
        string line = Format(_timeProvider.GetLocalNow(), level, category, message, exception);
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            _recentLines.Enqueue(line);
            while (_recentLines.Count > _options.RecentLineCount)
            {
                _recentLines.Dequeue();
            }

            try
            {
                StreamWriter writer = OpenWriter();
                writer.WriteLine(line);
                if (level >= LogLevel.Warning)
                {
                    writer.Flush();
                }

                RotateIfFull(writer);
            }
            catch (IOException)
            {
                CloseWriter();
            }
            catch (UnauthorizedAccessException)
            {
                CloseWriter();
            }
        }
    }

    public IReadOnlyList<string> RecentLines()
    {
        lock (_lock)
        {
            return [.. _recentLines];
        }
    }

    public string Export(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        lock (_lock)
        {
            _writer?.Flush();
            Directory.CreateDirectory(directory);
            string exportPath = Path.Combine(directory, "thre3ways-diagnostic.txt");
            using FileStream export = new(exportPath, FileMode.Create, FileAccess.Write, FileShare.None);
            AppendFile(PreviousPath, export);
            AppendFile(_options.FilePath, export);
            return exportPath;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            CloseWriter();
            _recentLines.Clear();
            File.Delete(_options.FilePath);
            File.Delete(PreviousPath);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isDisposed = true;
            CloseWriter();
        }
    }

    internal static string Format(DateTimeOffset at, LogLevel level, string category, string message, Exception? exception)
    {
        StringBuilder line = new();
        line.Append(at.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(' ')
            .Append(LevelLetter(level))
            .Append(' ')
            .Append(ShortCategory(category))
            .Append(": ")
            .Append(message);

        for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
        {
            line.Append(" | ").Append(cause.GetType().Name).Append(": ").Append(cause.Message);
        }

        return line.ToString();
    }

    private string PreviousPath => _options.FilePath + PreviousFileSuffix;

    private static char LevelLetter(LogLevel level) => level switch
    {
        LogLevel.Trace => 'T',
        LogLevel.Debug => 'D',
        LogLevel.Information => 'I',
        LogLevel.Warning => 'W',
        LogLevel.Error => 'E',
        LogLevel.Critical => 'C',
        _ => '-',
    };

    private static string ShortCategory(string category)
    {
        int lastDot = category.LastIndexOf('.');
        return lastDot < 0 ? category : category[(lastDot + 1)..];
    }

    private static void AppendFile(string path, Stream destination)
    {
        if (!File.Exists(path))
        {
            return;
        }

        using FileStream source = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        source.CopyTo(destination);
    }

    private void LoadRecentLines()
    {
        try
        {
            foreach (string path in new[] { PreviousPath, _options.FilePath })
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using StreamReader reader = new(stream);
                while (reader.ReadLine() is string line)
                {
                    _recentLines.Enqueue(line);
                    if (_recentLines.Count > _options.RecentLineCount)
                    {
                        _recentLines.Dequeue();
                    }
                }
            }
        }
        catch (IOException)
        {
            _recentLines.Clear();
        }
        catch (UnauthorizedAccessException)
        {
            _recentLines.Clear();
        }
    }

    private StreamWriter OpenWriter()
    {
        if (_writer is null)
        {
            string? directory = Path.GetDirectoryName(_options.FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            FileStream stream = new(_options.FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        return _writer;
    }

    private void RotateIfFull(StreamWriter writer)
    {
        writer.Flush();
        if (writer.BaseStream.Length < _options.MaxFileBytes)
        {
            return;
        }

        CloseWriter();
        File.Move(_options.FilePath, PreviousPath, overwrite: true);
    }

    private void CloseWriter()
    {
        _writer?.Dispose();
        _writer = null;
    }
}
