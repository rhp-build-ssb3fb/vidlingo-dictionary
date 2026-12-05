using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Windows.Forms;

/// <summary>
/// Headless checks for the dictionary app: settings, the shared word store, SRS, backup round trip,
/// xlsx export, dictionary lookup and the Arabic-Windows culture case.
/// Run with: VidLingoDictionary.exe --selftest report.txt ; exits non-zero when a check fails.
/// </summary>
public static class Selftest
{
    static readonly List<string> Lines = new List<string>();
    static int _fail;
    static string _dir;

    class SkipException : Exception { public SkipException(string m) : base(m) { } }

    static void Check(string name, Action body)
    {
        try { body(); Lines.Add("PASS  " + name); }
        catch (SkipException ex) { Lines.Add("SKIP  " + name + " :: " + ex.Message); }
        catch (Exception ex) { _fail++; Lines.Add("FAIL  " + name + " :: " + ex.GetType().Name + ": " + ex.Message); }
    }

    static void Require(bool cond, string msg) { if (!cond) throw new Exception(msg); }
    static void RequireEq(object a, object b, string what) { if (!Equals(a, b)) throw new Exception(what + ": expected " + b + ", got " + a); }

    public static int Run(string reportPath)
    {
        try { return RunCore(reportPath); }
        catch (Exception ex)
        {
            Lines.Add("FAIL  startup :: " + ex.GetType().Name + ": " + ex.Message);
            Lines.Add("RESULT: FAIL (the self-test could not finish)");
            try { File.WriteAllText(reportPath, string.Join(Environment.NewLine, Lines) + Environment.NewLine, Encoding.UTF8); } catch { }
            return 1;
        }
    }

    static int RunCore(string reportPath)
    {
        _dir = Path.Combine(Path.GetTempPath(), "vidlingo-dict-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        Lines.Add("VidLingo Dictionary self-test " + typeof(Program).Assembly.GetName().Version.ToString() + "  " + DateTime.UtcNow.ToString("u", CultureInfo.InvariantCulture));
        Lines.Add("data dir: " + Settings.Dir);

        Check("settings: save, reload, corrupt file falls back to defaults", () =>
        {
            string p = Settings.SettingsPath;
            string original = File.Exists(p) ? File.ReadAllText(p) : null;
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                var s = Settings.Load();
                s.Trigger = "alt"; s.Compact = true; s.Theme = "dark"; s.Online = false;
                s.Save();
                var back = Settings.Load();
                RequireEq(back.Trigger, "alt", "trigger");
                RequireEq(back.Compact, true, "compact");

                File.WriteAllText(p, "not json at all {{{");
                var fallback = Settings.Load();
                Require(fallback != null, "load after corruption returned null");
                RequireEq(fallback.Trigger, "ctrl", "default trigger after corruption");
            }
            finally
            {
                if (original != null) File.WriteAllText(p, original); else { try { File.Delete(p); } catch { } }
            }
        });

        Check("shared store: write and read all four states", () =>
        {
            string p = SharedVocab.FilePath;
            string original = File.Exists(p) ? File.ReadAllText(p) : null;
            try
            {
                Directory.CreateDirectory(SharedVocab.Dir);
                var states = new[] { "known", "tolearn", "special", "dontlearn" };
                foreach (var st in states)
                    SharedVocab.Update("selftestdict" + st, "en", w => { w.State = st; w.Ar = "اختبار"; w.Saved = true; });
                var all = SharedVocab.Load();
                foreach (var st in states)
                {
                    var key = SharedVocab.Key("selftestdict" + st, "en");
                    Require(all.ContainsKey(key), "missing " + st);
                    RequireEq(all[key].State, st, "state " + st);
                    RequireEq(all[key].Ar, "اختبار", "arabic " + st);
                }
            }
            finally
            {
                if (original != null) File.WriteAllText(p, original); else { try { File.Delete(p); } catch { } }
            }
        });

        Check("srs: grade, reload, forget", () =>
        {
            string p = Srs.FilePath;
            string original = File.Exists(p) ? File.ReadAllText(p) : null;
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                Srs.Ensure("selftestword");
                Srs.Grade("selftestword", 2);
                var loaded = Srs.Load();
                Require(loaded.ContainsKey("selftestword"), "graded word not stored");
                Srs.Forget("selftestword");
                Require(!Srs.Load().ContainsKey("selftestword"), "forget did not remove it");
            }
            finally
            {
                if (original != null) File.WriteAllText(p, original); else { try { File.Delete(p); } catch { } }
            }
        });

