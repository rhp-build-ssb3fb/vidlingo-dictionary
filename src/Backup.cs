using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>
/// One file that holds everything the app knows: every saved word with its state (the shared
/// store VidLingo and HoverDict read), the settings, the saved-words list, the search history
/// and the spaced-repetition data.
/// Restore merges instead of overwriting: a word keeps whichever copy was changed last, list
/// files are merged line by line, and nothing is ever deleted.
/// </summary>
public static class Backup
{
    public const int Format = 1;

    static JsonObject WordJson(SharedWord w)
    {
        return new JsonObject
        {
            ["word"] = w.Word ?? "",
            ["lang"] = string.IsNullOrEmpty(w.Lang) ? "en" : w.Lang,
            ["state"] = w.State ?? "",
            ["saved"] = w.Saved,
            ["added"] = w.Added,
            ["updated"] = w.Updated,
            ["ar"] = w.Ar ?? "",
            ["ipa"] = w.Ipa ?? "",
            ["pos"] = w.Pos ?? "",
            ["definition"] = w.Definition ?? "",
            ["source"] = w.Source ?? "",
            ["video_time"] = w.VideoTime,
            ["due"] = w.Due ?? "",
            ["interval"] = w.Interval,
            ["ease"] = w.Ease,
            ["reps"] = w.Reps,
            ["lapses"] = w.Lapses
        };
    }

    static string Str(JsonElement e, string name)
    {
        JsonElement v;
        if (!e.TryGetProperty(name, out v)) return "";
        return v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : v.ToString();
    }

    static long Lng(JsonElement e, string name)
    {
        JsonElement v;
        if (!e.TryGetProperty(name, out v)) return 0;
        if (v.ValueKind == JsonValueKind.Number) { long r; return v.TryGetInt64(out r) ? r : (long)v.GetDouble(); }
        if (v.ValueKind == JsonValueKind.String) { long r; return long.TryParse(v.GetString(), out r) ? r : 0; }
        return 0;
    }

    static double Dbl(JsonElement e, string name, double dflt)
    {
        JsonElement v;
        if (!e.TryGetProperty(name, out v)) return dflt;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        if (v.ValueKind == JsonValueKind.String) { double r; return double.TryParse(v.GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out r) ? r : dflt; }
        return dflt;
    }

    static bool Bool(JsonElement e, string name)
    {
        JsonElement v;
        if (!e.TryGetProperty(name, out v)) return false;
        if (v.ValueKind == JsonValueKind.True) return true;
        if (v.ValueKind == JsonValueKind.False) return false;
        if (v.ValueKind == JsonValueKind.String) { bool r; return bool.TryParse(v.GetString(), out r) && r; }
        return false;
    }

    static SharedWord ReadWord(JsonElement e)
    {
        var w = new SharedWord
        {
            Word = Str(e, "word"),
            Lang = Str(e, "lang"),
            State = Str(e, "state"),
            Saved = Bool(e, "saved"),
            Added = Lng(e, "added"),
            Updated = Lng(e, "updated"),
            Ar = Str(e, "ar"),
            Ipa = Str(e, "ipa"),
            Pos = Str(e, "pos"),
            Definition = Str(e, "definition"),
            Source = Str(e, "source"),
            VideoTime = Dbl(e, "video_time", 0),
            Due = Str(e, "due"),
            Interval = Dbl(e, "interval", 0),
            Ease = Dbl(e, "ease", 2.5),
            Reps = (int)Lng(e, "reps"),
            Lapses = (int)Lng(e, "lapses")
        };
        if (w.Lang.Length == 0) w.Lang = "en";
        return w;
    }

    /// <summary>Writes one backup file and returns how many words it carries.</summary>
    public static int Make(string path, Settings s)
    {
        var root = new JsonObject
        {
            ["format"] = Format,
            ["app"] = "VidLingo Dictionary",
            ["version"] = App.Ver,
            ["created"] = DateTimeOffset.Now.ToString("o")
        };
        int words = 0;
        var arr = new JsonArray();
        try
        {
            foreach (var w in SharedVocab.Load().Values.OrderBy(x => x.Word, StringComparer.OrdinalIgnoreCase)) { arr.Add(WordJson(w)); words++; }
        }
        catch { }
        root["words"] = arr;
        try { root["settings"] = JsonNode.Parse(JsonSerializer.Serialize(s)); } catch { }
        var files = new JsonObject();
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            foreach (var f in Directory.GetFiles(Settings.Dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(f);
                if (name.Equals("settings.json", StringComparison.OrdinalIgnoreCase)) continue;
                var ext = Path.GetExtension(name).ToLowerInvariant();
                if (ext != ".tsv" && ext != ".txt" && ext != ".csv") continue;
                try { files[name] = File.ReadAllText(f); } catch { }
            }
        }
        catch { }
        root["files"] = files;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        return words;
    }

