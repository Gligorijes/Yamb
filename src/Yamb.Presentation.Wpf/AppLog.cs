using System.IO;
using System.Text;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// Lightweight local diagnostics log for caught, non-fatal errors. Nothing is
/// ever uploaded; the file stays next to crash.log in the data directory.
/// </summary>
public static class AppLog
{
    private const int MaxLogCharacters = 200_000;
    private static readonly object Sync = new();

    public static string LogPath => Path.Combine(CrashReporter.LogDirectory, "app.log");

    public static void Write(string context, Exception? exception = null, string? message = null)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(CrashReporter.LogDirectory);
                var entry = new StringBuilder()
                    .Append(DateTimeOffset.Now.ToString("O"))
                    .Append(" [").Append(context).Append(']');
                if (!string.IsNullOrWhiteSpace(message))
                    entry.Append(' ').Append(message);
                entry.AppendLine();
                if (exception is not null)
                    entry.AppendLine(exception.ToString());
                File.AppendAllText(LogPath, entry.ToString(), Encoding.UTF8);
                Trim();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            System.Diagnostics.Debug.WriteLine($"{context}: {exception ?? ex}");
        }
    }

    private static void Trim()
    {
        var info = new FileInfo(LogPath);
        if (!info.Exists || info.Length < MaxLogCharacters * 2) return;

        string text = File.ReadAllText(LogPath);
        if (text.Length <= MaxLogCharacters) return;
        File.WriteAllText(LogPath, text[^MaxLogCharacters..], Encoding.UTF8);
    }
}
