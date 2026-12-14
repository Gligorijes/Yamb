using System.Globalization;

namespace YambSetup;

internal enum InstallerLanguage
{
    Serbian,
    English
}

internal sealed class InstallerText
{
    public required string WindowTitle { get; init; }
    public required string HeaderOverline { get; init; }
    public required string GameSubtitle { get; init; }
    public required string VersionFormat { get; init; }
    public required string FolderLabel { get; init; }
    public required string Browse { get; init; }
    public required string BrowseDescription { get; init; }
    public required string Info { get; init; }
    public required string DesktopShortcut { get; init; }
    public required string RunAfterInstall { get; init; }
    public required string Install { get; init; }
    public required string Installed { get; init; }
    public required string Close { get; init; }
    public required string Uninstall { get; init; }
    public required string Installing { get; init; }
    public required string Removing { get; init; }
    public required string InstallSuccessFormat { get; init; }
    public required string InstallFailedFormat { get; init; }
    public required string RemoveSuccess { get; init; }
    public required string RemoveFailedFormat { get; init; }
    public required string NotFound { get; init; }
    public required string ConfirmRemoveFormat { get; init; }
    public required string ConfirmRemoveTitle { get; init; }
    public required string ErrorTitle { get; init; }
    public required string StillRunning { get; init; }
    public required string MissingDirectory { get; init; }
    public required string LaunchFailedFormat { get; init; }
    public required string ShortcutDescription { get; init; }

    public required string LanguageWindowTitle { get; init; }
    public required string LanguageHeaderOverline { get; init; }
    public required string LanguageGameSubtitle { get; init; }
    public required string LanguageVersionFormat { get; init; }
    public required string LanguageHeading { get; init; }
    public required string LanguageHeadingAlt { get; init; }
    public required string LanguageSubheading { get; init; }
    public required string LanguageSubheadingAlt { get; init; }
    public required string LanguageHint { get; init; }
    public required string Cancel { get; init; }
    public required string SerbianTitle { get; init; }
    public required string SerbianSubtitle { get; init; }
    public required string EnglishTitle { get; init; }
    public required string EnglishSubtitle { get; init; }

    public static InstallerLanguage SystemDefault =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("sr", StringComparison.OrdinalIgnoreCase)
            ? InstallerLanguage.Serbian
            : InstallerLanguage.English;

    public static InstallerText For(InstallerLanguage language) =>
        language == InstallerLanguage.Serbian ? Serbian : English;

    public string VersionLine(string version) =>
        string.Format(CultureInfo.InvariantCulture, VersionFormat, version);

    public string LanguageVersionLine(string version) =>
        string.Format(CultureInfo.InvariantCulture, LanguageVersionFormat, version);

    public string InstallSuccess(string path) =>
        string.Format(CultureInfo.CurrentCulture, InstallSuccessFormat, path);

    public string InstallFailed(string error) =>
        string.Format(CultureInfo.CurrentCulture, InstallFailedFormat, error);

    public string RemoveFailed(string error) =>
        string.Format(CultureInfo.CurrentCulture, RemoveFailedFormat, error);

    public string ConfirmRemove(string path) =>
        string.Format(CultureInfo.CurrentCulture, ConfirmRemoveFormat, path);

    public string LaunchFailed(string error) =>
        string.Format(CultureInfo.CurrentCulture, LaunchFailedFormat, error);

