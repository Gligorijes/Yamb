using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Yamb.Application.Models;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Views;

public partial class SettingsView : UserControl
{
    private const string KofiUrl = "https://ko-fi.com/gligorijes";

    private readonly Action _onBack;
    private readonly SettingsViewModel _viewModel = new();
    private readonly Effect _dieShadow;
    private readonly Thickness _dieMargin = new(4);
    private readonly Dictionary<AppTheme, RadioButton> _themeRadios = new();
    private readonly Dictionary<string, TextBox> _customHexBoxes = new();
    private readonly Dictionary<string, Button> _customSwatches = new();
    private static readonly string[] ColorKeys =
    [
        "Background", "Surface", "Accent", "Text",
        "Die1", "Die2", "Die3", "Die4", "Die5", "Die6"
    ];
    private static readonly string[] PresetColors =
    [
        "#FFFFFF", "#F1F8FD", "#DCEAF7", "#2B7CB9", "#12263A", "#000000",
        "#E8F5EE", "#2F8A5B", "#FBE9E7", "#D36A62", "#F3D58F", "#A66BB0"
    ];
    private Popup? _presetPopup;
    private TextBlock? _customContrastWarning;
    private string? _activeColorKey;
    private bool _updatingCustom;
    private bool _loaded;

    public SettingsView(Action onBack)
    {
        InitializeComponent();
        _onBack = onBack;

        _dieShadow = (Effect)FindResource("DieShadow");
        BuildThemeCards();
        BuildCustomThemeEditor();
        SetControlsFromSettings();

        _loaded = true;
        RenderPreview();

        if (WpfSettings.LastError is not null)
        {
            Loaded += (_, _) => MessageBox.Show(
                Window.GetWindow(this),
                Localization.Format("L.Settings.LoadError", WpfSettings.LastError),
                Localization.Text("L.Settings.LoadErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void BuildThemeCards()
    {
        ThemeGrid.Children.Clear();
        _themeRadios.Clear();

        for (int i = 0; i < ThemeManager.Themes.Count; i++)
        {
            var info = ThemeManager.Info(ThemeManager.Themes[i].Theme);
            var radio = new RadioButton
            {
                GroupName = "Theme",
                MinHeight = 84,
                Padding = new Thickness(12, 10, 10, 10),
                Margin = new Thickness(0),
                Style = (Style)FindResource("ModeCardStyle"),
                Tag = info.Theme
            };
            AutomationProperties.SetAutomationId(radio, info.AutomationId);
            radio.Checked += OnThemeChanged;
            radio.Content = BuildThemeCardContent(info);

            Grid.SetColumn(radio, i % 3 * 2);
            Grid.SetRow(radio, i / 3 * 2);
            ThemeGrid.Children.Add(radio);
            _themeRadios[info.Theme] = radio;
        }

        if (ThemeCountText is not null) ThemeCountText.Text = ThemeManager.Themes.Count.ToString();
    }

    private FrameworkElement BuildThemeCardContent(ThemeInfo info)
    {
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var thumbnail = BuildThemeThumbnail(info);
        var title = new TextBlock
        {
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };
        title.SetResourceReference(TextBlock.TextProperty, info.NameKey);

        var subtitle = new TextBlock
        {
            FontSize = 10.5,
            Foreground = (Brush)FindResource("MutedTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        };
        subtitle.SetResourceReference(TextBlock.TextProperty, info.DescriptionKey);

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(title);
        labels.Children.Add(subtitle);

        Grid.SetColumn(thumbnail, 0);
        Grid.SetColumn(labels, 2);
        content.Children.Add(thumbnail);
        content.Children.Add(labels);
        return content;
    }

    private void UpdateCustomCardPreview()
    {
        if (_themeRadios.TryGetValue(AppTheme.Custom, out var radio))
        {
            radio.Content = BuildThemeCardContent(ThemeManager.Info(AppTheme.Custom));
        }
    }

    private static FrameworkElement BuildThemeThumbnail(ThemeInfo info)
    {
        var accent = ParseBrush(info.AccentColor);
        var surface = ParseBrush(info.SurfaceColor);
        var ink = ParseBrush(info.IsDark ? "#F7F5F0" : "#1D2430");

        var frame = new Border
        {
            Width = 88,
            Height = 58,
            CornerRadius = new CornerRadius(9),
            Background = surface,
            BorderBrush = accent,
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Center
        };

        var root = new Grid();
        root.Children.Add(new Border
        {
            Height = 5,
            Background = accent,
            VerticalAlignment = VerticalAlignment.Top
        });

        var dots = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 9, 6, 0)
        };
        for (int i = 0; i < 3; i++)
        {
            dots.Children.Add(new Ellipse
            {
                Width = 4,
                Height = 4,
                Fill = accent,
                Opacity = 0.45 + i * 0.22,
                Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0)
            });
        }
        root.Children.Add(dots);

        var miniCard = new Border
        {
            Width = 40,
            Height = 28,
            CornerRadius = new CornerRadius(5),
            Background = Fade(accent, 0.16),
            BorderBrush = Fade(accent, 0.55),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(7, 13, 0, 0)
        };
        var lines = new StackPanel { Margin = new Thickness(7, 6, 0, 0) };
        for (int i = 0; i < 3; i++)
        {
            lines.Children.Add(new Border
            {
                Width = i == 1 ? 18 : 26,
                Height = 2,
                CornerRadius = new CornerRadius(1),
                Background = Fade(ink, i == 0 ? 0.75 : 0.35),
                Margin = new Thickness(0, 0, 0, 4)
            });
        }
        miniCard.Child = lines;
        root.Children.Add(miniCard);

        var dice = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 7, 7)
        };
        dice.Children.Add(new Border
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(4),
            Background = accent,
            Margin = new Thickness(0, 0, 4, 0)
        });
        dice.Children.Add(new Border
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(4),
            Background = Fade(ink, 0.18),
            BorderBrush = Fade(accent, 0.7),
            BorderThickness = new Thickness(1)
        });
        root.Children.Add(dice);

