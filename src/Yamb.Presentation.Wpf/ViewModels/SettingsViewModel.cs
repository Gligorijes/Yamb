using Yamb.Application.Models;

namespace Yamb.Presentation.Wpf.ViewModels;

/// <summary>Presentation state and commands for the Settings screen.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    public AppTheme Theme { get; private set; }
    public DiceFaceStyle FaceStyle { get; private set; }
    public AppLanguage Language { get; private set; }
    public bool AutoCalculate { get; private set; }
    public BotDifficulty BotDifficulty { get; private set; }
    public bool ReduceMotion { get; private set; }
    public bool SoundEnabled { get; private set; }
    public bool AutoCheckForUpdates { get; private set; }
    public int DiceCount { get; private set; }
    public double DieSize { get; private set; }
    public bool HasLowContrast => WpfSettings.CustomTheme.HasLowContrast;

    public SettingsViewModel()
    {
        Reload();
    }

    public void Reload()
    {
        Theme = WpfSettings.Theme;
        FaceStyle = WpfSettings.FaceStyle;
        Language = WpfSettings.Language;
        AutoCalculate = WpfSettings.AutoCalculate;
        BotDifficulty = WpfSettings.BotDifficulty;
        ReduceMotion = WpfSettings.ReduceMotion;
        SoundEnabled = WpfSettings.SoundEnabled;
        AutoCheckForUpdates = WpfSettings.AutoCheckForUpdates;
        DiceCount = WpfSettings.DiceCount;
        DieSize = WpfSettings.DieSize;
        OnPropertyChanged(string.Empty);
    }

    public bool Save() => WpfSettings.Save();

    public void SetTheme(AppTheme theme)
    {
        Theme = theme;
        WpfSettings.Theme = theme;
        OnPropertyChanged(nameof(Theme));
    }

    public void SetFaceStyle(DiceFaceStyle style)
    {
        FaceStyle = style;
        WpfSettings.FaceStyle = style;
        OnPropertyChanged(nameof(FaceStyle));
    }

    public void SetLanguage(AppLanguage language)
    {
        Language = language;
        WpfSettings.Language = language;
        OnPropertyChanged(nameof(Language));
    }

    public void SetAutoCalculate(bool value)
    {
        AutoCalculate = value;
        WpfSettings.AutoCalculate = value;
        OnPropertyChanged(nameof(AutoCalculate));
    }

    public void SetBotDifficulty(BotDifficulty difficulty)
    {
        BotDifficulty = difficulty;
        WpfSettings.BotDifficulty = difficulty;
        OnPropertyChanged(nameof(BotDifficulty));
    }

    public void SetReduceMotion(bool value)
    {
        ReduceMotion = value;
        WpfSettings.ReduceMotion = value;
        OnPropertyChanged(nameof(ReduceMotion));
    }

    public void SetSoundEnabled(bool value)
    {
        SoundEnabled = value;
        WpfSettings.SoundEnabled = value;
        OnPropertyChanged(nameof(SoundEnabled));
    }

    public void SetAutoCheckForUpdates(bool value)
    {
        AutoCheckForUpdates = value;
        WpfSettings.AutoCheckForUpdates = value;
        OnPropertyChanged(nameof(AutoCheckForUpdates));
    }

    public void EnableSafeMode()
    {
        SetReduceMotion(true);
        SetSoundEnabled(false);
    }

    public void SetDiceCount(int value)
    {
        DiceCount = Math.Clamp(value, 5, 6);
        WpfSettings.DiceCount = DiceCount;
        OnPropertyChanged(nameof(DiceCount));
    }

    public void SetDieSize(double value)
    {
        DieSize = Math.Round(Math.Clamp(value, 36, 72));
        WpfSettings.DieSize = DieSize;
        OnPropertyChanged(nameof(DieSize));
    }

    public string? SetCustomColor(string field, string hex)
    {
        if (!CustomThemePalette.TryParse(hex, out _)) return null;
        string canonical = "#" + hex.Trim().TrimStart('#').ToUpperInvariant();
        WpfSettings.CustomTheme.Set(field, canonical);
        OnPropertyChanged(nameof(HasLowContrast));
        return canonical;
    }

    public void ResetCustomTheme()
    {
        WpfSettings.CustomTheme = CustomThemePalette.CreateDefault();
        OnPropertyChanged(nameof(HasLowContrast));
    }
}
