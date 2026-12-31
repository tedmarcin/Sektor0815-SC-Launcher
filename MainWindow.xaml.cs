using Microsoft.Win32;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Sektor;
public partial class MainWindow : Window
{
    readonly string home;
    readonly Updates updater;
    readonly CancellationTokenSource lifetime = new();
    string SettingsFile => Path.Combine(home, "paths.json");
    Locations paths = new();
    string lang = "en", build = "";
    Exception? checkError;
    Feed? feed;
    Selection? selection;
    bool working, checking, changing, closing;
    int generation;
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    internal MainWindow(string folder, HttpClient http)
    {
        home = folder;
        updater = new(http, home);
        InitializeComponent();
        MarkUi();
#if STORE
        AutoUpdate.Visibility = Visibility.Collapsed;
        StoreUpdates.Visibility = Visibility.Visible;
#else
        Later.Click += DismissApp;
        InstallApp.Click += InstallAppClick;
#endif
        Title += "  ·  v" + Updates.Installed.ToString(3);
        VersionText.Text = Title;
        SourceInitialized += (_, _) => { int dark = 1; DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, 4); };
        Closing += (_, args) => { if (working) { args.Cancel = true; return; } closing = true; lifetime.Cancel(); };
        Start.IsEnabled = Refresh.IsEnabled = Choices.IsEnabled = Paths.IsEnabled = false;
        ShowStatus(T("Searching"), T("Programs"), false);
    }
    void MarkUi() => (Ui.Code switch { "de" => UiDe, "pl" => UiPl, _ => UiEn }).IsChecked = true;

    void ChangeUi(object sender, RoutedEventArgs args)
    {
        string code = (string)((RadioButton)sender).Tag;
        if (code == Ui.Code) return;
        try { Ui.Select(code, home); }
        catch (Exception ex)
        {
            MarkUi();
            MessageBox.Show(this, Explain(ex), "Sektor0815 SC Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
#if !STORE
        if (offered != null) ShowAppOffer(offered);
        else AppBanner.Visibility = Visibility.Collapsed;
#endif
        if (!Paths.IsEnabled) { ShowStatus(T("Searching"), T("Programs"), false); return; }
        BuildLabel.Text = build == "" ? T("ChooseInstall") : "Build " + build;
        PathMessage.Text = build == "" ? T("SelectLive") : !GameFiles.IsRsi(paths.Rsi) ? T("SelectRsi") : T("PathHelp");
        UpdateView();
    }

    internal async Task LoadPaths(bool preview)
    {
        paths = await Task.Run(() => Locations.Find(SettingsFile));
        if (closing) return;
        Paths.IsEnabled = true;
#if !STORE
        if (!preview) _ = CheckLauncher(onStartup: true);
#endif
        await Configure();
    }
    async Task Configure(string? manifest = null)
    {
        build = GameFiles.TryBuild(paths.Live) ?? "";
        BuildLabel.Text = build == "" ? T("ChooseInstall") : "Build " + build;
        try { lang = GameFiles.Current(paths.Live); }
        catch (Exception ex) { OpenPaths(this, new()); PathMessage.Text = Explain(ex); return; }
        changing = true;
        (lang switch { "de" => German, "pl" => Polish, _ => English }).IsChecked = true;
        changing = false;
        Choices.IsEnabled = build != "";
        if (build == "" || !GameFiles.IsRsi(paths.Rsi))
        {
            OpenPaths(this, new());
            PathMessage.Text = build == "" ? T("SelectLive") : T("SelectRsi");
            return;
        }
        await CheckUpdates(manifest);
    }
    void ShowStatus(string title, string message, bool? ok)
    {
        Headline.Text = title; Detail.Text = message;
        StateIcon.Text = ok == true ? "\uE73E" : ok == false ? "\uE946" : "\uE896";
        StateIcon.Foreground = new SolidColorBrush(ok == true ? Color.FromRgb(115,222,183) :
            ok == false ? Color.FromRgb(145,186,230) : Color.FromRgb(255,186,101));
    }
    static string Explain(Exception e) => e switch
    {
        UnauthorizedAccessException => T("NoPermission"),
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => T("NoBuildDownload"),
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } => T("Forbidden"),
        TaskCanceledException or HttpRequestException => T("Offline"),
        JsonException => T("InvalidIndex"),
        _ => e.Message
    };
    void UpdateView()
    {
        Start.IsEnabled = false;
        Update.Visibility = Backup.Visibility = Visibility.Collapsed;
        Backup.IsChecked = true;
        Refresh.IsEnabled = !checking && !working && build != "";
        RefreshLabel.Text = checking ? T("Checking") : T("Refresh");
        if (build == "") { ShowStatus(T("MissingFolder"), T("ChooseInPaths"), false); return; }
        try
        {
            selection = updater.Inspect(paths.Live, build, lang, feed);
            Start.IsEnabled = !working && selection.CanStart && GameFiles.IsRsi(paths.Rsi);
            string version = feed?.Index.Label ?? "";
            string origin = feed?.Folder == null ? "GitHub" : T("LocalExport");
            Update.Content = selection.State == State.Install ? T("Install") : T("Update");
            Update.Visibility = selection.CanInstall && !checking ? Visibility.Visible : Visibility.Collapsed;
            if (selection.State == State.Update && !checking) Backup.Visibility = Visibility.Visible;
            string current = lang == "de" ? T("GermanLanguage") : T("PolishLanguage");
            switch (selection.State)
            {
                case State.Original: ShowStatus(T("Original"), T("Included"), true); break;
                case State.Update:
                case State.Install:
                    string details = $"{current} · {origin} · {version}";
                    if (feed is { Folder: null } && feed.Index.Files[lang].Zip is { } zip)
                        details += " · " + (zip.Size / 1_000_000d).ToString("0.00", Ui.Culture) + " MB";
                    ShowStatus(selection.State == State.Install ? T("Available", current) :
                        selection.Receipt == null ? T("OtherVersion") : T("LanguageUpdate"), details, null); break;
                case State.Current: ShowStatus(T("Current"), current + "   ·   " + origin + "   ·   " + version, true); break;
                case State.LocalNewer: ShowStatus(T("Newer"), T("Kept"), true); break;
                case State.Changed: ShowStatus(T("Edited"), T("EditsKept"), false); break;
                default:
                    ShowStatus(selection.CanStart ? T("InstalledLanguage", current) : T("MissingLanguage", current),
                        checking ? T("FindTranslation") : (checkError == null ? T("NoPackage") : Explain(checkError)) +
                            " " + (selection.CanStart ? T("CanLaunch") : T("PickInstalled")), false);
                    break;
            }
        }
        catch (Exception e) { selection = null; ShowStatus(T("Unreadable"), Explain(e), false); }
    }
    internal async Task CheckUpdates(string? manifest = null)
    {
        int mine = ++generation;
        checking = true; feed = null; checkError = null;
        UpdateView();
        try
        {
            var result = await updater.Check(build, manifest, lifetime.Token);
            if (mine != generation || closing) return;
            feed = result;
            if (result.Manual != null)
            {
                lang = result.Index.Files.Keys.Single();
                changing = true;
                (lang == "de" ? German : Polish).IsChecked = true;
                changing = false;
            }
        }
        catch (Exception e) { if (mine == generation) checkError = e; }
        finally { if (mine == generation && !closing) { checking = false; UpdateView(); } }
    }
    void PickLanguage(object sender, RoutedEventArgs e)
    {
        if (changing || working) return;
        lang = (string)((RadioButton)sender).Tag;
        UpdateView();
    }
    async void RefreshClick(object sender, RoutedEventArgs e)
    {
#if STORE
        await CheckUpdates();
#else
        await Task.WhenAll(CheckUpdates(), CheckLauncher(onStartup: false));
#endif
    }
    void OpenPaths(object sender, RoutedEventArgs e)
    {
        LivePath.Text = paths.Live; RsiPath.Text = paths.Rsi;
#if !STORE
        AutoUpdate.IsChecked = AutoEnabled;
#endif
        PathMessage.Text = T("PathHelp");
        Home.Visibility = Visibility.Collapsed; Settings.Visibility = Visibility.Visible; Start.IsDefault = false;
    }
    void Back(object sender, RoutedEventArgs e)
    {
        Settings.Visibility = Visibility.Collapsed; Home.Visibility = Visibility.Visible; Start.IsDefault = true;
        UpdateView();
    }
    void PickLive(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = T("BrowseLive") };
        if (dialog.ShowDialog(this) == true) LivePath.Text = dialog.FolderName;
    }
    void PickRsi(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "RSI Launcher|RSI Launcher.exe" };
        if (dialog.ShowDialog(this) == true) RsiPath.Text = dialog.FileName;
    }
    bool SavePaths()
    {
        try
        {
            var candidate = new Locations(GameFiles.Resolve(LivePath.Text), RsiPath.Text.Trim().Trim('"'));
            if (candidate.Live.Length == 0) throw new InvalidDataException(T("InvalidLive"));
            if (!GameFiles.IsRsi(candidate.Rsi)) throw new InvalidDataException(T("SelectRsi"));
            GameFiles.Atomic(SettingsFile, JsonSerializer.SerializeToUtf8Bytes(candidate));
#if !STORE
            if (AutoEnabled != (AutoUpdate.IsChecked == true))
                GameFiles.Atomic(AutoFile, JsonSerializer.SerializeToUtf8Bytes(AutoUpdate.IsChecked == true));
#endif
            paths = candidate; Back(this, new());
            return true;
        }
        catch (Exception ex) { PathMessage.Text = Explain(ex); return false; }
    }
    async void ApplyPaths(object sender, RoutedEventArgs e) { if (SavePaths()) await Configure(); }
    async void LocalExport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = T("ExportFilter") + " (ZIP, INI, JSON)|*.zip;*.ini;manifest.json", Title = T("OpenExport") };
        if (dialog.ShowDialog(this) == true && SavePaths()) await Configure(dialog.FileName);
    }
    void BackupChanged(object sender, RoutedEventArgs args)
    {
        if (selection?.State == State.Update)
            Update.Content = T(Backup.IsChecked == false ? "ReplaceWithoutBackup" : "Update");
    }
    async void UpdateClick(object sender, RoutedEventArgs args)
    {
        if (working || checking || feed == null || selection is not { CanInstall: true }) return;
        bool backup = selection.State != State.Update || Backup.IsChecked != false;
        Update.Visibility = Backup.Visibility = Visibility.Collapsed;
        working = true; LanguageBar.IsEnabled = Home.IsEnabled = AppBanner.IsEnabled = false;
        ShowStatus(T("VerifyLanguage"), T(feed.Index.Schema == 2 ? "Merge" : "SizeCheck"), false);
        try { await updater.Install(paths.Live, lang, feed, selection, lifetime.Token, backup); }
        catch (Exception e) { MessageBox.Show(this, Explain(e), T("UpdateFailed"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { working = false; LanguageBar.IsEnabled = Home.IsEnabled = AppBanner.IsEnabled = true; UpdateView(); }
    }
    void StartClick(object sender, RoutedEventArgs e)
    {
        if (working || !Start.IsEnabled) return;
        try
        {
            GameFiles.Start(paths, build, lang, home, exe =>
            {
                using var process = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! })
                    ?? throw new IOException(T("RsiFailed"));
            });
            Close();
        }
        catch (Exception ex) { MessageBox.Show(this, Explain(ex), T("LaunchFailed"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