    /// <summary>Merges a backup into the app. Returns a short human report.</summary>
    public static string Restore(string path, Settings target, out Settings restored)
    {
        restored = null;
        var sb = new StringBuilder();
        using (var doc = JsonDocument.Parse(File.ReadAllText(path)))
        {
            var root = doc.RootElement;
            JsonElement el;

            int added = 0, newer = 0, kept = 0;
            if (root.TryGetProperty("words", out el) && el.ValueKind == JsonValueKind.Array)
            {
                var all = SharedVocab.Load();
                foreach (var e in el.EnumerateArray())
                {
                    var w = ReadWord(e);
                    if (w.Word == null || w.Word.Trim().Length == 0) continue;
                    string k = SharedVocab.Key(w.Word, w.Lang);
                    SharedWord cur;
                    if (!all.TryGetValue(k, out cur)) { all[k] = w; added++; }
                    else if (w.Updated >= cur.Updated) { all[k] = w; newer++; }
                    else kept++;
                }
                SharedVocab.Save(all);
                sb.AppendLine("Words: " + added + " added, " + newer + " updated, " + kept + " already newer here.");
            }

            if (root.TryGetProperty("settings", out el) && el.ValueKind == JsonValueKind.Object)
            {
                try
                {
                    var s2 = JsonSerializer.Deserialize<Settings>(el.GetRawText());
                    if (s2 != null) { Copy(target, s2); target.Save(); restored = s2; sb.AppendLine("Settings restored."); }
                }
                catch (Exception ex) { sb.AppendLine("Settings could not be restored: " + ex.Message); }
            }

            if (root.TryGetProperty("files", out el) && el.ValueKind == JsonValueKind.Object)
            {
                int n = 0;
                try { Directory.CreateDirectory(Settings.Dir); } catch { }
                foreach (var p in el.EnumerateObject())
                {
                    var name = Path.GetFileName(p.Name ?? "");
                    if (name.Length == 0 || p.Value.ValueKind != JsonValueKind.String) continue;
                    var dest = Path.Combine(Settings.Dir, name);
                    try
                    {
                        var text = p.Value.GetString() ?? "";
                        if (!File.Exists(dest)) File.WriteAllText(dest, text, new UTF8Encoding(true));
                        else Merge(dest, text);
                        n++;
                    }
                    catch { }
                }
                sb.AppendLine("Lists restored: " + n + ".");
            }
        }
        return sb.ToString().Trim();
    }

    // Union of both files, keeping every existing line and appending the ones it lacks.
    static void Merge(string dest, string incoming)
    {
        try
        {
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lines = new List<string>();
            foreach (var l in File.ReadAllLines(dest))
            {
                var t = l.TrimStart('\uFEFF');
                if (t.Trim().Length == 0) continue;
                var key = t.Split('\t')[0].Trim();
                if (have.Add(key)) lines.Add(t);
            }
            bool grew = false;
            foreach (var l in incoming.Replace("\r\n", "\n").Split('\n'))
            {
                var t = l.TrimStart('\uFEFF');
                if (t.Trim().Length == 0) continue;
                var key = t.Split('\t')[0].Trim();
                if (have.Add(key)) { lines.Add(t); grew = true; }
            }
            if (grew) File.WriteAllLines(dest, lines, new UTF8Encoding(true));
        }
        catch { }
    }

    static void Copy(Settings to, Settings from)
    {
        foreach (var p in typeof(Settings).GetProperties())
        {
            if (!p.CanWrite) continue;
            try
            {
                var v = p.GetValue(from);
                if (v is List<string>) v = new List<string>((List<string>)v);
                p.SetValue(to, v);
            }
            catch { }
        }
    }
}