        frame.Child = root;
        return frame;
    }

    private static Brush ParseBrush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    private static Brush Fade(Brush brush, double opacity)
    {
        var clone = brush.Clone();
        clone.Opacity *= opacity;
        clone.Freeze();
        return clone;
    }

    private void BuildCustomThemeEditor()
    {
        var root = new StackPanel();

        var header = new TextBlock
        {
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("MutedTextBrush")
        };
        header.SetResourceReference(TextBlock.TextProperty, "L.Settings.CustomTheme");
        root.Children.Add(header);

        var hint = new TextBlock
        {
            FontSize = 12,
            Foreground = (Brush)FindResource("MutedTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 0)
        };
        hint.SetResourceReference(TextBlock.TextProperty, "L.Settings.CustomThemeHint");
        root.Children.Add(hint);

        var contrastWarning = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed
        };
        contrastWarning.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
        contrastWarning.SetResourceReference(TextBlock.TextProperty, "L.Settings.CustomContrastWarning");
        AutomationProperties.SetAutomationId(contrastWarning, "CustomContrastWarning");
        root.Children.Add(contrastWarning);
        _customContrastWarning = contrastWarning;

        var paletteGrid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        paletteGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        paletteGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        paletteGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var core = new StackPanel();
        AddColorRow(core, "Background", "L.Settings.CustomBackground");
        AddColorRow(core, "Surface", "L.Settings.CustomSurface");
        AddColorRow(core, "Accent", "L.Settings.CustomAccent");
        AddColorRow(core, "Text", "L.Settings.CustomText");

        var dice = new StackPanel();
        var diceHeader = new TextBlock
        {
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)FindResource("MutedTextBrush"),
            Margin = new Thickness(0, 0, 0, 8)
        };
        diceHeader.SetResourceReference(TextBlock.TextProperty, "L.Settings.CustomDice");
        dice.Children.Add(diceHeader);
        for (int i = 1; i <= 6; i++)
        {
            AddColorRow(dice, $"Die{i}", $"L.Settings.CustomDie{i}");
        }

        Grid.SetColumn(core, 0);
        Grid.SetColumn(dice, 2);
        paletteGrid.Children.Add(core);
        paletteGrid.Children.Add(dice);
        root.Children.Add(paletteGrid);

        var footer = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var reset = new Button
        {
            Padding = new Thickness(12, 6, 12, 6),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        reset.SetResourceReference(Button.ContentProperty, "L.Settings.CustomReset");
        AutomationProperties.SetAutomationId(reset, "CustomThemeReset");
        reset.Click += OnCustomResetClick;
        Grid.SetColumn(reset, 1);
        footer.Children.Add(reset);
        root.Children.Add(footer);

        _presetPopup = new Popup { StaysOpen = false, Placement = PlacementMode.Bottom };
        var presetPanel = new Border
        {
            Background = (Brush)FindResource("PanelBrush"),
            BorderBrush = (Brush)FindResource("BorderStrongBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8)
        };
        var presets = new WrapPanel { Width = 248 };
        foreach (var preset in PresetColors)
        {
            var presetButton = new Button
            {
                Width = 32,
                Height = 32,
                Margin = new Thickness(3),
                Padding = new Thickness(0),
                Background = ParseBrush(preset),
                BorderBrush = (Brush)FindResource("BorderBrush"),
                BorderThickness = new Thickness(1),
                ToolTip = preset,
                Tag = preset
            };
            AutomationProperties.SetAutomationId(presetButton, $"CustomPreset{preset.TrimStart('#')}");
            presetButton.Click += (_, _) =>
            {
                if (_activeColorKey is not null) SetCustomColor(_activeColorKey, preset);
                if (_presetPopup is not null) _presetPopup.IsOpen = false;
            };
            presets.Children.Add(presetButton);
        }

        presetPanel.Child = presets;
        _presetPopup.Child = presetPanel;
        CustomThemePanel.Child = root;
    }

    private void AddColorRow(StackPanel parent, string key, string labelKey)
    {
        var row = new Grid { Height = 30, Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var labelBlock = new TextBlock
        {
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)FindResource("TextBrush")
        };
        labelBlock.SetResourceReference(TextBlock.TextProperty, labelKey);
        Grid.SetColumn(labelBlock, 0);
        row.Children.Add(labelBlock);

        var swatch = new Button
        {
            Width = 46,
            Height = 26,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("BorderStrongBrush"),
            Background = ParseBrush(WpfSettings.CustomTheme.Get(key))
        };
        AutomationProperties.SetAutomationId(swatch, $"CustomSwatch{key}");
        swatch.Click += (_, _) =>
        {
            _activeColorKey = key;
            if (_presetPopup is not null)
            {
                _presetPopup.PlacementTarget = swatch;
                _presetPopup.IsOpen = true;
            }
        };
        Grid.SetColumn(swatch, 1);
        row.Children.Add(swatch);
        _customSwatches[key] = swatch;

        var box = new TextBox
        {
            Text = WpfSettings.CustomTheme.Get(key),
            Tag = key,
            Height = 28,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12
        };
        AutomationProperties.SetAutomationId(box, $"CustomColor{key}");
        box.TextChanged += OnCustomHexChanged;
        Grid.SetColumn(box, 2);
        row.Children.Add(box);
        _customHexBoxes[key] = box;

        parent.Children.Add(row);
    }

    private void UpdateSwatch(string key, string hex)
    {
        if (!_customSwatches.TryGetValue(key, out var swatch)) return;
        if (!CustomThemePalette.TryParse(hex, out var color)) return;
        swatch.Background = new SolidColorBrush(color);
    }

    private void OnCustomHexChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loaded || _updatingCustom || sender is not TextBox box || box.Tag is not string key) return;
        if (!CustomThemePalette.TryParse(box.Text, out _)) return;
        SetCustomColor(key, box.Text);
    }

    private void SetCustomColor(string key, string hex)
    {
        var canonical = _viewModel.SetCustomColor(key, hex);
        if (canonical is null) return;

        _updatingCustom = true;
        if (_customHexBoxes.TryGetValue(key, out var box)) box.Text = canonical;
        _updatingCustom = false;
        UpdateSwatch(key, canonical);

        SaveSettings();
        ApplyCustomTheme(selectCustom: true);
    }

    private void ApplyCustomTheme(bool selectCustom)
    {
        if (selectCustom && _viewModel.Theme != AppTheme.Custom)
        {
            _viewModel.SetTheme(AppTheme.Custom);
            SaveSettings();
            if (_themeRadios.TryGetValue(AppTheme.Custom, out var radio))
            {
                _loaded = false;
                radio.IsChecked = true;
                _loaded = true;
            }
        }

        ThemeManager.RefreshCustomTheme();
        UpdateCustomCardPreview();
        UpdateCustomContrastWarning();

        if (_viewModel.Theme == AppTheme.Custom) ThemeManager.Apply(AppTheme.Custom);
        CustomThemePanel.Visibility = _viewModel.Theme == AppTheme.Custom
            ? Visibility.Visible
            : Visibility.Collapsed;
        RenderPreview();
    }

    private void OnCustomResetClick(object sender, RoutedEventArgs e)
    {
        _viewModel.ResetCustomTheme();
        foreach (var key in ColorKeys)
        {
            var value = WpfSettings.CustomTheme.Get(key);
            _updatingCustom = true;
            if (_customHexBoxes.TryGetValue(key, out var box)) box.Text = value;
            _updatingCustom = false;
            UpdateSwatch(key, value);
        }

        SaveSettings();
        ApplyCustomTheme(selectCustom: false);
    }

    private void UpdateCustomContrastWarning()
    {
        if (_customContrastWarning is null) return;
        _customContrastWarning.Visibility = _viewModel.HasLowContrast
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void SetControlsFromSettings()
    {
        _viewModel.Reload();
        foreach (var pair in _themeRadios)
        {
            pair.Value.IsChecked = _viewModel.Theme == pair.Key;
        }

        ThemeManager.RefreshCustomTheme();
        UpdateCustomCardPreview();
        foreach (var key in ColorKeys)
        {
            var value = WpfSettings.CustomTheme.Get(key);
            _updatingCustom = true;
            if (_customHexBoxes.TryGetValue(key, out var box)) box.Text = value;
            _updatingCustom = false;
            UpdateSwatch(key, value);
        }
        CustomThemePanel.Visibility = _viewModel.Theme == AppTheme.Custom
            ? Visibility.Visible
            : Visibility.Collapsed;

        PipsRadio.IsChecked = _viewModel.FaceStyle == DiceFaceStyle.Pips;
        NumbersRadio.IsChecked = _viewModel.FaceStyle == DiceFaceStyle.Numbers;
        RomanRadio.IsChecked = _viewModel.FaceStyle == DiceFaceStyle.Roman;
        LanguageSerbianRadio.IsChecked = _viewModel.Language == AppLanguage.Serbian;
        LanguageEnglishRadio.IsChecked = _viewModel.Language == AppLanguage.English;
        LanguageGermanRadio.IsChecked = _viewModel.Language == AppLanguage.German;
        AutoCalculateCheck.IsChecked = _viewModel.AutoCalculate;
        BotNormalRadio.IsChecked = _viewModel.BotDifficulty == BotDifficulty.Normal;
        BotHardRadio.IsChecked = _viewModel.BotDifficulty == BotDifficulty.Hard;
        BotExpertRadio.IsChecked = _viewModel.BotDifficulty == BotDifficulty.Expert;
        BotMasterRadio.IsChecked = _viewModel.BotDifficulty == BotDifficulty.Master;
        ReduceMotionCheck.IsChecked = _viewModel.ReduceMotion;
        SoundCheck.IsChecked = _viewModel.SoundEnabled;
        DiceFiveRadio.IsChecked = _viewModel.DiceCount == 5;
        DiceSixRadio.IsChecked = _viewModel.DiceCount == 6;
        SizeSlider.Value = _viewModel.DieSize;
        SizeText.Text = $"{(int)_viewModel.DieSize} px";

    }

    private void SaveSettings()
    {
        if (_viewModel.Save()) return;

        MessageBox.Show(
            Window.GetWindow(this),
            Localization.Format("L.Settings.SaveError", WpfSettings.LastError ?? ""),
            Localization.Text("L.Settings.SaveErrorTitle"),
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void OnThemeChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded || sender is not RadioButton radio || radio.Tag is not AppTheme theme) return;
        if (_viewModel.Theme == theme && ThemeManager.Current == theme) return;

        _viewModel.SetTheme(theme);
        SaveSettings();
        if (theme == AppTheme.Custom) ThemeManager.RefreshCustomTheme();
        ThemeManager.Apply(theme);
        CustomThemePanel.Visibility = theme == AppTheme.Custom ? Visibility.Visible : Visibility.Collapsed;
        RenderPreview();
        UiAnimations.PopIn(radio, 0.2);
    }

    private void OnFaceStyleChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;

        _viewModel.SetFaceStyle(NumbersRadio.IsChecked == true
            ? DiceFaceStyle.Numbers
            : RomanRadio.IsChecked == true
                ? DiceFaceStyle.Roman
                : DiceFaceStyle.Pips);
        SaveSettings();
        RenderPreview();
    }

    private void OnLanguageChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;

        var language = LanguageGermanRadio.IsChecked == true
            ? AppLanguage.German
            : LanguageEnglishRadio.IsChecked == true
                ? AppLanguage.English
                : AppLanguage.Serbian;
        if (_viewModel.Language == language) return;

        _viewModel.SetLanguage(language);
        SaveSettings();
        Localization.Apply(language);
    }

    private void OnAutoCalculateChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;

        _viewModel.SetAutoCalculate(AutoCalculateCheck.IsChecked == true);
        SaveSettings();
    }

    private void OnBotDifficultyChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;

        _viewModel.SetBotDifficulty(BotMasterRadio.IsChecked == true
            ? BotDifficulty.Master
            : BotExpertRadio.IsChecked == true
                ? BotDifficulty.Expert
                : BotNormalRadio.IsChecked == true
                    ? BotDifficulty.Normal
                    : BotDifficulty.Hard);
        SaveSettings();
    }

    private void OnReduceMotionChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;

        _viewModel.SetReduceMotion(ReduceMotionCheck.IsChecked == true);
        SaveSettings();
    }

    private void OnSafeModeClick(object sender, RoutedEventArgs e)
    {
        _viewModel.EnableSafeMode();
        SaveSettings();

        _loaded = false;
        ReduceMotionCheck.IsChecked = true;
        SoundCheck.IsChecked = false;
        _loaded = true;
    }

    private void OnSoundChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;

        _viewModel.SetSoundEnabled(SoundCheck.IsChecked == true);
        SaveSettings();
        if (!_viewModel.SoundEnabled) return;

        GameSounds.Preload();
        GameSounds.Play(GameSound.Score);
    }

    private void OnDiceCountChanged(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;

        _viewModel.SetDiceCount(DiceFiveRadio.IsChecked == true ? 5 : 6);
        SaveSettings();
        RenderPreview();
    }

    private void OnSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_loaded) return;

        _viewModel.SetDieSize(e.NewValue);
        if (SizeText is not null) SizeText.Text = $"{(int)_viewModel.DieSize} px";
        SaveSettings();
        RenderPreview();
    }


    private void RenderPreview()
    {
        if (PreviewPanel is null) return;

        PreviewPanel.Children.Clear();
        double size = Math.Min(_viewModel.DieSize, 48);

        var brushes = new[]
        {
            (Brush)FindResource("DieMagentaBrush"),
            (Brush)FindResource("DieYellowBrush"),
            (Brush)FindResource("DieBlueBrush"),
            (Brush)FindResource("DieGreenBrush"),
            (Brush)FindResource("DieRedBrush"),
            (Brush)FindResource("DieWhiteBrush")
        };

        for (int value = 1; value <= _viewModel.DiceCount; value++)
        {
            var face = new Border
            {
                Width = size,
                Height = size,
                Margin = _dieMargin,
                CornerRadius = new CornerRadius(size * 0.18),
                Background = brushes[(value - 1) % brushes.Length],
                Effect = _dieShadow,
                Child = DiceVisuals.BuildFace(value, size, _viewModel.FaceStyle)
            };
            PreviewPanel.Children.Add(face);
        }
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        var confirmed = MessageBox.Show(
            Window.GetWindow(this),
            Localization.Text("L.Settings.ResetConfirm"),
            Localization.Text("L.Settings.ResetTitle"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

        if (!confirmed) return;

        _loaded = false;
        WpfSettings.Reset();
        _viewModel.Reload();
        var saved = _viewModel.Save();
        ThemeManager.RefreshCustomTheme();
        ThemeManager.Apply(_viewModel.Theme);
        Localization.Apply(_viewModel.Language);
        SetControlsFromSettings();
        _loaded = true;
        RenderPreview();

        if (!saved)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                Localization.Format("L.Settings.SaveError", WpfSettings.LastError ?? ""),
                Localization.Text("L.Settings.SaveErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnSupportClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(KofiUrl) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                Localization.Format("L.Settings.SupportOpenError", KofiUrl),
                Localization.Text("L.Settings.SupportOpenErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        _onBack();
    }
}
