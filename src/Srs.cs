using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

// Spaced repetition for saved words (a light SM-2).
// Stored next to the saved list: word <tab> interval days <tab> ease <tab> due date <tab> reps <tab> lapses
public static class Srs
{
    public static string FilePath { get { return Path.Combine(Settings.Dir, "srs.tsv"); } }

    public class Item
    {
        public string Word;
        public double Interval;
        public double Ease = 2.5;
        public DateTime Due;
        public int Reps;
        public int Lapses;
    }

    static readonly object lk = new object();

    public static Dictionary<string, Item> Load()
    {
        var d = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        lock (lk)
        {
            try
            {
                if (!File.Exists(FilePath)) return d;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var p = line.TrimStart('\uFEFF').Split('\t');
                    if (p.Length < 4 || p[0].Length == 0) continue;
                    var it = new Item { Word = p[0] };
                    double iv; if (double.TryParse(p[1], NumberStyles.Any, CultureInfo.InvariantCulture, out iv)) it.Interval = iv;
                    double ez; if (double.TryParse(p[2], NumberStyles.Any, CultureInfo.InvariantCulture, out ez)) it.Ease = ez;
                    DateTime du; if (DateTime.TryParse(p[3], CultureInfo.InvariantCulture, DateTimeStyles.None, out du)) it.Due = du;
                    int rp; if (int.TryParse(p[4], out rp)) it.Reps = rp;
                    int lp; if (int.TryParse(p[5], out lp)) it.Lapses = lp;
                    d[it.Word] = it;
                }
            }
            catch { }
        }
        return d;
    }

    public static void Save(Dictionary<string, Item> d)
    {
        lock (lk)
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                var sb = new StringBuilder();
                foreach (var it in d.Values.OrderBy(x => x.Word, StringComparer.OrdinalIgnoreCase))
                    sb.Append(it.Word).Append('\t')
                      .Append(it.Interval.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(it.Ease.ToString("0.##", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(it.Due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(it.Reps).Append('\t')
                      .Append(it.Lapses).Append("\r\n");
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(true));
            }
            catch { }
        }
    }

    public static void Ensure(string word)
    {
        if (string.IsNullOrWhiteSpace(word)) return;
        var d = Load();
        if (d.ContainsKey(word)) return;
        d[word] = new Item { Word = word, Interval = 0, Ease = 2.5, Due = DateTime.Today, Reps = 0 };
        Save(d);
    }

    public static void Forget(string word)
    {
        var d = Load();
        if (d.Remove(word)) Save(d);
    }

    // grade: 0 = again, 1 = good, 2 = easy
    public static void Grade(string word, int grade)
    {
        var d = Load();
        Item it;
        if (!d.TryGetValue(word, out it)) { it = new Item { Word = word, Due = DateTime.Today }; d[word] = it; }
        if (grade == 0)
        {
            it.Lapses++;
            it.Ease = Math.Max(1.3, it.Ease - 0.2);
            it.Interval = 0;
            it.Due = DateTime.Today;                 // comes back in the same session
        }
        else
        {
            it.Reps++;
            if (it.Interval < 1) it.Interval = 1;
            else if (it.Interval < 6) it.Interval = 6;
            else it.Interval = Math.Round(it.Interval * it.Ease * (grade == 2 ? 1.3 : 1.0));
            if (grade == 2) it.Ease = Math.Min(3.2, it.Ease + 0.15);
            if (it.Interval > 3650) it.Interval = 3650;
            it.Due = DateTime.Today.AddDays(it.Interval);
        }
        Save(d);
    }

    public static int DueCount()
    {
        var d = Load();
        return d.Values.Count(x => x.Due.Date <= DateTime.Today);
    }

    // Saved words that are due today, with their meaning from saved.tsv.
    public static List<KeyValuePair<string, string>> Due()
    {
        var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var f = Path.Combine(Settings.Dir, "saved.tsv");
            if (File.Exists(f))
                foreach (var line in File.ReadAllLines(f))
                {
                    var p = line.TrimStart('\uFEFF').Split('\t');
                    if (p.Length >= 1 && p[0].Length > 0) saved[p[0]] = p.Length > 1 ? p[1] : "";
                }
        }
        catch { }
        var list = new List<KeyValuePair<string, string>>();
        var d = Load();
        foreach (var kv in d)
        {
            if (kv.Value.Due.Date > DateTime.Today) continue;
            string meaning;
            if (!saved.TryGetValue(kv.Key, out meaning)) meaning = "";
            list.Add(new KeyValuePair<string, string>(kv.Key, meaning));
        }
        return list.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