    private static readonly InstallerText Serbian = new()
    {
        WindowTitle = "Yamb – instalacija",
        HeaderOverline = "YAMB · INSTALATER",
        GameSubtitle = "Balkanska igra kockicama",
        VersionFormat = "verzija {0} · Windows x64",
        FolderLabel = "Instalacioni folder",
        Browse = "Promeni…",
        BrowseDescription = "Izaberi direktorijum za instalaciju Yamb-a",
        Info = "Instalacija ne zahteva administratora. Sačuvane partije, podešavanja i rezultati ostaju netaknuti.",
        DesktopShortcut = "Napravi prečicu na Desktopu",
        RunAfterInstall = "Pokreni Yamb odmah posle instalacije",
        Install = "Instaliraj",
        Installed = "Instalirano",
        Close = "Zatvori",
        Uninstall = "Ukloni",
        Installing = "Instalacija je u toku…",
        Removing = "Uklanjanje je u toku…",
        InstallSuccessFormat = "Yamb je uspešno instaliran u {0}. Sačuvane partije i podešavanja su ostali netaknuti.",
        InstallFailedFormat = "Instalacija nije uspela: {0}",
        RemoveSuccess = "Yamb je uklonjen. Tvoje sačuvane partije i podešavanja su ostali.",
        RemoveFailedFormat = "Uklanjanje nije uspelo: {0}",
        NotFound = "Instalacija Yamb-a nije pronađena.",
        ConfirmRemoveFormat = "Da li želiš da ukloniš Yamb iz:\n{0}\n\nSačuvane partije i podešavanja NEĆE biti obrisani.",
        ConfirmRemoveTitle = "Uklanjanje Yamb-a",
        ErrorTitle = "Yamb – greška",
        StillRunning = "Yamb je još pokrenut. Zatvori igru pa pokušaj ponovo.",
        MissingDirectory = "Instalacioni direktorijum nije naveden.",
        LaunchFailedFormat = "Instalacija je uspela, ali igra nije mogla da se pokrene: {0}",
        ShortcutDescription = "Yamb – igra sa kockicama",
        LanguageWindowTitle = "Yamb – izbor jezika",
        LanguageHeaderOverline = "YAMB · INSTALATER · SETUP",
        LanguageGameSubtitle = "Balkanska igra kockicama · Balkan dice game",
        LanguageVersionFormat = "verzija / version {0} · Windows x64",
        LanguageHeading = "Izaberi jezik instalatera",
        LanguageHeadingAlt = "Choose the installer language",
        LanguageSubheading = "Jezik menja samo instalater. Igra ostaje ista.",
        LanguageSubheadingAlt = "This only changes the installer. The game stays the same.",
        LanguageHint = "Posle izbora jezika otvara se glavni prozor instalacije.",
        Cancel = "Otkaži",
        SerbianTitle = "Srpski",
        SerbianSubtitle = "Nastavi na srpskom jeziku",
        EnglishTitle = "English",
        EnglishSubtitle = "Continue in English"
    };

    private static readonly InstallerText English = new()
    {
        WindowTitle = "Yamb – setup",
        HeaderOverline = "YAMB · SETUP",
        GameSubtitle = "Balkan dice game",
        VersionFormat = "version {0} · Windows x64",
        FolderLabel = "Installation folder",
        Browse = "Change…",
        BrowseDescription = "Choose the folder to install Yamb into",
        Info = "No administrator rights required. Saved games, settings and scores stay untouched.",
        DesktopShortcut = "Create a desktop shortcut",
        RunAfterInstall = "Launch Yamb after installation",
        Install = "Install",
        Installed = "Installed",
        Close = "Close",
        Uninstall = "Uninstall",
        Installing = "Installing…",
        Removing = "Uninstalling…",
        InstallSuccessFormat = "Yamb was installed to {0}. Your saved games and settings were left untouched.",
        InstallFailedFormat = "Installation failed: {0}",
        RemoveSuccess = "Yamb was removed. Your saved games and settings were kept.",
        RemoveFailedFormat = "Uninstall failed: {0}",
        NotFound = "The Yamb installation was not found.",
        ConfirmRemoveFormat = "Remove Yamb from:\n{0}\n\nSaved games and settings will NOT be deleted.",
        ConfirmRemoveTitle = "Remove Yamb",
        ErrorTitle = "Yamb – error",
        StillRunning = "Yamb is still running. Close the game and try again.",
        MissingDirectory = "No installation folder was specified.",
        LaunchFailedFormat = "Installation succeeded, but the game could not start: {0}",
        ShortcutDescription = "Yamb – dice game",
        LanguageWindowTitle = "Yamb – language",
        LanguageHeaderOverline = "YAMB · INSTALATER · SETUP",
        LanguageGameSubtitle = "Balkanska igra kockicama · Balkan dice game",
        LanguageVersionFormat = "verzija / version {0} · Windows x64",
        LanguageHeading = "Izaberi jezik instalatera",
        LanguageHeadingAlt = "Choose the installer language",
        LanguageSubheading = "Jezik menja samo instalater. Igra ostaje ista.",
        LanguageSubheadingAlt = "This only changes the installer. The game stays the same.",
        LanguageHint = "The main setup window opens after you choose a language.",
        Cancel = "Cancel",
        SerbianTitle = "Srpski",
        SerbianSubtitle = "Nastavi na srpskom jeziku",
        EnglishTitle = "English",
        EnglishSubtitle = "Continue in English"
    };
}
