using System.Globalization;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// User-editable colours for the Custom theme. Only plain hexadecimal strings are
/// stored so the settings file stays readable and invalid values cannot crash startup.
/// </summary>
public sealed class CustomThemePalette
{
    public string Background { get; set; } = "#F1F8FD";
    public string Surface { get; set; } = "#FFFFFF";
    public string Accent { get; set; } = "#2B7CB9";
    public string Text { get; set; } = "#12263A";
    public string Die1 { get; set; } = "#A66BB0";
    public string Die2 { get; set; } = "#D9A441";
    public string Die3 { get; set; } = "#4A79C2";
    public string Die4 { get; set; } = "#3E9A73";
    public string Die5 { get; set; } = "#D36A62";
    public string Die6 { get; set; } = "#FFFFFF";

    public static CustomThemePalette CreateDefault() => new();

    public CustomThemePalette Clone() => (CustomThemePalette)MemberwiseClone();

    private static readonly CustomThemePalette Defaults = new();

    private static string[] Fields =
    [
        nameof(Background), nameof(Surface), nameof(Accent), nameof(Text),
        nameof(Die1), nameof(Die2), nameof(Die3), nameof(Die4), nameof(Die5), nameof(Die6)
    ];

    /// <summary>Replaces invalid or missing colours with the built-in defaults.</summary>
    public void Normalize()
    {
        foreach (var field in Fields)
        {
            var value = Get(field);
            Set(field, TryParse(value, out _) ? Canonical(value!) : Defaults.Get(field));
        }
    }

    public string Get(string field) => field switch
    {
        nameof(Background) => Background,
        nameof(Surface) => Surface,
        nameof(Accent) => Accent,
        nameof(Text) => Text,
        nameof(Die1) => Die1,
        nameof(Die2) => Die2,
        nameof(Die3) => Die3,
        nameof(Die4) => Die4,
        nameof(Die5) => Die5,
        nameof(Die6) => Die6,
        _ => string.Empty
    };

    public void Set(string field, string value)
    {
        switch (field)
        {
            case nameof(Background): Background = value; break;
            case nameof(Surface): Surface = value; break;
            case nameof(Accent): Accent = value; break;
            case nameof(Text): Text = value; break;
            case nameof(Die1): Die1 = value; break;
            case nameof(Die2): Die2 = value; break;
            case nameof(Die3): Die3 = value; break;
            case nameof(Die4): Die4 = value; break;
            case nameof(Die5): Die5 = value; break;
            case nameof(Die6): Die6 = value; break;
        }
    }

    public string[] GetDiceColors() => [Die1, Die2, Die3, Die4, Die5, Die6];

    [JsonIgnore]
    public bool IsDark => Luma(Parse(Background)) < 0.5;

    [JsonIgnore]
    public double TextOnBackgroundContrast => ContrastRatio(Text, Background);

    [JsonIgnore]
    public double TextOnSurfaceContrast => ContrastRatio(Text, Surface);

    [JsonIgnore]
    public double AccentOnBackgroundContrast => ContrastRatio(Accent, Background);

    [JsonIgnore]
    public bool HasLowContrast =>
        TextOnBackgroundContrast < 4.5 ||
        TextOnSurfaceContrast < 4.5 ||
        AccentOnBackgroundContrast < 3.0;

    public static double ContrastRatio(string foregroundHex, string backgroundHex)
    {
        if (!TryParse(foregroundHex, out var foreground) || !TryParse(backgroundHex, out var background))
            return 1;

        return ContrastRatio(foreground, background);
    }

    public static double ContrastRatio(Color foreground, Color background)
    {
        double first = RelativeLuminance(foreground);
        double second = RelativeLuminance(background);
        if (first < second) (first, second) = (second, first);
        return (first + 0.05) / (second + 0.05);
    }

    private static double RelativeLuminance(Color color)
    {
        static double Channel(byte component)
        {
            double value = component / 255.0;
            return value <= 0.03928
                ? value / 12.92
                : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R)
             + 0.7152 * Channel(color.G)
             + 0.0722 * Channel(color.B);
    }

