using System.Diagnostics;
using System.Net;
using System.Windows;

namespace Sektor;
public partial class MainWindow
{
    internal FileStream? PendingSetup { get; private set; }
    string AutoFile => Path.Combine(home, "auto-update.json");
    bool AutoEnabled
    {
        get { try { return File.ReadAllText(AutoFile).Trim() == "true"; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }
    }
    AppRelease? offered;
    int appGeneration;
    bool interacted;

    void ShowBanner(string heading, string detail, bool install)
    {
        AppHeadline.Text = heading;
        AppDetail.Text = detail;
        InstallApp.Visibility = install ? Visibility.Visible : Visibility.Collapsed;
        Later.Content = install ? T("Later") : T("Close");
        AppBanner.Visibility = Visibility.Visible;
        MinHeight = 610;
    }
    internal void ShowAppOffer(AppRelease item)
    {
        offered = item;
        string note = item.NoteFor(Ui.Code);
        ShowBanner(T("AppOffer", item.Version), string.IsNullOrWhiteSpace(note) ? T("AppSafe") : note, true);
    }
    void DismissApp(object sender, RoutedEventArgs args)
    {
        AppBanner.Visibility = Visibility.Collapsed;
        MinHeight = 570;
        offered = null;
    }
    async Task CheckLauncher(bool onStartup)
    {
        if (onStartup)
        {
            PreviewMouseDown += (_, _) => interacted = true;
            PreviewKeyDown += (_, _) => interacted = true;
            try { updater.CleanOldSetups(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        int id = ++appGeneration;
        DismissApp(this, new());
        try
        {
            var app = await updater.CheckApp(lifetime.Token);
            if (closing || id != appGeneration) return;
            if (app == null)
            {
                if (!onStartup) ShowBanner(T("AppCurrent"), T("Version", Updates.Installed.ToString(3)), false);
                return;
            }
            ShowAppOffer(app);
            if (onStartup && !interacted && !working && AutoEnabled && Settings.Visibility != Visibility.Visible &&
                IsInstalled() && !GameRunning()) await InstallLauncher(app);
        }
        catch (Exception ex)
        {
            if (!closing && id == appGeneration && (!onStartup || ex is InvalidDataException))
                ShowBanner(T("AppNotChecked"), ex is HttpRequestException { StatusCode: HttpStatusCode.NotFound } ?
                    T("NoRelease") : Explain(ex), false);
        }
    }

    static bool IsInstalled() => Directory.EnumerateFiles(AppContext.BaseDirectory, "unins???.exe").Any();
    static bool GameRunning()
    {
        var running = Process.GetProcessesByName("StarCitizen");
        foreach (var process in running) process.Dispose();
        return running.Length != 0;
    }
    async void InstallAppClick(object sender, RoutedEventArgs args)
    {
        if (!working && offered != null) await InstallLauncher(offered);
    }
    async Task InstallLauncher(AppRelease item)
    {
        working = true;
        LanguageBar.IsEnabled = Home.IsEnabled = Settings.IsEnabled = Later.IsEnabled = InstallApp.IsEnabled = false;
        string? path = null;
        try
        {
            if (!IsInstalled()) throw new IOException(T("NeedSetup"));
            if (GameRunning()) throw new IOException(T("ExitBeforeUpdate"));
            AppHeadline.Text = T("Downloading", item.Version);
            AppDetail.Text = T("DownloadStarts");
            var progress = new Progress<int>(p => { if (working) AppDetail.Text = p < 100 ? T("Downloaded", p) : T("CheckingSignature"); });
            path = await updater.DownloadApp(item, progress, lifetime.Token);
            var verified = await Task.Run(() => Updates.VerifySetup(path, item));
            if (GameRunning()) { verified.Dispose(); throw new IOException(T("Running")); }
            PendingSetup = verified;
        }
        catch (Exception ex)
        {
            ShowBanner(T("Paused"), Explain(ex), true);
            if (path != null)
                try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        finally
        {
            working = false;
            LanguageBar.IsEnabled = Home.IsEnabled = Settings.IsEnabled = Later.IsEnabled = InstallApp.IsEnabled = true;
        }
        if (PendingSetup != null) Close();
        else UpdateView();
    }
}
