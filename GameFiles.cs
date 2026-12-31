using Microsoft.Win32;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace Sektor;

internal record Locations(string Live = "", string Rsi = "")
{
    public static Locations Find(string settings)
    {
        Locations saved;
        try { saved = JsonSerializer.Deserialize<Locations>(File.ReadAllBytes(settings)) ?? new(); }
        catch { saved = new(); }
        var roots = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name).ToArray();
        string live = GameFiles.TryBuild(saved.Live) != null ? saved.Live : roots.SelectMany(d => new[]
        {
            @"Roberts Space Industries\StarCitizen\LIVE", @"Program Files\Roberts Space Industries\StarCitizen\LIVE",
            @"Games\StarCitizen\LIVE", @"StarCitizen\LIVE", @"Games\Roberts Space Industries\StarCitizen\LIVE"
        }.Select(r => Path.Combine(d, r))).FirstOrDefault(p => GameFiles.TryBuild(p) != null) ?? "";
        var rsi = new List<string> { saved.Rsi };
        const string uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        foreach (var key in new[] { uninstall, uninstall.Replace("SOFTWARE", @"SOFTWARE\WOW6432Node") })
        {
            try
            {
                using var programs = hive.OpenSubKey(key);
                foreach (string entry in programs?.GetSubKeyNames() ?? [])
                {
                    using var app = programs!.OpenSubKey(entry);
                    if (app?.GetValue("DisplayName") is not string title || !title.StartsWith("RSI Launcher", StringComparison.OrdinalIgnoreCase)) continue;
                    if (app.GetValue("InstallLocation") is string dir && dir.Length > 0) rsi.Add(Path.Combine(dir, GameFiles.Exe));
                    if (app.GetValue("DisplayIcon") is string icon && Path.GetDirectoryName(icon.Trim('"')) is string baseDir)
                        rsi.Add(Path.Combine(baseDir, GameFiles.Exe));
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        }
        foreach (string d in roots)
            foreach (string stem in new[] { "Program Files", "", "Games", "Program Files (x86)" })
                rsi.Add(Path.Combine(d, stem, "Roberts Space Industries", "RSI Launcher", GameFiles.Exe));
        return new(live, rsi.FirstOrDefault(GameFiles.IsRsi) ?? "");
    }
}

internal static class GameFiles
{
    internal const string Exe = "RSI Launcher.exe";
    static readonly UTF8Encoding Strict = new(false, true);
    static readonly Regex Language = new(@"(?im)^([ \t]*g_language[ \t]*=[ \t]*)(""[^""\r\n]*""|'[^'\r\n]*'|[a-zA-Z0-9_()-]+)(?=[ \t]*(?:(?:;|#|--|//)[^\r\n]*)?\r?$)");
    public static string Code(string lang) => lang switch { "de" => "german_(germany)", "pl" => "polish_(poland)", "en" => "english", _ => throw new InvalidDataException(T("Unknown")) };
    public static string Ini(string live, string lang) => lang is "de" or "pl"
        ? Path.Combine(live, "data", "Localization", Code(lang), "global.ini") : throw new InvalidOperationException();
    public static string Cfg(string live) => Path.Combine(live, "user.cfg");
    public static bool IsRsi(string? path) => path != null && Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") &&
        string.Equals(Path.GetFileName(path), Exe, StringComparison.OrdinalIgnoreCase) && File.Exists(path);
    public static string? TryBuild(string? live)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(live) || !Path.IsPathFullyQualified(live) || live.StartsWith(@"\\") ||
                !Path.GetFileName(Path.TrimEndingDirectorySeparator(live)).Equals("LIVE", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(live, "Data.p4k")) || !File.Exists(Path.Combine(live, "Bin64", "StarCitizen.exe"))) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(live, "build_manifest.id")));
            string value = doc.RootElement.GetProperty("Data").GetProperty("RequestedP4ChangeNum").ToString();
            return Regex.IsMatch(value, @"\A[0-9]{1,14}\z") ? value : null;
        }
        catch { return null; }
    }
    public static string Resolve(string raw)
    {
        string path = raw.Trim().Trim('"');
        if (path.Length == 0) return "";
        if (File.Exists(path) && Path.GetFileName(path).Equals("StarCitizen.exe", StringComparison.OrdinalIgnoreCase))
            path = Path.GetDirectoryName(Path.GetDirectoryName(path)) ?? "";
        return new[] { path, Path.Combine(path, "LIVE"), Path.Combine(path, "StarCitizen", "LIVE") }
            .FirstOrDefault(p => TryBuild(p) != null) ?? "";
    }
    public static void CheckReady(string live, string build)
    {
        if (TryBuild(live) != build) throw new IOException(T("BuildChanged"));
        foreach (var name in new[] { "StarCitizen", "StarCitizen_Launcher" })
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var p in processes) p.Dispose();
            if (processes.Length != 0) throw new IOException(T("ExitFirst"));
        }
    }
    public static string Current(string root)
    {
        if (string.IsNullOrEmpty(root) || !File.Exists(Cfg(root))) return "en";
        string text = Decode(File.ReadAllBytes(Cfg(root)));
        var matches = Language.Matches(text);
        var code = matches.Count > 0 ? matches[^1].Groups[2].Value.Trim('"', '\'').ToLowerInvariant() : "";
        return code switch { "polish_(poland)" => "pl", "german_(germany)" => "de", _ => "en" };
    }
    public static string Decode(byte[] raw) => Strict.GetString(raw).TrimStart('\uFEFF');
    internal static byte[] Configure(byte[]? file, string lang)
    {
        byte[] raw = file ?? []; string text = Decode(raw), code = Code(lang);
        int count = Regex.Count(text, @"(?im)^[ \t]*g_language[ \t]*=");
        if (count != Language.Count(text)) throw new InvalidDataException(T("BadConfig"));
        string newline = text.Contains('\n') && !text.Contains("\r\n") ? "\n" : "\r\n";
        if (count > 0) text = Language.Replace(text, m => m.Groups[1].Value + code);
        else text += (text.Length > 0 && !text.EndsWith('\n') ? newline : "") + "g_language = " + code + newline;
        return [.. (raw.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.GetPreamble() : Array.Empty<byte>()), .. Strict.GetBytes(text)];
    }
    public static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    public static string? FileHash(string path)
    {
        if (!File.Exists(path)) return null;
        using var s = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(s));
    }
    public static void Atomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(bytes); stream.Flush(true); }
            File.Move(tmp, path, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    // Only the two fixed language targets and user.cfg are written under LIVE.
    public static void WriteGameFile(string root, string target, byte[]? before, byte[] after, string home, bool createBackup = true)
    {
        if (before != null && after.AsSpan().SequenceEqual(before)) return;
        var path = Path.GetRelativePath(root, target);
        if (path != "user.cfg" && path != Path.GetRelativePath(root, Ini(root, "pl")) &&
            path != Path.GetRelativePath(root, Ini(root, "de"))) throw new IOException(T("BadPath"));
        string check = root;
        foreach (string part in path.Split(Path.DirectorySeparatorChar))
        {
            check = Path.Combine(check, part);
            if ((Directory.Exists(check) || File.Exists(check)) && File.GetAttributes(check).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException(T("Linked"));
        }
        if (createBackup && before != null)
        {
            string backup = Path.Combine(home, "Sicherungen", DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N")[..6], path);
            Atomic(backup, before);
        }
        if (FileHash(target) != (before == null ? null : Hash(before))) throw new IOException(T("Changed"));
        Atomic(target, after);
    }
    public static void Start(Locations paths, string build, string lang, string home, Action<string> launch)
    {
        CheckReady(paths.Live, build);
        if (!IsRsi(paths.Rsi)) throw new IOException(T("SelectPath"));
        if (lang != "en" && !File.Exists(Ini(paths.Live, lang))) throw new IOException(T("InstallFirst"));
        string cfg = Cfg(paths.Live);
        byte[]? before = File.Exists(cfg) ? File.ReadAllBytes(cfg) : null;
        var after = Configure(before, lang);
        WriteGameFile(paths.Live, cfg, before, after, home);
        try { launch(paths.Rsi); }
        catch
        {
            if (FileHash(cfg) == Hash(after) && (before == null || !before.AsSpan().SequenceEqual(after)))
            {
                if (before != null) Atomic(cfg, before); else File.Delete(cfg);
            }
            throw;
        }
    }
}
