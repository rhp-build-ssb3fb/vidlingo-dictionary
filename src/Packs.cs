using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

// Dictionary packs, in the format agreed with HoverDict:
//   <id>-<version>.zip  ->  manifest.json + <kind>.tsv.gz files (head, text, extra)
//   installed under %APPDATA%\VidLingoDictionaries\packs\<id>\
// Both VidLingo apps read that one folder, so a pack installed in one shows up in the other.
public class PackFile
{
    public string name { get; set; }
    public string kind { get; set; }
    public List<string> columns { get; set; }
}

public class PackManifest
{
    public int format { get; set; }
    public string id { get; set; }
    public string name { get; set; }
    public string version { get; set; }
    public string built { get; set; }
    public string licence { get; set; }
    public string licence_note { get; set; }
    public string source_url { get; set; }
    public string lang { get; set; }
    public bool optional { get; set; }
    public Dictionary<string, int> counts { get; set; }
    public List<PackFile> files { get; set; }
}

public class PackEntry
{
    public string id { get; set; }
    public string name { get; set; }
    public string version { get; set; }
    public long size { get; set; }
    public string sha256 { get; set; }
    public string url { get; set; }
    public string licence { get; set; }
    public string licence_note { get; set; }
    public string lang { get; set; }
    public List<string> kinds { get; set; }
}

public class InstalledPack
{
    public PackManifest Manifest;
    public string Dir;
    public string Id { get { return Manifest != null ? Manifest.id : Path.GetFileName(Dir); } }
    public string Version { get { return Manifest != null ? Manifest.version : ""; } }
    public string Name { get { return Manifest != null && !string.IsNullOrWhiteSpace(Manifest.name) ? Manifest.name : Id; } }
}

public static class Packs
{
    public static string Root
    {
        get
        {
            var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VidLingoDictionaries", "packs");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }
    }

    public const string CatalogUrl = "https://github.com/rhp-build-ssb3fb/hover-dict/releases/download/packs/index.json";

    public static List<InstalledPack> Installed()
    {
        var list = new List<InstalledPack>();
        try
        {
            foreach (var d in Directory.GetDirectories(Root))
            {
                var p = new InstalledPack { Dir = d };
                try
                {
                    var mf = Path.Combine(d, "manifest.json");
                    if (File.Exists(mf)) p.Manifest = JsonSerializer.Deserialize<PackManifest>(File.ReadAllText(mf));
                }
                catch { }
                list.Add(p);
            }
        }
        catch { }
        return list.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static PackManifest ReadManifest(string zip)
    {
        using (var z = ZipFile.OpenRead(zip))
        {
            ZipArchiveEntry e = null;
            foreach (var x in z.Entries) if (x.FullName.Equals("manifest.json", StringComparison.OrdinalIgnoreCase) || x.Name.Equals("manifest.json", StringComparison.OrdinalIgnoreCase)) { e = x; break; }
            if (e == null) throw new Exception("This zip has no manifest.json, so it is not a dictionary pack.");
            using (var s = e.Open())
            using (var r = new StreamReader(s, System.Text.Encoding.UTF8))
            {
                var m = JsonSerializer.Deserialize<PackManifest>(r.ReadToEnd());
                if (m == null || string.IsNullOrWhiteSpace(m.id)) throw new Exception("The pack manifest has no id.");
                return m;
            }
        }
    }

    // Extract to a temp folder, then rename into place (never half-written).
    public static InstalledPack InstallZip(string zip, IProgress<double> progress = null)
    {
        var m = ReadManifest(zip);
        var safe = new string(m.id.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.').ToArray());
        if (safe.Length == 0) throw new Exception("The pack id is not usable: " + m.id);
        var tmpRoot = Path.Combine(Path.GetTempPath(), "vldict-pack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpRoot);
        var tmp = Path.Combine(tmpRoot, safe);
        try
        {
            ZipFile.ExtractToDirectory(zip, tmp);
            var dest = Path.Combine(Root, safe);
            if (Directory.Exists(dest))
            {
                var old = Path.Combine(Path.GetTempPath(), "vldict-old-" + Guid.NewGuid().ToString("N"));
                try { Directory.Move(dest, old); } catch { }
                try { Directory.Move(tmp, dest); } catch (Exception ex) { throw new Exception("Could not replace the installed pack: " + ex.Message); }
                try { Directory.Delete(old, true); } catch { }
            }
            else
            {
                Directory.Move(tmp, dest);
            }
            progress?.Report(1.0);
            return new InstalledPack { Dir = Path.Combine(Root, safe), Manifest = m };
        }
        finally
        {
            try { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true); } catch { }
        }
    }

    public static void Remove(InstalledPack p)
    {
        if (p == null || string.IsNullOrWhiteSpace(p.Dir)) return;
        var full = Path.GetFullPath(p.Dir);
        if (!full.StartsWith(Path.GetFullPath(Root), StringComparison.OrdinalIgnoreCase)) throw new Exception("That folder is not inside the packs folder.");
        Directory.Delete(full, true);
    }

    public static List<PackEntry> Catalog()
    {
        try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288; } catch { }
        using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) })
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("VidLingoDictionary/" + App.Ver);
            var json = http.GetStringAsync(CatalogUrl).GetAwaiter().GetResult();
            var list = JsonSerializer.Deserialize<List<PackEntry>>(json);
            return list ?? new List<PackEntry>();
        }
    }

    public static void Download(PackEntry e, IProgress<double> progress, CancellationToken ct)
    {
        if (e == null || string.IsNullOrWhiteSpace(e.url)) throw new Exception("This catalog entry has no download address.");
        try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288; } catch { }
        var tmp = Path.Combine(Path.GetTempPath(), "vldict-" + Guid.NewGuid().ToString("N") + ".zip");
        using (var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan })
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("VidLingoDictionary/" + App.Ver);
            using (var resp = http.GetAsync(e.url, HttpCompletionOption.ResponseHeadersRead, ct).GetAwaiter().GetResult())
            {
                if (!resp.IsSuccessStatusCode) throw new Exception("The server answered " + (int)resp.StatusCode + " " + resp.ReasonPhrase);
                long total = resp.Content.Headers.ContentLength ?? (e.size > 0 ? e.size : 1);
                using (var src = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using (var dst = File.Create(tmp))
                {
                    var buf = new byte[81920]; long got = 0; int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        dst.Write(buf, 0, n); got += n;
                        progress?.Report(Math.Min(0.85, (double)got / Math.Max(1, total) * 0.85));
                    }
                }
            }
        }
        try
        {
            progress?.Report(0.9);
            InstallZip(tmp, progress);
        }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
    }

    public static bool IsNewer(string installed, string available)
    {
        Version a, b;
        if (!Version.TryParse((installed ?? "").Trim(), out a)) a = new Version(0, 0);
        if (!Version.TryParse((available ?? "").Trim(), out b)) b = new Version(0, 0);
        return b > a;
    }
}