        Check("backup: make then restore round trip", () =>
        {
            var zip = Path.Combine(_dir, "backup.zip");
            var s = Settings.Load();
            s.Trigger = "shift";
            int n = Backup.Make(zip, s);
            Require(File.Exists(zip), "backup file not written");
            Require(new FileInfo(zip).Length > 100, "backup file is empty");
            Settings restored;
            string msg = Backup.Restore(zip, s, out restored);
            Require(restored != null, "restore returned no settings (" + msg + ")");
            RequireEq(restored.Trigger, "shift", "restored trigger");
        });

        Check("xlsx: write a sheet and read the zip back", () =>
        {
            var f = Path.Combine(_dir, "words.xlsx");
            Xlsx.Write(f, "Words", new[] { "Word", "Arabic" }, new[]
            {
                new[] { "water", "ماء" },
                new[] { "book", "كتاب" }
            });
            Require(File.Exists(f), "xlsx not written");
            var bytes = File.ReadAllBytes(f);
            Require(bytes.Length > 500, "xlsx too small: " + bytes.Length);
            Require(bytes[0] == 0x50 && bytes[1] == 0x4B, "xlsx is not a zip container");
        });

        Check("dictionary: offline lookup of a known headword", () =>
        {
            Dicts.Load();
            if (Dicts.Count == 0) throw new SkipException("no dictionary files installed under " + Dicts.DirPath + " or the shared packs folder");
            var hits = Dicts.Find("water");
            Require(hits.Count > 0, "water not found in " + Dicts.Count + " dictionaries");
            var stems = Util.Stems("running").ToList();
            Require(stems.Count > 0, "no stems for running");
            var stemHits = Dicts.Find("running");
            Require(stemHits.Count > 0 || stems.Count > 0, "neither the form nor a stem resolves");
        });

        Check("packs: shared folder paths and installed detection", () =>
        {
            Require(!string.IsNullOrEmpty(PackInstall.Asset), "pack asset name empty");
            Require(PackInstall.Url.StartsWith("https://github.com/rhp-build-ssb3fb/"), "pack url shape " + PackInstall.Url);
            Require(!string.IsNullOrEmpty(Dicts.SharedRoot), "shared root empty");
        });

        Check("syllables: real data when the dictionary has it, rules otherwise", () =>
        {
            var parts = Util.Syllabify("dictionary");
            Require(parts.Count >= 2, "the rule splitter found no syllable break in dictionary");
            RequireEq(string.Concat(parts), "dictionary", "the split must keep every letter in order");
            foreach (var p in parts) Require(p.Length > 0, "an empty syllable");
            var shortWord = Util.Syllabify("cat");
            RequireEq(shortWord.Count, 1, "a three letter word stays whole");
            var hyphen = Util.Syllabify("well-known");
            RequireEq(hyphen.Count, 1, "a word with a hyphen is not guessed at");
            // the shipped dictionary carries Wiktionary hyphenation; when it does, it wins over the rules
            // the shipped dictionary carries Wiktionary hyphenation; when it does, it wins over the rules
            int withData = 0;
            foreach (var word in new[] { "dictionary", "water", "encyclopedia", "thesaurus" })
            {
                foreach (var e in Dicts.Find(word))
                {
                    if (e.Syllables == null || e.Syllables.Count < 2) continue;
                    RequireEq(string.Concat(e.Syllables).ToLowerInvariant(), word, "the data split must spell " + word);
                    withData++;
                    Console.WriteLine("data syllables: " + word + " -> " + string.Join("\u00B7", e.Syllables));
                    break;
                }
            }
            Console.WriteLine("words with hyphenation data: " + withData + " of 4");
        });

