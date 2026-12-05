using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

// Offline English-Arabic / Arabic-English data for VidLingo Dictionary.
// Reads the same dictionary pack VidLingo uses (dict.db: words / forms / arrev),
// one word at a time, so nothing big is held in memory.
public static class VidPack
{
    static SqliteConnection _c;
    static readonly object _lock = new object();
    public static bool Available { get; private set; }
    public static string DbPath { get; private set; }
    public static string LastError { get; private set; }

    public static string DataDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VidLingoDictionary"); }
    }

    public static IEnumerable<string> Candidates()
    {
        yield return Path.Combine(DataDir, "dicts", "dict.db");
        yield return Path.Combine(DataDir, "dict.db");
        yield return Path.Combine(DataDir, "packs", "dict", "dict.db");
        yield return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dicts", "dict.db");
        // the shared packs folder both VidLingo apps read
        string shared = null;
        try { shared = Packs.Root; } catch { }
        if (!string.IsNullOrEmpty(shared))
        {
            string[] subs = new string[0];
            try { subs = Directory.GetDirectories(shared); } catch { }
            foreach (var d in subs) yield return Path.Combine(d, "dict.db");
        }
        // reuse the pack if VidLingo itself already installed it
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VidLingo", "packs", "dict", "dict.db");
    }

    /// <summary>True when a dictionary data file is on disk, even if it could not be opened.</summary>
    public static bool DataOnDisk()
    {
        foreach (var p in Candidates())
        {
            try { if (File.Exists(p)) return true; } catch { }
        }
        return false;
    }

    public static void Init()
    {
        lock (_lock)
        {
            if (_c != null) return;
            foreach (var p in Candidates())
            {
                try
                {
                    if (!File.Exists(p)) continue;
                    var c = new SqliteConnection("Data Source=" + p + ";Mode=ReadOnly");
                    c.Open();
                    _c = c;
                    DbPath = p;
                    Available = true;
                    return;
                }
                catch (Exception ex) { LastError = ex.Message; }
            }
            Available = false;
        }
    }

    public static void Reopen()
    {
        lock (_lock)
        {
            try { if (_c != null) _c.Dispose(); } catch { }
            _c = null; Available = false; DbPath = null;
        }
        Init();
    }

    static string Key(string s)
    {
        s = (s ?? "").Trim().ToLowerInvariant().Replace('\u2019', '\'');
        s = s.Trim('\'', '"', '-', '.', ',', '!', '?', ';', ':', '(', ')', '[', ']', '\u201c', '\u201d');
        if (s.EndsWith("'s")) s = s.Substring(0, s.Length - 2);
        else if (s.EndsWith("s'")) s = s.Substring(0, s.Length - 1);
        return s;
    }

    static string Blob(string w)
    {
        try
        {
            using (var cmd = _c.CreateCommand())
            {
                cmd.CommandText = "SELECT j FROM words WHERE w=$w";
                cmd.Parameters.AddWithValue("$w", w);
                var o = cmd.ExecuteScalar() as byte[];
                if (o == null) return null;
                using (var ms = new MemoryStream(o))
                {
                    ms.ReadByte(); ms.ReadByte();               // zlib header
                    using (var z = new DeflateStream(ms, CompressionMode.Decompress))
                    using (var sr = new StreamReader(z, Encoding.UTF8))
                        return sr.ReadToEnd();
                }
            }
        }
        catch (Exception ex) { LastError = ex.Message; return null; }
    }

    static string LemmaOf(string form)
    {
        try
        {
            using (var cmd = _c.CreateCommand())
            {
                cmd.CommandText = "SELECT lemma FROM forms WHERE f=$f";
                cmd.Parameters.AddWithValue("$f", form);
                var o = cmd.ExecuteScalar();
                return o as string;
            }
        }
        catch { return null; }
    }

    static void Strs(JsonElement e, string name, List<string> into)
    {
        if (e.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var s in arr.EnumerateArray()) into.Add(s.GetString() ?? "");
    }

    // One list of labels per gloss, in the same order as "g".
    static void TagLists(JsonElement e, string name, List<List<string>> into)
    {
        if (!e.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array) return;
        foreach (var a in arr.EnumerateArray())
        {
            var one = new List<string>();
            if (a.ValueKind == JsonValueKind.Array)
                foreach (var s in a.EnumerateArray()) one.Add(s.GetString() ?? "");
            into.Add(one);
        }
    }

    // One readable block per part of speech, in the order VidLingo shows it.
    internal static string Format(string json)
    {
        var sb = new StringBuilder();
        using (var doc = JsonDocument.Parse(json))
        {
            var root = doc.RootElement;
            string ipa = root.TryGetProperty("i", out var i) ? (i.GetString() ?? "") : "";
            if (ipa.Length > 0) sb.Append("/").Append(ipa.Trim('/')).Append("/\n");
            if (root.TryGetProperty("p", out var p) && p.ValueKind == JsonValueKind.Array)
            {
                foreach (var b in p.EnumerateArray())
                {
                    var pos = b.TryGetProperty("t", out var t) ? (t.GetString() ?? "") : "";
                    var ar = new List<string>(); var gl = new List<string>(); var ex = new List<string>();
                    var syn = new List<string>(); var ant = new List<string>(); var forms = new List<string>();
                    var gt = new List<List<string>>();
                    Strs(b, "r", ar); Strs(b, "g", gl); Strs(b, "e", ex);
                    Strs(b, "s", syn); Strs(b, "n", ant); Strs(b, "f", forms);
                    TagLists(b, "gt", gt);
                    if (sb.Length > 0) sb.Append('\n');
                    if (pos.Length > 0) sb.Append(pos).Append('\n');
                    if (ar.Count > 0) sb.Append(string.Join("، ", ar.Take(6))).Append('\n');
                    // A sense Wiktionary marks archaic, obsolete or figurative stays in the pack
                    // but goes behind "more senses" instead of into the definition list.
                    var clean = new List<string>();
                    var marked = new List<KeyValuePair<string, string>>();
                    for (int k = 0; k < gl.Count; k++)
                    {
                        var tags = k < gt.Count ? gt[k] : null;
                        if (tags != null && tags.Count > 0)
                        {
                            if (marked.Count < 4) marked.Add(new KeyValuePair<string, string>(tags[0], gl[k]));
                        }
                        else if (clean.Count < 3) clean.Add(gl[k]);
                    }
                    // Never leave the line blank: if every sense carried a label, show the first one.
                    if (clean.Count == 0 && marked.Count > 0)
                    {
                        clean.Add(marked[0].Value);
                        marked.RemoveAt(0);
                    }
                    foreach (var g in clean) sb.Append("- ").Append(g).Append('\n');
                    foreach (var m in marked) sb.Append("- [").Append(m.Key).Append("] ").Append(m.Value).Append('\n');
                    if (ex.Count > 0) sb.Append("ex: ").Append(ex[0]).Append('\n');
                    if (syn.Count > 0) sb.Append("syn: ").Append(string.Join(", ", syn.Take(6))).Append('\n');
                    if (ant.Count > 0) sb.Append("ant: ").Append(string.Join(", ", ant.Take(6))).Append('\n');
                    if (forms.Count > 0) sb.Append("forms: ").Append(string.Join(", ", forms.Take(8))).Append('\n');
                }
            }
            if (root.TryGetProperty("x", out var x) && x.ValueKind == JsonValueKind.Array)
            {
                int n = 0;
                foreach (var pr in x.EnumerateArray())
                {
                    if (n++ >= 3) break;
                    sb.Append("\n").Append(pr[0].GetString()).Append(" - ").Append(pr[1].GetString());
                }
            }
        }
        return sb.ToString().Trim();
    }

    static Entry Make(string head, string json, bool arabic)
    {
        var text = Format(json);
        if (string.IsNullOrWhiteSpace(text)) return null;
        var e = new Entry { Dict = arabic ? "VidLingo AR-EN" : "VidLingo EN-AR", Head = head, Text = text };
        try
        {
            using (var doc = JsonDocument.Parse(json))
                if (doc.RootElement.TryGetProperty("h", out var h) && h.ValueKind == JsonValueKind.Array)
                    foreach (var part in h.EnumerateArray())
                    {
                        var v = part.GetString();
                        if (!string.IsNullOrEmpty(v)) e.Syllables.Add(v);
                    }
        }
        catch { }
        return e;
    }

    // Exact word (or its lemma) in the offline pack.
    public static List<Entry> Find(string word)
    {
        var list = new List<Entry>();
        Init();
        if (!Available) return list;
        lock (_lock)
        {
            var s = Key(word);
            if (s.Length == 0) return list;
            try
            {
                var lemma = LemmaOf(s);
                var json = lemma != null ? Blob(lemma) : null;
                var head = lemma;
                if (json == null) { json = Blob(s); head = s; }
                var e = json != null ? Make(head, json, false) : null;
                if (e != null) list.Add(e);

                // Arabic headword: look the word up in the reverse index
                if (list.Count == 0 && Util.IsArabic(word))
                {
                    foreach (var w in FromArabic(word, 3))
                    {
                        var j = Blob(w);
                        var ae = j != null ? Make(w, j, true) : null;
                        if (ae != null) list.Add(ae);
                    }
                }
            }
            catch (Exception ex) { LastError = ex.Message; }
        }
        return list;
    }

    // Prefix suggestions: English words, or Arabic words via the reverse index.
    public static List<string> PrefixWords(string q, int n)
    {
        var list = new List<string>();
        Init();
        if (!Available) return list;
        q = (q ?? "").Trim();
        if (q.Length == 0) return list;
        lock (_lock)
        {
            try
            {
                if (Util.IsArabic(q))
                {
                    var a = Util.Norm(q);
                    using (var cmd = _c.CreateCommand())
                    {
                        cmd.CommandText = "SELECT a FROM arrev WHERE a>=$a AND a<$b ORDER BY length(a), a LIMIT $n";
                        cmd.Parameters.AddWithValue("$a", a);
                        cmd.Parameters.AddWithValue("$b", a + "\uffff");
                        cmd.Parameters.AddWithValue("$n", n);
                        using (var rd = cmd.ExecuteReader())
                            while (rd.Read()) { var v = rd.GetString(0); if (!list.Contains(v)) list.Add(v); }
                    }
                }
                else
                {
                    var w = Key(q);
                    using (var cmd = _c.CreateCommand())
                    {
                        cmd.CommandText = "SELECT w FROM words WHERE w>=$a AND w<$b ORDER BY length(w), w LIMIT $n";
                        cmd.Parameters.AddWithValue("$a", w);
                        cmd.Parameters.AddWithValue("$b", w + "\uffff");
                        cmd.Parameters.AddWithValue("$n", n);
                        using (var rd = cmd.ExecuteReader())
                            while (rd.Read()) { var v = rd.GetString(0); if (!list.Contains(v)) list.Add(v); }
                    }
                }
            }
            catch (Exception ex) { LastError = ex.Message; }
        }
        return list;
    }

    public static List<string> FromArabic(string ar, int limit)
    {
        var l = new List<string>();
        Init();
        if (!Available) return l;
        ar = Util.Norm(ar);
        if (ar.Length == 0) return l;
        lock (_lock)
        {
            try
            {
                using (var cmd = _c.CreateCommand())
                {
                    cmd.CommandText = "SELECT w, a=$a AS ex FROM arrev WHERE a>=$a AND a<$b ORDER BY ex DESC, length(a), length(w) LIMIT $n";
                    cmd.Parameters.AddWithValue("$a", ar);
                    cmd.Parameters.AddWithValue("$b", ar + "\uffff");
                    cmd.Parameters.AddWithValue("$n", limit * 3);
                    using (var rd = cmd.ExecuteReader())
                        while (rd.Read())
                        {
                            var w = rd.GetString(0);
                            if (!l.Contains(w)) l.Add(w);
                            if (l.Count >= limit) break;
                        }
                }
            }
            catch (Exception ex) { LastError = ex.Message; }
        }
        return l;
    }

    public static List<Entry> PrefixEntries(string q, int n)
    {
        var list = new List<Entry>();
        foreach (var w in PrefixWords(q, n))
        {
            var e = Find(w).FirstOrDefault();
            if (e != null) list.Add(e);
        }
        return list;
    }

    public static int CountWords()
    {
        Init();
        if (!Available) return 0;
        lock (_lock)
        {
            try
            {
                using (var cmd = _c.CreateCommand())
                {
                    cmd.CommandText = "SELECT count(*) FROM words";
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }
            }
            catch { return 0; }
        }
    }
}
