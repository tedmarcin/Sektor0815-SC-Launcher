using System.Globalization;
using System.Net;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sektor;

internal record Archive(string Name, string Sha256, int Size);
internal record Package(string Sha256, int Size, Archive? Zip = null, string? BaseSha256 = null, string? MergedSha256 = null);
internal record Release(int Schema, string Channel, string Build, string Version, Dictionary<string, Package> Files)
{
    internal const string Stamp = "yyyyMMddHHmmssfff";
    internal string Label => DateTime.ParseExact(Version, Stamp, CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal).ToLocalTime().ToString("g", Ui.Culture);
}
internal record Feed(Release Index, string? Folder, byte[]? Manual = null);
internal record Receipt(string Version, string Hash);
internal enum State { Original, Missing, Existing, Install, Update, Current, LocalNewer, Changed }
internal record Selection(State State, string? Hash, Receipt? Receipt)
{
    internal bool CanInstall => State is State.Install or State.Update;
    internal bool CanStart => State == State.Original || Hash != null;
}

internal sealed partial class Updates(HttpClient http, string home, byte[]? testPublicKey = null)
{
    internal static readonly Version Installed = typeof(Updates).Assembly.GetName().Version!;
    const int MaxIni = 48 * 1024 * 1024;
    const int MaxZip = MaxIni + 1024 * 1024;
    internal const string Raw = "https://raw.githubusercontent.com/tedmarcin/";
    internal const string Releases = "https://github.com/tedmarcin/";
    const string Translations = "Sektor0815-SC-Translations";
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    static string Base(string build) => Regex.IsMatch(build, @"\A[0-9]{1,14}\z")
        ? $"{Raw}{Translations}/main/versions/LIVE/{build}" : throw new InvalidDataException(T("BuildMissing"));
    static string Asset(Release index, Archive archive) =>
        $"{Releases}{Translations}/releases/download/live-{index.Build}-{index.Version}/{archive.Name}";

    // HttpClient has automatic redirects disabled. Only release downloads can move to the GitHub CDN.
    async Task<HttpResponseMessage> Open(string url, CancellationToken token)
    {
        bool asset = url.StartsWith(Releases, StringComparison.Ordinal);
        Uri uri = new(url);
        for (int hop = 0; ; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.CacheControl = new() { NoCache = true };
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if (!asset || hop >= 3 || response.StatusCode is not (HttpStatusCode.Redirect or
                    HttpStatusCode.MovedPermanently or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or
                    HttpStatusCode.PermanentRedirect) || response.Headers.Location is not { IsAbsoluteUri: true } next ||
                    next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo.Length != 0 ||
                    next.IdnHost is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new HttpRequestException($"HTTP {(int)response.StatusCode}", null, response.StatusCode);
                uri = next;
            }
        }
    }

