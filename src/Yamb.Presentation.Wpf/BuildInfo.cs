using System.Reflection;

namespace Yamb.Presentation.Wpf;

public static class BuildInfo
{
    private static readonly Assembly Assembly = typeof(BuildInfo).Assembly;

    public static string Version { get; } = ReadVersion();

    public static int BuildNumber { get; } = ReadBuildNumber();

    public static string Stage =>
        Version.Contains("alpha", StringComparison.OrdinalIgnoreCase) ? "Alpha" : "Release";

    public static string Display => $"{Stage} {Version} Â· build {BuildNumber}";

    private static string ReadVersion()
    {
        var informational = Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (string.IsNullOrWhiteSpace(informational))
            return Assembly.GetName().Version?.ToString() ?? "1.3.0";

        int metadataIndex = informational.IndexOf('+');
        return metadataIndex >= 0 ? informational[..metadataIndex] : informational;
    }

    private static int ReadBuildNumber()
    {
        var fileVersion = Assembly
            .GetCustomAttribute<AssemblyFileVersionAttribute>()?
            .Version;
        if (string.IsNullOrWhiteSpace(fileVersion)) return 0;

        var parts = fileVersion.Split('.');
        return int.TryParse(parts.LastOrDefault(), out int revision) ? revision : 0;
    }
}
