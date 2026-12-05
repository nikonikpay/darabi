using System.Diagnostics; using System.IO.Compression; using System.Text.Json;
using Mazesta.Diagnostics.Benchmarks; using Mazesta.Persistence.Updates;

// The shop's release tool. Two commands:
//   keygen --out <folder>            a new signing key pair: the private key to a file there (never into the repository), the public key printed
//   site   --key <private.pem> --out <site folder> [--app <published app folder>] [--notes-fa <file>] [--notes-en <file>] [--desk <published staff program folder>] [--desk-notes-fa <file>]
//          [--runs <Data or runs folder>]... [--archive <folder>]
//          gathers the run logs into the archive (each run once, by its id; upload sends them to the site, which builds the lists), zips the app if
//          given (otherwise keeps the release the folder already offers) and writes update.json with its signature. The site folder is then
//          uploaded as it is, to /mazesta/ on the site.
//   upload --dir <site folder> --key-file <file> [--site <api>] [--archive <folder>]
//          sends that folder to the site through its Mazesta Connect plugin, and the archive's runs into the plugin's database (its lists are the only ones) (the release key from the plugin's settings page, kept in a file
//          outside the repository).
return args.FirstOrDefault() switch
{
    "keygen" => KeyGen(Opt(args, "--out") ?? throw Usage()),
    "site" => Site(args),
    "upload" => await Upload(args),
    _ => throw Usage(),
};

static int KeyGen(string folder)
{
    Directory.CreateDirectory(folder);
    string file = Path.Combine(folder, "mazesta-update-private.pem");
    if (File.Exists(file)) { Console.Error.WriteLine($"{file} exists; not overwritten (a new key would make every installed copy refuse the next update)."); return 1; }
    var (priv, pub) = UpdateSigning.NewKey();
    File.WriteAllText(file, priv);
    Console.WriteLine($"Private key: {file}  (keep it, and a copy of it, outside the repository)");
    Console.WriteLine($"Public key (src/Mazesta.App/UpdateKey.cs): {pub}");
    return 0;
}

