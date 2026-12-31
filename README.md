**English** · [Deutsch](README.de.md) · [Polski](README.pl.md)

# Sektor0815 SC Launcher

An unofficial Windows launcher from [Sektor 0815](https://sc.server0815.com/) for **Star Citizen LIVE**. Select German, Polish or the original English game text, check for translation updates and open the official RSI Launcher.

![English interface with Polish game text selected](docs/launcher-en.png)

## Install the launcher

[Get Sektor0815 SC Launcher from Microsoft Store](https://apps.microsoft.com/detail/9PB5ZPW5PDXL).

## What's in the download?

**The ZIP and the standalone INI contain a partial translation.** Copying one directly into the game can leave missing labels or show entries such as `@key`. Do not rename the INI to `global.ini`.

Starting with **1.5.0**, Sektor0815 SC Launcher reads the English text from the `Data.p4k` of your installed LIVE build during installation. It applies the translations and keeps all other entries in English. It creates the complete `global.ini` locally and leaves the game archive unchanged. If the build or the English source does not match, installation stops.

For a manual download, choose **Paths and updates → Check local export**, open the signed ZIP or INI for your language and click **Install** or **Update**. This works offline too. For a direct download, select your language in the launcher and click **Install** or **Update**.

## First launch

1. Choose **EN**, **DE** or **PL** in the top right. Sektor remembers the interface language separately from the game language. It initially follows the Windows display language and falls back to English.
2. Check the detected LIVE folder and RSI Launcher under **Paths and updates**. You can paste a path or browse for it. LIVE must contain `Data.p4k`, `build_manifest.id` and `Bin64\StarCitizen.exe`.
3. Close the game before changing its language. Select a language and click **Install** or **Update** if needed. Original English is built in. You can also use **Check local export** to select a trusted Sektor Translator `manifest.json`.
4. Click **Open RSI Launcher**. Sektor updates `g_language` in `LIVE\user.cfg`, starts the official launcher and exits. Audio language and other settings are preserved. If the handoff fails, Sektor restores the previous configuration unless it has changed in the meantime.

## Build and test

Use Windows x64, the .NET 10 SDK and PowerShell 7.4 or newer. From the repository root, build and run the self-tests without installing Inno Setup.

```powershell
.\build.ps1 -SkipSetup
```

The self-tests use a temporary LIVE folder, simulated downloads and a simulated RSI handoff. You can run them without Star Citizen, the private translator or a signing key. Run the application with `.\build\Release\SektorLauncher.exe`.

For the per-user installer, install Inno Setup 6 with English, German and Polish support. This command also writes previews for all three languages under `build` and the installer and checksum under `build\Setup`.

```powershell
.\build.ps1 -Preview
```

## Contributing

- Use relative paths for project files. Resolve runtime locations through Windows or the user's settings. Keep personal paths, game files and credentials out of commits.
- Change interface text in [English](Locales/en.json), [German](Locales/de.json) and [Polish](Locales/pl.json) together. Preserve keys and placeholders such as `{0}`. Run the self-tests and check all three previews before submitting a change.
- [MainWindow.xaml](MainWindow.xaml) defines the interface. [GameFiles.cs](GameFiles.cs) handles the installation and configuration. [Updates.cs](Updates.cs) handles language packs and [LauncherUpdates.cs](LauncherUpdates.cs) handles the application itself.

## Files and updates

Language files go to `LIVE\data\Localization\<language>\global.ini`. Starting with version 1.5.1, **Back up the file before updating** is checked by default. **Update** backs up and replaces the file without another prompt. Clearing the checkbox changes the button to **Replace without backup** for this update only. In the standalone edition, settings, receipts and backups are stored under `%LOCALAPPDATA%\Sektor0815`. Existing profiles can continue using `Orbita0815`. The uninstaller leaves these and the game files in place. If you have the original all-users 1.0 installer, remove it before installing the per-user version to avoid duplicate shortcuts.

Both editions check [GitHub](https://github.com/tedmarcin/Sektor0815-SC-Translations) over HTTPS for a translation matching your LIVE build. Only choosing Install or Update downloads a language ZIP. The launcher checks the signed version file and verifies the size and SHA-256 of the ZIP and the partial translation, then checks the final global.ini hash. Installed languages work offline. GitHub receives the launcher version, LIVE build and, during download, the language code. Local paths and RSI credentials stay on your PC.

The Store edition receives program updates through Microsoft Store. Independently installed builds that support the GitHub updater require a trusted, signed setup.

Windows can redirect Store app data into the package profile and remove it when the app is uninstalled. Keep a separate copy of important backups.

[Privacy](https://sc.server0815.com/launcher-privacy.html#en)

[GNU GPL v3 only](LICENSE)

This independent fan project is not affiliated with Cloud Imperium Games. The repository excludes game data, translation packages, the Sektor Translator and private keys.
