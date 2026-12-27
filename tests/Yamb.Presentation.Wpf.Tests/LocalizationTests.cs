using System.Globalization;
using System.IO;
using System.Resources;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;
using Yamb.Application.Exceptions;
using Yamb.Application.Models;
using Yamb.Domain.Exceptions;
using Yamb.Presentation.Wpf;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf.Tests;

public class LocalizationTests
{
    private static readonly string SourceDir = Path.Combine(
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..")),
        "src", "Yamb.Presentation.Wpf");

    private static Dictionary<string, string> ReadResx(string fileName)
    {
        string path = Path.Combine(SourceDir, fileName);
        File.Exists(path).Should().BeTrue($"missing resource file {path}");
        var document = XDocument.Load(path);
        return document.Root!.Elements("data")
            .ToDictionary(
                element => (string)element.Attribute("name")!,
                element => (string)element.Element("value")!,
                StringComparer.Ordinal);
    }

    private static (Dictionary<string, string> Sr, Dictionary<string, string> En, Dictionary<string, string> De) AllStrings() =>
        (ReadResx("Strings.resx"), ReadResx("Strings.en.resx"), ReadResx("Strings.de.resx"));

    [Fact]
    public void AllThreeResxFilesHaveSameKeysAndNonEmptyValues()
    {
        var (sr, en, de) = AllStrings();

        sr.Should().NotBeEmpty();
        en.Keys.Should().BeEquivalentTo(sr.Keys);
        de.Keys.Should().BeEquivalentTo(sr.Keys);

        foreach (var (key, value) in sr)
        {
            value.Should().NotBeNullOrWhiteSpace($"Serbian value for {key}");
            en[key].Should().NotBeNullOrWhiteSpace($"English value for {key}");
            de[key].Should().NotBeNullOrWhiteSpace($"German value for {key}");
        }
    }

    [Fact]
    public void PlaceholdersMatchAcrossAllLanguages()
    {
        var (sr, en, de) = AllStrings();
        var placeholder = new Regex(@"\{(\d+)(?::[^}]*)?\}", RegexOptions.CultureInvariant);

        foreach (string key in sr.Keys)
        {
            var expected = placeholder.Matches(sr[key]).Select(m => m.Groups[1].Value).ToHashSet();
            placeholder.Matches(en[key]).Select(m => m.Groups[1].Value).ToHashSet()
                .Should().BeEquivalentTo(expected, $"English placeholders for {key}");
            placeholder.Matches(de[key]).Select(m => m.Groups[1].Value).ToHashSet()
                .Should().BeEquivalentTo(expected, $"German placeholders for {key}");
        }
    }

