using System.Windows;

namespace Yamb.Presentation.Wpf;

public enum AppTheme
{
    Dark,
    Light,
    Midnight,
    Emerald,
    Sunset,
    Rose,
    HighContrast,
    Custom
}

public sealed record ThemeInfo(
    AppTheme Theme,
    string NameKey,
    string DescriptionKey,
    string SurfaceColor,
    string AccentColor,
    bool IsDark)
{
    public string AutomationId => $"Theme{Theme}";
}

public static class ThemeManager
{
    private static ResourceDictionary? _themeDictionary;

    private static readonly List<ThemeInfo> ThemeList =
    [
        new(AppTheme.Light, "L.Settings.ThemeLight", "L.Settings.ThemeLightSubtitle", "#FFFFFF", "#2B7CB9", false),
        new(AppTheme.Dark, "L.Settings.ThemeDark", "L.Settings.ThemeDarkSubtitle", "#12263A", "#EAF6FF", true),
        new(AppTheme.Midnight, "L.Settings.ThemeMidnight", "L.Settings.ThemeMidnightSubtitle", "#0D1E31", "#57D4FF", true),
        new(AppTheme.Emerald, "L.Settings.ThemeEmerald", "L.Settings.ThemeEmeraldSubtitle", "#0E2118", "#6EE7B7", true),
        new(AppTheme.Sunset, "L.Settings.ThemeSunset", "L.Settings.ThemeSunsetSubtitle", "#2A1424", "#FF9F6E", true),
        new(AppTheme.Rose, "L.Settings.ThemeRose", "L.Settings.ThemeRoseSubtitle", "#FFF1F4", "#D6336C", false),
        new(AppTheme.HighContrast, "L.Settings.ThemeHighContrast", "L.Settings.ThemeHighContrastSubtitle", "#000000", "#FFD400", true),
        BuildCustomInfo()
    ];

    public static IReadOnlyList<ThemeInfo> Themes => ThemeList;

    public static AppTheme Current { get; private set; } = AppTheme.Light;

    private static ThemeInfo BuildCustomInfo()
    {
        var palette = WpfSettings.CustomTheme;
        return new ThemeInfo(
            AppTheme.Custom,
            "L.Settings.ThemeCustom",
            "L.Settings.ThemeCustomSubtitle",
            palette.Surface,
            palette.Accent,
            palette.IsDark);
    }

    /// <summary>Keeps the Custom card preview in sync with edited colours.</summary>
    public static void RefreshCustomTheme()
    {
        var info = BuildCustomInfo();
        for (int i = 0; i < ThemeList.Count; i++)
        {
            if (ThemeList[i].Theme == AppTheme.Custom)
            {
                ThemeList[i] = info;
                return;
            }
        }

        ThemeList.Add(info);
    }

    public static ThemeInfo Info(AppTheme theme)
    {
        if (theme == AppTheme.Custom) RefreshCustomTheme();

        foreach (var info in Themes)
        {
            if (info.Theme == theme) return info;
        }

        return Themes[0];
    }

    public static bool IsSupported(AppTheme theme)
    {
        foreach (var info in Themes)
        {
            if (info.Theme == theme) return true;
        }

        return false;
    }

    public static void Apply(AppTheme theme)
    {
        var resources = System.Windows.Application.Current?.Resources;
        if (resources is null) return;

        var selected = IsSupported(theme) ? theme : AppTheme.Light;
        RefreshCustomTheme();

        ResourceDictionary dictionary = selected == AppTheme.Custom
            ? WpfSettings.CustomTheme.BuildDictionary()
            : new ResourceDictionary
            {
                Source = new Uri($"Themes/{selected}.xaml", UriKind.Relative)
            };

        if (_themeDictionary is not null)
        {
            resources.MergedDictionaries.Remove(_themeDictionary);
        }

        resources.MergedDictionaries.Add(dictionary);
        _themeDictionary = dictionary;
        Current = selected;
    }
}
