using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

static class Program
{
    public static string LogPath
    {
        get
        {
            var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VidLingoDictionary");
            try { Directory.CreateDirectory(d); } catch { }
            return Path.Combine(d, "log.txt");
        }
    }

    public static string CrashLog(Exception ex)
    {
        try
        {
            var p = LogPath;
            var fi = new FileInfo(p);
            if (fi.Exists && fi.Length > 1024 * 1024) { try { File.Delete(p + ".old"); File.Move(p, p + ".old"); } catch { } }
            File.AppendAllText(p, DateTime.Now.ToString("s") + "  " + (ex == null ? "unknown error" : ex.ToString()) + Environment.NewLine);
            return p;
        }
        catch { return ""; }
    }

    [STAThread]
    static void Main(string[] args)
    {
        // --selftest <report> runs the headless checks and exits with 0/1, before the single-instance
        // mutex and before any window is created, so CI can run it on a bare machine.
        if (args != null && args.Length > 0 && args[0] == "--render")
        {
            string dir = args.Length > 1 ? args[1] : "render";
            Environment.ExitCode = Selftest.Render(dir);
            return;
        }
        if (args != null && args.Length > 0 && args[0] == "--selftest")
        {
            string rep = args.Length > 1 ? args[1] : "selftest.txt";
            Environment.ExitCode = Selftest.Run(rep);
            return;
        }
        bool created;
        using (var mtx = new Mutex(true, "VidLingoDictionarySingleInstance", out created))
        {
            if (!created) return;
            // Numbers, dates and sorting must not follow the machine's language: on an Arabic
            // Windows the culture is ar-EG and culture-sensitive parsing of files breaks.
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = inv;
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = inv;
            System.Threading.Thread.CurrentThread.CurrentCulture = inv;
            System.Threading.Thread.CurrentThread.CurrentUICulture = inv;
            Compat.SetDpiAware();
            Application.EnableVisualStyles();
            // keep a readable record of a crash instead of a silent disappear
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                string log = CrashLog(e.Exception);
                MessageBox.Show("Something went wrong: " + e.Exception.Message +
                    "\r\n\r\nThe details were saved to:\r\n" + log, "VidLingo Dictionary",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try { CrashLog(e.ExceptionObject as Exception); } catch { }
            };
            Application.Run(new App());
        }
    }
}

