using System.IO;
using System.Text.Json;
using Yamb.Application.Models;

namespace Yamb.Presentation.Wpf;

public enum DiceFaceStyle
{
    Pips,
    Numbers,
    Roman
}

public enum AppLanguage
{
    Serbian,
    English,
    German
}

public enum SettingsLoadStatus
{
    Ok,
    RecoveredFromBackup,
    ResetToDefaults
}

public static class WpfSettings
{
    public const string DataDirectoryEnvironmentVariable = "YAMB_DATA_DIR";
    public const int CurrentSchemaVersion = 1;

    internal static string? DataDirectoryOverride { get; set; }

    public static string DataDirectory
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(DataDirectoryOverride))
                return DataDirectoryOverride;
            string? overridePath = Environment.GetEnvironmentVariable(DataDirectoryEnvironmentVariable);
            return !string.IsNullOrWhiteSpace(overridePath)
                ? overridePath
                : Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Yamb");
        }
    }

    private static string FilePath => Path.Combine(DataDirectory, "settings.json");

    private static string BackupPath => FilePath + ".bak";

    private static bool _primaryCorrupt;

    public static DiceFaceStyle FaceStyle { get; set; } = DiceFaceStyle.Pips;

    public static double DieSize { get; set; } = 54;

    public static int DiceCount { get; set; } = 6;

    public static AppTheme Theme { get; set; } = AppTheme.Light;

    public static CustomThemePalette CustomTheme { get; set; } = CustomThemePalette.CreateDefault();

    public static AppLanguage Language { get; set; } = AppLanguage.Serbian;

    public static bool AutoCalculate { get; set; } = true;

    public static BotDifficulty BotDifficulty { get; set; } = BotDifficulty.Hard;

    public static bool ReduceMotion { get; set; }

    public static bool SoundEnabled { get; set; } = true;

    /// <summary>
    /// Opt-in background check of GitHub releases on startup. Disabled by default;
    /// the manual check in Help is always available.
    /// </summary>
    public static bool AutoCheckForUpdates { get; set; }

    public static DateTime? LastUpdateCheckUtc { get; set; }

    public static string? LatestAvailableVersion { get; set; }

    public static string? LatestReleaseUrl { get; set; }

    public static string? LatestDownloadUrl { get; set; }

    public static string? LatestDigest { get; set; }

    public static string? LastError { get; private set; }

    public static SettingsLoadStatus LastLoadStatus { get; private set; } = SettingsLoadStatus.Ok;

    public static void AcknowledgeLoadStatus()
    {
        LastError = null;
        LastLoadStatus = SettingsLoadStatus.Ok;
    }

    public static void Load()
    {
        LastError = null;
        LastLoadStatus = SettingsLoadStatus.Ok;
        _primaryCorrupt = false;
        string path = FilePath;
        if (!File.Exists(path)) return;

        try
        {
            ApplyData(ReadData(path));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            LastError = ex.Message;
            _primaryCorrupt = true;
            if (TryLoadBackup(out var backupData))
            {
                ApplyData(backupData!);
                LastLoadStatus = SettingsLoadStatus.RecoveredFromBackup;
                TryRestorePrimaryFromBackup(path);
            }
            else
            {
                ResetValues();
                LastLoadStatus = SettingsLoadStatus.ResetToDefaults;
            }
        }
    }

    public static bool Save()
    {
        LastError = null;
        string? tempPath = null;
        try
        {
            string path = FilePath;
            var directory = Path.GetDirectoryName(path);
            if (directory is not null) Directory.CreateDirectory(directory);

            var data = new SettingsData
            {
                SchemaVersion = CurrentSchemaVersion,
                FaceStyle = FaceStyle.ToString(),
                DieSize = DieSize,
                DiceCount = DiceCount,
                Theme = Theme.ToString(),
                CustomTheme = CustomTheme,
                Language = Language.ToString(),
                AutoCalculate = AutoCalculate,
                BotDifficulty = BotDifficulty.ToString(),
                ReduceMotion = ReduceMotion,
                SoundEnabled = SoundEnabled,
                AutoCheckForUpdates = AutoCheckForUpdates,
                LastUpdateCheckUtc = LastUpdateCheckUtc,
                LatestAvailableVersion = LatestAvailableVersion,
                LatestReleaseUrl = LatestReleaseUrl,
                LatestDownloadUrl = LatestDownloadUrl,
                LatestDigest = LatestDigest
            };

            tempPath = path + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(data));
            if (!_primaryCorrupt && File.Exists(path))
                File.Copy(path, BackupPath, overwrite: true);
            File.Move(tempPath, path, overwrite: true);
            _primaryCorrupt = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LastError = ex.Message;
            if (tempPath is not null && File.Exists(tempPath))
            {
                try { File.Delete(tempPath); }
                catch (IOException cleanupEx) { LastError = cleanupEx.Message; }
            }

            return false;
        }
    }

    public static void Reset()
    {
        ResetValues();
        _primaryCorrupt = false;
        LastError = null;
        LastLoadStatus = SettingsLoadStatus.Ok;
    }

    private static void ResetValues()
    {
        FaceStyle = DiceFaceStyle.Pips;
        DieSize = 54;
        DiceCount = 6;
        Theme = AppTheme.Light;
        CustomTheme = CustomThemePalette.CreateDefault();
        Language = AppLanguage.Serbian;
        AutoCalculate = true;
        BotDifficulty = BotDifficulty.Hard;
        ReduceMotion = false;
        SoundEnabled = true;
        AutoCheckForUpdates = false;
        LastUpdateCheckUtc = null;
        LatestAvailableVersion = null;
        LatestReleaseUrl = null;
        LatestDownloadUrl = null;
        LatestDigest = null;
    }

    private static SettingsData ReadData(string path)
    {
        var data = JsonSerializer.Deserialize<SettingsData>(File.ReadAllText(path));
        return data ?? throw new JsonException("Settings file is empty.");
    }

    private static bool TryLoadBackup(out SettingsData? data)
    {
        data = null;
        try
        {
            string backup = BackupPath;
            if (!File.Exists(backup)) return false;
            data = ReadData(backup);
            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    private static void TryRestorePrimaryFromBackup(string path)
    {
        try
        {
            File.Copy(BackupPath, path, overwrite: true);
            _primaryCorrupt = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The settings were loaded from the backup; the next save will
            // rewrite the primary file.
        }
    }

    private static void ApplyData(SettingsData data)
    {
        FaceStyle = Enum.TryParse<DiceFaceStyle>(data.FaceStyle, out var style) ? style : DiceFaceStyle.Pips;
        DieSize = Math.Clamp(data.DieSize, 36, 72);
        DiceCount = Math.Clamp(data.DiceCount ?? 6, 5, 6);
        Theme = Enum.TryParse<AppTheme>(data.Theme, ignoreCase: true, out var theme) && ThemeManager.IsSupported(theme)
            ? theme
            : AppTheme.Light;
        CustomTheme = data.CustomTheme ?? CustomThemePalette.CreateDefault();
        CustomTheme.Normalize();
        Language = Enum.TryParse<AppLanguage>(data.Language, out var language) ? language : AppLanguage.Serbian;
        AutoCalculate = data.AutoCalculate ?? true;
        BotDifficulty = Enum.TryParse<BotDifficulty>(data.BotDifficulty, ignoreCase: true, out var botDifficulty)
            ? botDifficulty
            : BotDifficulty.Hard;
        ReduceMotion = data.ReduceMotion ?? false;
        SoundEnabled = data.SoundEnabled ?? true;
        AutoCheckForUpdates = data.AutoCheckForUpdates ?? false;
        LastUpdateCheckUtc = data.LastUpdateCheckUtc;
        LatestAvailableVersion = string.IsNullOrWhiteSpace(data.LatestAvailableVersion) ? null : data.LatestAvailableVersion;
        LatestReleaseUrl = string.IsNullOrWhiteSpace(data.LatestReleaseUrl) ? null : data.LatestReleaseUrl;
        LatestDownloadUrl = string.IsNullOrWhiteSpace(data.LatestDownloadUrl) ? null : data.LatestDownloadUrl;
        LatestDigest = string.IsNullOrWhiteSpace(data.LatestDigest) ? null : data.LatestDigest;
    }

    private sealed class SettingsData
    {
        public int? SchemaVersion { get; set; }

        public string FaceStyle { get; set; } = "Pips";

        public double DieSize { get; set; } = 54;

        public int? DiceCount { get; set; }

        public string Theme { get; set; } = "Light";

        public CustomThemePalette? CustomTheme { get; set; }

        public string Language { get; set; } = "Serbian";

        public bool? AutoCalculate { get; set; }

        public string BotDifficulty { get; set; } = "Hard";

        public bool? ReduceMotion { get; set; }

        public bool? SoundEnabled { get; set; }

        public bool? AutoCheckForUpdates { get; set; }

        public DateTime? LastUpdateCheckUtc { get; set; }

        public string? LatestAvailableVersion { get; set; }

        public string? LatestReleaseUrl { get; set; }

        public string? LatestDownloadUrl { get; set; }

        public string? LatestDigest { get; set; }
    }
}
