using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sektor;

internal sealed record AppRelease(int Schema, string Channel, string Version, string Sha256, long Size,
    DateTimeOffset Expires, string Notes, Dictionary<string, string>? LocalizedNotes = null)
{
    internal string NoteFor(string code) =>
        LocalizedNotes != null && LocalizedNotes.TryGetValue(code, out var note) &&
        !string.IsNullOrWhiteSpace(note) && note.Length <= 500 ? note : Notes;
    internal string FileName => $"Sektor-Launcher-Setup-{Version}-x64.exe";
    internal string Url => Updates.Releases + $"Sektor0815-SC-Launcher/releases/download/v{Version}/{FileName}";
}

internal sealed partial class Updates
{
    internal const string AppFeed = Raw + "Sektor0815-SC-Launcher/main/versions/windows-x64";
    const long MaxSetup = 180 * 1024 * 1024;
    internal async Task<AppRelease?> CheckApp(CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        var index = await SignedIndex(AppFeed, limit.Token);
        var item = JsonSerializer.Deserialize<AppRelease>(index, Json);
        if (item is not { Schema: 1, Channel: "windows-x64", Size: > 0 and <= MaxSetup, Notes.Length: <= 500 } ||
            !Regex.IsMatch(item.Version ?? "", @"\A(0|[1-9][0-9]{0,4})(\.(0|[1-9][0-9]{0,4})){2}\z") ||
            !Regex.IsMatch(item.Sha256 ?? "", @"\A[0-9a-f]{64}\z") || item.Expires <= DateTimeOffset.UtcNow)
            throw new InvalidDataException(T("InvalidRelease"));
        return Version.Parse(item.Version!) > Installed ? item : null;
    }

    // Only the signed manifest selects the version. The host, path pattern and arguments are fixed locally.
    internal async Task<string> DownloadApp(AppRelease item, IProgress<int>? progress, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        token = limit.Token;
        if (item.Expires <= DateTimeOffset.UtcNow) throw new InvalidDataException(T("Recheck"));
        using var response = await Open(item.Url, token);
        if (response.Content.Headers.ContentLength is long length && length != item.Size)
            throw new InvalidDataException(T("WrongSize"));
        var dir = Directory.CreateDirectory(Path.Combine(home, "Updates", Guid.NewGuid().ToString("N")));
        string path = Path.Combine(dir.FullName, item.FileName);
        try
        {
            await using var input = await response.Content.ReadAsStreamAsync(token);
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[65536];
            long total = 0;
            int n, last = -1;
            while ((n = await input.ReadAsync(buffer, token)) > 0)
            {
                total += n;
                if (total > item.Size) throw new InvalidDataException(T("SetupLarge"));
                sha.AppendData(buffer, 0, n);
                await file.WriteAsync(buffer.AsMemory(0, n), token);
                int percent = (int)(100 * total / item.Size);
                if (last != percent) progress?.Report(last = percent);
            }
            if (total != item.Size || Convert.ToHexStringLower(sha.GetHashAndReset()) != item.Sha256)
                throw new InvalidDataException(T("SetupHash"));
            return path;
        }
        catch
        {
            File.Delete(path);
            dir.Delete();
            throw;
        }
    }

    internal static FileStream VerifySetup(string path, AppRelease item)
    {
        // Keep a read lock until Windows has opened this exact file as a process.
        var locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (item.Expires <= DateTimeOffset.UtcNow || locked.Length != item.Size ||
                Convert.ToHexStringLower(SHA256.HashData(locked)) != item.Sha256)
                throw new InvalidDataException(T("Expired"));
            if (!Authenticode.Trusted(path))
                throw new InvalidDataException(T("WindowsSignature"));
            var info = FileVersionInfo.GetVersionInfo(path);
            if ($"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}" != item.Version ||
                info.FileDescription?.TrimEnd() != "Sektor0815 SC Launcher Setup")
                throw new InvalidDataException(T("WrongInstaller"));
            return locked;
        }
        catch { locked.Dispose(); throw; }
    }

    internal static void StartSetup(string path)
    {
        var info = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)! };
        foreach (var arg in new[] { "/SP-", "/SILENT", "/NORESTART", "/SEKTORUPDATE=1",
            "/DIR=" + Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory) })
            info.ArgumentList.Add(arg);
        using var setup = Process.Start(info) ?? throw new IOException(T("SetupStart"));
    }

    internal void CleanOldSetups()
    {
        string baseDir = Path.Combine(home, "Updates");
        if (!Directory.Exists(baseDir) || File.GetAttributes(baseDir).HasFlag(FileAttributes.ReparsePoint)) return;
        foreach (var dir in new DirectoryInfo(baseDir).EnumerateDirectories())
        {
            if (!Guid.TryParseExact(dir.Name, "N", out _) || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            foreach (var file in dir.EnumerateFiles("Sektor-Launcher-Setup-*-x64.exe"))
                if (file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1)) file.Delete();
            if (!dir.EnumerateFileSystemInfos().Any()) dir.Delete();
        }
    }
}

internal static class Authenticode
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfoData
    {
        public uint Size;
        [MarshalAs(UnmanagedType.LPWStr)] public string Path;
        public IntPtr Handle, Subject;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public uint Size;
        public IntPtr Policy, Client;
        public uint UI, Revocation, Choice;
        public IntPtr File;
        public uint Action;
        public IntPtr State, URL;
        public uint Flags, Context;
        public IntPtr SignatureSettings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
    internal static bool Trusted(string path)
    {
        var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
        var file = new FileInfoData { Size = (uint)Marshal.SizeOf<FileInfoData>(), Path = path };
        var ptr = Marshal.AllocHGlobal((int)file.Size);
        try
        {
            Marshal.StructureToPtr(file, ptr, false);
            var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), File = ptr,
                UI = 2, Choice = 1, Flags = 0x80 }; // WTD_UI_NONE, WTD_CHOICE_FILE, check chain except root
            try { return WinVerifyTrust(new IntPtr(-1), ref action, ref data) == 0; }
            finally { Marshal.DestroyStructure<FileInfoData>(ptr); }
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }
}
