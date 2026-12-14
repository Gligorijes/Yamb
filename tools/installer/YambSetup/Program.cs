using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;

namespace YambSetup;

internal static class Program
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Yamb";
    private const string GameFileName = "Yamb.exe";
    private const string LicenseFileName = "LICENSE.txt";

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        bool silent = args.Contains("--silent", StringComparer.OrdinalIgnoreCase);
        bool restart = args.Contains("--restart", StringComparer.OrdinalIgnoreCase);
        int waitPid = ReadWaitPid(args);

        if (args.Length > 0 && string.Equals(args[0], "--uninstall", StringComparison.OrdinalIgnoreCase))
        {
            Uninstall(silent, InstallerText.For(InstallerText.SystemDefault));
            return;
        }

        if (args.Length > 1 && string.Equals(args[0], "--install", StringComparison.OrdinalIgnoreCase))
        {
            WaitForProcessExit(waitPid);
            var installed = Install(args[1], desktopShortcut: false, silent: true, InstallerText.For(InstallerText.SystemDefault));
            if (restart) RestartIfRequested(installed);
            return;
        }

        // Unattended install for package managers and the in-app updater:
        // --silent without a path installs into the default per-user location.
        // The in-app updater also passes --wait-pid and --restart.
        if (silent)
        {
            WaitForProcessExit(waitPid);
            var installed = Install(DefaultInstallDirectory(), desktopShortcut: false, silent: true, InstallerText.For(InstallerText.SystemDefault));
            if (restart) RestartIfRequested(installed);
            return;
        }

        using var languageForm = new LanguageForm();
        if (languageForm.ShowDialog() != DialogResult.OK)
            return;

        Application.Run(new SetupForm(languageForm.SelectedText, Install, Uninstall, DefaultInstallDirectory()));
    }

    private static int ReadWaitPid(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--wait-pid", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(args[i + 1], out int pid) && pid > 0)
            {
                return pid;
            }
        }
        return 0;
    }

    private static void WaitForProcessExit(int pid)
    {
        if (pid <= 0) return;
        try
        {
            using var process = Process.GetProcessById(pid);
            process.WaitForExit(15000);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException
            or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // The game already exited.
        }
    }

    private static void RestartIfRequested(SetupResult result)
    {
        if (!result.Success || string.IsNullOrWhiteSpace(result.ExecutablePath)) return;
        try
        {
            Process.Start(new ProcessStartInfo(result.ExecutablePath) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Installation succeeded; restarting is a convenience.
        }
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

    private static SetupResult Install(string directory, bool desktopShortcut, bool silent, InstallerText text)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException(text.MissingDirectory);

            string fullPath = Path.GetFullPath(directory);
            Directory.CreateDirectory(fullPath);

            string exePath = Path.Combine(fullPath, GameFileName);
            if (IsRunning(exePath))
                throw new InvalidOperationException(text.StillRunning);

            WriteResource("Yamb.exe", exePath);
            WriteResource("LICENSE.txt", Path.Combine(fullPath, LicenseFileName));

            // Keep a copy of the uninstaller next to the game so uninstalling
            // keeps working after the downloaded setup file is deleted.
            string installedSetup = Path.Combine(fullPath, "YambSetup.exe");
            string? currentProcess = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(currentProcess) &&
                !string.Equals(Path.GetFullPath(currentProcess), Path.GetFullPath(installedSetup), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(currentProcess, installedSetup, overwrite: true);
            }

            string startMenu = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows", "Start Menu", "Programs");
            Directory.CreateDirectory(startMenu);
            CreateShortcut(Path.Combine(startMenu, "Yamb.lnk"), exePath, fullPath, text.ShortcutDescription);

            if (desktopShortcut)
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrWhiteSpace(desktop))
                    CreateShortcut(Path.Combine(desktop, "Yamb.lnk"), exePath, fullPath, text.ShortcutDescription);
            }

            WriteUninstallRegistry(fullPath, installedSetup);

            return new SetupResult(true, text.InstallSuccess(fullPath), exePath);
        }
        catch (Exception ex)
        {
            if (!silent)
            {
                MessageBox.Show(
                    text.InstallFailed(ex.Message),
                    text.ErrorTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            return new SetupResult(false, text.InstallFailed(ex.Message));
        }
    }

    private static SetupResult Uninstall(bool silent, InstallerText text)
    {
        try
        {
            string directory = Registry.CurrentUser.OpenSubKey(UninstallKey)?.GetValue("InstallLocation") as string ?? "";
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                if (!silent)
                    MessageBox.Show(
                        text.NotFound,
                        text.ConfirmRemoveTitle,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                return new SetupResult(false, text.NotFound);
            }

            if (!silent)
            {
                var result = MessageBox.Show(
                    text.ConfirmRemove(directory),
                    text.ConfirmRemoveTitle,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (result != DialogResult.Yes)
                    return new SetupResult(false, string.Empty, Canceled: true);
            }

            string exePath = Path.Combine(directory, GameFileName);
            if (IsRunning(exePath))
                throw new InvalidOperationException(text.StillRunning);

            File.Delete(exePath);
            string license = Path.Combine(directory, LicenseFileName);
            if (File.Exists(license)) File.Delete(license);

            string installedSetup = Path.Combine(directory, "YambSetup.exe");
            if (File.Exists(installedSetup) &&
                !string.Equals(Path.GetFullPath(installedSetup), Path.GetFullPath(Environment.ProcessPath ?? ""), StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(installedSetup);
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

            ScheduleSelfCleanup(directory);

            return new SetupResult(true, text.RemoveSuccess);
        }
        catch (Exception ex)
        {
            if (!silent)
            {
                MessageBox.Show(
                    text.RemoveFailed(ex.Message),
                    text.ErrorTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            return new SetupResult(false, text.RemoveFailed(ex.Message));
        }
    }

    private static void WriteResource(string name, string destination)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Nedostaje ugrađeni resurs: {name}.");
        using var file = File.Create(destination);
        stream.CopyTo(file);
    }

    private static void WriteUninstallRegistry(string installDirectory, string uninstallerPath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey)
            ?? throw new InvalidOperationException("Ne mogu da upišem uninstall podatke.");
        key.SetValue("DisplayName", "Yamb");
        string version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0";
        int metadata = version.IndexOf('+');
        if (metadata >= 0) version = version[..metadata];
        key.SetValue("DisplayVersion", version);
        key.SetValue("Publisher", "Yamb");
        key.SetValue("InstallLocation", installDirectory);
        key.SetValue("UninstallString", $"\"{uninstallerPath}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{uninstallerPath}\" --uninstall --silent");
        key.SetValue("DisplayIcon", Path.Combine(installDirectory, GameFileName));
        key.SetValue("EstimatedSize", EstimateInstalledSize(installDirectory), RegistryValueKind.DWord);
    }

    private static int EstimateInstalledSize(string installDirectory)
    {
        try
        {
            long total = Directory.EnumerateFiles(installDirectory, "*", SearchOption.AllDirectories)
                .Sum(file => new FileInfo(file).Length);
            return (int)Math.Max(1, total / 1024);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    private static void ScheduleSelfCleanup(string installDirectory)
    {
        string? processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath)) return;

        try
        {
            // The uninstaller cannot delete the file it is running from. Let a
            // short-lived hidden shell remove it (and the now-empty folder)
            // after this process exits.
            string command = $"/c timeout /t 2 /nobreak >nul & del /f /q \"{processPath}\" & rmdir \"{installDirectory}\" 2>nul";
            Process.Start(new ProcessStartInfo("cmd.exe", command)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Leaving the uninstaller behind is harmless; the game is removed.
        }
    }

    private static void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string description)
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
            shortcut.Description = description;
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