    async Task<byte[]> Read(string url, int limit, CancellationToken token)
    {
        using var response = await Open(url, token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException(T("FileLarge"));
        await using var input = await response.Content.ReadAsStreamAsync(token);
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int n;
        while ((n = await input.ReadAsync(chunk, token)) > 0)
        {
            if (buffer.Length + n > limit) throw new InvalidDataException(T("DownloadLarge"));
            buffer.Write(chunk, 0, n);
        }
        return buffer.ToArray();
    }
    internal async Task<byte[]> SignedIndex(string url, CancellationToken token)
    {
        var index = Read(url + ".json", 65536, token);
        var signature = Read(url + ".sig", 256, token);
        await Task.WhenAll(index, signature);
        using var ecdsa = ECDsa.Create();
        using var embedded = new StreamReader(typeof(Updates).Assembly.GetManifestResourceStream("Sektor.UpdateKey")!);
        ecdsa.ImportSubjectPublicKeyInfo(testPublicKey ?? Convert.FromBase64String(embedded.ReadToEnd()), out _);
        var sig = new byte[64];
        if (!Convert.TryFromBase64String(System.Text.Encoding.ASCII.GetString(await signature), sig, out int used) ||
            used != sig.Length || !ecdsa.VerifyData(await index, sig, HashAlgorithmName.SHA256))
            throw new InvalidDataException(T("BadSignature"));
        return await index;
    }

    public async Task<Feed> Check(string build, string? file, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        string endpoint = Base(build);
        if (file != null && Path.GetExtension(file).ToLowerInvariant() is ".zip" or ".ini")
            return await Task.Run(() => OpenPatch(build, file, timeout.Token), timeout.Token);
        if (file != null && new FileInfo(file).Length > 65536) throw new InvalidDataException(T("FileLarge"));
        var bytes = file == null ? await SignedIndex(endpoint, timeout.Token) :
            await File.ReadAllBytesAsync(file, timeout.Token);
        var index = JsonSerializer.Deserialize<Release>(bytes, Json);
        if (index is not { Schema: 1 or 2, Channel: "LIVE", Files: { Count: >= 1 and <= 2 } } || index.Build != build ||
            !DateTime.TryParseExact(index.Version, Release.Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new InvalidDataException(T("NoIndex"));
        static bool ValidHash(string? value) => Regex.IsMatch(value ?? "", @"\A[0-9a-f]{64}\z");
        foreach (var (language, pkg) in index.Files)
        {
            if (language is not ("de" or "pl") || pkg is not { Size: > 0 and <= MaxIni } || !ValidHash(pkg.Sha256))
                throw new InvalidDataException(T("BadPackage"));
            if (index.Schema == 2 && (!Digest(pkg.BaseSha256) || !Digest(pkg.MergedSha256)) ||
                index.Schema == 1 && (pkg.BaseSha256 != null || pkg.MergedSha256 != null))
                throw new InvalidDataException(T("BadPackage"));
            // Local imports still use the original hash-named INI, including exports predating ZIP support.
            if (file == null && (pkg.Zip is not { Size: > 0 and <= MaxZip } zip || !ValidHash(zip.Sha256) ||
                zip.Name != $"sektor-live-{build}-{language}-{index.Version}.zip"))
                throw new InvalidDataException(T("BadPackage"));
        }
        return new(index, file == null ? null : Path.GetDirectoryName(Path.GetFullPath(file)));
    }
    string Record(string live, string build, string lang) => Path.Combine(home, "Stand",
        GameFiles.Hash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(live).ToUpperInvariant()))[..16], build, lang + ".json");
    public Selection Inspect(string live, string build, string lang, Feed? feed)
    {
        if (lang == "en") return new(State.Original, null, null);
        string? hash = GameFiles.FileHash(GameFiles.Ini(live, lang));
        Receipt? saved = null;
        try { saved = JsonSerializer.Deserialize<Receipt>(File.ReadAllBytes(Record(live, build, lang))); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        var state = hash == null ? State.Missing : State.Existing;
        if (feed != null && build == feed.Index.Build && feed.Index.Files.TryGetValue(lang, out var pkg))
        {
            if (hash != null && hash == (pkg.MergedSha256 ?? pkg.Sha256)) state = State.Current;
            else if (hash == null) state = State.Install;
            else if (saved != null && string.CompareOrdinal(saved.Version, feed.Index.Version) > 0) state = State.LocalNewer;
            else if (saved != null && saved.Hash != hash && saved.Version == feed.Index.Version) state = State.Changed;
            else state = State.Update;
        }
        return new(state, hash, saved);
    }
    static byte[] Unpack(byte[] compressed, Package pkg, string lang, CancellationToken token)
    {
        var info = pkg.Zip!;
        if (compressed.Length != info.Size || GameFiles.Hash(compressed) != info.Sha256)
            throw new InvalidDataException(T("Checksum"));
        token.ThrowIfCancellationRequested();
        using var zip = new ZipArchive(new MemoryStream(compressed, writable: false), ZipArchiveMode.Read);
        string name = pkg.MergedSha256 != null ? $"global-{lang}.ini" : $"data/Localization/{GameFiles.Code(lang)}/global.ini";
        // Never extract paths from the archive. Only read the expected language into a bounded buffer.
        if (zip.Entries.Count is < 1 or > 2 || zip.GetEntry(name) is not { } entry ||
            entry.Length != pkg.Size || (zip.Entries.Count == 2 && zip.GetEntry("README.txt") == null))
            throw new InvalidDataException(T("BadPackage"));
        return EntryBytes(entry, pkg.Size, token);
    }

    static byte[] EntryBytes(ZipArchiveEntry entry, int size, CancellationToken token)
    {
        using var input = entry.Open();
        var result = new byte[size];
        int offset = 0;
        while (offset < result.Length)
        {
            token.ThrowIfCancellationRequested();
            int read = input.Read(result, offset, Math.Min(65536, result.Length - offset));
            if (read == 0) throw new InvalidDataException(T("Checksum"));
            offset += read;
        }
        if (input.ReadByte() != -1) throw new InvalidDataException(T("Checksum"));
        return result;
    }

    public async Task Install(string live, string lang, Feed feed, Selection seen, CancellationToken cancel, bool backup = true)
    {
        var index = feed.Index;
        if (!seen.CanInstall || lang is not ("de" or "pl")) throw new InvalidOperationException(T("NoUpdate"));
        GameFiles.CheckReady(live, index.Build);
        var pkg = index.Files[lang];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        byte[] bytes;
        if (feed.Manual != null) bytes = feed.Manual;
        else if (feed.Folder != null)
        {
            string path = Path.Combine(feed.Folder, lang, pkg.Sha256 + ".ini");
            if (new FileInfo(path).Length != pkg.Size) throw new InvalidDataException(T("Checksum"));
            bytes = await File.ReadAllBytesAsync(path, timeout.Token).ConfigureAwait(false);
        }
        else
        {
            var archive = pkg.Zip ?? throw new InvalidDataException(T("BadPackage"));
            var compressed = await Read(Asset(index, archive), archive.Size, timeout.Token).ConfigureAwait(false);
            bytes = await Task.Run(() => Unpack(compressed, pkg, lang, timeout.Token), timeout.Token).ConfigureAwait(false);
        }
        if (bytes.Length != pkg.Size || GameFiles.Hash(bytes) != pkg.Sha256)
            throw new InvalidDataException(T("Checksum"));
        if (index.Schema == 2)
            bytes = await Task.Run(() => Merge(bytes, lang, index, live, timeout.Token), timeout.Token).ConfigureAwait(false);
        var installedHash = pkg.MergedSha256 ?? pkg.Sha256;
        string ini = GameFiles.Decode(bytes);
        if (ini.Contains('\0') || !ini.Contains('=') || ini.TrimStart().StartsWith('<'))
            throw new InvalidDataException(T("BadLanguage"));
        string target = GameFiles.Ini(live, lang);
        byte[]? old = File.Exists(target) ? await File.ReadAllBytesAsync(target, timeout.Token).ConfigureAwait(false) : null;
        if ((old == null ? null : GameFiles.Hash(old)) != seen.Hash) throw new IOException(T("LanguageChanged"));
        timeout.Token.ThrowIfCancellationRequested();
        GameFiles.CheckReady(live, index.Build);
        GameFiles.WriteGameFile(live, target, old, bytes, home, backup);
        try
        {
            if (GameFiles.FileHash(target) != installedHash) throw new IOException(T("WriteFailed"));
            GameFiles.Atomic(Record(live, index.Build, lang), JsonSerializer.SerializeToUtf8Bytes(new Receipt(index.Version, installedHash)));
        }
        catch
        {
            // A failed receipt must not leave an unrecorded update. Preserve any concurrent external edit.
            if (GameFiles.FileHash(target) == installedHash)
            {
                if (old == null) File.Delete(target);
                else GameFiles.Atomic(target, old);
            }
            throw;
        }
    }
}
