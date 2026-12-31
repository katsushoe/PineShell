using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace PineShell.Infrastructure.Hosting;

/// <summary>製品ログを日ごとのファイルへ1件1行で書きます。</summary>
public sealed class FileLoggerProvider(string directory, TimeProvider time) : ILoggerProvider
{
    private readonly Lock _lock = new();

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName[(categoryName.LastIndexOf('.') + 1)..]);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <summary>保存期限を過ぎた製品ログを消します。</summary>
    public void Purge(DateTimeOffset before)
    {
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("pineshell-*.log"))
        {
            if (file.LastWriteTimeUtc < before.UtcDateTime)
            {
                file.Delete();
            }
        }
    }

    private static string FindCaller()
    {
        foreach (var frame in new StackTrace(3, true).GetFrames())
        {
            if (frame.GetFileName() is { } file && frame.GetMethod()?.DeclaringType != typeof(FileLoggerProvider))
            {
                return string.Create(CultureInfo.InvariantCulture, $" {Path.GetFileName(file)}（{frame.GetFileLineNumber()}）");
            }
        }

        return string.Empty;
    }

    private void Write(string category, LogLevel level, string message, Exception? exception)
    {
        var now = time.GetLocalNow();
        var mark = level switch
        {
            LogLevel.Error or LogLevel.Critical => "E",
            LogLevel.Warning => "W",
            LogLevel.Information => "I",
            _ => "D",
        };
        var body = (exception is null ? message : $"{message} {exception}").ReplaceLineEndings(" | ");
        var line = string.Create(
            CultureInfo.InvariantCulture, $"{now:yyyy-MM-ddTHH:mm:ss.fffzzz} [{mark}] [{category}] {body}{FindCaller()}\n");
        var path = Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"pineshell-{now:yyyyMMdd}.log"));
        lock (_lock)
        {
            try
            {
                File.AppendAllText(path, line);
            }
            catch (IOException failure)
            {
                // ログの保存に失敗しても、製品の動作は止めません。
                Debug.WriteLine(failure);
            }
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                provider.Write(category, logLevel, formatter(state, exception), exception);
            }
        }
    }
}
