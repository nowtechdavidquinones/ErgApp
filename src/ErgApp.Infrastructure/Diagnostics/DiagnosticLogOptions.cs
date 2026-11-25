namespace ErgApp.Infrastructure.Diagnostics;

public sealed record DiagnosticLogOptions(string FilePath, int MaxFileBytes = 2 * 1024 * 1024, int RecentLineCount = 400);
