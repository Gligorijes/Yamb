using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;

namespace YambSetup;

internal static class Program
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Yamb";
    private const string GameFileName = "Yamb.exe";
    private const string LicenseFileName = "LICENSE.txt";
    private const string UninstallerFileName = "YambSetup.exe";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        bool silent = args.Contains("--silent", StringComparer.OrdinalIgnoreCase);

        if (args.Length > 0 && string.Equals(args[0], "--uninstall", StringComparison.OrdinalIgnoreCase))
        {
            Uninstall(silent);
            return;
        }

        if (args.Length > 1 && string.Equals(args[0], "--install", StringComparison.OrdinalIgnoreCase))
        {
            Install(args[1], desktopShortcut: false, silent: true);
            return;
        }

        Application.Run(new SetupForm(Install, () => Uninstall(false), DefaultInstallDirectory()));
    }

    internal static string DefaultInstallDirectory()
    {
        string registryDir = Registry.CurrentUser.OpenSubKey(UninstallKey)?.GetValue("InstallLocation") as string ?? "";
        if (!string.IsNullOrWhiteSpace(registryDir) && Directory.Exists(registryDir))
            return registryDir;

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "Yamb");
    }

    private static void Install(string directory, bool desktopShortcut, bool silent)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("Instalacioni direktorijum nije naveden.");

            string fullPath = Path.GetFullPath(directory);
            Directory.CreateDirectory(fullPath);

            string exePath = Path.Combine(fullPath, GameFileName);
            if (IsRunning(exePath))
                throw new InvalidOperationException("Yamb je još pokrenut. Zatvori igru pa pokušaj ponovo.");

            WriteResource("Yamb.exe", exePath);
            WriteResource("LICENSE.txt", Path.Combine(fullPath, LicenseFileName));

            // Keep a copy of the installer next to the game so the uninstall
            // entry keeps working even if the original download is deleted.
            string setupSource = Environment.ProcessPath
                ?? throw new InvalidOperationException("Ne mogu da pronađem instalater.");
            string uninstallerPath = Path.Combine(fullPath, UninstallerFileName);
            if (!string.Equals(
                    Path.GetFullPath(setupSource),
                    Path.GetFullPath(uninstallerPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(setupSource, uninstallerPath, overwrite: true);
            }

            string startMenu = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows", "Start Menu", "Programs");
            Directory.CreateDirectory(startMenu);
            CreateShortcut(Path.Combine(startMenu, "Yamb.lnk"), exePath, fullPath);

            if (desktopShortcut)
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrWhiteSpace(desktop))
                    CreateShortcut(Path.Combine(desktop, "Yamb.lnk"), exePath, fullPath);
            }

            WriteUninstallRegistry(fullPath);

            if (!silent)
                MessageBox.Show(
                    $"Yamb je instaliran u:\n{fullPath}\n\nSačuvane partije i podešavanja ostaju na svom mestu.",
                    "Instalacija završena",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Instalacija nije uspela:\n{ex.Message}",
                "Yamb – greška",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private static void Uninstall(bool silent)
    {
        try
        {
            string directory = Registry.CurrentUser.OpenSubKey(UninstallKey)?.GetValue("InstallLocation") as string ?? "";
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                if (!silent)
                    MessageBox.Show(
                        "Instalacija Yamb-a nije pronađena.",
                        "Yamb – uklanjanje",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                return;
            }

            if (!silent)
            {
                var result = MessageBox.Show(
                    $"Da li želiš da ukloniš Yamb iz:\n{directory}\n\nSačuvane partije i podešavanja NEĆE biti obrisani.",
                    "Uklanjanje Yamb-a",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (result != DialogResult.Yes) return;
            }

            string exePath = Path.Combine(directory, GameFileName);
            if (IsRunning(exePath))
                throw new InvalidOperationException("Yamb je još pokrenut. Zatvori igru pa pokušaj ponovo.");

            File.Delete(exePath);
            string license = Path.Combine(directory, LicenseFileName);
            if (File.Exists(license)) File.Delete(license);

            string uninstaller = Path.Combine(directory, UninstallerFileName);
            string? runningPath = Environment.ProcessPath;
            if (File.Exists(uninstaller) &&
                !string.Equals(
                    Path.GetFullPath(uninstaller),
                    Path.GetFullPath(runningPath ?? string.Empty),
                    StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(uninstaller);
            }

            string startMenu = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows", "Start Menu", "Programs", "Yamb.lnk");
            if (File.Exists(startMenu)) File.Delete(startMenu);

            string desktop = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "Yamb.lnk");
            if (File.Exists(desktop)) File.Delete(desktop);

            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);

            if (!Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);

            if (!silent)
                MessageBox.Show(
                    "Yamb je uklonjen. Tvoje sačuvane partije i podešavanja su ostali.",
                    "Uklanjanje završeno",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Uklanjanje nije uspelo:\n{ex.Message}",
                "Yamb – greška",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private static void WriteResource(string name, string destination)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Nedostaje ugrađeni resurs: {name}.");
        using var file = File.Create(destination);
        stream.CopyTo(file);
    }

    private static void WriteUninstallRegistry(string installDirectory)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey)
            ?? throw new InvalidOperationException("Ne mogu da upišem uninstall podatke.");
        string gamePath = Path.Combine(installDirectory, GameFileName);
        string uninstallerPath = Path.Combine(installDirectory, UninstallerFileName);
        long installedBytes = 0;
        foreach (string file in new[] { gamePath, uninstallerPath, Path.Combine(installDirectory, LicenseFileName) })
        {
            if (File.Exists(file)) installedBytes += new FileInfo(file).Length;
        }

        key.SetValue("DisplayName", "Yamb");
        key.SetValue("DisplayVersion", Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0");
        key.SetValue("Publisher", "Yamb");
        key.SetValue("DisplayIcon", gamePath);
        key.SetValue("InstallLocation", installDirectory);
        key.SetValue("UninstallString", $"\"{uninstallerPath}\" --uninstall");
        key.SetValue("EstimatedSize", (int)Math.Max(0, installedBytes / 1024), RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory)
    {
        try
        {
            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = targetPath;
            shortcut.WorkingDirectory = workingDirectory;
            shortcut.IconLocation = targetPath;
            shortcut.Description = "Yamb – igra sa kockicama";
            shortcut.Save();
        }
        catch
        {
            // Shortcut is a convenience; installation itself must still succeed.
        }
    }

    private static bool IsRunning(string exePath)
    {
        string name = Path.GetFileNameWithoutExtension(exePath);
        return Process.GetProcessesByName(name).Length > 0;
    }
}
