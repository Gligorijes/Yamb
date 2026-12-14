using System.IO;
using System.Text;
using System.Windows;
using Yamb.Presentation.Wpf.Views;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// Writes unhandled exceptions to a local log and shows a dialog whose details
/// can be copied with one click. Nothing is sent anywhere automatically.
/// </summary>
public static class CrashReporter
{
    private const int MaxLogCharacters = 400_000;

    public static string LogDirectory => Path.Combine(WpfSettings.DataDirectory, "logs");

    public static string LogPath => Path.Combine(LogDirectory, "crash.log");

    public static void Report(Exception exception, string context)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            var entry = new StringBuilder()
                .AppendLine(new string('-', 80))
                .Append("Time: ").AppendLine(DateTimeOffset.Now.ToString("O"))
                .Append("Version: ").AppendLine(BuildInfo.Display)
                .Append("Context: ").AppendLine(context)
                .AppendLine(exception.ToString())
                .AppendLine();

            File.AppendAllText(LogPath, entry.ToString(), Encoding.UTF8);
            TrimLog();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Diagnostics must never turn one crash into another.
        }
    }

    public static string BuildReport(Exception exception, string context)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"Yamb {BuildInfo.Display}");
        builder.AppendLine($"Time: {DateTimeOffset.Now:O}");
        builder.AppendLine($"OS: {Environment.OSVersion}");
        builder.AppendLine($".NET: {Environment.Version}");
        builder.AppendLine($"Data directory: {WpfSettings.DataDirectory}");
        builder.AppendLine($"Context: {context}");
        builder.AppendLine();
        builder.AppendLine(exception.ToString());
        builder.AppendLine();
        builder.AppendLine("--- recent crash log ---");
        builder.AppendLine(ReadLogTail());
        return builder.ToString();
    }

    public static void Show(Exception exception, string titleKey, string context)
    {
        Report(exception, context);

        string title = Localization.Text(titleKey);
        if (string.Equals(title, titleKey, StringComparison.Ordinal))
            title = titleKey == "L.App.StartErrorTitle" ? "Yamb failed to start" : "Error";

        try
        {
            var dialog = new CrashDialog(title, ErrorText.From(exception), BuildReport(exception, context));
            if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner && !ReferenceEquals(owner, dialog))
                dialog.Owner = owner;
            dialog.ShowDialog();
        }
        catch (Exception dialogException) when (dialogException is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(
                $"{ErrorText.From(exception)}\n\n{LogPath}",
                title,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static string ReadLogTail()
    {
        try
        {
            if (!File.Exists(LogPath)) return "(no crash log yet)";

            string text = File.ReadAllText(LogPath);
            return text.Length <= MaxLogCharacters
                ? text
                : text[^MaxLogCharacters..];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "(crash log could not be read)";
        }
    }

    private static void TrimLog()
    {
        var info = new FileInfo(LogPath);
        if (!info.Exists || info.Length < MaxLogCharacters * 2) return;

        string text = File.ReadAllText(LogPath);
        if (text.Length <= MaxLogCharacters) return;

        File.WriteAllText(LogPath, text[^MaxLogCharacters..], Encoding.UTF8);
    }
}