static int Site(string[] args)
{
    string key = File.ReadAllText(Opt(args, "--key") ?? throw Usage());
    string outDir = Path.GetFullPath(Opt(args, "--out") ?? throw Usage());
    string archive = Path.GetFullPath(Opt(args, "--archive") ?? Path.Combine(outDir, "..", "bench-archive"));
    Directory.CreateDirectory(outDir);

    // 1. The runs, gathered into the archive: each copy's run logs may be brought in again and again, a run is added once.
    var known = BenchmarkRunLog.ReadFolder(archive).Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
    int added = 0;
    // The shop's marks (featured, overclocked) come along with the runs; for a run marked on more than one copy, the latest mark wins.
    string marksFile = Path.Combine(archive, BenchmarkMarks.FileName);
    var markSets = new List<IReadOnlyDictionary<string, BenchmarkMark>> { BenchmarkMarks.Read(marksFile) };
    foreach (var from in Opts(args, "--runs"))
    {
        string folder = Directory.Exists(Path.Combine(from, "benchmarks", "runs")) ? Path.Combine(from, "benchmarks", "runs") : from;
        markSets.Add(BenchmarkMarks.Read(Path.Combine(folder, BenchmarkMarks.FileName)));
        foreach (var run in BenchmarkRunLog.ReadFolder(folder).Where(r => known.Add(r.Id)))
        {
            Directory.CreateDirectory(archive);
            File.AppendAllText(Path.Combine(archive, $"{run.At.UtcDateTime:yyyy-MM}.jsonl"), JsonSerializer.Serialize(run, Json) + "\n");
            added++;
        }
    }
    var all = BenchmarkRunLog.ReadFolder(archive).ToList();
    var marks = BenchmarkMarks.Merge(markSets);
    if (marks.Count > 0) { Directory.CreateDirectory(archive); File.WriteAllText(marksFile, JsonSerializer.Serialize(marks, Json)); }
    Console.WriteLine($"Archive {archive}: {added} new runs, {all.Count} in all; {marks.Values.Count(m => m.Featured)} featured");

    // 2. No comparison lists here any more: the site's plugin builds them from the runs it holds (upload sends it the archive), and the apps read those.
    //    A folder from before is emptied, so the manifest names no lists and the copies drop the old signed ones.
    string db = Path.Combine(outDir, "benchdb");
    if (Directory.Exists(db)) Directory.Delete(db, true);

    // 3. The releases: the app's and the staff program's. Each is a new zip when its folder is given, otherwise the one update.json already offers.
    string manifestFile = Path.Combine(outDir, UpdateManifest.FileName);
    var before = File.Exists(manifestFile) ? UpdateManifest.Parse(File.ReadAllBytes(manifestFile)) : null;
    AppRelease? Kept(AppRelease? r)
    {
        if (r is not null && !File.Exists(Path.Combine(outDir, r.File))) { Console.Error.WriteLine($"{r.File} is missing; the manifest offers no such release."); return null; }
        return r;
    }
    AppRelease Pack(string folder, string exeName, string prefix, string? notesFa, string? notesEn)
    {
        string exe = Path.Combine(folder, exeName);
        string version = FileVersionInfo.GetVersionInfo(exe).FileVersion is { } v && Version.TryParse(v, out var parsed) ? parsed.ToString(3) : throw new InvalidOperationException($"No version in {exe}");
        // Only installed copies fetch this (update.json names it); new users get the installer or the exe, so a version in the name costs no download link.
        string zipName = $"{prefix}-{version}.zip", zip = Path.Combine(outDir, zipName);
        File.Delete(zip);
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(folder, file).Replace('\\', '/');
                if (rel.StartsWith("Data/", StringComparison.OrdinalIgnoreCase)) continue;   // the owner's settings and reports never ship
                z.CreateEntryFromFile(file, rel, CompressionLevel.Optimal);
            }
        // earlier releases of this program (and, for the app, the names before MazestaUpdate); the other program's zip stays
        foreach (var old in Directory.EnumerateFiles(outDir, "Mazesta*.zip").Where(f => Path.GetFileName(f) != zipName && (Path.GetFileName(f).StartsWith("MazestaDeskUpdate-", StringComparison.Ordinal) == (prefix == "MazestaDeskUpdate")))) File.Delete(old);
        var r = new AppRelease(version, zipName, new FileInfo(zip).Length, UpdateSigning.Sha256(zip), DateTimeOffset.UtcNow, notesFa is null ? null : File.ReadAllText(notesFa).Trim(), notesEn is null ? null : File.ReadAllText(notesEn).Trim());
        Console.WriteLine($"Release {version}: {zipName}, {r.Size / 1048576.0:0.0} MB");
        return r;
    }
    var release = Opt(args, "--app") is { } appDir ? Pack(appDir, UpdateInstaller.ExeName, "MazestaUpdate", Opt(args, "--notes-fa"), Opt(args, "--notes-en")) : Kept(before?.App);
    var desk = Opt(args, "--desk") is { } deskDir ? Pack(deskDir, "MazestaDesk.exe", "MazestaDeskUpdate", Opt(args, "--desk-notes-fa"), null) : Kept(before?.Desk);

    // 4. The manifest and its signature, checked once more the way the app will check it.
    var data = new List<UpdateFile>();
    var manifest = new UpdateManifest(UpdateManifest.CurrentFormat, DateTimeOffset.UtcNow, release, data, desk);
    var bytes = manifest.ToBytes();
    string sig = UpdateSigning.Sign(bytes, key);
    File.WriteAllBytes(manifestFile, bytes);
    File.WriteAllText(Path.Combine(outDir, UpdateManifest.SignatureName), sig);
    UpdateManifest.Parse(bytes);
    Console.WriteLine($"Signed {manifestFile}: {(release is null ? "no release" : "release " + release.Version)}, staff program {(desk is null ? "none" : desk.Version)}. Upload the folder's contents to /mazesta/ on the site.");
    return 0;
}