class Popup : Form
{
    const int W = 440;
    Dictionary<string, string> tr;
    public Point Anchor;
    public bool Pinned;
    public bool UserPinned;
    public Action OnOpenMain;
    public Result Cur;
    public Func<string, Task> OnSearch;
    public Action<double> OnZoom;
    public Action OnSpeak;
    public Action OnSave;
    public double Zoom = 1.0;
    // Same look settings as the entry pane: full or compact, font family, colour, size.
    public string Mode = "full";
    public string FontName = "Segoe UI";
    public Color? MainColor;
    public double TextScale = 1.15;
    readonly Panel head = new Panel();
    readonly TextBox box = new TextBox();
    readonly Label lblCount = new Label();
    readonly Button bSave = new Button();
    readonly Panel scroll = new Panel();
    readonly ToolTip tt = new ToolTip { InitialDelay = 250, AutoPopDelay = 8000 };
    readonly FlowLayoutPanel flow = new FlowLayoutPanel();
    static Color Bg { get { return Th.Bg; } }
    static Color HeadC { get { return Th.Head; } }
    static Color PosC { get { return Th.Pos; } }
    static Color TransC { get { return Th.Trans; } }
    static Color Dim { get { return Th.Dim; } }
    static Color TextC { get { return Th.ResText; } }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x8; return cp; }
    }

    public Popup()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Bg;
        Padding = new Padding(12);
        head.Size = new Size(W, 70);
        box.Location = new Point(0, 0);
        box.Size = new Size(W - 36, 30);
        box.Font = new Font("Segoe UI", 12f);
        box.BackColor = Color.FromArgb(46, 50, 60);
        box.ForeColor = Color.White;
        box.BorderStyle = BorderStyle.FixedSingle;
        box.KeyDown += (o, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Pinned = true; if (OnSearch != null) OnSearch(box.Text); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Hide(); }
        };
        head.Controls.Add(box);
        head.Controls.Add(Btn("\u2715", W - 30, 0, (o, e) => Hide(), null, "close"));
        lblCount.AutoSize = true;
        lblCount.Location = new Point(0, 42);
        lblCount.ForeColor = Dim;
        lblCount.Font = new Font("Segoe UI Semibold", 10f);
        head.Controls.Add(lblCount);
        head.Controls.Add(Btn("\u2605", W - 30, 36, (o, e) => { if (OnSave != null) OnSave(); }, bSave, "star-on"));
        head.Controls.Add(Btn("\U0001F50A", W - 64, 36, (o, e) => { if (OnSpeak != null) OnSpeak(); }, null, "speaker"));
        head.Controls.Add(Btn("\U0001F4CC", W - 166, 36, (o, e) => { UserPinned = !UserPinned; }, null, "pin"));
        head.Controls.Add(Btn("\u2922", W - 200, 36, (o, e) => { if (OnOpenMain != null) OnOpenMain(); }, null, "open"));
        head.Controls.Add(Btn("A+", W - 98, 36, (o, e) => SetZoom(Zoom + 0.15)));
        head.Controls.Add(Btn("A\u2212", W - 132, 36, (o, e) => SetZoom(Zoom - 0.15)));
        foreach (Control hc in head.Controls)
        {
            var hb = hc as Button;
            if (hb == null) continue;
            string tip = hb.Text == "\u2715" ? "Close (Esc)" : hb.Text == "\u2605" ? "Save this word" : hb.Text == "\U0001F50A" ? "Pronounce the word" : hb.Text == "\U0001F4CC" ? "Pin: keep this panel open" : hb.Text == "\u2922" ? "Open in the main window" : hb.Text == "A+" ? "Bigger text (Ctrl +)" : hb.Text == "A\u2212" ? "Smaller text (Ctrl -)" : null;
            if (tip != null) tt.SetToolTip(hb, tip);
        }
        flow.FlowDirection = FlowDirection.TopDown;
        flow.WrapContents = false;
        flow.AutoSize = true;
        flow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        flow.BackColor = Bg;
        scroll.AutoScroll = true;
        scroll.BackColor = Bg;
        scroll.Controls.Add(flow);
        Controls.Add(scroll);
        Controls.Add(head);
        head.Dock = DockStyle.Top;
        scroll.Dock = DockStyle.Fill;
        scroll.BringToFront();
        MouseWheel += OnWheel;
        scroll.MouseWheel += OnWheel;
        flow.MouseWheel += OnWheel;
        KeyPreview = true;
        KeyDown += (o, e) =>
        {
            if (e.KeyCode == Keys.Escape) Hide();
            else if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add)) SetZoom(Zoom + 0.15);
            else if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract)) SetZoom(Zoom - 0.15);
        };
    }

    void OnWheel(object o, MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) != 0) SetZoom(Zoom + (e.Delta > 0 ? 0.1 : -0.1));
    }

    void SetZoom(double z)
    {
        Zoom = Math.Max(0.7, Math.Min(2.4, z));
        if (OnZoom != null) OnZoom(Zoom);
        if (Cur != null) Present(Cur, Anchor, false);
    }

    Button Btn(string t, int x, int y, EventHandler click, Button reuse = null, string icon = null)
    {
        var b = reuse ?? new Button();
        if (icon != null) Icons.Apply(b, icon, 16);
        b.Text = t;
        b.Location = new Point(x, y);
        b.Size = new Size(30, 28);
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = Color.FromArgb(46, 50, 60);
        b.ForeColor = Color.White;
        b.Font = new Font("Segoe UI Emoji", 9f);
        b.TabStop = false;
        b.Click += click;
        return b;
    }

    Label Mk(string t, float size, Color c, FontStyle st = FontStyle.Regular, int indent = 0)
    {
        bool rtl = Util.IsArabic(t);
        if (MainColor.HasValue && (c == TextC || c == HeadC)) c = MainColor.Value;
        Font f;
        try { f = new Font(string.IsNullOrEmpty(FontName) ? "Segoe UI" : FontName, (float)(size * Zoom * TextScale), st); }
        catch { f = new Font("Segoe UI", (float)(size * Zoom * TextScale), st); }
        int w = W - indent;
        var sz = TextRenderer.MeasureText(t, f, new Size(w, 0), TextFormatFlags.WordBreak | (rtl ? TextFormatFlags.RightToLeft : 0));
        var l = new Label { Text = t, Font = f, ForeColor = c, AutoSize = false, Width = w, Height = sz.Height + 6, Margin = new Padding(indent, 0, 0, 2), BackColor = Bg };
        if (rtl) l.RightToLeft = RightToLeft.Yes;
        l.MouseWheel += OnWheel;
        return l;
    }

    static Label Sep(int w)
    {
        return new Label { AutoSize = false, Width = w, Height = 1, BackColor = Th.Sep, Margin = new Padding(0, 4, 0, 6) };
    }

    void AddTr(string key, int indent)
    {
        string t;
        if (tr != null && key != null && tr.TryGetValue(key, out t)) flow.Controls.Add(Mk(t, 11.5f, TransC, FontStyle.Regular, indent));
    }

    static List<string> Runs(string text)
    {
        var runs = new List<string>();
        if (string.IsNullOrEmpty(text)) return runs;
        var sb = new System.Text.StringBuilder();
        bool? ar = null;
        foreach (var ch in text)
        {
            bool isAr = (ch >= 0x0600 && ch <= 0x06FF) || (ch >= 0x0750 && ch <= 0x077F) || (ch >= 0xFB50 && ch <= 0xFEFF);
            bool neutral = char.IsWhiteSpace(ch) || char.IsPunctuation(ch) || char.IsSymbol(ch);
            if (ar == null || neutral || isAr == ar.Value) { if (!neutral) ar = isAr; sb.Append(ch); }
            else { runs.Add(sb.ToString().Trim()); sb.Clear(); sb.Append(ch); ar = isAr; }
        }
        if (sb.Length > 0) runs.Add(sb.ToString().Trim());
        return runs.Where(x => x.Length > 0).ToList();
    }

    void MkBidi(string t, float size, Color c, FontStyle st, int indent)
    {
        var rs = Runs(t ?? "");
        if (rs.Count <= 1) { flow.Controls.Add(Mk(t, size, c, st, indent)); return; }
        foreach (var r in rs) flow.Controls.Add(Mk(r, size, c, st, indent));
    }

    readonly HashSet<string> seenLines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // Compact mode: the headword and the meaning, nothing else.
    void AddLinesCompact(string text)
    {
        int glosses = 0;
        foreach (var raw in text.Split('\n'))
        {
            var ln = raw.Trim();
            if (ln.Length == 0) continue;
            if (ln.IndexOf(' ') < 0 && System.Text.RegularExpressions.Regex.IsMatch(ln, "^[A-Za-z][A-Za-z'\\-]*$")) continue;
            if (!seenLines.Add(ln)) continue;
            bool ar = Util.IsArabic(ln);
            bool gloss = ln.StartsWith("- ");
            if (!ar && !gloss) continue;
            if (gloss && glosses++ >= 2) continue;
            flow.Controls.Add(Mk(ln, ar ? 15f : 12f, ar ? TransC : TextC, FontStyle.Regular, 14));
        }
    }

    void AddLines(string text)
    {
        foreach (var raw in text.Split('\n'))
        {
            var ln = raw.Trim();
            if (ln.Length == 0) continue;
            if (ln.IndexOf(' ') < 0 && System.Text.RegularExpressions.Regex.IsMatch(ln, "^[A-Za-z][A-Za-z'\\-]*$")) continue;   // a bare spelling of the head
            if (!seenLines.Add(ln)) continue;
            if (ln[0] == '[' && ln.IndexOf(']') > 0)
            {
                int c = ln.IndexOf(']');
                flow.Controls.Add(Mk(ln.Substring(0, c + 1), 10.5f, PosC, FontStyle.Bold, 14));
                var rest = ln.Substring(c + 1).Trim();
                if (rest.Length > 0) { MkBidi(rest, 12f, Util.IsArabic(rest) ? TransC : TextC, FontStyle.Regular, 24); AddTr(rest, 34); }
            }
            else if (ln[0] == '=') flow.Controls.Add(Mk(ln, 10.5f, Dim, FontStyle.Regular, 24));
            else if (ln[0] == '"') { MkBidi(ln, 10.5f, Dim, FontStyle.Italic, 24); AddTr(ln, 34); }
            else MkBidi(ln, 12f, Util.IsArabic(ln) ? TransC : TextC, FontStyle.Regular, 14);
        }
    }

    public void Present(Result r, Point anchor, bool reposition = true)
    {
        Cur = r;
        Anchor = anchor;
        tr = r.Tr;
        if (!box.Focused) box.Text = r.Word;
        bSave.Text = "\u2605";
        bool exactHead = r.Offline.Any(x => string.Equals((x.Head ?? "").Trim(), r.Word, StringComparison.OrdinalIgnoreCase));
        int n = (exactHead ? r.Offline.Where(x => string.Equals((x.Head ?? "").Trim(), r.Word, StringComparison.OrdinalIgnoreCase)) : r.Offline)
                .Select(x => (x.Head ?? "").Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                + (r.Defs.Count > 0 && exactHead ? 0 : 0) + (r.Translation != null ? 1 : 0);
        lblCount.Text = r.Loading ? "..." : n + (n == 1 ? " match" : " matches");
        seenLines.Clear();
        scroll.SuspendLayout();
        flow.SuspendLayout();
        foreach (Control c in flow.Controls.Cast<Control>().ToList()) { flow.Controls.Remove(c); c.Dispose(); }
        if (!string.IsNullOrEmpty(r.Phonetic)) flow.Controls.Add(Mk(r.Phonetic + (r.Lemma != null ? "   (" + r.Lemma + ")" : ""), 10.5f, Dim));
        // One head, one block: the dictionary splits a word over many rows, and printing a row
        // at a time turns a lookup into twenty copies of the same headword.
        var off = r.Offline;
        bool exact = off.Any(x => string.Equals((x.Head ?? "").Trim(), r.Word, StringComparison.OrdinalIgnoreCase));
        var groups = (exact ? off.Where(x => string.Equals((x.Head ?? "").Trim(), r.Word, StringComparison.OrdinalIgnoreCase)) : off)
            .GroupBy(x => (x.Head ?? "").Trim(), StringComparer.OrdinalIgnoreCase);
        foreach (var g in groups)
        {
            flow.Controls.Add(Mk("\u2022 " + (Mode == "compact" ? ResultView.WithSyllables(r) : g.Key), 13f, HeadC, FontStyle.Bold));
            foreach (var e in g)
            {
                if (Mode == "compact") AddLinesCompact(e.Text); else AddLines(e.Text);
                if (!string.IsNullOrEmpty(e.Example)) flow.Controls.Add(Mk(e.Example, 10.5f, Dim, FontStyle.Italic, 14));
            }
            flow.Controls.Add(Mk("[" + g.First().Dict + "]", 8.5f, Dim, FontStyle.Regular, 14));
            flow.Controls.Add(Sep(W));
        }
        if (r.Translation != null && Mode != "compact")
        {
            flow.Controls.Add(Mk("\u2022 " + r.Word, 13f, HeadC, FontStyle.Bold));
            flow.Controls.Add(Mk(r.Translation, 14f, TransC, FontStyle.Regular, 14));
            flow.Controls.Add(Sep(W));
        }
        foreach (var d in r.Defs)
        {
            if (Mode == "compact") break;
            flow.Controls.Add(Mk("[" + d.Pos + "]", 10.5f, PosC, FontStyle.Bold));
            MkBidi(d.Text, 11.5f, TextC, FontStyle.Regular, 14);
            AddTr(d.Text, 24);
            if (!string.IsNullOrEmpty(d.Example)) flow.Controls.Add(Mk("\u201C" + d.Example + "\u201D", 10.5f, Dim, FontStyle.Italic, 14));
            AddTr(d.Example, 24);
        }
        if (r.Examples.Count > 0 && Mode != "compact")
        {
            flow.Controls.Add(Sep(W));
            flow.Controls.Add(Mk("Examples", 10.5f, PosC, FontStyle.Bold));
            foreach (var ex in r.Examples)
            {
                MkBidi(ex[0], 10.5f, TextC, FontStyle.Regular, 8);
                MkBidi(ex[1], 11f, TransC, FontStyle.Regular, 8);
            }
        }
        if (n == 0 && !r.Loading) flow.Controls.Add(Mk("No result (offline). Check the connection or add a dictionary.", 10.5f, Dim));
        flow.ResumeLayout(true);
        var pref = flow.GetPreferredSize(Size.Empty);
        int sh = Math.Min(pref.Height + 4, 460);
        scroll.ResumeLayout(true);
        ClientSize = new Size(W + 24 + (pref.Height + 4 > 460 ? 20 : 0), 70 + sh + 24);
        Region = new Region(Round(new Rectangle(0, 0, Width, Height), 12));
        if (reposition)
        {
            var wa = Screen.FromPoint(anchor).WorkingArea;
            int x = anchor.X + 16, y = anchor.Y + 22;
            if (x + Width > wa.Right) x = anchor.X - Width - 16;
            if (y + Height > wa.Bottom) y = anchor.Y - Height - 16;
            x = Math.Max(wa.Left, x);
            y = Math.Max(wa.Top, y);
            Location = new Point(x, y);
        }
        if (!Visible) Show();
    }

    static GraphicsPath Round(Rectangle r, int rad)
    {
        var p = new GraphicsPath();
        int d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public void MarkSaved() { bSave.Text = "\u2714"; }
}

class App : ApplicationContext
{
    public static string Ver { get { var v = typeof(App).Assembly.GetName().Version; return v == null ? "0.0.0" : v.Major + "." + v.Minor + "." + v.Build; } }
    readonly Settings S = Settings.Load();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly Popup pop = new Popup();
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
    Point last;
    DateTime since = DateTime.UtcNow;
    bool fired;
    int gen;
    object voice;
    MainWindow win;
    Windows.Media.Playback.MediaPlayer player;

    public static bool StartupOn()
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                return k != null && k.GetValue("VidLingoDictionary") != null;
        }
        catch { return false; }
    }

    public static void SetStartup(bool on)
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
            {
                if (k == null) return;
                if (on) k.SetValue("VidLingoDictionary", "\"" + Compat.ProcessPath + "\"");
                else k.DeleteValue("VidLingoDictionary", false);
            }
        }
        catch { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vk);

    public App()
    {
        if (S.DictFolders == null) S.DictFolders = new List<string>();
        var oldPal = Th.Snapshot();
        Th.Set(S.Theme, S.CustomBg, S.CustomAccent);
        Th.Recolor(pop, oldPal, Th.Snapshot());
        Th.Changed += old =>
        {
            Th.Recolor(pop, old, Th.Snapshot());
            if (pop.Visible && pop.Cur != null) pop.Present(pop.Cur, pop.Anchor, false);
        };
        Dicts.Roots = S.DictFolders;
        System.Threading.Tasks.Task.Run(() => { Dicts.Load(); Dicts.Dirty = true; });
        History.Load();
        pop.Zoom = S.Zoom;
        pop.Mode = S.CardMode ?? "full";
        pop.FontName = S.CardFont ?? "Segoe UI";
        try { pop.MainColor = string.IsNullOrWhiteSpace(S.CardColor) ? (Color?)null : ColorTranslator.FromHtml(S.CardColor); } catch { pop.MainColor = null; }
        pop.TextScale = S.CardSize <= 0 ? 1.15 : S.CardSize;
        pop.OnZoom = z => { S.Zoom = z; S.Save(); };
        pop.OnSpeak = () => Speak(pop.Cur);
        pop.OnSave = () => SaveWord(pop.Cur);
        pop.OnOpenMain = () => { if (pop.Cur != null) win.Lookup(pop.Cur.Word); };
        win = new MainWindow(S, () => Rebuild(), () => { Dicts.Load(); Rebuild(); }, Speak, SaveWord, z => pop.Zoom = z);
        pop.OnSearch = async t =>
        {
            var w = (t ?? "").Trim();
            if (w.Length == 0) return;
            int my = ++gen;
            pop.Present(new Result { Word = w, Loading = true }, pop.Anchor, false);
            var r = await Lookup.Run(w, S, new[] { w });
            if (my == gen)
            {
                pop.Present(r, pop.Anchor, false);
                if (r.Offline.Count + r.Defs.Count > 0 || r.Translation != null) Lookups.Remember(w);
            }
        };
        var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillEllipse(new SolidBrush(Color.FromArgb(52, 120, 246)), 1, 1, 30, 30);
            g.DrawString("A", new Font("Segoe UI", 14f, FontStyle.Bold), Brushes.White, 6, 4);
        }
        try
        {
            tray.Icon = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetEntryAssembly().Location);
        }
        catch { }
        if (tray.Icon == null) tray.Icon = Icon.FromHandle(bmp.GetHicon());
        tray.Text = "VidLingo Dictionary v" + Ver;
        tray.Visible = true;
        tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) win.ShowMain(); };
        Rebuild();
        tick.Interval = 50;
        tick.Tick += (o, e) => Tick();
        tick.Start();
        win.ShowMain();
        tray.ShowBalloonTip(4000, "VidLingo Dictionary v" + Ver, "Hold Ctrl and rest the mouse on a word. Right-click the tray icon for options.", ToolTipIcon.Info);
    }

    bool TriggerDown()
    {
        switch (S.Trigger)
        {
            case "ctrl": return (GetAsyncKeyState(0x11) & 0x8000) != 0;
            case "alt": return (GetAsyncKeyState(0x12) & 0x8000) != 0;
            case "shift": return (GetAsyncKeyState(0x10) & 0x8000) != 0;
            default: return true;
        }
    }

    static double Dist(Point a, Point b) { return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)); }

    bool lastLmb;

    void Tick()
    {
        var p = Cursor.Position;
        bool lmb = (GetAsyncKeyState(0x01) & 0x8000) != 0;
        bool click = lmb && !lastLmb;
        lastLmb = lmb;
        if (Dicts.Dirty) { Dicts.Dirty = false; Rebuild(); }
        if (!pop.Visible) { pop.Pinned = false; pop.UserPinned = false; }
        else if (!pop.UserPinned)
        {
            bool inside = pop.Bounds.Contains(p);
            if (S.PanelMode == "click") { if (click && !inside) pop.Hide(); }
            else if (S.PanelMode == "auto")
            {
                if (pop.ContainsFocus) pop.Pinned = true;
                if (!pop.Pinned && !inside && Dist(p, pop.Anchor) > 60) pop.Hide();
            }
        }
        if (!S.Enabled) return;
        if (Dist(p, last) > 3) { last = p; since = DateTime.UtcNow; fired = false; return; }
        if (fired) return;
        if (pop.Visible && pop.Bounds.Contains(p) && S.Trigger == "none") return;
        if (!TriggerDown()) return;
        if ((DateTime.UtcNow - since).TotalMilliseconds < S.DwellMs) return;
        fired = true;
        var _ = DoLookup(p);
    }

    async Task DoLookup(Point p)
    {
        int my = ++gen;
        Ctx c = null;
        try { if (S.Ocr) c = await Grab.WordAt(p); } catch { }
        if (c == null) return;
        var word = Util.Clean(c.Word);
        if (word == null || my != gen) return;
        var phrases = new List<string>();
        var toks = c.Line.Select(x => Util.Clean(x) ?? "").ToList();
        for (int n = 3; n >= 2; n--)
            for (int st = Math.Max(0, c.Idx - n + 1); st <= c.Idx && st + n <= toks.Count; st++)
            {
                var seg = toks.Skip(st).Take(n).ToList();
                if (seg.Any(x => x.Length == 0)) continue;
                phrases.Add(string.Join(" ", seg));
            }
        pop.Pinned = false;
        pop.Present(new Result { Word = word, Loading = true }, p, !pop.UserPinned);
        var r = await Lookup.Run(word, S, phrases.ToArray());
        if (my != gen) return;
        pop.Present(r, p, !pop.UserPinned);
        if (r.Offline.Count + r.Defs.Count > 0 || r.Translation != null) Lookups.Remember(word);
    }

    public static List<string> VoiceNames()
    {
        var l = new List<string>();
        try
        {
            dynamic v = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice"));
            var vs = v.GetVoices();
            int n = vs.Count;
            for (int i = 0; i < n; i++) l.Add((string)vs.Item(i).GetDescription());
        }
        catch { }
        return l;
    }

    string FindAudio(string w)
    {
        var dir = S.AudioFolder;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;
        if (w.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        string[] exts = { ".mp3", ".wav", ".ogg", ".wma", ".m4a", ".flac" };
        foreach (var e in exts)
        {
            var f = Path.Combine(dir, w + e);
            if (File.Exists(f)) return f;
        }
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                if (Path.GetFileName(f).StartsWith(w + ".", StringComparison.OrdinalIgnoreCase) && exts.Contains(Path.GetExtension(f).ToLowerInvariant())) return f;
        }
        catch { }
        return null;
    }

    void PlayUri(Uri u)
    {
        if (player == null) player = new Windows.Media.Playback.MediaPlayer();
        player.Source = Windows.Media.Core.MediaSource.CreateFromUri(u);
        player.Play();
    }

    void Speak(Result r)
    {
        if (r == null || string.IsNullOrEmpty(r.Word)) return;
        var w = r.Word;
        try { var f = FindAudio(w); if (f != null) { PlayUri(new Uri(f)); return; } } catch { }
        try { if (!string.IsNullOrEmpty(r.Audio)) { PlayUri(new Uri(r.Audio)); return; } } catch { }
        if (!string.IsNullOrWhiteSpace(S.TtsCommand))
        {
            try
            {
                var safe = new string(w.Where(ch => char.IsLetterOrDigit(ch) || ch == ' ' || ch == '\'' || ch == '-').ToArray());
                var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c " + S.TtsCommand.Replace("{word}", safe)) { CreateNoWindow = true, UseShellExecute = false };
                System.Diagnostics.Process.Start(psi);
                return;
            }
            catch { }
        }
        try
        {
            if (voice == null) voice = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice"));
            dynamic v = voice;
            if (!string.IsNullOrEmpty(S.Voice))
            {
                var vs = v.GetVoices();
                int n = vs.Count;
                for (int i = 0; i < n; i++)
                    if ((string)vs.Item(i).GetDescription() == S.Voice) { v.Voice = vs.Item(i); break; }
            }
            v.Rate = Math.Max(-10, Math.Min(10, S.SpeechRate));
            v.Speak(w, 3);
        }
        catch { }
    }

    void SaveWord(Result r)
    {
        if (r == null) return;
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            try { SharedVocab.Update(r.Word, "en", x => { x.Saved = true; }); } catch { }
            string meaning = r.Translation;
            if (string.IsNullOrEmpty(meaning) && r.Offline.Count > 0)
            {
                // The first Arabic meaning of the entry is what the saved-words list should show.
                string english = null;
                foreach (var raw in (r.Offline[0].Text ?? "").Split('\n'))
                {
                    var ln = raw.Trim();
                    if (ln.Length == 0) continue;
                    if (ln[0] == '/' || ln[0] == '[' || ln.StartsWith("- ") || ln.StartsWith("ex:") || ln.StartsWith("syn:") || ln.StartsWith("ant:") || ln.StartsWith("forms:")) continue;
                    if (Util.IsArabic(ln)) { meaning = ln; break; }
                    if (english == null) english = ln;
                }
                if (string.IsNullOrEmpty(meaning)) meaning = english;
            }
            if (string.IsNullOrEmpty(meaning) && r.Defs.Count > 0) meaning = r.Defs[0].Text;
            if (meaning == null) meaning = "";
            var sf = Path.Combine(Settings.Dir, "saved.tsv");
            bool have = File.Exists(sf) && File.ReadLines(sf).Any(l => l.TrimStart('\uFEFF').Split('\t')[0].Equals(r.Word, StringComparison.OrdinalIgnoreCase));
            if (!have) File.AppendAllText(sf, r.Word + "\t" + meaning.Replace("\n", " ") + "\t" + DateTime.Now.ToString("yyyy-MM-dd") + "\r\n", new System.Text.UTF8Encoding(true));
            try { Srs.Ensure(r.Word); } catch { }
            pop.MarkSaved();
        }
        catch { }
    }

    ToolStripMenuItem Radio(string text, bool on, Action act)
    {
        var it = new ToolStripMenuItem(text) { Checked = on };
        it.Click += (o, e) => { act(); S.Save(); Rebuild(); };
        return it;
    }

    void Rebuild()
    {
        var m = new ContextMenuStrip();
        var ver = new ToolStripMenuItem("VidLingo Dictionary v" + Ver) { Enabled = false };
        m.Items.Add(ver);
        var openMain = new ToolStripMenuItem("Open VidLingo Dictionary", null, (o, e) => win.ShowMain());
        openMain.Font = new Font(openMain.Font, FontStyle.Bold);
        m.Items.Add(openMain);
        m.Items.Add(Radio("Enabled", S.Enabled, () => S.Enabled = !S.Enabled));
        var trig = new ToolStripMenuItem("Trigger key");
        trig.DropDownItems.Add(Radio("Hold Ctrl", S.Trigger == "ctrl", () => S.Trigger = "ctrl"));
        trig.DropDownItems.Add(Radio("Hold Alt", S.Trigger == "alt", () => S.Trigger = "alt"));
        trig.DropDownItems.Add(Radio("Hold Shift", S.Trigger == "shift", () => S.Trigger = "shift"));
        trig.DropDownItems.Add(Radio("Hover only (no key)", S.Trigger == "none", () => S.Trigger = "none"));
        m.Items.Add(trig);
        var lang = new ToolStripMenuItem("Translate to");
        foreach (var kv in new[] { new[] { "ar", "Arabic" }, new[] { "en", "English" }, new[] { "fr", "French" }, new[] { "es", "Spanish" }, new[] { "de", "German" }, new[] { "tr", "Turkish" }, new[] { "ru", "Russian" } })
        {
            var code = kv[0];
            lang.DropDownItems.Add(Radio(kv[1], S.Target == code, () => S.Target = code));
        }
        m.Items.Add(lang);
        var dw = new ToolStripMenuItem("Hover delay");
        foreach (var ms in new[] { 250, 450, 700, 1000 }) { var v = ms; dw.DropDownItems.Add(Radio(v + " ms", S.DwellMs == v, () => S.DwellMs = v)); }
        m.Items.Add(dw);
        m.Items.Add(Radio("Use online sources (optional)", S.Online, () => S.Online = !S.Online));
        m.Items.Add(Radio("Compact window", S.Compact, () => { S.Compact = !S.Compact; win.RefreshMode(); }));
        m.Items.Add(new ToolStripSeparator());
        var open = new ToolStripMenuItem("Open dictionaries folder");
        open.Click += (o, e) => { Dicts.Load(); Directory.CreateDirectory(Dicts.DirPath); System.Diagnostics.Process.Start("explorer.exe", Dicts.DirPath); };
        m.Items.Add(open);
        var reload = new ToolStripMenuItem("Reload dictionaries (" + Dicts.Count + " entries)");
        reload.Click += (o, e) => { Dicts.Load(); Rebuild(); };
        m.Items.Add(reload);
        var packs = new ToolStripMenuItem("Dictionary packs...");
        packs.Click += (o, e) => win.ShowPacks();
        m.Items.Add(packs);
        var saved = new ToolStripMenuItem("Open saved words");
        saved.Click += (o, e) =>
        {
            var f = Path.Combine(Settings.Dir, "saved.tsv");
            if (File.Exists(f)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = true });
        };
        m.Items.Add(saved);
        m.Items.Add(new ToolStripSeparator());
        var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
        bool on = run != null && run.GetValue("VidLingoDictionary") != null;
        var startup = new ToolStripMenuItem("Start with Windows") { Checked = on };
        startup.Click += (o, e) =>
        {
            try
            {
                if (on) run.DeleteValue("VidLingoDictionary", false);
                else run.SetValue("VidLingoDictionary", "\"" + Compat.ProcessPath + "\"");
            }
            catch { }
            Rebuild();
        };
        m.Items.Add(startup);
        var about = new ToolStripMenuItem("About");
        about.Click += (o, e) => MessageBox.Show("VidLingo Dictionary v" + Ver + "\r\nHover translate dictionary. Works offline.\r\n\r\nData and licences:\r\n- Wiktionary data via kaikki.org, Arabic and English editions (CC BY-SA 4.0)\r\n- Tatoeba sentence pairs, contributors (CC BY 2.0 FR)\r\n- Arabic WordNet via Open Multilingual Wordnet (CC BY-SA 3.0)\r\n- CMU Pronouncing Dictionary (BSD, Carnegie Mellon University)\r\n- WordNet 3.0, Princeton University (WordNet licence)\r\n- Optional online: dictionaryapi.dev, MyMemory, Tatoeba (CC BY 2.0 FR)\r\n\r\nData folder: " + Settings.Dir, "About VidLingo Dictionary");
        m.Items.Add(about);
        var exit = new ToolStripMenuItem("Exit");
        exit.Click += (o, e) => { tray.Visible = false; Application.Exit(); };
        m.Items.Add(exit);
        tray.ContextMenuStrip = m;
    }
}
