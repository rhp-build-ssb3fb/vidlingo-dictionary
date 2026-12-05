using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Small quality-of-life additions: typo hint, copy entry, random word, history navigation,
// restore the last search, and a global hotkey that brings the window up.
partial class MainWindow
{
    // ------------------------------------------------------------ global hotkey (Ctrl+Alt+D)
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    const int HotKeyId = 0x5A11;
    public const int HotKeyMessage = 0x0312;
    bool hotKeyTried;

    void InstallHotKey()
    {
        if (hotKeyTried) return;
        hotKeyTried = true;
        try
        {
            // Alt = 0x1, Ctrl = 0x2; D = 0x44
            if (!RegisterHotKey(Handle, HotKeyId, 0x1 | 0x2, 0x44))
                Program.CrashLog(null);   // nothing to report, just leaves a line in the log
        }
        catch (Exception ex) { Program.CrashLog(ex); }
    }

    void RemoveHotKey()
    {
        try { UnregisterHotKey(Handle, HotKeyId); } catch { }
    }

    void OnHotKey()
    {
        try
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            Select(0);
            box.Focus();
            box.SelectAll();
        }
        catch (Exception ex) { Program.CrashLog(ex); }
    }

    // ------------------------------------------------------------ typo tolerance
    /// <summary>When a search finds nothing, look for close spellings and offer them.</summary>
    void FuzzyHint(string word)
    {
        try
        {
            var near = FuzzyWords(word, 6);
            if (near.Count == 0) return;
            SetCount("no exact match - did you mean: " + string.Join(", ", near.Take(3)));
        }
        catch (Exception ex) { Program.CrashLog(ex); }
    }

    static int EditDistance(string a, string b, int stop)
    {
        if (a == null) a = "";
        if (b == null) b = "";
        if (Math.Abs(a.Length - b.Length) > stop) return stop + 1;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            int best = cur[0];
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                if (cur[j] < best) best = cur[j];
            }
            if (best > stop) return stop + 1;
            var t = prev; prev = cur; cur = t;
        }
        return prev[b.Length];
    }

    List<string> FuzzyWords(string word, int max)
    {
        var w = (word ?? "").Trim().ToLowerInvariant();
        if (w.Length < 3) return new List<string>();
        // candidates: words that start with the same first letter(s), then rank by edit distance
        var stem = w.Substring(0, Math.Min(3, w.Length));
        var cands = new List<string>();
        try { cands.AddRange(Dicts.PrefixWords(stem, 400)); } catch { }
        try { cands.AddRange(Dicts.PrefixWords(w.Substring(0, Math.Min(2, w.Length)), 400)); } catch { }
        int limit = w.Length <= 4 ? 1 : 2;
        var scored = new List<(string word, int d)>();
        foreach (var c in cands.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var lc = (c ?? "").ToLowerInvariant();
            if (lc.Length == 0 || lc == w) continue;
            int d = EditDistance(w, lc, limit);
            if (d <= limit) scored.Add((c, d));
        }
        return scored.OrderBy(x => x.d).ThenBy(x => Math.Abs(x.word.Length - w.Length)).ThenBy(x => x.word, StringComparer.OrdinalIgnoreCase)
                     .Select(x => x.word).Distinct(StringComparer.OrdinalIgnoreCase).Take(max).ToList();
    }

    // ------------------------------------------------------------ copy the entry
    void CopyEntry()
    {
        try
        {
            if (cur == null) { SetCount("nothing to copy yet"); return; }
            var sb = new StringBuilder();
            sb.AppendLine(string.IsNullOrEmpty(cur.Lemma) ? cur.Word : cur.Lemma);
            if (!string.IsNullOrEmpty(cur.Phonetic)) sb.AppendLine("/" + cur.Phonetic.Trim('/') + "/");
            if (!string.IsNullOrEmpty(cur.Translation)) sb.AppendLine(cur.Translation);
            foreach (var d in cur.Defs)
            {
                sb.Append("- ");
                if (!string.IsNullOrEmpty(d.Pos)) sb.Append("(" + d.Pos + ") ");
                sb.AppendLine(d.Text);
                if (!string.IsNullOrEmpty(d.Example)) sb.AppendLine("  " + d.Example);
            }
            foreach (var e in cur.Offline)
            {
                if (string.IsNullOrWhiteSpace(e.Text)) continue;
                sb.AppendLine(e.Text.Trim());
            }
            foreach (var kv in cur.Tr)
            {
                if (string.IsNullOrWhiteSpace(kv.Value)) continue;
                sb.AppendLine(kv.Key + ": " + kv.Value);
            }
            var text = sb.ToString().TrimEnd();
            if (text.Length == 0) { SetCount("nothing to copy for this word"); return; }
            Clipboard.SetText(text);
            SetCount("entry copied to the clipboard");
        }
        catch (Exception ex) { Program.CrashLog(ex); SetCount("could not copy"); }
    }

    // ------------------------------------------------------------ random word
    void RandomWord()
    {
        try
        {
            var words = new List<string>();
            try { words = Dicts.PrefixWords("", 0); } catch { }
            if (words.Count == 0)
            {
                // fall back to a few letters, so the button always does something
                var rndLetters = "abcdefghilmnoprstuw";
                var r = new Random();
                for (int i = 0; i < 6 && words.Count == 0; i++)
                    words = Dicts.PrefixWords(rndLetters[r.Next(rndLetters.Length)].ToString(), 200);
            }
            if (words.Count == 0) { SetCount("no dictionary loaded"); return; }
            var pick = words[new Random().Next(words.Count)];
            Select(0);
            box.Text = pick;
            DoSearch(false, true);
        }
        catch (Exception ex) { Program.CrashLog(ex); }
    }

    // ------------------------------------------------------------ import words
    /// <summary>Adds words from a CSV (word, definition) or a JSON list to the favourites, skipping duplicates.</summary>
    void ImportWords()
    {
        try
        {
            using (var d = new OpenFileDialog())
            {
                d.Filter = "Word list (*.csv;*.txt;*.json)|*.csv;*.txt;*.json|All files (*.*)|*.*";
                d.Title = "Import words into your favourites";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var added = 0; var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var lines = File.ReadAllLines(d.FileName);
                bool json = Path.GetExtension(d.FileName).Equals(".json", StringComparison.OrdinalIgnoreCase);
                var words = new List<string>();
                if (json)
                {
                    try
                    {
                        using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(d.FileName)))
                        {
                            if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
                                foreach (var e in doc.RootElement.EnumerateArray())
                                    words.Add(e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : (e.TryGetProperty("word", out var w) ? w.GetString() : ""));
                            else if (doc.RootElement.TryGetProperty("words", out var arr) && arr.ValueKind == System.Text.Json.JsonValueKind.Array)
                                foreach (var e in arr.EnumerateArray())
                                    words.Add(e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : (e.TryGetProperty("word", out var w) ? w.GetString() : ""));
                        }
                    }
                    catch (Exception ex) { Program.CrashLog(ex); SetCount("that JSON file could not be read"); return; }
                }
                else
                {
                    foreach (var line in lines)
                    {
                        var t0 = (line ?? "").Trim();
                        if (t0.Length == 0) continue;
                        var first = t0.Split(new[] { ',', ';', '\t' }, StringSplitOptions.None)[0].Trim().Trim('"');
                        if (first.Length == 0) continue;
                        if (first.Equals("word", StringComparison.OrdinalIgnoreCase) || first.Equals("english", StringComparison.OrdinalIgnoreCase)) continue;
                        words.Add(first);
                    }
                }
                foreach (var w in words)
                {
                    var word = (w ?? "").Trim();
                    if (word.Length == 0 || !seen.Add(word)) continue;
                    try
                    {
                        SharedVocab.Update(word, "en", sw => { sw.Saved = true; if (string.IsNullOrEmpty(sw.State)) sw.State = "known"; sw.Added = SharedVocab.NowMs(); });
                        added++;
                    }
                    catch (Exception ex) { Program.CrashLog(ex); }
                }
                Select(4);
                SetCount(added == 0 ? "nothing new to import" : added + " words added to your favourites");
            }
        }
        catch (Exception ex) { Program.CrashLog(ex); SetCount("import failed: " + ex.Message); }
    }

    // ------------------------------------------------------------ word of the day
    /// <summary>The same word all day, changing at midnight, so it is something to come back to.</summary>
    string PickWordOfDay()
    {
        try
        {
            var day = DateTime.Now.Date;
            var seed = day.Year * 1000 + day.DayOfYear;
            var letters = "abcdefghilmnoprstuw";
            var l = letters[seed % letters.Length].ToString();
            var list = Dicts.PrefixWords(l, 400);
            if (list.Count == 0) list = Dicts.PrefixWords("a", 400);
            if (list.Count == 0) return "";
            var r = new Random(seed);
            return list[r.Next(list.Count)];
        }
        catch (Exception ex) { Program.CrashLog(ex); return ""; }
    }

    void ShowWordOfDay()
    {
        var w = PickWordOfDay();
        if (string.IsNullOrEmpty(w)) { SetCount("no dictionary loaded"); return; }
        Select(0);
        box.Text = w;
        DoSearch(false, false);
        SetCount("word of the day: " + w);
    }

    void WordOfDayHint()
    {
        var w = PickWordOfDay();
        if (!string.IsNullOrEmpty(w)) SetCount("word of the day: " + w + "   (Ctrl+D)");
    }

    // ------------------------------------------------------------ history navigation
    readonly List<string> back = new List<string>();
    readonly List<string> fwd = new List<string>();
    string navCurrent = "";

    void HistoryBack()
    {
        try
        {
            if (back.Count == 0) { SetCount("no earlier word"); return; }
            var w = back[back.Count - 1];
            back.RemoveAt(back.Count - 1);
            if (!string.IsNullOrEmpty(navCurrent)) fwd.Add(navCurrent);
            navCurrent = w;
            Select(0);
            box.Text = w;
            DoSearch(false, false);
        }
        catch (Exception ex) { Program.CrashLog(ex); }
    }

    void HistoryForward()
    {
        try
        {
            if (fwd.Count == 0) { SetCount("no later word"); return; }
            var w = fwd[fwd.Count - 1];
            fwd.RemoveAt(fwd.Count - 1);
            if (!string.IsNullOrEmpty(navCurrent)) back.Add(navCurrent);
            navCurrent = w;
            Select(0);
            box.Text = w;
            DoSearch(false, false);
        }
        catch (Exception ex) { Program.CrashLog(ex); }
    }

    /// <summary>Called from DoSearch so Alt+Left can walk back through what was looked up.</summary>
    void NavRemember(string w)
    {
        if (string.IsNullOrEmpty(w)) return;
        if (string.Equals(w, navCurrent, StringComparison.OrdinalIgnoreCase)) return;
        if (!string.IsNullOrEmpty(navCurrent)) back.Add(navCurrent);
        navCurrent = w;
        fwd.Clear();
    }

    // ------------------------------------------------------------ last search on startup
    void RestoreLastQuery()
    {
        try
        {
            InstallHotKey();
            var q = S.LastQuery;
            if (string.IsNullOrWhiteSpace(q)) return;
            if (box.Text.Length > 0) return;
            box.Text = q;
            Select(0);
            DoSearch(false, false);
        }
        catch (Exception ex) { Program.CrashLog(ex); }
    }
}
