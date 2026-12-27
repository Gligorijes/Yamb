using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Yamb.Infrastructure;

/// <summary>
/// Minimal local rolling file logger for infrastructure components. Writes only
/// warnings and errors; nothing is sent off the machine.
/// </summary>
public sealed class InfrastructureFileLoggerProvider : ILoggerProvider
{
    public const int MaxLogCharacters = 200_000;

    private readonly string _filePath;
    private readonly object _sync = new();

    public InfrastructureFileLoggerProvider(string filePath)
    {
        _filePath = filePath;
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
    }

    private void Append(string entry)
    {
        try
        {
            lock (_sync)
            {
                string? directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
                File.AppendAllText(_filePath, entry, Encoding.UTF8);
                Trim();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Debug.WriteLine($"Infrastructure log write failed: {ex.Message}");
        }
    }

    private void Trim()
    {
        var info = new FileInfo(_filePath);
        if (!info.Exists || info.Length < MaxLogCharacters * 2) return;

        string text = File.ReadAllText(_filePath);
        if (text.Length <= MaxLogCharacters) return;
        File.WriteAllText(_filePath, text[^MaxLogCharacters..], Encoding.UTF8);
    }

    private sealed class FileLogger(InfrastructureFileLoggerProvider provider, string categoryName) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            var builder = new StringBuilder()
                .Append(DateTimeOffset.Now.ToString("O"))
                .Append(" [").Append(logLevel).Append("] ")
                .Append(categoryName)
                .Append(": ")
                .AppendLine(formatter(state, exception));
            if (exception is not null)
                builder.AppendLine(exception.ToString());
            provider.Append(builder.ToString());
        }
    }
}
