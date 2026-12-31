using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sektor;
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
#if BUILD_TOOLS
        bool test = args.Length >= 2 && args[0] == "--selftest";
        bool preview = args.Length is 2 or 3 && args[0] == "--preview";
#else
        bool test = false, preview = false;
#endif
        using var mutex = new Mutex(true, test || preview ? null : @"Local\Orbita0815Launcher.317E39AA", out bool first);
        if (!first) return 0;
        var home = DataHome(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        try
        {
#if BUILD_TOOLS
            if (test)
            {
                Checks.Run(Path.GetFullPath(args[1]), args.ElementAtOrDefault(2), args.ElementAtOrDefault(3)).GetAwaiter().GetResult();
                return 0;
            }
#endif
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Sektor0815Launcher/" + Updates.Installed.ToString(3));
            var app = new Application();
            Ui.Select(preview && args.Length == 3 ? args[2] : Ui.ReadLanguage(home));
            var win = new MainWindow(home, http);
#if BUILD_TOOLS
            if (preview)
            {
                win.ShowActivated = false; win.ShowInTaskbar = false; win.WindowStartupLocation = WindowStartupLocation.Manual;
                win.Left = -20000; win.Top = -20000; win.WindowStyle = WindowStyle.None;
            }
#endif
            win.Loaded += async (_, _) =>
            {
                try
                {
                    await win.LoadPaths(preview);
#if BUILD_TOOLS
                    if (preview)
                    {
                        if (!win.Title.EndsWith("v" + Updates.Installed.ToString(3), StringComparison.Ordinal) || win.VersionText.Text != win.Title)
                            throw new InvalidOperationException("Launcher version missing from the title or settings.");
                        void Capture(string path, int scale)
                        {
                            win.UpdateLayout();
                            var bitmap = new RenderTargetBitmap((int)win.Layout.ActualWidth * scale, (int)win.Layout.ActualHeight * scale,
                                96 * scale, 96 * scale, PixelFormats.Pbgra32);
                            bitmap.Render(win.Layout);
                            var png = new PngBitmapEncoder();
                            png.Frames.Add(BitmapFrame.Create(bitmap));
                            using var file = File.Create(path);
                            png.Save(file);
                        }
#if STORE
                        Capture(args[1], 2);
#else
                        Capture(args[1], 1);
                        win.ShowAppOffer(new(1, "windows-x64", "1.4.1", "", 0, DateTimeOffset.UtcNow.AddDays(1), T("PreviewNote")));
                        Capture(Path.ChangeExtension(args[1], "update.png"), 1);
#endif
                        if (win.Backup.IsVisible)
                        {
                            var chosen = win.Polish.IsChecked == true ? win.Polish : win.German;
                            if (win.Backup.IsChecked != true || !Equals(win.Update.Content, T("Update")))
                                throw new InvalidOperationException("Backup must be enabled by default.");
                            win.Backup.IsChecked = false;
                            if (!Equals(win.Update.Content, T("ReplaceWithoutBackup")))
                                throw new InvalidOperationException("Missing warning for update without backup.");
                            Capture(Path.ChangeExtension(args[1], "no-backup.png"), 1);
                            win.English.IsChecked = true;
                            if (win.Backup.IsVisible || win.Update.IsVisible)
                                throw new InvalidOperationException("Unexpected backup option for English.");
                            chosen.IsChecked = true;
                            if (!win.Backup.IsVisible || win.Backup.IsChecked != true || !Equals(win.Update.Content, T("Update")))
                                throw new InvalidOperationException("Backup choice carried over to a different selection.");
                        }
                        win.Close();
                    }
#endif
                }
                catch (Exception ex)
                {
                    if (preview) { File.WriteAllText(args[1] + ".log", ex.ToString()); app.Shutdown(1); }
                    else MessageBox.Show(ex.Message, "Sektor0815 SC Launcher");
                }
            };
            int result = app.Run(win);
#if !STORE
            using var installer = win.PendingSetup;
            if (installer != null)
            {
                mutex.Dispose();
                Updates.StartSetup(installer.Name);
            }
#endif
            return result;
        }
        catch (Exception e)
        {
            if (test || preview) File.WriteAllText(args[1] + ".log", e.ToString());
            else MessageBox.Show(e.Message, "Sektor0815 SC Launcher");
            return 1;
        }
    }

    internal static string DataHome(string parent)
    {
        string previous = Path.Combine(parent, "Orbita0815");
        string current = Path.Combine(parent, "Sektor0815");
        return Directory.Exists(previous) && !Directory.Exists(current) ? previous : current;
    }
}
