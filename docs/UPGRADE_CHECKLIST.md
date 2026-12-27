# Upgrade and clean-machine checks

These checks are manual on purpose: they cover installer behaviour, existing user data and a machine
without a .NET runtime, none of which the unit tests or the WPF UI Automation suite can exercise.
Run them before a release that changes the runtime, the installer, the data layer or the settings
format.

## 1. Upgrade test (previous release -> current)

Use a disposable Windows user profile or a VM if possible. At minimum, back up the data folder first:

```powershell
Copy-Item "$env:LOCALAPPDATA\Yamb" "$env:LOCALAPPDATA\Yamb-backup" -Recurse
```

1. Download `YambSetup.exe` from the previous release (for example
   <https://github.com/Gligorijes/Yamb/releases/tag/v1.2.6>) and install it.
2. Open the game and create state that must survive:
   - save one finished or in-progress game;
   - leave a second game in progress;
   - change the theme (for example Rose) and language;
   - play one bot game and add a leaderboard entry;
   - toggle at least one settings option (for example hide totals);
   - leave a `settings.json.bak` next to `settings.json` and confirm a custom setting is inside.
3. Record the install directory and the uninstall entry:

   ```powershell
   Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Yamb' |
       Select-Object DisplayName, DisplayVersion, InstallLocation, UninstallString, QuietUninstallString
   ```

4. Run the new `YambSetup.exe` **over** the old installation, without uninstalling first.
5. Verify:
   - [ ] saved games are listed and still load;
   - [ ] the in-progress game can be continued;
   - [ ] theme, language, bot difficulty and other settings are kept (the removed animation FPS field is ignored safely);
   - [ ] leaderboard and bot experience are kept;
   - [ ] game history and achievements load, and a corrupt `settings.json` recovers from `.bak` with a startup notice;
   - [ ] the new leaderboard/mode filters and Progress screen work;
   - [ ] Start Menu shortcut still works and points at the install directory;
   - [ ] `DisplayVersion` shows the new version;
   - [ ] there is only one `Yamb` entry in **Settings > Apps**;
   - [ ] the database opens without migration errors and `__EFMigrationsHistory` contains `20261227152126_AddLeaderboardMetadataAndGameHistory` (check `%LOCALAPPDATA%\Yamb\logs`).
6. Uninstall the new version and verify:
   - [ ] saved games, settings and leaderboard are still in `%LOCALAPPDATA%\Yamb`;
   - [ ] the install directory, Start Menu shortcut and uninstall entry are gone;
   - [ ] running the game again from a fresh install keeps the old data.

Restore the backup when finished:

```powershell
Remove-Item "$env:LOCALAPPDATA\Yamb" -Recurse -Force
Move-Item "$env:LOCALAPPDATA\Yamb-backup" "$env:LOCALAPPDATA\Yamb"
```

## 2. Clean Windows test

Use Windows Sandbox or a VM with **no .NET SDK/runtime installed** and no previous Yamb installation.

1. Enable Windows Sandbox (Pro/Enterprise) or start a clean Windows 11 VM.
2. Map or download `YambSetup.exe` inside the sandbox.
3. Install with the wizard and confirm:
   - [ ] no administrator prompt;
   - [ ] default install folder is `%LOCALAPPDATA%\Programs\Yamb`;
   - [ ] Start Menu shortcut is created;
   - [ ] the game starts without installing .NET separately;
   - [ ] SmartScreen shows the expected warning while the installer is unsigned (document
     **More info -> Run anyway** in the release notes when relevant);
   - [ ] a game can be played and saved;
   - [ ] data is written to `%LOCALAPPDATA%\Yamb`;
   - [ ] uninstall removes the program and keeps the saved data.
4. Repeat the install with `YambSetup.exe --silent` and confirm it installs to the default folder
   without UI, then remove it with `YambSetup.exe --uninstall --silent`.

## 3. Windows 10 check

If Windows 10 remains supported, repeat the clean install on Windows 10 22H2 x64. Check that the
window renders correctly at 100% and 150% scaling and that the game starts after a reboot.

## Result

Record the result in the release pull request or issue:

| Check | Version | Windows | Result | Notes |
| --- | --- | --- | --- | --- |
| Upgrade from previous | | | | |
| Clean install (no .NET) | | | | |
| Silent install/uninstall | | | | |
| Windows 10 (if supported) | | | | |