    [Fact]
    public void AllReferencedLocalizationKeysExistInAllThreeLanguages()
    {
        var (sr, en, de) = AllStrings();
        var regex = new Regex(@"L\.[A-Za-z0-9_.]+", RegexOptions.CultureInvariant);
        var missing = new HashSet<string>();

        foreach (string file in Directory.EnumerateFiles(SourceDir, "*.*", SearchOption.AllDirectories)
                     .Where(path => (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
                                    && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                                    && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            if (Path.GetFileName(file).Equals("Localization.cs", StringComparison.OrdinalIgnoreCase)) continue;
            string text = File.ReadAllText(file);
            foreach (Match match in regex.Matches(text))
            {
                string key = match.Value;
                int end = match.Index + match.Length;
                if (key.EndsWith('.') || (end < text.Length && text[end] == '{')) continue;
                if (!sr.ContainsKey(key) || !en.ContainsKey(key) || !de.ContainsKey(key))
                    missing.Add($"{Path.GetFileName(file)}: {key}");
            }
        }

        missing.Should().BeEmpty();
    }

    [Fact]
    public void AchievementCatalogKeysExistInAllThreeLanguages()
    {
        var (sr, en, de) = AllStrings();

        foreach (var achievement in AchievementCatalog.All)
        {
            sr.Should().ContainKey(achievement.NameKey);
            sr.Should().ContainKey(achievement.DescriptionKey);
            en.Should().ContainKey(achievement.NameKey);
            en.Should().ContainKey(achievement.DescriptionKey);
            de.Should().ContainKey(achievement.NameKey);
            de.Should().ContainKey(achievement.DescriptionKey);
        }

        AchievementCatalog.All.Should().HaveCount(16);
    }

    [Fact]
    public void ThemeKeysExistForEverySupportedThemeIncludingHighContrast()
    {
        var (sr, en, de) = AllStrings();
        ThemeManager.IsSupported(AppTheme.HighContrast).Should().BeTrue();
        ThemeManager.Info(AppTheme.HighContrast).NameKey.Should().Be("L.Settings.ThemeHighContrast");

        foreach (var theme in ThemeManager.Themes)
        {
            sr.Should().ContainKey(theme.NameKey);
            sr.Should().ContainKey(theme.DescriptionKey);
            en.Should().ContainKey(theme.NameKey);
            en.Should().ContainKey(theme.DescriptionKey);
            de.Should().ContainKey(theme.NameKey);
            de.Should().ContainKey(theme.DescriptionKey);
        }
    }

    [Fact]
    public void HelpAboutPage_DocumentsStatsPrivacyTlsAndLicenseInEveryLanguage()
    {
        var (sr, en, de) = AllStrings();

        foreach (var text in new[] { sr["L.Help.AboutPage"], en["L.Help.AboutPage"], de["L.Help.AboutPage"] })
        {
            text.Should().Contain("TLS");
            text.Should().Contain("GPL-3.0-or-later");
        }
        sr["L.Help.AboutPage"].Should().Contain("STATISTIKA");
        en["L.Help.AboutPage"].Should().Contain("STATISTICS");
        de["L.Help.AboutPage"].Should().Contain("STATISTIK");
    }

    [Fact]
    public void ResourceManagerReturnsGermanAndEnglishValuesWithoutNeutralFallback()
    {
        var (sr, en, de) = AllStrings();
        var resources = new ResourceManager("Yamb.Presentation.Wpf.Strings", typeof(Localization).Assembly);
        var german = CultureInfo.GetCultureInfo("de");
        var english = CultureInfo.GetCultureInfo("en");
        var serbian = CultureInfo.GetCultureInfo("sr-RS");

        static string Normalize(string value) => value.Replace("\r\n", "\n", StringComparison.Ordinal);

        foreach (string key in de.Keys)
        {
            Normalize(resources.GetString(key, german) ?? string.Empty)
                .Should().Be(Normalize(de[key]), $"German resource lookup for {key}");
            Normalize(resources.GetString(key, english) ?? string.Empty)
                .Should().Be(Normalize(en[key]), $"English resource lookup for {key}");
            Normalize(resources.GetString(key, serbian) ?? string.Empty)
                .Should().Be(Normalize(sr[key]), $"Serbian resource lookup for {key}");
        }
    }

    [Fact]
    public void FormatUsesSelectedLanguageCultureForNumbers()
    {
        var previous = Localization.Language;
        try
        {
            Localization.Apply(AppLanguage.Serbian);
            Localization.Culture.NumberFormat.NumberDecimalSeparator.Should().Be(",");
            Localization.Format("L.New.StepCount", 1.5).Should().Contain("1,5");

            Localization.Apply(AppLanguage.English);
            Localization.Culture.NumberFormat.NumberDecimalSeparator.Should().Be(".");
            Localization.Format("L.New.StepCount", 1.5).Should().Contain("1.5");

            Localization.Apply(AppLanguage.German);
            Localization.Culture.NumberFormat.NumberDecimalSeparator.Should().Be(",");
            Localization.Format("L.New.StepCount", 1.5).Should().Contain("1,5");
        }
        finally
        {
            Localization.Apply(previous);
        }
    }

    [Fact]
    public void ErrorTextMapsLanErrorCodesAndFallsBackToLegacyMessages()
    {
        var previous = Localization.Language;
        try
        {
            Localization.Apply(AppLanguage.Serbian);
            ErrorText.From(new LanException(LanErrorCode.TooManyAttempts))
                .Should().Be(Localization.Text("L.New.LanTooManyAttempts"));
            ErrorText.From(new LanRequestOutcomeUnknownException(LanMethod.RollDice))
                .Should().Be(Localization.Text("L.Game.LanOutcomeUnknown"));
            ErrorText.From(new LanException(LanErrorCode.BadPin))
                .Should().Be(Localization.Text("L.New.LanBadPin"));

            Localization.Apply(AppLanguage.German);
            ErrorText.From(new LanException(LanErrorCode.HostBusy))
                .Should().Be(Localization.Text("L.New.LanHostBusy"));
            ErrorText.From(new LanException(LanErrorCode.NameTaken))
                .Should().Be(Localization.Text("L.New.LanNameTaken"));
            ErrorText.From(new LanException(LanErrorCode.ConnectionClosed))
                .Should().Be(Localization.Text("L.Game.LanDisconnected"));

            Localization.Apply(AppLanguage.English);
            ErrorText.From(new LanException(LanErrorCode.HostBusy))
                .Should().Be(LanException.DefaultMessage(LanErrorCode.HostBusy));
        }
        finally
        {
            Localization.Apply(previous);
        }
    }

    [Fact]
    public void ErrorTextTranslatesRuleMessages()
    {
        var previous = Localization.Language;
        Localization.Apply(AppLanguage.Serbian);
        try
        {
            (string Message, DomainErrorCode Code)[] domainMessages =
            {
                ("Roll the dice first.", DomainErrorCode.RollFirst),
                ("Maximum 3 rolls per turn. Write a score first.", DomainErrorCode.MaxRolls),
                ("Cannot change holds after the final roll.", DomainErrorCode.HoldsAfterFinal),
                ("Announcement can only be made after the first roll.", DomainErrorCode.AnnouncePhase),
                ("A row has already been announced this turn.", DomainErrorCode.AlreadyAnnounced),
                ("The game is already over.", DomainErrorCode.GameOver),
                ("You must roll at least once before writing a score.", DomainErrorCode.RollFirst),
                ("Column Downward is not part of this sheet.", DomainErrorCode.ColumnNotInSheet),
                ("Cannot write to [Downward][Ones] under current rules.", DomainErrorCode.CellNotAvailable),
                ("Cell [Downward][Ones] is already filled.", DomainErrorCode.Unknown),
                ("Player name cannot be empty.", DomainErrorCode.InvalidPlayerName),
                ("Player name can be at most 32 characters.", DomainErrorCode.InvalidPlayerName),
                ("Player name contains invalid characters.", DomainErrorCode.InvalidPlayerName),
                ("Player names must be unique.", DomainErrorCode.InvalidPlayerName)
            };
            foreach (var (message, code) in domainMessages)
            {
                string translated = ErrorText.From(new DomainException(message, code));
                translated.Should().NotBe(message, $"DomainException message '{message}' must be localized");
            }

            (string Message, GameErrorCode Code)[] gameMessages =
            {
                ("At least one player name is required.", GameErrorCode.InvalidRequest),
                ("Player names cannot be empty.", GameErrorCode.InvalidRequest),
                ("Player names must be unique.", GameErrorCode.InvalidRequest),
                ("Invalid player index 9.", GameErrorCode.InvalidRequest),
                ("It is Ana's turn.", GameErrorCode.InvalidState),
                ("No saved game found with id 00000000-0000-0000-0000-000000000001.", GameErrorCode.GameNotFound)
            };
            foreach (var (message, code) in gameMessages)
            {
                string translated = ErrorText.From(new GameException(message, code));
                translated.Should().NotBe(message, $"GameException message '{message}' must be localized");
            }
        }
        finally
        {
            Localization.Apply(previous);
        }
    }
}
