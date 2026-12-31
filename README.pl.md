[English](README.md) · [Deutsch](README.de.md) · **Polski**

# Sektor0815 SC Launcher

Nieoficjalny program dla Windows od [Sektor 0815](https://sc.server0815.com/) do **Star Citizen LIVE**. Wybierz polskie, niemieckie lub oryginalne angielskie teksty gry, sprawdź dostępność aktualizacji tłumaczenia i otwórz oficjalny RSI Launcher.

![Polski interfejs z wybranym polskim tłumaczeniem gry](docs/launcher-pl.png)

## Instalacja launchera

[Pobierz Sektor0815 SC Launcher z Microsoft Store](https://apps.microsoft.com/detail/9PB5ZPW5PDXL?hl=pl-pl&gl=PL).

## Co zawiera pobrany plik?

**Archiwum ZIP i osobny plik INI zawierają tylko częściowe tłumaczenie.** Po skopiowaniu pliku bezpośrednio do gry może brakować tekstów lub zamiast nich mogą pojawić się wpisy typu `@klucz`. Nie zmieniaj nazwy pliku INI na `global.ini`.

Od wersji **1.5.0** Sektor0815 SC Launcher podczas instalacji odczytuje angielskie teksty z pliku `Data.p4k` zainstalowanej wersji LIVE. Wstawia tłumaczenia, a pozostałe wpisy zachowuje po angielsku. Kompletny plik `global.ini` powstaje na Twoim komputerze. Archiwum gry pozostaje bez zmian. Jeśli kompilacja lub angielski plik źródłowy nie pasuje, instalacja zostaje przerwana.

Jeśli plik został pobrany ręcznie, wybierz **Ścieżki i aktualizacje → Sprawdź lokalny eksport**, otwórz podpisany plik ZIP lub INI dla swojego języka i kliknij **Zainstaluj** lub **Aktualizuj**. Możesz to zrobić również offline. Aby pobrać tłumaczenie w aplikacji, wybierz język i kliknij **Zainstaluj** lub **Aktualizuj**.

## Pierwsze uruchomienie

1. W prawym górnym rogu wybierz **EN**, **DE** lub **PL**. Sektor zapamiętuje język interfejsu niezależnie od języka gry. Przy pierwszym uruchomieniu wybiera język systemu Windows. Jeśli go nie obsługuje, używa angielskiego.
2. W sekcji **Ścieżki i aktualizacje** sprawdź wykryty folder LIVE i plik RSI Launcher. Możesz wkleić ścieżki lub wybrać je ręcznie. Folder LIVE musi zawierać `Data.p4k`, `build_manifest.id` i `Bin64\StarCitizen.exe`.
3. Przed zmianą języka zamknij grę. Wybierz język, a w razie potrzeby kliknij **Zainstaluj** lub **Aktualizuj**. Gra zawiera oryginalne angielskie teksty. Przycisk **Sprawdź lokalny eksport** pozwala wybrać zaufany plik `manifest.json` z programu Sektor Translator.
4. Kliknij **Uruchom RSI Launcher**. Sektor zmieni wpis `g_language` w pliku `LIVE\user.cfg`, uruchomi oficjalny program RSI i zamknie się. Język dźwięku i inne ustawienia pozostaną bez zmian. Jeśli uruchomienie się nie powiedzie, Sektor przywróci poprzednią konfigurację, o ile plik nie zmienił się w międzyczasie.

## Kompilacja i testy

Potrzebujesz Windows x64, .NET 10 SDK i PowerShell w wersji co najmniej 7.4. W głównym katalogu projektu uruchom poniższe polecenie, aby skompilować program i wykonać testy bez Inno Setup.

```powershell
.\build.ps1 -SkipSetup
```

Testy korzystają z tymczasowego folderu LIVE oraz symulują pobieranie plików i uruchomienie RSI Launcher. Nie wymagają gry, prywatnego programu do tłumaczeń ani klucza do podpisywania. Gotowy program uruchom poleceniem `.\build\Release\SektorLauncher.exe`.

Do przygotowania instalatora dla bieżącego użytkownika potrzebujesz Inno Setup 6 z obsługą języka angielskiego, niemieckiego i polskiego. Poniższe polecenie zapisze podglądy trzech wersji językowych w katalogu `build`, a instalator i sumę kontrolną w `build\Setup`.

```powershell
.\build.ps1 -Preview
```

## Jak pomóc w rozwoju

- Używaj ścieżek względnych w projekcie. Ścieżki potrzebne po uruchomieniu pobieraj z systemu Windows lub ustawień użytkownika. Nie dodawaj prywatnych ścieżek, danych gry ani danych logowania.
- Aktualizuj razem pliki dla języka [angielskiego](Locales/en.json), [niemieckiego](Locales/de.json) i [polskiego](Locales/pl.json). Zachowaj klucze i znaczniki takie jak `{0}`. Przed wysłaniem zmian uruchom testy i sprawdź trzy podglądy.
- Interfejs znajdziesz w [MainWindow.xaml](MainWindow.xaml). [GameFiles.cs](GameFiles.cs) obsługuje ścieżki i ustawienia gry, [Updates.cs](Updates.cs) pakiety językowe, a [LauncherUpdates.cs](LauncherUpdates.cs) aktualizacje programu.

## Pliki i aktualizacje

Sektor zapisuje tłumaczenie w `LIVE\data\Localization\<język>\global.ini`. Od wersji 1.5.1 opcja **Utwórz kopię zapasową przed aktualizacją** jest domyślnie zaznaczona. Kliknięcie **Aktualizuj** zapisuje kopię i zastępuje plik bez dodatkowego pytania. Jeśli odznaczysz tę opcję, przycisk zmieni nazwę na **Zastąp bez kopii**. Wybór dotyczy tylko tej aktualizacji. W wersji z instalatora ustawienia, informacje o wersjach i kopie zapasowe trafiają do `%LOCALAPPDATA%\Sektor0815`. Istniejące profile mogą nadal używać folderu `Orbita0815`. Odinstalowanie programu nie usuwa tych danych ani plików gry. Jeśli masz wersję 1.0 zainstalowaną dla wszystkich użytkowników, usuń ją przed zmianą wersji, aby uniknąć podwójnych skrótów.

Obie wersje sprawdzają przez HTTPS, czy w serwisie [GitHub](https://github.com/tedmarcin/Sektor0815-SC-Translations) jest tłumaczenie dla Twojej kompilacji LIVE. Dopiero po wybraniu instalacji lub aktualizacji program pobiera ZIP z wybranym językiem. Sprawdza podpis pliku wersji oraz rozmiar i sumę SHA-256 archiwum i częściowego tłumaczenia, a następnie sumę kontrolną gotowego pliku global.ini. Zainstalowane języki działają też offline. GitHub otrzymuje wersję aplikacji, numer kompilacji LIVE i podczas pobierania kod języka. Ścieżki lokalne i dane logowania RSI pozostają na komputerze.

Wersję sklepową aktualizuje Microsoft Store. Wersje instalowane niezależnie, które obsługują aktualizacje przez GitHub, wymagają podpisanego instalatora z zaufanym certyfikatem.

Windows może zapisać jej dane lokalne w profilu pakietu i usunąć je podczas odinstalowania. Zachowaj osobną kopię ważnych plików.

[Prywatność](https://sc.server0815.com/launcher-privacy.html#pl)

[GNU GPL, wyłącznie wersja 3](LICENSE)

Niezależny projekt fanowski bez powiązań z Cloud Imperium Games. Repozytorium nie zawiera danych gry, pakietów językowych, programu Sektor Translator ani kluczy prywatnych.