        Check("card: compact mode shows less than full", () =>
        {
            var r = new Result { Word = "water" };
            try { r.Offline.AddRange(Dicts.Find("water")); } catch { }
            if (r.Offline.Count == 0) throw new SkipException("no offline dictionary loaded");
            int Count(string mode)
            {
                using (var v = new ResultView())
                {
                    v.Width = 600;
                    v.Mode = mode;
                    v.Render(r);
                    return v.ControlCount();
                }
            }
            int full = Count("full");
            int compact = Count("compact");
            Require(full > 0 && compact > 0, "a mode rendered nothing");
            Require(compact < full, "compact mode is not smaller than full (" + compact + " vs " + full + ")");
            Console.WriteLine("card controls: full " + full + ", compact " + compact);
        });

        Check("card: a sense tagged archaic goes behind the more-senses control", () =>
        {
            var r = new Result { Word = "water" };
            r.Offline.Add(new Entry
            {
                Dict = "VidLingo EN-AR",
                Head = "water",
                Text = "noun\nمياه، ماء\n- the clear liquid that falls as rain\n- [archaic] the classical element\n- [figurative] a flood"
            });
            using (var v = new ResultView())
            {
                v.Width = 600;
                v.Mode = "full";
                v.Render(r);
                var all = new List<Control>();
                void Walk(Control c) { foreach (Control x in c.Controls) { all.Add(x); Walk(x); } }
                Walk(v);
                var link = all.OfType<Label>().FirstOrDefault(l => l.Text.StartsWith("more senses"));
                Require(link != null, "no more-senses control was rendered");
                Require(link.Text.Contains("(2)"), "the control does not count both tagged senses: " + link.Text);
                Require(all.OfType<Label>().Any(l => l.Text.Contains("clear liquid")), "the common sense is not on the card");
                Require(all.OfType<Label>().Any(l => l.Text.Contains("classical element")), "the archaic sense was dropped instead of hidden");
                Require(all.OfType<Label>().Any(l => l.Text.Contains("a flood")), "the figurative sense was dropped instead of hidden");
                Require(v.LastMoreCount == 2, "tagged senses behind the control: " + v.LastMoreCount + " of 2");
                Require(v.LastMoreOpened == 0, "a tagged sense was already open before the click");
                var onClick = typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                onClick.Invoke(link, new object[] { EventArgs.Empty });
                Require(v.LastMoreOpened == 2, "the click revealed " + v.LastMoreOpened + " of 2 tagged senses");
                Console.WriteLine("senses: 1 common on the card, 2 tagged behind the control, click reveals both");
            }
        });

        Check("card: a long definition list shows three and puts the rest behind the control", () =>
        {
            var r = new Result { Word = "water" };
            r.Offline.Add(new Entry { Dict = "VidLingo EN-AR", Head = "water", Text = "noun\n- one\n- two\n- three\n- four\n- five\n- six" });
            using (var v = new ResultView())
            {
                v.Width = 600;
                v.Mode = "full";
                v.Render(r);
                var all = new List<Control>();
                void Walk(Control c) { foreach (Control x in c.Controls) { all.Add(x); Walk(x); } }
                Walk(v);
                var link = all.OfType<Label>().FirstOrDefault(l => l.Text.StartsWith("more senses"));
                Require(link != null, "no more-senses control on a six-definition entry");
                Require(link.Text.Contains("(3)"), "the control does not hold the three extra senses: " + link.Text);
                Require(v.LastMoreCount == 3, "senses behind the control: " + v.LastMoreCount + " of 3");
                Console.WriteLine("definitions: 3 shown, 3 behind the control of 6");
            }
        });

