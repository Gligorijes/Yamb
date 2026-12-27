using System.Collections;
using System.Globalization;
using System.Resources;
using System.Windows;

namespace Yamb.Presentation.Wpf;

public static class Localization
{
    private static readonly ResourceManager Resources =
        new("Yamb.Presentation.Wpf.Strings", typeof(Localization).Assembly);

    private static ResourceDictionary? _dictionary;

    public static AppLanguage Language { get; private set; } = AppLanguage.Serbian;

    public static event EventHandler? LanguageChanged;

    public static string Text(string key)
    {
        if (System.Windows.Application.Current?.TryFindResource(key) is string resource)
            return resource;

        return Resources.GetString(key, CultureFor(Language)) ?? key;
    }

    public static CultureInfo Culture => CultureFor(Language);

    public static string Format(string key, params object[] args) =>
        string.Format(Culture, Text(key), args);

    public static void Apply(AppLanguage language)
    {
        Language = language;

        var application = System.Windows.Application.Current;
        if (application is null) return;

        var dictionary = new ResourceDictionary();
        var resourceSet = Resources.GetResourceSet(
            CultureFor(language),
            createIfNotExists: true,
            tryParents: true);

        if (resourceSet is not null)
        {
            foreach (DictionaryEntry entry in resourceSet)
            {
                if (entry.Key is string key && entry.Value is string value)
                    dictionary[key] = value;
            }
        }

        if (_dictionary is not null)
            application.Resources.MergedDictionaries.Remove(_dictionary);

        _dictionary = dictionary;
        application.Resources.MergedDictionaries.Add(dictionary);
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    private static CultureInfo CultureFor(AppLanguage language) => language switch
    {
        AppLanguage.English => CultureInfo.GetCultureInfo("en-US"),
        AppLanguage.German => CultureInfo.GetCultureInfo("de-DE"),
        _ => CultureInfo.GetCultureInfo("sr-RS")
    };
}
