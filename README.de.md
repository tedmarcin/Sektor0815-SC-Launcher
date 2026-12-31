[English](README.md) · **Deutsch** · [Polski](README.pl.md)

# Sektor0815 SC Launcher

Ein inoffizieller Windows-Launcher von [Sektor 0815](https://sc.server0815.com/) für **Star Citizen LIVE**. Wähle deutsche, polnische oder englische Spieltexte, prüfe die Übersetzungen auf Updates und öffne den offiziellen RSI Launcher.

![Deutschsprachige Oberfläche mit polnischen Spieltexten](docs/launcher-de.png)

## Launcher installieren

[Sektor0815 SC Launcher im Microsoft Store öffnen](https://apps.microsoft.com/detail/9PB5ZPW5PDXL?hl=de-de&gl=DE).

## Was ist im Download enthalten?

**Die ZIP und die einzelne INI enthalten nur eine Teilübersetzung.** Wer die Datei direkt ins Spiel kopiert, kann fehlende Texte oder Einträge wie `@Schlüssel` sehen. Benenne die INI daher nicht in `global.ini` um.

Ab Version **1.5.0** liest der Sektor0815 SC Launcher bei der Installation die englischen Texte aus der `Data.p4k` deines LIVE-Builds. Er übernimmt die Übersetzungen und ergänzt alle übrigen Einträge auf Englisch. Die vollständige `global.ini` entsteht auf deinem PC. Das Spielarchiv bleibt unverändert. Sind Build oder Originaldatei unpassend, bricht die Installation ab.

Für einen manuellen Download wähle **Pfade und Updates → Lokalen Export prüfen** und öffne die signierte ZIP oder INI deiner Sprache. Klicke anschließend auf **Installieren** oder **Aktualisieren**. Das funktioniert auch offline. Für den direkten Download wähle im Launcher die Sprache und klicke auf **Installieren** oder **Aktualisieren**.

## Erster Start

1. Wähle oben rechts **EN**, **DE** oder **PL**. Sektor speichert die Menüsprache getrennt von der Spielsprache. Beim ersten Start folgt sie der Windows-Anzeigesprache. Für andere Sprachen erscheint Englisch.
2. Prüfe unter **Pfade und Updates**, ob Sektor den LIVE-Ordner und den RSI Launcher erkannt hat. Du kannst Pfade einfügen oder auswählen. Im LIVE-Ordner müssen `Data.p4k`, `build_manifest.id` und `Bin64\StarCitizen.exe` liegen.
3. Schließe vor einem Sprachwechsel das Spiel. Wähle die Sprache und bei Bedarf **Installieren** oder **Aktualisieren**. Das englische Original ist im Spiel enthalten. Über **Lokalen Export prüfen** kannst du auch eine vertrauenswürdige `manifest.json` aus Sektor Translator wählen.
4. Klicke auf **RSI Launcher starten**. Sektor passt `g_language` in `LIVE\user.cfg` an, startet den offiziellen Launcher und schließt sich. Audiosprache und übrige Einstellungen bleiben erhalten. Scheitert der Start, stellt Sektor die vorherige Konfiguration wieder her, sofern sich die Datei inzwischen nicht geändert hat.

## Bauen und testen

Du brauchst Windows x64, das .NET 10 SDK und PowerShell ab 7.4. Mit diesem Befehl im Projektordner baust und testest du den Launcher ohne Inno Setup.

```powershell
.\build.ps1 -SkipSetup
```

Die Selbsttests nutzen einen temporären LIVE-Ordner und simulieren Downloads und den Start des RSI Launchers. Du brauchst dafür weder das Spiel noch den privaten Translator oder einen Signierschlüssel. Starte die Anwendung über `.\build\Release\SektorLauncher.exe`.

Für die Installation im eigenen Benutzerkonto brauchst du Inno Setup 6 mit Englisch, Deutsch und Polnisch. Dieser Befehl erzeugt zusätzlich Vorschauen aller drei Sprachen unter `build` sowie Setup und Prüfsumme unter `build\Setup`.

```powershell
.\build.ps1 -Preview
```

## Mitentwickeln

- Verwende relative Projektpfade. Ermittle Laufzeitpfade über Windows oder die Einstellungen. Halte persönliche Pfade, Spieldateien und Zugangsdaten aus Commits heraus.
- Pflege die Texte für [Englisch](Locales/en.json), [Deutsch](Locales/de.json) und [Polnisch](Locales/pl.json) zusammen. Behalte Schlüssel und Platzhalter wie `{0}` bei. Prüfe vor dem Einreichen die Selbsttests und alle drei Vorschauen.
- [MainWindow.xaml](MainWindow.xaml) enthält die Oberfläche. [GameFiles.cs](GameFiles.cs) kümmert sich um Spielpfade und Konfiguration. [Updates.cs](Updates.cs) verwaltet Sprachpakete und [LauncherUpdates.cs](LauncherUpdates.cs) die Programmupdates.

## Dateien und Updates

Die Sprachdatei landet unter `LIVE\data\Localization\<Sprache>\global.ini`. Ab Version 1.5.1 ist **Vor dem Update eine Sicherung erstellen** standardmäßig aktiviert. **Aktualisieren** sichert und ersetzt die Datei ohne weitere Nachfrage. Entfernst du den Haken, wechselt die Schaltfläche zu **Ohne Sicherung ersetzen**. Das gilt nur für dieses Update. In der Setup-Ausgabe werden Einstellungen, Versionsbelege und Sicherungen in `%LOCALAPPDATA%\Sektor0815` gespeichert. Bestehende Profile können weiterhin `Orbita0815` verwenden. Bei einer Deinstallation bleiben diese Daten und die Spieldateien erhalten. Entferne eine für alle Benutzer installierte Version 1.0 vor dem Wechsel, um doppelte Verknüpfungen zu vermeiden.

Beide Ausgaben prüfen Sprachupdates über HTTPS bei [GitHub](https://github.com/tedmarcin/Sektor0815-SC-Translations). Der Launcher fragt nur nach der Version für deinen LIVE-Build. Erst wenn du Installieren oder Aktualisieren wählst, lädt er das ZIP deiner Sprache. Er prüft die signierte Versionsdatei sowie Größe und SHA-256 von ZIP und Teilübersetzung sowie die Prüfsumme der fertigen global.ini. Installierte Sprachen funktionieren auch offline. GitHub erhält die Launcher-Version, den LIVE-Build und beim Download das Sprachkürzel. Lokale Pfade und RSI-Zugangsdaten bleiben auf deinem PC.

Die Store-Ausgabe erhält Programmupdates über den Microsoft Store. Separat installierte Builds mit GitHub-Updater benötigen ein vertrauenswürdig signiertes Setup.

Windows kann die lokalen Daten der Store-Ausgabe ins Paketprofil umleiten und beim Deinstallieren entfernen. Sichere wichtige Kopien separat.

[Datenschutz](https://sc.server0815.com/launcher-privacy.html#de)

[GNU GPL, ausschließlich Version 3](LICENSE)

Dieses unabhängige Fanprojekt ist nicht mit Cloud Imperium Games verbunden. Spieldaten, Sprachpakete, Sektor Translator und private Schlüssel bleiben außerhalb des Repositorys.