    public static bool TryParse(string? hex, out Color color)
    {
        color = Colors.Transparent;
        if (hex is null) return false;

        var raw = hex.Trim().TrimStart('#');
        if (raw.Length != 6) return false;

        if (!byte.TryParse(raw[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) ||
            !byte.TryParse(raw[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) ||
            !byte.TryParse(raw[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return false;
        }

        color = Color.FromRgb(r, g, b);
        return true;
    }

    private static string Canonical(string hex) => "#" + hex.Trim().TrimStart('#').ToUpperInvariant();

    private static Color Parse(string hex) => TryParse(hex, out var color) ? color : Colors.White;

    private static Color Blend(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    private static Color Lighten(Color color, double amount) => Blend(color, Colors.White, amount);

    private static Color Darken(Color color, double amount) => Blend(color, Colors.Black, amount);

    private static double Luma(Color color) =>
        (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;

    /// <summary>Builds the same resource keys as the built-in theme dictionaries.</summary>
    public ResourceDictionary BuildDictionary()
    {
        Normalize();

        var background = Parse(Background);
        var surface = Parse(Surface);
        var accent = Parse(Accent);
        var text = Parse(Text);
        bool dark = Luma(background) < 0.5;
        var overlayInk = dark ? Colors.White : Colors.Black;

        var resources = new ResourceDictionary();

        void Brush(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }

        void Alpha(string key, byte alpha, Color color) => Brush(key, Color.FromArgb(alpha, color.R, color.G, color.B));

        Brush("BgBrush", background);
        Brush("AppBackgroundBrush", background);
        Brush("PanelBrush", surface);
        Brush("PanelGradientBrush", surface);
        Brush("SurfaceAltBrush", Blend(surface, background, 0.55));
        Brush("ElevatedBrush", Lighten(surface, dark ? 0.10 : 0.0));
        Brush("CellBrush", dark ? Darken(surface, 0.10) : surface);
        Brush("HoverCellBrush", Blend(surface, accent, dark ? 0.18 : 0.12));
        Brush("AccentSoftBrush", Blend(surface, accent, dark ? 0.22 : 0.14));
        Brush("LabelBrush", Blend(surface, accent, dark ? 0.14 : 0.08));
        Brush("SheetFrameBrush", Darken(dark ? background : surface, dark ? 0.22 : 0.16));
        Brush("HeaderBandBrush", Blend(surface, background, dark ? 0.30 : 0.45));
        Brush("SumBandBrush", Blend(surface, background, dark ? 0.18 : 0.30));
        Brush("BorderBrush", Blend(background, text, dark ? 0.28 : 0.20));
        Brush("BorderStrongBrush", Blend(background, text, dark ? 0.52 : 0.42));
        Brush("TextBrush", text);
        Brush("MutedTextBrush", Blend(text, background, dark ? 0.34 : 0.38));
        Brush("AccentBrush", accent);
        Brush("AccentHoverBrush", Lighten(accent, dark ? 0.18 : 0.12));
        Brush("AccentPressedBrush", Darken(accent, 0.14));
        Brush("OnAccentBrush", Luma(accent) > 0.55 ? Color.FromRgb(16, 24, 32) : Colors.White);
        Brush("TopAccentBrush", accent);
        Brush("AccentButtonBrush", accent);
        Brush("HeroBackgroundBrush", accent);
        Brush("HeroSubtitleBrush", Blend(text, surface, 0.30));
        Brush("RedBrush", dark ? Color.FromRgb(242, 139, 130) : Color.FromRgb(199, 69, 75));
        Brush("DangerBrush", dark ? Color.FromRgb(242, 139, 130) : Color.FromRgb(199, 69, 75));
        Brush("BlueBrush", dark ? Color.FromRgb(174, 203, 250) : Color.FromRgb(43, 111, 168));
        Brush("GreenBrush", dark ? Color.FromRgb(168, 218, 181) : Color.FromRgb(47, 138, 91));
        Brush("CyanBrush", dark ? Color.FromRgb(167, 215, 232) : Color.FromRgb(42, 127, 158));
        Brush("WarningBrush", dark ? Color.FromRgb(243, 195, 107) : Color.FromRgb(167, 112, 26));
        Brush("AnnouncedBrush", dark ? Lighten(surface, 0.12) : Color.FromRgb(251, 233, 231));
        Brush("SettingsIconBrush", Blend(surface, accent, dark ? 0.22 : 0.14));
        Brush("LeaderboardIconBrush", Blend(surface, accent, dark ? 0.22 : 0.14));
        Brush("HelpIconBrush", Blend(surface, accent, dark ? 0.22 : 0.14));
        Brush("ExitIconBrush", dark ? Lighten(surface, 0.12) : Color.FromRgb(251, 233, 231));

        Alpha("HeroOverlayBrush", 0x22, overlayInk);
        Alpha("PopupShadeBrush", dark ? (byte)0xB3 : (byte)0x66, Colors.Black);
        Alpha("TitleBarBrush", 0xE6, background);
        Brush("TransparentBrush", Colors.Transparent);
        Brush("GlowBrush", Colors.Transparent);
        Brush("WindowGlowSecondaryBrush", Colors.Transparent);

        var dice = GetDiceColors();
        string[] diceKeys =
        [
            "DieMagentaBrush", "DieYellowBrush", "DieBlueBrush",
            "DieGreenBrush", "DieRedBrush", "DieWhiteBrush"
        ];
        for (int i = 0; i < diceKeys.Length; i++)
        {
            Brush(diceKeys[i], Parse(dice[i]));
        }

        var glow = new DropShadowEffect
        {
            Color = accent,
            BlurRadius = 0,
            ShadowDepth = 0,
            Opacity = 0
        };
        glow.Freeze();
        resources["AccentGlow"] = glow;

        return resources;
    }
}