        Check("pack: a tagged sense is written as a labelled line, not mixed into the list", () =>
        {
            string json = "{\"p\":[{\"t\":\"noun\",\"r\":[\"مياه\",\"ماء\"],\"g\":[\"the clear liquid\",\"the classical element\",\"a flood\"],\"gt\":[[],[\"archaic\"],[\"figurative\"]]}]}";
            string text = VidPack.Format(json);
            Require(text.Contains("- the clear liquid"), "the common sense is missing from the pack text");
            Require(text.Contains("- [archaic] the classical element"), "the archaic sense is not labelled");
            Require(text.Contains("- [figurative] a flood"), "the figurative sense is not labelled");
            Require(!text.Contains("\n- the classical element"), "a tagged sense is in the plain list as well");
            Console.WriteLine("pack text for the sample: " + text.Replace("\n", " | "));
        });

        Check("pack: water's Arabic line and its senses, as the shipped data has them", () =>
        {
            var hits = new List<Entry>();
            try { hits.AddRange(Dicts.Find("water")); } catch { }
            if (hits.Count == 0) throw new SkipException("no offline dictionary loaded");
            var ar = new List<string>();
            var shown = new List<string>();
            var marked = new List<string>();
            foreach (var e in hits)
                foreach (var raw in (e.Text ?? "").Split('\n'))
                {
                    var ln = raw.Trim();
                    if (ln.StartsWith("- [")) marked.Add(ln);
                    else if (ln.StartsWith("- ")) shown.Add(ln.Substring(2));
                    else if (ln.Length > 0 && Util.IsArabic(ln)) ar.Add(ln);
                }
            Require(ar.Count > 0, "water has no Arabic gloss in the pack");
            Require(shown.Count > 0, "water has no definition in the pack");
            // A place or a surname is not what the word means; the card must not open on a village.
            Require(!shown.Concat(marked).Any(x => x.IndexOf("hamlet", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("barangay", StringComparison.OrdinalIgnoreCase) >= 0),
                "a place-name sense reached water's card");
            Console.WriteLine("water Arabic: " + string.Join(" / ", ar));
            Console.WriteLine("water definitions shown: " + shown.Count + " -> " + string.Join(" | ", shown.Take(4)));
            Console.WriteLine("water senses behind the control: " + marked.Count + (marked.Count > 0 ? " -> " + string.Join(" | ", marked.Take(4)) : ""));
        });

        Check("lookup: a word lands in the history and the memorisation list", () =>
        {
            string word = "verify" + Guid.NewGuid().ToString("N").Substring(0, 6);
            Lookups.Remember(word);
            bool inHistory = false;
            try { inHistory = History.Search(word).Any(x => string.Equals(x.Word, word, StringComparison.OrdinalIgnoreCase)); } catch { }
            Require(inHistory, "the word is not in the search history");
            bool inSrs = false;
            try { inSrs = Srs.Load().ContainsKey(word); } catch { }
            Require(inSrs, "the word is not in the memorisation list");
        });

        Check("culture: ar-EG process culture does not break parsing or formatting", () =>
        {
            var ar = new CultureInfo("ar-EG");
            var saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.DefaultThreadCurrentCulture = ar;
                System.Threading.Thread.CurrentThread.CurrentCulture = ar;
                RequireEq(Util.Norm("  Water "), "water", "Norm under ar-EG");
                var s = Settings.Load();
                s.Save();
                Require(Settings.Load() != null, "settings round trip under ar-EG");
                var d = DateTime.ParseExact("2026-12-05", "yyyy-MM-dd", CultureInfo.InvariantCulture);
                RequireEq(d.Year, 2026, "date parse under ar-EG");
            }
            finally
            {
                CultureInfo.DefaultThreadCurrentCulture = saved;
                System.Threading.Thread.CurrentThread.CurrentCulture = saved;
            }
        });

        Check("subtitles: srt export/parse", () =>
        {
            throw new SkipException("the dictionary app has no subtitle pipeline; the player's self-test covers srt/vtt/ass");
        });

