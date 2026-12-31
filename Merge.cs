using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sektor;

internal sealed partial class Updates
{
    internal record PatchHeader(string Build, string Language, string Version, string BaseSha256,
        string MergedSha256, int Count, string MenuSuffix);

    static bool Digest(string? value) => Regex.IsMatch(value ?? "", @"\A[0-9a-f]{64}\z");

    (PatchHeader header, string changes) ReadPatch(byte[] bytes, string build)
    {
        const string prefix = ";Sektor0815-v2 ";
        var text = GameFiles.Decode(bytes);
        int start = text.IndexOf("\r\n;", StringComparison.Ordinal);
        if (!text.StartsWith(prefix, StringComparison.Ordinal) || start != prefix.Length + 88)
            throw new InvalidDataException(T("BadPackage"));
        int end = text.IndexOf("\r\n", start + 3, StringComparison.Ordinal);
        if (end < 0 || end > 4096) throw new InvalidDataException(T("BadPackage"));
        Span<byte> signature = stackalloc byte[64];
        using var ecdsa = ECDsa.Create();
        using var key = new StreamReader(typeof(Updates).Assembly.GetManifestResourceStream("Sektor.UpdateKey")!);
        ecdsa.ImportSubjectPublicKeyInfo(testPublicKey ?? Convert.FromBase64String(key.ReadToEnd()), out _);
        if (!Convert.TryFromBase64String(text[prefix.Length..start], signature, out int used) || used != 64 ||
            !ecdsa.VerifyData(Encoding.UTF8.GetBytes(text[(start + 2)..]), signature, HashAlgorithmName.SHA256))
            throw new InvalidDataException(T("BadSignature"));
        var h = JsonSerializer.Deserialize<PatchHeader>(text[(start + 3)..end], Json);
        if (h == null || h.Language is not ("pl" or "de") || h.Build != build ||
            !Digest(h.BaseSha256) || !Digest(h.MergedSha256) || h.Count < 0 || h.MenuSuffix == null ||
            h.MenuSuffix.IndexOfAny(['\r', '\n', '\0']) >= 0 ||
            !DateTime.TryParseExact(h.Version, Release.Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new InvalidDataException(T("BadPackage"));
        return (h, text[(end + 2)..]);
    }

    // A standalone download carries its own signature, even when the player is offline.
    Feed OpenPatch(string build, string path, CancellationToken token)
    {
        using var file = File.OpenRead(path);
        if (file.Length is < 1 or > MaxZip) throw new InvalidDataException(T("FileLarge"));
        byte[] bytes;
        string? filename = null;
        if (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            if (zip.Entries.Count != 2 || zip.GetEntry("README.txt") == null ||
                (zip.GetEntry("global-pl.ini") ?? zip.GetEntry("global-de.ini")) is not { } entry ||
                entry.Length is < 1 or > MaxIni) throw new InvalidDataException(T("BadPackage"));
            filename = entry.FullName;
            bytes = EntryBytes(entry, (int)entry.Length, token);
        }
        else
        {
            if (file.Length > MaxIni) throw new InvalidDataException(T("FileLarge"));
            bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
        }
        var (h, _) = ReadPatch(bytes, build);
        if (filename != null && filename != $"global-{h.Language}.ini") throw new InvalidDataException(T("BadPackage"));
        Package pkg = new(GameFiles.Hash(bytes), bytes.Length, null, h.BaseSha256, h.MergedSha256);
        return new(new(2, "LIVE", build, h.Version, new() { [h.Language] = pkg }), Path.GetDirectoryName(Path.GetFullPath(path)), bytes);
    }

    static Dictionary<string, string> ParseRows(string data, bool original, CancellationToken token)
    {
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var range in data.AsSpan().Split('\n'))
        {
            token.ThrowIfCancellationRequested();
            var line = data.AsSpan()[range].TrimEnd('\r');
            if (line.IsEmpty || (original && line[0] == ';')) continue;
            int separator = line.IndexOf('=');
            if (line[0] == ';' || separator < 1 || line.ContainsAny('\0','\r') ||
                !rows.TryAdd(line[..separator].ToString(), line[(separator + 1)..].ToString()))
                throw new InvalidDataException(T("BadLanguage"));
        }
        return rows;
    }

    byte[] Merge(byte[] patch, string lang, Release index, string live, CancellationToken token)
    {
        var pkg = index.Files[lang];
        var (h, changes) = ReadPatch(patch, index.Build);
        if (h.Language != lang || h.Version != index.Version || h.BaseSha256 != pkg.BaseSha256 || h.MergedSha256 != pkg.MergedSha256)
            throw new InvalidDataException(T("BadPackage"));
        var english = EnglishSource.Load(live, index.Build, token);
        if (GameFiles.Hash(Encoding.UTF8.GetBytes(english)) != h.BaseSha256) throw new InvalidDataException(T("BaseMismatch"));
        return Combine(h, changes, english, token);
    }

    internal static byte[] Combine(PatchHeader header, string changes, string english, CancellationToken token)
    {
        const string menu = "Frontend_PU_Version,P";
        var original = ParseRows(english, true, token);
        var edits = ParseRows(changes, false, token);
        if (original.Count == 0 || edits.Count != header.Count || edits.ContainsKey(menu))
            throw new InvalidDataException(T("BadLanguage"));
        using var output = new MemoryStream();
        using (var writer = new StreamWriter(output, new UTF8Encoding(true, true), 65536, true))
        {
            writer.NewLine = "\r\n";
            foreach (var (name, value) in original)
            {
                token.ThrowIfCancellationRequested();
                writer.Write(name);
                writer.Write('=');
                writer.Write(edits.Remove(name, out var translation) ? translation : value);
                if (name == menu) writer.Write(header.MenuSuffix);
                writer.WriteLine();
                if (output.Length > MaxIni) throw new InvalidDataException(T("FileLarge"));
            }
        }
        var bytes = output.ToArray();
        if (edits.Count != 0 || bytes.Length > MaxIni || GameFiles.Hash(bytes) != header.MergedSha256)
            throw new InvalidDataException(T("Checksum"));
        return bytes;
    }
}