// Sends the signed folder to the site through its Mazesta Connect plugin, which writes it to /mazesta/: every file in pieces (a host's upload
// limit is often a few megabytes), each checked there against its size and SHA-256 before anything is put in place; update.json and its
// signature go in last.
static async Task<int> Upload(string[] args)
{
    string dir = Path.GetFullPath(Opt(args, "--dir") ?? throw Usage());
    var api = new Uri((Opt(args, "--site") ?? "https://www.dfmrendering.com/wp-json/mazesta/v1/").TrimEnd('/') + "/");
    string key = File.ReadAllText(Opt(args, "--key-file") ?? throw Usage()).Trim();
    var manifest = UpdateManifest.Parse(File.ReadAllBytes(Path.Combine(dir, UpdateManifest.FileName)));
    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
    http.DefaultRequestHeaders.TryAddWithoutValidation(SiteClient.KeyHeader, key);
    http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "MazestaRelease/1.0");

    var files = new List<string>();
    // Always sent, so a damaged or stale copy on the site is replaced.
    if (manifest.App is { } app) files.Add(app.File);
    if (manifest.Desk is { } desk) files.Add(desk.File);
    files.AddRange(manifest.Data.Select(d => d.File));
    files.Add(UpdateManifest.FileName); files.Add(UpdateManifest.SignatureName);

    const int Piece = 2 * 1024 * 1024;
    var sent = new List<object>();
    foreach (var name in files)
    {
        string path = Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar)); long size = new FileInfo(path).Length, offset = 0;
        await using var src = File.OpenRead(path); var buffer = new byte[Piece];
        for (int tries = 0; offset < size;)
        {
            src.Position = offset; int n = await src.ReadAtLeastAsync(buffer, (int)Math.Min(Piece, size - offset), throwOnEndOfStream: false);
            using var body = new ByteArrayContent(buffer, 0, n); body.Headers.ContentType = new("application/octet-stream");
            using var res = await http.PostAsync(new Uri(api, $"release/chunk?name={Uri.EscapeDataString(name)}&offset={offset}"), body);
            string text = await res.Content.ReadAsStringAsync();
            long? have = null; try { have = JsonDocument.Parse(text).RootElement.TryGetProperty("have", out var h) ? h.GetInt64() : null; } catch (JsonException) { }
            if (res.IsSuccessStatusCode && have == offset + n) { offset += n; tries = 0; Console.Write($"\r{name}: {offset * 100 / size}%   "); continue; }
            // The site holds a different length than expected (a piece was lost or doubled on the way): carry on from what it has.
            if ((int)res.StatusCode == 409 && have is { } h2 && ++tries <= 5) { offset = Math.Min(h2, size); continue; }
            Console.Error.WriteLine($"\n{name}: the site answered {(int)res.StatusCode}: {text[..Math.Min(300, text.Length)]}"); return 1;
        }
        Console.WriteLine();
        sent.Add(new { name, size, sha256 = UpdateSigning.Sha256(path) });
    }
    // The archive's runs (and the shop's marks) into the plugin's database, from which it builds the only comparison lists; it takes each run once, by its id.
    if (Opt(args, "--archive") is { } archive && Directory.Exists(archive))
    {
        var runs = BenchmarkRunLog.ReadFolder(archive).ToList();
        var marks = BenchmarkMarks.Read(Path.Combine(archive, BenchmarkMarks.FileName));
        var higher = runs.Select(r => r.Benchmark).Distinct().ToDictionary(b => b, b => BenchmarkRecords.Headline(b)?.HigherIsBetter ?? true);
        int added = 0, known = 0, refused = 0;
        foreach (var batch in runs.Count == 0 ? [[]] : runs.Chunk(SiteClient.RunsPerRequest).ToArray())
        {
            string json = "{\"runs\":[" + string.Join(",", batch.Select(BenchmarkPeers.WriteRun)) + "],\"higher\":" + JsonSerializer.Serialize(higher) + (marks.Count > 0 ? ",\"marks\":" + BenchmarkPeers.WriteMarks(marks) : "") + "}";
            using var res = await http.PostAsync(new Uri(api, "bench/runs"), new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
            string text = await res.Content.ReadAsStringAsync();
            if (!res.IsSuccessStatusCode) { Console.Error.WriteLine($"Benchmark runs refused ({(int)res.StatusCode}): {text[..Math.Min(300, text.Length)]}"); return 1; }
            using var d = JsonDocument.Parse(text); var r = d.RootElement;
            added += r.GetProperty("added").GetInt32(); known += r.GetProperty("known").GetInt32(); refused += r.GetProperty("rejected").GetInt32();
        }
        Console.WriteLine($"Benchmark runs to the site: {added} new, {known} it had, {refused} refused ({runs.Count} in the archive).");
    }
    using var commit = await http.PostAsync(new Uri(api, "release/commit"), new StringContent(JsonSerializer.Serialize(new { files = sent }), System.Text.Encoding.UTF8, "application/json"));
    string answer = await commit.Content.ReadAsStringAsync();
    if (!commit.IsSuccessStatusCode) { Console.Error.WriteLine($"The site did not put the files in place ({(int)commit.StatusCode}): {answer[..Math.Min(300, answer.Length)]}"); return 1; }
    Console.WriteLine($"On the site: {(manifest.App is null ? "no release" : "release " + manifest.App.Version)}, {manifest.Data.Count} lists. Check {new Uri(new Uri(api.GetLeftPart(UriPartial.Authority)), "/mazesta/update.json")}");
    return 0;
}

static string? Opt(string[] args, string name) => Opts(args, name).LastOrDefault();
static IEnumerable<string> Opts(string[] args, string name) { for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) yield return args[i + 1]; }
static ArgumentException Usage() => new("usage: mazesta-release keygen --out <folder> | site --key <pem> --out <folder> [--app <folder>] [--notes-fa <file>] [--notes-en <file>] [--desk <folder>] [--desk-notes-fa <file>] [--runs <folder>]... [--archive <folder>] | upload --dir <site folder> --key-file <release key file> [--site <api address>] [--archive <folder>]");

internal static partial class Program
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
}