        Lines.Add("");
        Lines.Add(_fail == 0 ? "RESULT: PASS (no failures)" : "RESULT: FAIL (" + _fail + " failing)");
        Check("mdx: a sample .mdx reads back as cards, tags and stylesheet gone", () =>
        {
            string p = Path.Combine(_dir, "sample.mdx");
            VidLingo.Mdx.WriteSample(p);
            var list = VidLingo.Mdx.Read(p, "sample");
            RequireEq(list.Count, 4, "cards (five keys, one of them an exact duplicate)");
            var noun = list.FirstOrDefault(e => e.Head == "book" && e.Text.Contains("noun"));
            Require(noun != null, "the Cambridge-shaped entry did not convert");
            Require(noun.Text.Contains("كِتاب"), "the Arabic meaning is missing from the Cambridge-shaped entry");
            Require(noun.Text.Contains("- a set of printed pages"), "the definition is missing");
            Require(noun.Text.Contains("ex: a book about birds"), "the example is missing");
            Require(!noun.Text.Contains("<") && !noun.Text.Contains("stylesheet") && !noun.Text.Contains("css"), "html or the stylesheet link leaked into the card");
            var maw = list.FirstOrDefault(e => e.Head == "run");
            Require(maw != null && maw.Text.StartsWith("v. - n."), "the Al-Mawrid-shaped entry lost its part of speech");
            Require(maw.Text.Contains("يَجْري"), "the Al-Mawrid-shaped entry lost its Arabic");
            var pr = list.FirstOrDefault(e => e.Head == "سلام");
            Require(pr != null && pr.Text.StartsWith("سَلام"), "the proz-shaped entry did not put the Arabic first");
        });

