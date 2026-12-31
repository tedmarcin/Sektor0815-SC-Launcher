using System.Net;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

namespace Sektor;
internal static class Checks
{
    sealed class Server : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Files { get; } = new();
        public Dictionary<string, string> Redirects { get; } = new();
        public void AddSigned(string endpoint, byte[] data, ECDsa signer)
        {
            Files[endpoint + ".json"] = data;
            Files[endpoint + ".sig"] = Encoding.ASCII.GetBytes(Convert.ToBase64String(signer.SignData(data, HashAlgorithmName.SHA256)));
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            var key = req.RequestUri!.AbsoluteUri;
            token.ThrowIfCancellationRequested();
            Ensure(req.Method == HttpMethod.Get && req.RequestUri.Scheme == "https" &&
                req.RequestUri.IdnHost is "raw.githubusercontent.com" or "github.com" or "release-assets.githubusercontent.com", "Host");
            if (Redirects.TryGetValue(key, out string? redirect))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri(redirect) } });
            if (!Files.TryGetValue(key, out var bytes)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        }
    }
    static void Ensure(bool check, string text) { if (!check) throw new Exception(text); }
    static async Task Reject(Func<Task> action, string reason)
    {
        try { await action(); }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or InvalidDataException) { return; }
        throw new Exception(reason);
    }
    // Minimal ZIP64 fixture in the isolated test directory. Never write to the source installation.
    static void ArchiveFixture(string live, string english)
    {
        byte[] raw = Encoding.UTF8.GetBytes(english);
        byte[] name = Encoding.UTF8.GetBytes(@"Data\Localization\english\global.ini");
        using var output = new BinaryWriter(File.Create(Path.Combine(live, "Data.p4k")));
        output.Write(0x04034b50); output.Write(new byte[22]); output.Write((ushort)name.Length);
        output.Write((ushort)0); output.Write(name); output.Write(raw);
        long start = output.BaseStream.Position;
        output.Write(0x02014b50); output.Write(new byte[16]); output.Write(uint.MaxValue); output.Write(uint.MaxValue);
        output.Write((ushort)name.Length); output.Write((ushort)28); output.Write(new byte[10]); output.Write(uint.MaxValue);
        output.Write(name); output.Write((ushort)1); output.Write((ushort)24);
        output.Write((long)raw.Length); output.Write((long)raw.Length); output.Write(0L);
        long end = output.BaseStream.Position;
        output.Write(0x06064b50); output.Write(new byte[36]); output.Write(end - start); output.Write(start);
        output.Write(0x07064b50); output.Write(0); output.Write(end); output.Write(1);
        output.Write(0x06054b50); output.Write(new byte[18]);
    }

    public static async Task Run(string log, string? export, string? staged)
    {
        var root = Path.Combine(Path.GetDirectoryName(log)!, Guid.NewGuid().ToString("N"));
        void Ok(string msg) => File.AppendAllText(log, "OK · " + msg + Environment.NewLine);
        const string build = "12345678";
        var live = Path.Combine(root, "LIVE");
        var paths = new Locations(live, Path.Combine(root, GameFiles.Exe));
        Directory.CreateDirectory(Path.Combine(live, "Bin64"));
        Ensure(Program.DataHome(root) == Path.Combine(root, "Sektor0815"), "new settings");
        string previous = Directory.CreateDirectory(Path.Combine(root, "Orbita0815")).FullName;
        Ensure(Program.DataHome(root) == previous, "existing settings");
        Ui.Validate();
        foreach (var code in Ui.Languages)
        {
            Ui.Select(code, root);
            Ensure(Ui.ReadLanguage(root) == code && !File.Exists(GameFiles.Cfg(live)), "independent UI language");
            Ensure(T("AppOffer", "2.0.0").Contains("2.0.0") && !T("Start").Contains('{'), "translated format");
        }
        Ui.Select("en");
        Ok("English, German, Polish · matching locale keys, placeholders and independent UI settings");
        Ok("New and existing profiles");
        File.WriteAllText(Path.Combine(live, "Bin64", "StarCitizen.exe"), "");
        File.WriteAllText(paths.Rsi, "");
        File.WriteAllText(Path.Combine(live, "Data.p4k"), "");
        var manifest = Path.Combine(live, "build_manifest.id");
        File.WriteAllText(manifest, """{"Data":{"RequestedP4ChangeNum":"12345678"}}""");
        Ensure(GameFiles.Resolve(root) == live && GameFiles.TryBuild(live) == build && GameFiles.IsRsi(paths.Rsi), "paths");
        Ensure(GameFiles.Resolve(Path.Combine(live,"Bin64","StarCitizen.exe")) == live,"exe path");
        var cfg = GameFiles.Cfg(live);
        const string raw = "g_languageAudio = english\r\ng_language = german_(germany)  ; text\r\nother=123\r\n";
        File.WriteAllText(cfg, raw, new UTF8Encoding(true));
        Ensure(GameFiles.Current(live)=="de","de");
        Ensure(GameFiles.Configure("g_language = english\n"u8.ToArray(),"en").SequenceEqual("g_language = english\n"u8.ToArray()), "no unnecessary change");
        var server = new Server(); using var http = new HttpClient(server);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var updater = new Updates(http, root, key.ExportSubjectPublicKeyInfo());
#if STORE
        Ensure(typeof(Updates).Assembly.GetType("Sektor.AppRelease") == null, "Store build contains a setup updater");
        Ok("Microsoft Store · standalone updater excluded");
#else
        await Reject(() => updater.CheckApp(default), "app offline");
        var bytes = "no executable"u8.ToArray();
        byte[] App(string v, int days = 1) => JsonSerializer.SerializeToUtf8Bytes(new {
            schema = 1, channel = "windows-x64", version = v, size = bytes.Length, sha256 = GameFiles.Hash(bytes),
            expires = DateTimeOffset.UtcNow.AddDays(days), notes = "Test"
        });
        foreach (var old in new[] {"1.0.0", Updates.Installed.ToString(3)})
        {
            server.AddSigned(Updates.AppFeed, App(old), key);
            Ensure(await updater.CheckApp(default) == null, "rollback");
        }
        server.AddSigned(Updates.AppFeed, App("1.2.0", -1), key);
        await Reject(() => updater.CheckApp(default), "expired app release");
        server.AddSigned(Updates.AppFeed, App("../example"), key);
        await Reject(() => updater.CheckApp(default), "version format");
        server.AddSigned(Updates.AppFeed, App("9.0.0"), key);
        await Reject(() => new Updates(http, root).CheckApp(default), "wrong signing key");
        var offer = await updater.CheckApp(default) ?? throw new Exception("missing update");
        var translated = offer with { LocalizedNotes = new() { ["pl"] = "Próba", ["de"] = "Beispiel" } };
        Ensure(offer.NoteFor("de") == offer.Notes && translated.NoteFor("pl") == "Próba" &&
            translated.NoteFor("de") == "Beispiel" && translated.NoteFor("en") == offer.Notes, "release notes");
        Ensure(offer.Url == "https://github.com/tedmarcin/Sektor0815-SC-Launcher/releases/download/v9.0.0/Sektor-Launcher-Setup-9.0.0-x64.exe" &&
            Updates.AppFeed == "https://raw.githubusercontent.com/tedmarcin/Sektor0815-SC-Launcher/main/versions/windows-x64", "Sektor update URLs");
        server.Files[Updates.AppFeed + ".json"][3] ^= 1;
        await Reject(() => updater.CheckApp(default), "tampered app index");
        server.Files[offer.Url] = new byte[bytes.Length + 1];
        await Reject(() => updater.DownloadApp(offer, null, default), "oversized setup");
        server.Files[offer.Url] = new byte[bytes.Length];
        await Reject(() => updater.DownloadApp(offer, null, default), "setup hash");
        server.Redirects[offer.Url] = "https://release-assets.githubusercontent.com/setup";
        server.Files[server.Redirects[offer.Url]] = bytes;
        var downloaded = await updater.DownloadApp(offer, null, default);
        Ensure(File.ReadAllBytes(downloaded).SequenceEqual(bytes), "setup download");
        await Reject(() => { using var f = Updates.VerifySetup(downloaded, offer); return Task.CompletedTask; }, "untrusted setup");
        File.WriteAllBytes(downloaded, [1]);
        await Reject(() => { using var f = Updates.VerifySetup(downloaded, offer); return Task.CompletedTask; }, "setup replaced");
        Ok("Launcher update · signature, expiry, rollback, download, tampering and unsigned installer rejection");
#endif
        await Reject(() => updater.Check(build, null, default), "offline");
        Ensure(updater.Inspect(live, build, "en", null).CanStart && !updater.Inspect(live, build, "pl", null).CanStart, "offline selection");
        Ok("LIVE path, RSI executable, original English and offline launch");
        byte[] ini = Encoding.UTF8.GetBytes("a=Zażółć gęślą jaźń\r\n");
        var sha = GameFiles.Hash(ini);
        const string stamp = "20261221123000123";
        const string endpoint = "https://raw.githubusercontent.com/tedmarcin/Sektor0815-SC-Translations/main/versions/LIVE/" + build;
        const string zipName = $"sektor-live-{build}-pl-{stamp}.zip";
        const string url = $"https://github.com/tedmarcin/Sektor0815-SC-Translations/releases/download/live-{build}-{stamp}/{zipName}";
        const string cdn = "https://release-assets.githubusercontent.com/example?key=123";
        const string expected = "data/Localization/polish_(poland)/global.ini";
        byte[] Pack(string path, byte[] contents, string? extra = null)
        {
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            {
                using (var entry = zip.CreateEntry(path).Open()) entry.Write(contents);
                zip.CreateEntry(extra ?? "README.txt");
            }
            return buffer.ToArray();
        }
        byte[] package = Pack(expected, ini);
        void Publish(byte[] payload, string id = build, string name = zipName)
        {
            var archive = new Archive(name, GameFiles.Hash(payload), payload.Length);
            var data = new Release(1, "LIVE", id, stamp, new() { ["pl"] = new(sha, ini.Length, archive) });
            server.AddSigned(endpoint, JsonSerializer.SerializeToUtf8Bytes(data, new JsonSerializerOptions(JsonSerializerDefaults.Web)), key);
            server.Files[cdn] = payload;
        }
        Publish(package, "999");
        await Reject(() => updater.Check(build, null, default), "wrong build");
        Publish(package, name: "../file.zip");
        await Reject(() => updater.Check(build, null, default), "invalid filename");
        Publish(package);
        await Reject(() => new Updates(http, root).Check(build, null, default), "untrusted translation source");
        server.Redirects[endpoint + ".json"] = cdn;
        await Reject(() => updater.Check(build, null, default), "index redirect");
        server.Redirects.Remove(endpoint + ".json");
        var feed = await updater.Check(build, null, default);
        string file = GameFiles.Ini(live, "pl");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "a=Alt");
        var before = updater.Inspect(live, build, "pl", feed);
        Ensure(before.State == State.Update, "local");
        foreach (var bad in new[] { "https://example.org/file", "http://release-assets.githubusercontent.com/test",
            "https://release-assets.githubusercontent.com:1234/file", "https://github.com/file" })
        {
            server.Redirects[url] = bad;
            await Reject(() => updater.Install(live, "pl", feed, before, default), "redirect accepted");
        }
        server.Redirects[url] = cdn;
        server.Redirects[cdn] = cdn;
        await Reject(() => updater.Install(live, "pl", feed, before, default), "redirect loop");
        server.Redirects.Remove(cdn);
        server.Files[cdn] = new byte[package.Length];
        await Reject(() => updater.Install(live, "pl", feed, before, default), "bad zip hash");
        foreach (var invalid in new[] { new byte[12], Pack("../global.ini", ini), Pack(expected, ini, expected),
            Pack(expected, ini, "start.exe"), Pack(expected, new byte[ini.Length]), Pack(expected, new byte[ini.Length+1]) })
        {
            Publish(invalid);
            var badFeed = await updater.Check(build, null, default);
            await Reject(() => updater.Install(live, "pl", badFeed, before, default), "unsafe package");
        }
        Publish(package);
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            try { await updater.Install(live, "pl", feed, before, cancel.Token); throw new Exception("cancel"); }
            catch (OperationCanceledException) { }
        }
        Ensure(File.ReadAllText(file) == "a=Alt" && !Directory.Exists(Path.Combine(root, "Sicherungen")), "rejected download changed local files");
        Ok("GitHub · exact build and tag, restricted redirects, cancellation, ZIP layout, size and both SHA-256 checks");
        string blockedHome = Directory.CreateDirectory(Path.Combine(root, "blocked")).FullName;
        File.WriteAllText(Path.Combine(blockedHome, "Stand"), "block receipt directory");
        var blocked = new Updates(http, blockedHome, key.ExportSubjectPublicKeyInfo());
        await Reject(() => blocked.Install(live, "pl", feed, before, default), "receipt failure");
        Ensure(File.ReadAllText(file) == "a=Alt", "restore previous language on receipt failure");
        var noBackup = new Updates(http, Path.Combine(root, "no-backup"), key.ExportSubjectPublicKeyInfo());
        string blockedBackups = Path.Combine(root, "no-backup", "Sicherungen");
        Directory.CreateDirectory(Path.GetDirectoryName(blockedBackups)!);
        File.WriteAllText(blockedBackups, "block backup directory");
        await Reject(() => noBackup.Install(live, "pl", feed, before, default), "backup failure");
        Ensure(File.ReadAllText(file) == "a=Alt", "backup failure must abort before replacing the file");
        await Reject(() => blocked.Install(live, "pl", feed, before, default, backup: false), "receipt failure without backup");
        Ensure(File.ReadAllText(file) == "a=Alt" &&
            Directory.GetFiles(Path.Combine(blockedHome, "Sicherungen"), "global.ini", SearchOption.AllDirectories).Length == 1,
            "rollback without a second backup");
        await noBackup.Install(live, "pl", feed, before, default, backup: false);
        Ensure(noBackup.Inspect(live, build, "pl", feed).State == State.Current && File.Exists(blockedBackups),
            "explicit update without a backup");
        Ok("Backup on by default, failed backup prevents replacement, opt-out and rollback with either choice");
        File.WriteAllText(file,"a=Extern");
        await Reject(()=>updater.Install(live,"pl",feed,before,default),"race");
        await updater.Install(live,"pl",feed,updater.Inspect(live,build,"pl",feed),default);
        Ensure(updater.Inspect(live,build,"pl",feed).State==State.Current && File.ReadAllText(cfg)==raw,"current");
        Ensure(Directory.GetFiles(Path.Combine(root,"Sicherungen"),"global.ini",SearchOption.AllDirectories).Any(s=>File.ReadAllText(s)=="a=Extern"),"backup");
        var older = feed with { Index = feed.Index with { Version = "20260101000000000",
            Files = new() { ["pl"] = new Package(new string('0',64), 5) } } };
        Ensure(updater.Inspect(live,build,"pl",older).State == State.LocalNewer, "older translation blocked");
        Ensure(updater.Inspect(live,build,"pl",null).CanStart, "offline with installed file");
        Ok("Simulated download, wrong build, SHA-256, concurrent changes and backup");
        bool called=false;
        GameFiles.Start(paths,build,"pl",root,path=>{called=path==paths.Rsi;});
        Ensure(Directory.GetFiles(Path.Combine(root, "Sicherungen"), "user.cfg", SearchOption.AllDirectories)
            .Any(s => File.ReadAllText(s) == raw), "configuration backup remains mandatory");
        Ensure(called && GameFiles.Current(live)=="pl" && File.ReadAllText(cfg)==raw.Replace("german_(germany)","polish_(poland)") &&
            File.ReadAllBytes(cfg).AsSpan().StartsWith(Encoding.UTF8.Preamble),"PL and BOM");
        await Reject(()=> { GameFiles.Start(paths,build,"en",root,_=>throw new IOException()); return Task.CompletedTask; },"launch failed");
        Ensure(GameFiles.Current(live)=="pl","rollback");
        GameFiles.Start(paths,build,"en",root,_=>{});
        Ensure(GameFiles.Current(live)=="en" && File.Exists(file),"English leaves INI");
        Ok("PL, DE, EN, BOM, comments and audio preserved, simulated RSI handoff and rollback");
        const string englishMini = "a=Drink\nb=Door\nc=Price=10\n";
        byte[] merged = [.. Encoding.UTF8.Preamble, .. "a=Wypij\r\nb=Door\r\nc=Price=10\r\n"u8];
        var header = new Updates.PatchHeader(build, "pl", stamp, GameFiles.Hash(Encoding.UTF8.GetBytes(englishMini)),
            GameFiles.Hash(merged), 1, "");
        string meta = JsonSerializer.Serialize(header, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        byte[] payload = Encoding.UTF8.GetBytes(";" + meta + "\r\na=Wypij\r\n");
        var sig = Convert.ToBase64String(key.SignData(payload, HashAlgorithmName.SHA256));
        byte[] partial = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes($";Sektor0815-v2 {sig}\r\n"), .. payload];
        string local = Path.Combine(root, "manual.ini");
        File.WriteAllBytes(local, partial);
        var manual = await updater.Check(build, local, default);
        await Reject(() => updater.Check("999", local, default), "manual build");
        partial[^4] ^= 1;
        File.WriteAllBytes(local, partial);
        await Reject(() => updater.Check(build, local, default), "manual signature");
        var previousIni = File.ReadAllBytes(file);
        var localChoice = updater.Inspect(live, build, "pl", manual);
        ArchiveFixture(live, "a=Changed\n");
        await Reject(() => updater.Install(live, "pl", manual, localChoice, default), "different English base");
        Ensure(File.ReadAllBytes(file).SequenceEqual(previousIni), "mismatch wrote INI");
        ArchiveFixture(live, englishMini);
        Ensure(EnglishSource.Load(live, build, default) == englishMini, "test P4K");
        await Reject(() => Task.FromResult(Updates.Combine(header, "a=Wypij\na=Wypij\n", englishMini, default)), "duplicate");
        await Reject(() => Task.FromResult(Updates.Combine(header, "other=Wypij\n", englishMini, default)), "unknown key");
        await Reject(() => Task.FromResult(Updates.Combine(header, "a=Other\n", englishMini, default)), "bad merged hash");
        await updater.Install(live, "pl", manual, localChoice, default);
        Ensure(File.ReadAllBytes(file).SequenceEqual(merged) && updater.Inspect(live,build,"pl",manual).State == State.Current,
            "merged output and receipt");
        File.WriteAllText(file,"a=Changed");
        Ensure(updater.Inspect(live,build,"pl",manual).State == State.Changed, "merged edit protection");
        Ok("Signed partial INI, local English fallback, invalid build/base/signature, missing and duplicate keys, merged receipt and edits");
        if(export != null)
        {
            string target=Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(export)))!;
            File.WriteAllText(manifest,JsonSerializer.Serialize(new{Data=new{RequestedP4ChangeNum=target}}));
            var installer = new Updates(http, root);
            var source=await installer.Check(target,Path.GetFullPath(export),default);
            string? english = null;
            if (source.Index.Schema == 2)
            {
                string origin = Environment.GetEnvironmentVariable("SEKTOR_TEST_LIVE") ?? throw new Exception("Set SEKTOR_TEST_LIVE for a real partial export.");
                Ensure(GameFiles.TryBuild(origin) == target, "different local LIVE build");
                english = EnglishSource.Load(origin, target, default);
                ArchiveFixture(live, english);
                Ok("Read installed Data.p4k read-only and prepared isolated archive");
                if (staged != null)
                {
                    foreach (var (language, pkg) in source.Index.Files)
                    {
                        foreach (var name in new[] { $"global-{language}.ini", pkg.Zip!.Name })
                        {
                            var direct = await installer.Check(target, Path.Combine(staged, "assets", name), default);
                            var selected = installer.Inspect(live, target, language, direct);
                            Ensure(selected.CanInstall, "manual installation");
                            await installer.Install(live, language, direct, selected, default);
                            Ensure(GameFiles.FileHash(GameFiles.Ini(live, language)) == pkg.MergedSha256, "manual merged file");
                            File.Delete(GameFiles.Ini(live, language));
                        }
                    }
                    Ok("Both standalone ZIPs and INIs verified and merged offline");
                }
            }
            foreach (var code in new[] { "de", "pl" })
            {
                var choice = installer.Inspect(live, target, code, source);
                if (choice.CanInstall) await installer.Install(live, code, source, choice, default);
                Ensure(installer.Inspect(live, target, code, source).State == State.Current, "local " + code);
                // Keep the installed file for legacy exports without a ZIP.
                if (staged != null || source.Index.Files.Values.All(p => p.Zip != null))
                    File.Delete(GameFiles.Ini(live, code));
            }
            if (staged != null)
            {
                string prefix = Updates.Raw + "Sektor0815-SC-Translations/main/versions/LIVE/" + target;
                foreach (string ext in new[] { ".json", ".sig" })
                    server.Files[prefix + ext] = File.ReadAllBytes(Path.Combine(staged, "versions", "LIVE", target + ext));
                foreach (var (language, pkg) in source.Index.Files)
                {
                    var name = $"sektor-live-{target}-{language}-{source.Index.Version}.zip";
                    string link = Updates.Releases + $"Sektor0815-SC-Translations/releases/download/live-{target}-{source.Index.Version}/{name}";
                    server.Files[link] = File.ReadAllBytes(Path.Combine(staged, "assets", name));
                }
                var published = await new Updates(http, root).Check(target, null, default);
                Ensure(published.Index.Version == source.Index.Version, "staged index");
                source = published;
                Ok("Verified staged feed with embedded public key");
            }
            if (staged == null && source.Index.Files.Values.All(p => p.Zip != null))
            {
                foreach (var code in new[] { "pl", "de" })
                {
                    var pkg = source.Index.Files[code];
                    string name = $"sektor-live-{target}-{code}-{source.Index.Version}.zip";
                    Ensure(pkg.Zip?.Name == name, "signed export needs the expected ZIP");
                    string link = Updates.Releases + $"Sektor0815-SC-Translations/releases/download/live-{target}-{source.Index.Version}/{name}";
                    server.Files[link] = File.ReadAllBytes(Path.Combine(source.Folder!, "..", "..", "..", "Downloads", name));
                }
                server.AddSigned(Updates.Raw + "Sektor0815-SC-Translations/main/versions/LIVE/" + target, File.ReadAllBytes(export), key);
                source = await updater.Check(target, null, default);
            }
            foreach(string lang in new[] {"de","pl"})
            {
                var selected=installer.Inspect(live,target,lang,source);
                if (source.Folder != null && selected.State == State.Current) continue;
                Ensure(selected.CanInstall, "expected language installation");
                await installer.Install(live,lang,source,selected,default);
                Ensure(installer.Inspect(live,target,lang,source).State==State.Current,lang);
                if (english != null)
                {
                    static Dictionary<string,string> Rows(string text) => text.Split('\n')
                        .Where(s => s.Length > 0 && !s.StartsWith(';') && s.Contains('='))
                        .Select(s => s.TrimEnd('\r').Split('=', 2)).ToDictionary(x => x[0], x => x[1]);
                    var en = Rows(english);
                    var final = Rows(GameFiles.Decode(File.ReadAllBytes(GameFiles.Ini(live, lang))));
                    var patch = Rows(File.ReadAllText(Path.Combine(Path.GetDirectoryName(export)!,lang,source.Index.Files[lang].Sha256+".ini")));
                    Ensure(en.Keys.SequenceEqual(final.Keys), "full key set");
                    foreach (var (k, v) in en)
                        Ensure(k == "Frontend_PU_Version,P" ? final[k].StartsWith(v, StringComparison.Ordinal) && final[k].Contains("Sektor0815") :
                            final[k] == patch.GetValueOrDefault(k, v), "wrong merge output");
                    Ok($"{lang} · {final.Count} keys, {patch.Count} edits, all local English values and menu verified");
                }
            }
            foreach (string language in new[] { "de", "pl", "en" })
            {
                GameFiles.Start(paths, target, language, root, exe => Ensure(exe == paths.Rsi, "wrong RSI target"));
                Ensure(GameFiles.Current(live) == language && File.ReadAllText(cfg).Contains("g_languageAudio = english"), language);
            }
            Ok("DE → PL → EN on Translator export, audio unchanged");
            Ok("Sektor Translator → Launcher · both languages verified in isolated installation");
        }
    }
}