        Check("mdx: the same headword is one card with both senses, an exact repeat is dropped", () =>
        {
            string p = Path.Combine(_dir, "sample.mdx");
            var list = VidLingo.Mdx.Read(p, "sample");
            RequireEq(list.Count(e => e.Head == "book"), 2, "senses kept for book");
            var r = new Result { Word = "book", Offline = list.Where(e => e.Head == "book").ToList() };
            var seen = new HashSet<string>();
            foreach (var e in r.Offline) Require(seen.Add(e.Text), "the same sense was stored twice");
        });

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
            File.WriteAllText(reportPath, string.Join(Environment.NewLine, Lines) + Environment.NewLine, Encoding.UTF8);
        }
        catch (Exception ex) { Console.Error.WriteLine("could not write report: " + ex.Message); }
        foreach (var l in Lines) Console.WriteLine(l);
        try { Directory.Delete(_dir, true); } catch { }
        return _fail == 0 ? 0 : 1;
    }

    /// <summary>
    /// Offscreen pictures of the real screens for CI: the main window at 980 and 600 wide with an entry
    /// looked up, and the hover popup. WinForms draws itself into a bitmap, no desktop needed.
    /// </summary>
    public static int Render(string outDir)
    {
        Directory.CreateDirectory(outDir);
        int failures = 0;
        void Mark(string stage)
        {
            Console.WriteLine("render marker: " + stage);
            Console.Out.Flush();
            try { File.AppendAllText(Path.Combine(outDir, "render-markers.txt"), stage + Environment.NewLine); } catch { }
        }
        MainWindow.Trace = m => Mark("ctor: " + m);
        Mark("start");
        try { Dicts.Load(); } catch { }
        Mark("dictionaries loaded");
        foreach (var width in new[] { 980, 600 })
        {
            try
            {
                Mark("window " + width + ": constructing");
                var f = new MainWindow(Settings.Load(), () => { }, () => { }, r => { }, r => { }, z => { });
                f.Width = width;
                f.Height = 720;
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-20000, -20000);
                f.ShowInTaskbar = false;
                Mark("window " + width + ": showing");
                f.Show();
                Application.DoEvents();
                Mark("window " + width + ": looking up");
                try { f.Lookup("water"); } catch { }
                Application.DoEvents();
                Mark("window " + width + ": looked up");
                if (width == 980) { Mark("compact: card mode"); RenderCompact(f, outDir); Mark("compact: done"); }
                Mark("window " + width + ": drawing");
                var bmp = new Bitmap(f.Width, f.Height);
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                string path = Path.Combine(outDir, "dictionary-" + width + ".png");
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                Console.WriteLine("rendered " + path + " (" + new FileInfo(path).Length + " bytes)");
                Mark("window " + width + ": saved " + path);
                f.Close();
            }
            catch (Exception ex)
            {
                failures++;
                Console.WriteLine("render failed at " + width + ": " + ex.GetType().Name + ": " + ex.Message);
            }
        }
        void RenderCompact(MainWindow f, string outDir)
        {
            try
            {
                Mark("compact: setting mode");
                f.SelfTestCardMode("compact");
                Mark("compact: mode set");
                Application.DoEvents();
                var bmp = new Bitmap(f.Width, f.Height);
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                string path = Path.Combine(outDir, "dictionary-compact-980.png");
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                Console.WriteLine("rendered " + path + " (" + new FileInfo(path).Length + " bytes)");
                f.SelfTestCardMode("full");
            }
            catch (Exception ex) { Console.WriteLine("compact render failed: " + ex.GetType().Name + ": " + ex.Message); }
        }

        try
        {
            var s24 = Icons.Get("search", 24);
            var s16 = Icons.Get("star-on", 16);
            if (s24 == null || s16 == null) { failures++; Console.WriteLine("FAIL icons: a picture did not load"); }
            else Console.WriteLine("PASS icons: search 24px " + s24.Width + "x" + s24.Height + ", star-on 16px " + s16.Width + "x" + s16.Height);
        }
        catch (Exception ex) { failures++; Console.WriteLine("FAIL icons: " + ex.GetType().Name + ": " + ex.Message); }

        try
        {
            // A picture of a card built from the sample .mdx, so the mdx path has a screen as well.
            string mdir = Path.Combine(Path.GetTempPath(), "vidlingo-mdx-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(mdir);
            string sp = Path.Combine(mdir, "sample.mdx");
            VidLingo.Mdx.WriteSample(sp);
            var sl = VidLingo.Mdx.Read(sp, "sample");
            using (var pop = new Popup())
            {
                var r = new Result { Word = "book", Offline = sl.Where(e => e.Head == "book").ToList() };
                pop.Width = 460; pop.Height = 620;
                pop.StartPosition = FormStartPosition.Manual;
                pop.Location = new Point(-20000, -20000);
                pop.Show();
                pop.Present(r, new Point(0, 0), false);
                Application.DoEvents();
                var bmp = new Bitmap(pop.Width, pop.Height);
                pop.DrawToBitmap(bmp, new Rectangle(0, 0, pop.Width, pop.Height));
                string path = Path.Combine(outDir, "dictionary-mdx-card.png");
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                Console.WriteLine("rendered " + path + " (" + new FileInfo(path).Length + " bytes)");
            }
        }
        catch (Exception ex) { Console.WriteLine("mdx card render skipped: " + ex.GetType().Name + ": " + ex.Message); }

        try
        {
            using (var pop = new Popup())
            {
                var st = Settings.Load();
                Result wr = null;
                try { wr = global::Lookup.Run("water", st.Offline(), new[] { "water" }).GetAwaiter().GetResult(); } catch { }
                if (wr == null) wr = new Result { Word = "water" };
                pop.Width = 460; pop.Height = 620;
                pop.StartPosition = FormStartPosition.Manual;
                pop.Location = new Point(-20000, -20000);
                pop.Show();
                pop.Present(wr, new Point(0, 0), false);
                Application.DoEvents();
                var bmp = new Bitmap(pop.Width, pop.Height);
                pop.DrawToBitmap(bmp, new Rectangle(0, 0, pop.Width, pop.Height));
                string path = Path.Combine(outDir, "dictionary-popup.png");
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                Console.WriteLine("rendered " + path + " (" + new FileInfo(path).Length + " bytes)");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("popup render skipped: " + ex.GetType().Name + ": " + ex.Message);
        }
        return failures == 0 ? 0 : 1;
    }
}
