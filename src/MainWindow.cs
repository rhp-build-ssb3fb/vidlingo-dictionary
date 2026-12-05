using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

class Btn3D : Button
{
    bool down, hot;
    public Btn3D()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
    }
    static Color Adj(Color c, int n)
    {
        return Color.FromArgb(Math.Max(0, Math.Min(255, c.R + n)), Math.Max(0, Math.Min(255, c.G + n)), Math.Max(0, Math.Min(255, c.B + n)));
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        var b = BackColor;
        Color top = Adj(b, hot ? 26 : 16), bot = Adj(b, -16);
        if (down) { var t = top; top = bot; bot = t; }
        using (var br = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), top, bot, 90f)) g.FillRectangle(br, r);
        using (var pen = new Pen(Color.FromArgb(90, 0, 0, 0))) g.DrawRectangle(pen, r);
        if (!down) using (var pen = new Pen(Color.FromArgb(80, 255, 255, 255))) g.DrawLine(pen, 1, 1, Math.Max(1, Width - 3), 1);
        var rect = ClientRectangle;
        if (down) rect.Offset(1, 1);
        if (Image != null)
        {
            // The icon buttons carry a picture instead of text; this control paints itself, so it
            // has to draw the picture too.
            var ir = new Rectangle((Width - Image.Width) / 2, (Height - Image.Height) / 2, Image.Width, Image.Height);
            if (down) ir.Offset(1, 1);
            g.DrawImage(Image, ir);
            return;
        }
        var fl = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        if (TextAlign == ContentAlignment.MiddleLeft) { fl |= TextFormatFlags.Left; rect.X += 12; rect.Width -= 12; }
        else fl |= TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(g, Text, Font, rect, Enabled ? ForeColor : Th.Dim, fl);
    }
}


// The word card, drawn like the VidLingo video player's popup:
// a small language tab, a dark rounded card, the word with pronunciation chips,
// then one section per part of speech with the Arabic meanings in bold and the
// English definitions under them.
class Pill : Control
{
    public int Radius = 8;
    public Pill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    public static GraphicsPath RoundRect(Rectangle r, int rad)
    {
        var p = new GraphicsPath();
        int d = Math.Max(2, rad * 2);
        if (r.Width <= d || r.Height <= d) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = RoundRect(r, Radius))
        using (var b = new SolidBrush(BackColor)) g.FillPath(b, path);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

public class Blk
{
    public string Pos = "";
    public List<string> Ar = new List<string>();
    public List<string> Gl = new List<string>();
    // Senses the pack tagged archaic, obsolete or figurative: kept, but shown behind a control.
    public List<KeyValuePair<string, string>> More = new List<KeyValuePair<string, string>>();
    public List<string> Ex = new List<string>();
    public List<string> Syn = new List<string>();
    public List<string> Ant = new List<string>();
    public List<string> Forms = new List<string>();
}

class ResultView : Panel
{
    Dictionary<string, string> tr;
    public double Zoom = 1.0;
    // Word card look, set from the settings: full or compact, font family, text colour and size.
    public string Mode = "full";
    public string FontName = "Segoe UI";
    public Color? MainColor;
    public double TextScale = 1.15;
    public Action<int> OnCtrlWheel;
    public Action<string> OnSpeakWord;
    public Action<string, string> OnSaveWord;
    readonly ToolTip rtt = new ToolTip { InitialDelay = 250, AutoPopDelay = 8000 };
    readonly FlowLayoutPanel flow = new FlowLayoutPanel();
    Result cur;
    int lastW;
    int W { get { return Math.Max(300, Width - 50); } }
    static Color Bg { get { return Th.Bg; } }
    static Color HeadC { get { return Th.Head; } }
    static Color PosC { get { return Th.Pos; } }
    static Color TransC { get { return Th.Trans; } }
    static Color Dim { get { return Th.Dim; } }
    static Color TextC { get { return Th.ResText; } }
    Control host;
    int cw;
    Color lbg = Th.Bg;
    public Func<string, bool> IsSaved;
    public Func<string, bool> OnToggleSave;

    // Colours of the word card, the same as the video player's popup.
    static readonly Color TabBg = Color.FromArgb(0x34, 0x39, 0x57);
    static readonly Color TabText = Color.FromArgb(0xE6, 0xE8, 0xF5);
    static readonly Color CardBg = Color.FromArgb(0x26, 0x2A, 0x3E);
    static readonly Color CardWord = Color.White;
    static readonly Color ChipWord = Color.FromArgb(0x6C, 0x63, 0xF2);
    static readonly Color ChipBg = Color.FromArgb(0x36, 0x3B, 0x59);
    static readonly Color ChipText = Color.FromArgb(0xE6, 0xE8, 0xF5);
    static readonly Color CardDiv = Color.FromArgb(0x3A, 0x3F, 0x5E);
    static readonly Color CardPos = Color.FromArgb(0x9E, 0xA3, 0xC8);
    static readonly Color CardDef = Color.FromArgb(0xD3, 0xD6, 0xEA);
    static readonly Color CardSection = Color.FromArgb(0x7F, 0x84, 0xA8);
    static readonly Color CardIcon = Color.FromArgb(0xB9, 0xBC, 0xD6);
    static readonly Color CardStar = Color.FromArgb(0x8B, 0x7B, 0xFF);

    public ResultView()
    {
        AutoScroll = true;
        BackColor = Bg;
        flow.FlowDirection = FlowDirection.TopDown;
        flow.WrapContents = false;
        flow.AutoSize = true;
        flow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        flow.BackColor = Bg;
        flow.Location = new Point(14, 10);
        host = flow;
        cw = 300;
        Controls.Add(flow);
        MouseWheel += Wheel;
        flow.MouseWheel += Wheel;
        Resize += (o, e) => { if (cur != null && Math.Abs(lastW - Width) > 25) Render(cur); };
    }

    void Wheel(object o, MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) != 0 && OnCtrlWheel != null) OnCtrlWheel(e.Delta);
    }

    Label Mk(string t, float size, Color c, FontStyle st = FontStyle.Regular, int indent = 0)
    {
        bool rtl = Util.IsArabic(t);
        var f = new Font("Segoe UI", (float)(size * Zoom), st);
        int w = cw - indent;
        var sz = TextRenderer.MeasureText(t, f, new Size(w, 0), TextFormatFlags.WordBreak | (rtl ? TextFormatFlags.RightToLeft : 0));
        var l = new Label { Text = t, Font = f, ForeColor = c, AutoSize = false, Width = w, Height = sz.Height + 6, Margin = new Padding(indent, 0, 0, 2), BackColor = lbg };
        if (rtl) l.RightToLeft = RightToLeft.Yes;
        l.MouseWheel += Wheel;
        return l;
    }

    Label Sep()
    {
        return new Label { AutoSize = false, Width = cw, Height = 1, BackColor = Th.Sep, Margin = new Padding(0, 4, 0, 6) };
    }

    static string FirstMeaning(string text)
    {
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var ln = raw.Trim();
            if (ln.Length == 0 || ln[0] == '=' || ln[0] == '"') continue;
            if (ln[0] == '[' && ln.IndexOf(']') > 0) { ln = ln.Substring(ln.IndexOf(']') + 1).Trim(); if (ln.Length == 0) continue; }
            return ln;
        }
        return "";
    }

    static string FirstPos(string text)
    {
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var ln = raw.Trim();
            if (ln.Length > 2 && ln[0] == '[')
            {
                int c = ln.IndexOf(']');
                if (c > 1) return ln.Substring(1, c - 1);
            }
        }
        return "";
    }

    Control HeadRow(string head, string text)
    {
        var row = new Panel { Width = cw, Height = (int)(34 * Math.Max(1.0, Zoom)), BackColor = lbg, Margin = new Padding(0, 0, 0, 2) };
        var l = new Label { Text = head, Font = new Font("Segoe UI", (float)(14f * Zoom), FontStyle.Bold), ForeColor = HeadC, AutoSize = true, Location = new Point(0, 4), BackColor = lbg };
        l.MouseWheel += Wheel;
        row.Controls.Add(l);
        var pos = FirstPos(text);
        if (pos.Length > 0)
        {
            var pf = new Font("Segoe UI", (float)(9f * Zoom), FontStyle.Regular);
            var psz = TextRenderer.MeasureText(pos, pf);
            var pl = new Label { Text = pos, Font = pf, ForeColor = Th.UiText, BackColor = PosC, AutoSize = false, Size = new Size(psz.Width + 16, psz.Height + 6), TextAlign = ContentAlignment.MiddleCenter };
            pl.Location = new Point(Math.Max(0, cw - pl.Width), 6);
            row.Controls.Add(pl);
        }
        return row;
    }

    Control ActionRow(string head, string text)
    {
        var row = new Panel { Width = cw, Height = 38, BackColor = lbg, Margin = new Padding(0, 2, 0, 0) };
        var sp = new Button { Text = "\U0001F50A", Size = new Size(36, 32), FlatStyle = FlatStyle.Flat, ForeColor = Color.FromArgb(40, 170, 200), BackColor = lbg, Font = new Font("Segoe UI Emoji", 11f), Location = new Point(Math.Max(0, cw - 78), 2), TabStop = false };
        sp.FlatAppearance.BorderSize = 0;
        sp.Click += (o, e) => { if (OnSpeakWord != null) OnSpeakWord(head); };
        rtt.SetToolTip(sp, "Pronounce this word");
        bool saved = IsSaved != null && IsSaved(head);
        var st = new Button { Text = saved ? "\u2605" : "\u2606", Size = new Size(36, 32), FlatStyle = FlatStyle.Flat, ForeColor = saved ? Color.FromArgb(255, 200, 87) : Dim, BackColor = lbg, Font = new Font("Segoe UI Emoji", 11f), Location = new Point(Math.Max(0, cw - 40), 2), TabStop = false };
        st.FlatAppearance.BorderSize = 0;
        st.Click += (o, e) => { if (OnSaveWord != null) OnSaveWord(head, FirstMeaning(text)); st.Text = "\u2605"; st.ForeColor = Color.FromArgb(255, 200, 87); };
        rtt.SetToolTip(st, "Save this word to favourites");
        row.Controls.Add(sp);
        row.Controls.Add(st);
        return row;
    }

    void AddTr(string key, int indent)
    {
        string t;
        if (tr != null && key != null && tr.TryGetValue(key, out t)) host.Controls.Add(Mk(t, 11.5f, TransC, FontStyle.Regular, indent));
    }

    void AddLines(string text)
    {
        foreach (var raw in text.Split('\n'))
        {
            var ln = raw.Trim();
            if (ln.Length == 0) continue;
            if (ln[0] == '[' && ln.IndexOf(']') > 0)
            {
                int c = ln.IndexOf(']');
                host.Controls.Add(Mk(ln.Substring(0, c + 1), 10.5f, PosC, FontStyle.Bold, 14));
                var rest = ln.Substring(c + 1).Trim();
                if (rest.Length > 0) { host.Controls.Add(Mk(rest, 12f, Util.IsArabic(rest) ? TransC : TextC, FontStyle.Regular, 24)); AddTr(rest, 34); }
            }
            else if (ln[0] == '=') host.Controls.Add(Mk(ln, 10.5f, Dim, FontStyle.Regular, 24));
            else if (ln[0] == '"') { host.Controls.Add(Mk(ln, 10.5f, Dim, FontStyle.Italic, 24)); AddTr(ln, 34); }
            else host.Controls.Add(Mk(ln, 12f, Util.IsArabic(ln) ? TransC : TextC, FontStyle.Regular, 14));
        }
    }

    public void Clear()
    {
        cur = null;
        foreach (Control c in flow.Controls.Cast<Control>().ToList()) { flow.Controls.Remove(c); c.Dispose(); }
    }

    int innerW = 300;
    double Z { get { return Math.Max(0.8, Zoom); } }

    static string PosAr(string p)
    {
        switch ((p ?? "").Trim().ToLowerInvariant())
        {
            case "noun": return "اسم"; case "verb": return "فعل"; case "adj": case "adjective": return "صفة";
            case "adv": case "adverb": return "حال"; case "prep": return "حرف جر"; case "pron": return "ضمير";
            case "conj": return "حرف عطف"; case "intj": return "تعجب"; case "det": return "محدد";
            case "name": return "علم"; case "num": return "عدد"; case "phrase": return "عبارة";
            case "abbr": return "اختصار"; case "aux": case "modal": return "فعل مساعد"; case "excl": return "تعجب";
            default: return p ?? "";
        }
    }

    static bool IsPosWord(string t)
    {
        var p = (t ?? "").Trim().Trim('[', ']', ' ').ToLowerInvariant();
        switch (p)
        {
            case "noun": case "verb": case "adj": case "adjective": case "adv": case "adverb":
            case "prep": case "pron": case "conj": case "intj": case "det": case "num": case "name":
            case "phrase": case "abbr": case "aux": case "modal": case "excl": case "prefix": case "suffix":
                return true;
        }
        return false;
    }

    /// <summary>
    /// The headword with its syllable breaks, from the dictionary data when it has them and from
    /// the rule-based splitter otherwise. A word we cannot split with confidence stays whole.
    /// </summary>
    internal static string WithSyllables(Result r)
    {
        if (r == null || string.IsNullOrEmpty(r.Word)) return "";
        List<string> parts = null;
        foreach (var e in r.Offline)
            if (e.Syllables != null && e.Syllables.Count > 1) { parts = e.Syllables; break; }
        if (parts == null)
        {
            var w = r.Word;
            bool plain = w.Length >= 4 && w.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'));
            if (plain) parts = Util.Syllabify(w);
        }
        if (parts == null || parts.Count < 2) return r.Word;
        if (string.Equals(string.Join("", parts), r.Word, StringComparison.OrdinalIgnoreCase)) return string.Join("\u00B7", parts);
        return r.Word;
    }

    static IEnumerable<string> SplitList(string t)
    {
        return (t ?? "").Split(new[] { ',', '،', ';' }).Select(x => x.Trim()).Where(x => x.Length > 0);
    }

    // Groups every dictionary entry into one section per part of speech.
    List<Blk> BuildBlocks(Result r)
    {
        var blocks = new List<Blk>();
        Func<string, Blk> Cur = pos =>
        {
            var key = (pos ?? "").Trim();
            var b = blocks.FirstOrDefault(x => string.Equals(x.Pos, key, StringComparison.OrdinalIgnoreCase));
            if (b == null) { b = new Blk { Pos = key }; blocks.Add(b); }
            return b;
        };
        foreach (var e in r.Offline)
        {
            var pos = "";
            foreach (var raw in (e.Text ?? "").Split('\n'))
            {
                var ln = raw.Trim();
                if (ln.Length == 0) continue;
                var low = ln.ToLowerInvariant();
                if (low.StartsWith("syn:")) { Cur(pos).Syn.AddRange(SplitList(ln.Substring(4))); continue; }
                if (low.StartsWith("ant:")) { Cur(pos).Ant.AddRange(SplitList(ln.Substring(4))); continue; }
                if (low.StartsWith("forms:")) { Cur(pos).Forms.AddRange(SplitList(ln.Substring(6))); continue; }
                if (low.StartsWith("ex:")) { Cur(pos).Ex.Add(ln.Substring(3).Trim()); continue; }
                if (ln.Length > 1 && ln[0] == '/' && ln[ln.Length - 1] == '/') continue;
                if (ln.Length > 3 && ln[0] == '-' && ln[1] == ' ' && ln[2] == '[')
                {
                    // "- [archaic] text": a labelled sense, kept out of the main list.
                    int close = ln.IndexOf(']');
                    if (close > 3)
                    {
                        var tag = ln.Substring(3, close - 3).Trim();
                        var body = ln.Substring(close + 1).Trim();
                        if (body.Length > 0) { Cur(pos).More.Add(new KeyValuePair<string, string>(tag, body)); continue; }
                    }
                }
                if (ln.StartsWith("- ")) { Cur(pos).Gl.Add(ln.Substring(2).Trim()); continue; }
                if (IsPosWord(ln)) { pos = ln.Trim('[', ']', ' '); Cur(pos); continue; }
                if (System.Text.RegularExpressions.Regex.IsMatch(ln, "^[A-Za-z][A-Za-z'\\-]*$"))
                {
                    // A line that is one bare word is a variant spelling from the source data
                    // (watereth, wahter). It is neither a meaning nor a form a learner needs.
                    continue;
                }
                if (Util.IsArabic(ln))
                {
                    var b = Cur(pos);
                    foreach (var a in SplitList(ln))
                    {
                        if (System.Text.RegularExpressions.Regex.IsMatch(a, "[A-Za-z]"))
                        {
                            // Mixed Arabic and English on one line is a translated example, not a meaning.
                            if (!b.Ex.Contains(a)) b.Ex.Add(a);
                        }
                        else if (!b.Ar.Contains(a)) b.Ar.Add(a);
                    }
                    continue;
                }
                Cur(pos).Gl.Add(ln);
            }
        }
        foreach (var d in r.Defs)
        {
            var b = Cur((d.Pos ?? "").Trim());
            if (!string.IsNullOrEmpty(d.Text)) b.Gl.Add(d.Text);
            if (!string.IsNullOrEmpty(d.Example)) b.Ex.Add(d.Example);
        }
        return blocks.Where(b => b.Ar.Count + b.Gl.Count + b.Ex.Count > 0).ToList();
    }

    Font CardFont(float size, FontStyle st)
    {
        try { return new Font(string.IsNullOrEmpty(FontName) ? "Segoe UI" : FontName, (float)(size * Z * TextScale), st); }
        catch { return new Font("Segoe UI", (float)(size * Z * TextScale), st); }
    }

    Label CL(Control parent, string t, float size, Color c, FontStyle st = FontStyle.Regular, int indent = 0, bool wrap = true)
    {
        bool rtl = Util.IsArabic(t);
        if (MainColor.HasValue && (c == CardWord || c == CardDef)) c = MainColor.Value;
        var f = CardFont(size, st);
        int w = Math.Max(40, innerW - indent);
        // Measure once as a single line: a label that fits does not reserve a second line, which
        // is what left the tall empty gaps. Only wrap when the text really is wider than the card.
        var one = TextRenderer.MeasureText(t, f, new Size(10000, 10000), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        var sz = wrap && one.Width > w
            ? TextRenderer.MeasureText(t, f, new Size(w, 0), TextFormatFlags.WordBreak | (rtl ? TextFormatFlags.RightToLeft : 0))
            : one;
        var l = new Label { Text = t, Font = f, ForeColor = c, BackColor = CardBg, AutoSize = false, Width = w, Height = sz.Height + 2, Margin = new Padding(indent, 0, 0, 1) };
        if (rtl) l.RightToLeft = RightToLeft.Yes;
        l.MouseWheel += Wheel;
        if (parent != null) parent.Controls.Add(l);
        return l;
    }

    /// <summary>
    /// Splits a line into runs of Arabic and non-Arabic text so each run can be drawn in its own
    /// direction. One paragraph holding both directions is what turns an entry into a bidi mess.
    /// </summary>
    static List<string> ScriptRuns(string text)
    {
        var runs = new List<string>();
        if (string.IsNullOrEmpty(text)) return runs;
        var sb = new System.Text.StringBuilder();
        bool? ar = null;
        foreach (var ch in text)
        {
            bool isAr = (ch >= 0x0600 && ch <= 0x06FF) || (ch >= 0x0750 && ch <= 0x077F) || (ch >= 0xFB50 && ch <= 0xFEFF);
            bool neutral = char.IsWhiteSpace(ch) || char.IsPunctuation(ch) || char.IsSymbol(ch);
            if (ar == null || neutral || isAr == ar.Value)
            {
                if (!neutral) ar = isAr;
                sb.Append(ch);
            }
            else
            {
                runs.Add(sb.ToString().Trim());
                sb.Clear();
                sb.Append(ch);
                ar = isAr;
            }
        }
        if (sb.Length > 0) runs.Add(sb.ToString().Trim());
        return runs.Where(x => x.Length > 0).ToList();
    }

    /// <summary>Adds a line that may mix Arabic and English as one label per direction.</summary>
    void AddBidi(Control card, string text, float size, Color c, FontStyle st = FontStyle.Regular)
    {
        var runs = ScriptRuns(text ?? "");
        if (runs.Count <= 1) { CL(card, text, size, c, st); return; }
        foreach (var run in runs) CL(card, run, size, c, st);
    }

    Button IconBtn(Control parent, string glyph, Color c, int x, int y, Action click, string tip, string icon = null)
    {
        var b = new Button { Text = glyph, Location = new Point(x, y), Size = new Size(28, 26), FlatStyle = FlatStyle.Flat, ForeColor = c, BackColor = CardBg, Font = new Font("Segoe UI Symbol, Segoe UI Emoji", (float)(12 * Z)), TabStop = false };
        if (icon != null) Icons.Apply(b, icon, 16);
        b.FlatAppearance.BorderSize = 0;
        b.Click += (o, e) => { try { click(); } catch { } };
        b.MouseWheel += Wheel;
        if (tip != null) rtt.SetToolTip(b, tip);
        if (parent != null) parent.Controls.Add(b);
        return b;
    }

    Pill Chip(Control parent, string text, Color bg, Color fg)
    {
        var f = new Font("Segoe UI", (float)(11 * Z), FontStyle.Regular);
        var sz = TextRenderer.MeasureText(text, f, new Size(1000, 0), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        var p = new Pill { Text = text, Font = f, BackColor = bg, ForeColor = fg, Radius = 9, Size = new Size(sz.Width + 22, sz.Height + 8), Margin = new Padding(0, 2, 6, 0) };
        p.MouseWheel += Wheel;
        if (parent != null) parent.Controls.Add(p);
        return p;
    }

    FlowLayoutPanel NewCard()
    {
        var card = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = CardBg, Padding = new Padding(16, 12, 16, 14), Margin = new Padding(0, 0, 0, 12) };
        card.Paint += (o, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Th.Bg)) g.FillRectangle(bg, new Rectangle(0, 0, card.Width, card.Height));
            using (var path = Pill.RoundRect(new Rectangle(0, 0, card.Width - 1, card.Height - 1), 14))
            using (var b = new SolidBrush(CardBg)) g.FillPath(b, path);
        };
        card.MouseWheel += Wheel;
        return card;
    }

    /// <summary>How many controls the last render produced; the self-test uses it to compare modes.</summary>
    public int ControlCount()
    {
        int n = 0;
        void Walk(Control c) { foreach (Control x in c.Controls) { n++; Walk(x); } }
        Walk(this);
        return n;
    }

    /// <summary>Tagged senses the last render put behind the control, and how many a click revealed.</summary>
    public int LastMoreCount;
    public int LastMoreOpened;

    // A layout that re-enters Render is a stack overflow with no trace, so count the depth and
    // turn it into an ordinary exception that names the problem.
    [ThreadStatic] static int _depth;

    public int Render(Result r)
    {
        if (++_depth > 10)
        {
            _depth = 0;
            throw new InvalidOperationException("ResultView.Render re-entered itself more than 10 times; layout is looping");
        }
        try { return RenderCore(r); }
        finally { _depth--; }
    }

    int RenderCore(Result r)
    {
        cur = r;
        lastW = Width;
        tr = r.Tr;
        host = flow; cw = W; lbg = Th.Bg;
        BackColor = Th.Bg; flow.BackColor = Th.Bg;
        SuspendLayout();
        flow.SuspendLayout();
        LastMoreCount = 0;
        LastMoreOpened = 0;
        foreach (Control c in flow.Controls.Cast<Control>().ToList()) { flow.Controls.Remove(c); c.Dispose(); }
        if (r.Loading)
        {
            host.Controls.Add(Mk("Looking up...", 12f, Dim));
            flow.ResumeLayout(true);
            ResumeLayout(true);
            return 0;
        }

        var blocks = BuildBlocks(r);
        int n = blocks.Count + (r.Translation != null ? 1 : 0) + (r.Examples.Count > 0 ? 1 : 0);

        var tab = new Pill { Text = r.Arabic ? "ARABIC  \u2192  ENGLISH" : "ENGLISH  \u2192  ARABIC", BackColor = TabBg, ForeColor = TabText, Font = new Font("Segoe UI", (float)(10 * Z), FontStyle.Bold), Radius = 9, Margin = new Padding(16, 0, 0, 0) };
        var tsz = TextRenderer.MeasureText(tab.Text, tab.Font);
        tab.Size = new Size(tsz.Width + 26, tsz.Height + 10);
        host.Controls.Add(tab);

        var card = NewCard();
        innerW = Math.Max(200, W - 34);

        var head = new Panel { Width = innerW, Height = (int)(32 * Z), BackColor = CardBg, Margin = new Padding(0, 0, 0, 2) };
        var wordL = new Label { Text = WithSyllables(r), Font = new Font("Segoe UI", (float)(22 * Z), FontStyle.Bold), ForeColor = CardWord, BackColor = CardBg, AutoSize = true, Location = new Point(0, 0) };
        wordL.MouseWheel += Wheel;
        head.Controls.Add(wordL);
        bool saved = IsSaved != null && IsSaved(r.Word);
        Button st = null;
        st = IconBtn(head, saved ? "\u2605" : "\u2606", saved ? CardStar : CardIcon, Math.Max(0, innerW - 30), 0, () =>
        {
            bool nowSaved;
            if (OnToggleSave != null) nowSaved = OnToggleSave(r.Word);
            else { if (OnSaveWord != null) OnSaveWord(r.Word, FirstMeaning(r.Offline.Count > 0 ? r.Offline[0].Text : null)); nowSaved = true; }
            if (st != null) { st.Text = nowSaved ? "\u2605" : "\u2606"; st.ForeColor = nowSaved ? CardStar : CardIcon; Icons.Apply(st, nowSaved ? "star-on" : "star-off", 16); }
        }, saved ? "Remove from favourites" : "Save this word", saved ? "star-on" : "star-off");
        card.Controls.Add(head);

        var pron = new FlowLayoutPanel { Width = innerW, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = CardBg, Margin = new Padding(0, 2, 0, 4) };
        var spk = new Button { Text = "\U0001F50A", Size = new Size(26, 26), FlatStyle = FlatStyle.Flat, ForeColor = CardIcon, BackColor = CardBg, Font = new Font("Segoe UI Emoji", (float)(10 * Z)), TabStop = false, Margin = new Padding(0, 2, 6, 0) };
        spk.FlatAppearance.BorderSize = 0;
        Icons.Apply(spk, "speaker", 16);
        spk.Click += (o, e) => { if (OnSpeakWord != null) OnSpeakWord(r.Word); };
        rtt.SetToolTip(spk, "Pronounce this word");
        spk.MouseWheel += Wheel;
        pron.Controls.Add(spk);
        pron.Controls.Add(Chip(null, r.Word, ChipWord, Color.White));
        var ipa = !string.IsNullOrEmpty(r.Phonetic) ? r.Phonetic : "";
        if (ipa.Length > 0) pron.Controls.Add(Chip(null, ipa, ChipBg, ChipText));
        if (!string.IsNullOrEmpty(r.Lemma) && !string.Equals(r.Lemma, r.Word, StringComparison.OrdinalIgnoreCase)) pron.Controls.Add(Chip(null, "form: " + r.Lemma, ChipBg, CardPos));
        foreach (Control c in pron.Controls.Cast<Control>().ToList()) { } // keep order
        card.Controls.Add(pron);

        var div = new Panel { Width = innerW, Height = 1, BackColor = CardDiv, Margin = new Padding(0, 4, 0, 8) };
        card.Controls.Add(div);

        if (blocks.Count == 0 && r.Translation == null)
            CL(card, "No entry in the offline dictionaries for this word.", 11f, CardPos);

        foreach (var b in blocks)
        {
            if (b.Pos.Length > 0)
            {
                var pl = CL(card, b.Pos + " \u2022 " + PosAr(b.Pos), 10.5f, CardPos, FontStyle.Regular);
                pl.Margin = new Padding(0, 6, 0, 1);
            }
            if (b.Ar.Count > 0)
            {
                var arParts = new List<string>();
                foreach (var a in b.Ar.Distinct())
                    foreach (var run in ScriptRuns(a))
                        if (Util.IsArabic(run) && !arParts.Contains(run)) arParts.Add(run);
                var arText = string.Join("\u060C ", arParts.Take(8));
                var ar = CL(card, arText, 15f, CardWord, FontStyle.Bold);
                ar.Margin = new Padding(0, 0, 0, 3);
            }
            int maxDefs = Mode == "compact" ? 2 : 3;
            var glist = b.Gl.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var g in glist.Take(maxDefs)) CL(card, "\u2022 " + g, 10.5f, CardDef);
            if (Mode == "compact") continue;
            // Everything past the third definition, and every labelled sense, waits behind one control:
            // the card answers "what does this word mean", not "list every sense in the file".
            var extra = glist.Skip(maxDefs).Take(6).ToList();
            if (b.More.Count + extra.Count > 0)
            {
                var hidden = new List<Control>();
                var link = CL(card, "more senses (" + (b.More.Count + extra.Count) + ")", 9f, CardSection, FontStyle.Bold);
                link.Cursor = Cursors.Hand;
                LastMoreCount += b.More.Count + extra.Count;
                foreach (var g in extra)
                {
                    var hl = CL(card, "\u2022 " + g, 10.5f, CardPos);
                    hl.Visible = false;
                    hidden.Add(hl);
                }
                foreach (var m in b.More)
                {
                    var hl = CL(card, "\u2022 " + m.Value + "  \u00B7 " + m.Key, 10.5f, CardPos);
                    hl.Visible = false;
                    hidden.Add(hl);
                }
                link.Click += (o, e) =>
                {
                    foreach (var h in hidden) h.Visible = true;
                    LastMoreOpened += hidden.Count;
                    link.Visible = false;
                    card.PerformLayout();
                };
            }
        }
        if (Mode == "compact")
        {
            host.Controls.Add(card);
            flow.ResumeLayout(true);
            ResumeLayout(true);
            AutoScrollPosition = new Point(0, 0);
            return n;
        }

        if (r.Translation != null)
        {
            CL(card, "\u0645\u0646 \u0627\u0644\u062a\u0631\u062c\u0645\u0629 \u0627\u0644\u0622\u0644\u064a\u0629", 9f, CardSection, FontStyle.Bold).Margin = new Padding(0, 8, 0, 2);
            CL(card, r.Translation, 15f, CardWord, FontStyle.Bold);
        }

        var exs = blocks.SelectMany(b => b.Ex).Distinct().Take(3).ToList();
        if (exs.Count == 0) foreach (var pair in r.Examples.Take(3)) exs.Add(pair[0] + (string.IsNullOrEmpty(pair[1]) ? "" : "\n" + pair[1]));
        if (exs.Count > 0)
        {
            CL(card, "EXAMPLES", 9f, CardSection, FontStyle.Bold).Margin = new Padding(0, 10, 0, 3);
            foreach (var ex in exs)
            {
                var parts = ex.Split('\n');
                AddBidi(card, parts[0], 10.5f, CardDef);
                if (parts.Length > 1) AddBidi(card, parts[1], 10.5f, Color.FromArgb(0xC9, 0xB9, 0x6A));
            }
        }

        var syn = blocks.SelectMany(b => b.Syn).Distinct().Take(12).ToList();
        var ant = blocks.SelectMany(b => b.Ant).Distinct().Take(10).ToList();
        var forms = blocks.SelectMany(b => b.Forms).Distinct().Take(4).ToList();
        if (syn.Count > 0) { CL(card, "SYNONYMS", 9f, CardSection, FontStyle.Bold).Margin = new Padding(0, 10, 0, 3); CL(card, string.Join("  \u00B7  ", syn), 10.5f, ChipText); }
        if (ant.Count > 0) { CL(card, "ANTONYMS", 9f, CardSection, FontStyle.Bold).Margin = new Padding(0, 8, 0, 3); CL(card, string.Join("  \u00B7  ", ant), 10.5f, ChipText); }
        if (forms.Count > 0) { CL(card, "WORD FORMS", 9f, CardSection, FontStyle.Bold).Margin = new Padding(0, 8, 0, 3); CL(card, string.Join("  \u00B7  ", forms), 10.5f, ChipText); }

        host.Controls.Add(card);
        flow.ResumeLayout(true);
        ResumeLayout(true);
        AutoScrollPosition = new Point(0, 0);
        return n;
    }
}

partial class MainWindow : Form
{
    readonly Settings S;
    readonly Action changed, reload;
    readonly Action<Result> speak, save;
    readonly Action<double> zoomChanged;
    readonly Panel pDict = new Panel(), pDicts = new Panel(), pSet = new Panel();
    readonly Panel[] navBox = new Panel[4];
    readonly Label[] navIcon = new Label[4];
    readonly Label[] navText = new Label[4];
    Panel navHost; Label lblTitle; Button btnGear;
    static readonly string[] navNames = { "Dictionary", "History", "Dictionaries", "Settings" };
    static readonly string[] navGlyphs = { "\U0001F50D", "\U0001F552", "\U0001F4DA", "\u2699\uFE0F" };
    static readonly string[] navIcons = { "search", "history", "books", "settings" };
    static readonly string[] navTips = { "Look up words and read definitions (Ctrl+T opens a new tab)", "Words you searched before", "Manage dictionaries and watched folders", "Hover, language and other options" };
    readonly Panel pHist = new Panel();
    readonly ListView lvh = new ListView();
    readonly TextBox boxh = new TextBox();
    readonly CheckBox cbOnline = new CheckBox();
    readonly CheckBox cbTr = new CheckBox();
    readonly TextBox box = new TextBox();
    readonly Label lblCount = new Label();
    readonly ResultView view = new ResultView();
    readonly ListView lv = new ListView();
    readonly Label lblDicts = new Label();
    readonly Label lblStatus = new Label { AutoSize = true, ForeColor = Dim, Font = new Font("Segoe UI", 9f), Text = "Loading dictionaries..." };
    readonly CheckBox cbEnabled = new CheckBox(), cbOcr = new CheckBox(), cbStart = new CheckBox();
    readonly ComboBox cbTrig = new ComboBox(), cbLang = new ComboBox();
    readonly NumericUpDown nudDwell = new NumericUpDown();
    Panel side, strip, hdr;
    readonly ToolTip tt = new ToolTip { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 8000 };
    readonly System.Windows.Forms.Timer liveT = new System.Windows.Forms.Timer { Interval = 300 };
    readonly System.Windows.Forms.Timer idleT = new System.Windows.Forms.Timer { Interval = 900 };
    readonly FlowLayoutPanel sugBar = new FlowLayoutPanel();
    readonly CheckBox cbAuto = new CheckBox(), cbCompact = new CheckBox();
    readonly ListBox lbFolders = new ListBox();
    Button btnMode, starBtn;
    readonly Panel pQuiz = new Panel();
    readonly Label qWord = new Label(), qInfo = new Label();
    readonly Button[] qOpt = new Button[4];
    readonly Random rnd = new Random();
    string qAnswer, qSpeak, favFilter = "all";
    int qTotal, qCorrect;
    readonly ComboBox cbTheme = new ComboBox(), cbVoice = new ComboBox();
    readonly ComboBox cbCardMode = new ComboBox(), cbCardFont = new ComboBox();
    readonly NumericUpDown nudCardSize = new NumericUpDown();
    readonly NumericUpDown nudRate = new NumericUpDown();
    readonly TextBox tbAudio = new TextBox(), tbTts = new TextBox();
    static readonly string[][] Themes = { new[] { "dark", "Dark" }, new[] { "light", "Light" }, new[] { "verbace", "Verbace-like (light, blue and khaki)" }, new[] { "custom", "Custom colours" } };
    FlowLayoutPanel tb;
    readonly Panel pSaved = new Panel();
    readonly ListView lvs = new ListView();
    string lastSpoken = "";
    bool settingText, compactApplied;
    class TabState { public string Title = "Dictionary"; public string Query = ""; public Result R; }
    readonly List<TabState> tabs = new List<TabState> { new TabState() };
    int active;
    readonly FlowLayoutPanel tabBar = new FlowLayoutPanel();
    readonly ComboBox cbPanel = new ComboBox();
    Result cur;
    bool loading;
    int gen;
    static Color Bg { get { return Th.Bg; } }
    static Color Side { get { return Th.Side; } }
    static Color Field { get { return Th.Field; } }
    static Color Dim { get { return Th.Dim; } }
    static readonly string[][] Trigs = { new[] { "ctrl", "Hold Ctrl" }, new[] { "alt", "Hold Alt" }, new[] { "shift", "Hold Shift" }, new[] { "none", "Hover only (no key)" } };
    static readonly string[][] Panels = { new[] { "auto", "Hide when the mouse moves away" }, new[] { "click", "Stay until I click elsewhere" }, new[] { "pin", "Pinned (close with X or Esc)" } };
    static readonly string[][] Langs = { new[] { "ar", "Arabic" }, new[] { "en", "English" }, new[] { "fr", "French" }, new[] { "es", "Spanish" }, new[] { "de", "German" }, new[] { "tr", "Turkish" }, new[] { "ru", "Russian" } };

    // The render step in CI needs to know how far window construction got when a crash kills the
    // process, because a stack overflow leaves no exception and no trace.
    internal static Action<string> Trace = m => { };
    static void Trace_(string m) { try { Trace(m); } catch { } }

    public MainWindow(Settings s, Action changed, Action reload, Action<Result> speak, Action<Result> save, Action<double> zoomChanged)
    {
        S = s; this.changed = changed; this.reload = reload; this.speak = speak; this.save = save; this.zoomChanged = zoomChanged;
        Trace_("ctor start");
        SyncShared();
        Trace_("shared synced");
        Text = "VidLingo Dictionary v" + App.Ver;
        SetStyle(ControlStyles.ResizeRedraw, true);
        FormBorderStyle = FormBorderStyle.None;
        Padding = new Padding(7);
        Paint += (o, e) => PaintFrame(e.Graphics);
        Size = new Size(980, 680);
        RestoreWindowBounds();
        Trace_("bounds restored");
        MinimumSize = new Size(160, 120);   // he wants to shrink the window as far as he likes
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        ForeColor = Th.UiText;
        Font = new Font("Segoe UI", 10f);
        FormClosed += (o, e) => RemoveHotKey();
        Packs.Warn = msg => { try { SetCount(msg); } catch { } };
        Shown += (o, e) =>
        {
            try { if (!VidPack.Available) PackInstall.AskAndInstall(this); } catch { }
            RestoreLastQuery();
        };
        Dicts.Progress = (d, t, n) =>
        {
            try { BeginInvoke(new Action(() => { lblStatus.Text = "Loading dictionaries " + d + "/" + t + " - " + n; PlaceStatus(); })); } catch { }
        };
        Dicts.Loaded = () =>
        {
            try { BeginInvoke(new Action(() => { lblStatus.Text = Dicts.Status; PlaceStatus(); })); } catch { }
        };
        Trace_("build nav");
        BuildNav();
        Trace_("build dict");
        BuildDict();
        Trace_("build dicts");
        BuildDicts();
        Trace_("build settings");
        BuildSettings();
        Trace_("build hist");
        BuildHist();
        Trace_("build saved");
        BuildSaved();
        Trace_("build quiz");
        BuildQuiz();
        Controls.Add(pDict); Controls.Add(pHist); Controls.Add(pDicts); Controls.Add(pSet); Controls.Add(pSaved); Controls.Add(pQuiz);
        foreach (var p in new[] { pDict, pHist, pDicts, pSet, pSaved, pQuiz }) { p.Dock = DockStyle.Fill; p.BackColor = Bg; }
        foreach (var p in new[] { pDict, pHist, pDicts, pSet, pSaved, pQuiz }) p.BringToFront();
        side.SendToBack();
        tb.SendToBack();
        strip.SendToBack();
        Trace_("panels added");
        Select(S.LastTab >= 0 && S.LastTab <= 3 ? S.LastTab : 0);
        Trace_("panel selected");
        liveT.Tick += (o, e) => { liveT.Stop(); DoSearch(true, false); };
        idleT.Tick += (o, e) => { idleT.Stop(); DoSearch(false, false); };
        ApplyMode();
        Trace_("mode applied");
        Th.Changed += old => { Th.Recolor(this, old, Th.Snapshot()); if (hdr != null) hdr.Invalidate(); RebuildTabs(); if (cur != null) view.Render(cur); RefreshStar(); };
        FormClosing += (o, e) => { SaveBounds(); if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
        Activated += (o, e) => LoadSettings();
        AllowDrop = true;
        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;
        foreach (var c in new Control[] { pDict, pHist, pDicts, pSet, lv, lvh, view })
        {
            c.AllowDrop = true;
            c.DragEnter += OnDragEnter;
            c.DragDrop += OnDragDrop;
        }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { int v = 2; DwmSetWindowAttribute(Handle, 33, ref v, 4); } catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Th.Accent, 2)) e.Graphics.DrawRectangle(p, 1, 1, Width - 3, Height - 3);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == HotKeyMessage) { OnHotKey(); return; }
        if (m.Msg == 0x84 && WindowState == FormWindowState.Normal)
        {
            long lp = m.LParam.ToInt64();
            var p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int g = 7;
            bool l = p.X < g, r = p.X >= ClientSize.Width - g, t = p.Y < g, b = p.Y >= ClientSize.Height - g;
            int hit = 0;
            if (t && l) hit = 13; else if (t && r) hit = 14; else if (b && l) hit = 16; else if (b && r) hit = 17;
            else if (l) hit = 10; else if (r) hit = 11; else if (t) hit = 12; else if (b) hit = 15;
            if (hit != 0) { m.Result = (IntPtr)hit; return; }
        }
        base.WndProc(ref m);
    }

    // Classic raised silver-gray frame: highlight top-left, shadow bottom-right, then the reverse inside.
    void PaintFrame(Graphics g)
    {
        var c = ClientRectangle;
        if (c.Width < 10 || c.Height < 10) return;
        var hi = Color.FromArgb(240, 243, 248);
        var lo = Color.FromArgb(104, 109, 118);
        var mid = Color.FromArgb(178, 183, 192);
        var inHi = Color.FromArgb(214, 218, 225);
        using (var p = new Pen(mid)) g.DrawRectangle(p, 0, 0, c.Width - 1, c.Height - 1);
        using (var p = new Pen(hi)) { g.DrawLine(p, 1, 1, c.Width - 2, 1); g.DrawLine(p, 1, 1, 1, c.Height - 2); }
        using (var p = new Pen(lo)) { g.DrawLine(p, 1, c.Height - 2, c.Width - 2, c.Height - 2); g.DrawLine(p, c.Width - 2, 1, c.Width - 2, c.Height - 2); }
        using (var p = new Pen(inHi)) g.DrawRectangle(p, 2, 2, c.Width - 5, c.Height - 5);
        using (var p = new Pen(lo)) { g.DrawLine(p, 3, 3, c.Width - 4, 3); g.DrawLine(p, 3, 3, 3, c.Height - 4); }
        using (var p = new Pen(hi)) { g.DrawLine(p, 3, c.Height - 4, c.Width - 4, c.Height - 4); g.DrawLine(p, c.Width - 4, 3, c.Width - 4, c.Height - 4); }
    }

    void BuildNav()
    {
        strip = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = Side, Cursor = Cursors.SizeAll };
        var title = new Label { Text = "VidLingo Dictionary v" + App.Ver, ForeColor = Th.Accent, Location = new Point(10, 5), AutoSize = true, Font = new Font("Segoe UI Semibold", 9f) };
        lblTitle = title;
        MouseEventHandler drag = (o, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); } };
        strip.MouseDown += drag;
        title.MouseDown += drag;
        strip.DoubleClick += (o, e) => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        // Windows order, right to left: close, maximize/restore, minimize, then the compact toggle and the gear.
        string[] glyphs = { "\uE8BB", "\uE922", "\uE921" };
        for (int i = 0; i < 3; i++)
        {
            int k = i;
            var cb = new Button { Text = glyphs[i], Dock = DockStyle.Right, Width = 40, FlatStyle = FlatStyle.Flat, ForeColor = Th.UiText, BackColor = Side, TabStop = false, Font = new Font("Segoe MDL2 Assets", 9f) };
            cb.FlatAppearance.BorderSize = 0;
            cb.Click += (o, e) =>
            {
                if (k == 0) Hide();
                else if (k == 1) WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                else WindowState = FormWindowState.Minimized;
            };
            tt.SetToolTip(cb, k == 0 ? "Close to the tray (VidLingo Dictionary keeps running)" : k == 1 ? "Maximize or restore" : "Minimize");
            strip.Controls.Add(cb);
        }
        btnMode = new Button { Text = "\u25AD", Dock = DockStyle.Right, Width = 40, FlatStyle = FlatStyle.Flat, ForeColor = Th.UiText, BackColor = Side, TabStop = false };
        btnMode.FlatAppearance.BorderSize = 0;
        btnMode.Click += (o, e) => SetCompact(!S.Compact);
        strip.Controls.Add(btnMode);
        var gear = new Button { Text = "\u2699\uFE0F", Dock = DockStyle.Right, Width = 32, FlatStyle = FlatStyle.Flat, ForeColor = Th.UiText, BackColor = Side, TabStop = false, Font = new Font("Segoe UI Emoji", 9f) };
        gear.FlatAppearance.BorderSize = 0;
        Icons.Apply(gear, "settings", 16);
        gear.Click += (o, e) => Select(3);
        tt.SetToolTip(gear, "Settings");
        strip.Controls.Add(gear);
        // Menus sit on the same line as the drag handle, in small text, so the chrome stays compact.
        // When the window gets narrow the text drops out and only the icons remain.
        side = new Panel { Dock = DockStyle.Top, Height = 0, BackColor = Bg };
        navHost = new Panel { Dock = DockStyle.Left, Width = 470, BackColor = Side, Cursor = Cursors.SizeAll };
        navHost.MouseDown += drag;
        navHost.Controls.Add(title);
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            var box = new Panel { BackColor = Side, Cursor = Cursors.Hand, Size = new Size(80, 24) };
            var ic = new Label { Text = navGlyphs[i], Font = new Font("Segoe UI Emoji", 10f), ForeColor = Th.UiText, BackColor = Side, Size = new Size(22, 20), Location = new Point(3, 2), TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.Hand };
            Icons.Apply(ic, navIcons[i], 16);
            var tx = new Label { Text = navNames[i], Font = new Font("Segoe UI", 8.5f), ForeColor = Th.UiText, BackColor = Side, Size = new Size(50, 20), Location = new Point(23, 2), TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.Hand };
            box.Controls.Add(ic); box.Controls.Add(tx);
            EventHandler click = (o, e) => Select(k);
            box.Click += click; ic.Click += click; tx.Click += click;
            EventHandler enter = (o, e) => { if (box.BackColor != Color.FromArgb(52, 120, 246)) box.BackColor = Th.Tool; };
            EventHandler leave = (o, e) => { if (box.BackColor != Color.FromArgb(52, 120, 246)) box.BackColor = Side; };
            box.MouseEnter += enter; box.MouseLeave += leave;
            ic.MouseEnter += enter; ic.MouseLeave += leave;
            tx.MouseEnter += enter; tx.MouseLeave += leave;
            navBox[i] = box; navIcon[i] = ic; navText[i] = tx;
            tt.SetToolTip(box, navTips[i]); tt.SetToolTip(ic, navTips[i]); tt.SetToolTip(tx, navTips[i]);
            navHost.Controls.Add(box);
        }
        strip.Controls.Add(navHost);
        strip.Controls.Add(lblStatus);
        strip.Resize += (o, e) => { PlaceStatus(); LayoutNav(); };
        LayoutNav();
        tb = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30, BackColor = Th.Tool, Padding = new Padding(6, 2, 0, 0), WrapContents = false };
        starBtn = Btn("\u2606", 30, (o, e) => { if (cur != null) { save(cur); RefreshStar(); } }, "Save this word to your favourites");
        Icons.Apply(starBtn, "star-off", 16);
        tb.Controls.Add(BtnIcon("search", "\U0001F50D", 30, (o, e) => Select(0), "Dictionary: search and read definitions"));
        tb.Controls.Add(starBtn);
        tb.Controls.Add(BtnIcon("speaker", "\U0001F50A", 30, (o, e) => { if (cur != null) speak(cur); }, "Pronounce the word"));
        tb.Controls.Add(BtnIcon("bookmark", "\U0001F4D1", 30, (o, e) => Select(4), "Favourites: your saved words"));
        tb.Controls.Add(BtnIcon("target", "\U0001F3AF", 30, (o, e) => Select(5), "Quiz: test yourself on your favourite words"));
        tb.Controls.Add(BtnIcon("history", "\U0001F552", 30, (o, e) => Select(1), "History of searched words"));
        tb.Controls.Add(BtnIcon("books", "\U0001F4DA", 30, (o, e) => Select(2), "Dictionaries and watched folders"));
        tb.Controls.Add(BtnIcon("settings", "\u2699\uFE0F", 30, (o, e) => Select(3), "Settings"));
        tb.Controls.Add(Btn("A\u2212", 32, (o, e) => Zoom(-0.15), "Smaller text"));
        tb.Controls.Add(Btn("A+", 32, (o, e) => Zoom(0.15), "Bigger text"));
        Controls.Add(tb);
        Controls.Add(strip);
    }

    void BuildHeader()
    {
        // Menus moved onto the drag-handle line (BuildNav), so this tall title band is no longer needed:
        // it kept the window looking like it had a big header while the menus sat underneath it.
        hdr = new Panel { Dock = DockStyle.Top, Height = 0, BackColor = Bg, Visible = false };
        hdr.Paint += (o, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (var f = new Font("Segoe UI Semibold", 21f))
            {
                var sz = g.MeasureString("VidLingoDictionary", f);
                var r = new RectangleF((hdr.Width - sz.Width) / 2f, (hdr.Height - sz.Height) / 2f, sz.Width, sz.Height);
                using (var br = new LinearGradientBrush(r, Color.FromArgb(52, 150, 246), Color.FromArgb(196, 80, 220), 0f))
                    g.DrawString("VidLingoDictionary", f, br, r.Location);
            }
            var gicon = Icons.Get("settings", 24);
            if (gicon != null) g.DrawImage(gicon, 12, 10, 24, 24);
            else
            {
                using (var gf = new Font("Segoe UI Symbol", 22f))
                using (var gb = new SolidBrush(Th.Accent))
                    g.DrawString("\u2699", gf, gb, 14, 8);
            }
            int bx = hdr.Width - 40;
            var bicon = Icons.Get("bookmark", 24);
            if (bicon != null) g.DrawImage(bicon, bx, 10, 24, 24);
            else
            {
                using (var bb = new SolidBrush(Color.FromArgb(214, 60, 60)))
                    g.FillPolygon(bb, new[] { new Point(bx, 12), new Point(bx + 20, 12), new Point(bx + 20, 42), new Point(bx + 10, 33), new Point(bx, 42) });
            }
            using (var p = new Pen(Th.Side, 1))
                g.DrawLine(p, 0, hdr.Height - 1, hdr.Width, hdr.Height - 1);
        };
        hdr.MouseMove += (o, e) => hdr.Cursor = (e.X < 56 || e.X > hdr.Width - 60) ? Cursors.Hand : Cursors.Default;
        hdr.MouseClick += (o, e) => { if (e.X < 56) Select(3); else if (e.X > hdr.Width - 60) Select(4); };
        hdr.Resize += (o, e) => hdr.Invalidate();
        tt.SetToolTip(hdr, "Gear: settings. Bookmark: your favourites");
    }

    int _navIndex;

    // Remembers where the window was and how big it was, and which tab was open.
    void RestoreWindowBounds()
    {
        try
        {
            if (S.WinW > 200 && S.WinH > 150)
            {
                var r = new Rectangle(S.WinX, S.WinY, S.WinW, S.WinH);
                foreach (var sc in Screen.AllScreens)
                {
                    if (!sc.WorkingArea.IntersectsWith(r)) continue;
                    StartPosition = FormStartPosition.Manual;
                    Bounds = r;
                    break;
                }
            }
            if (S.WinMax) WindowState = FormWindowState.Maximized;
        }
        catch { }
    }

    void SaveBounds()
    {
        try
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (b.Width > 100 && b.Height > 100) { S.WinX = b.X; S.WinY = b.Y; S.WinW = b.Width; S.WinH = b.Height; }
            S.WinMax = WindowState == FormWindowState.Maximized;
            S.LastTab = _navIndex;
            S.Save();
        }
        catch { }
    }

    void Select(int i)
    {
        _navIndex = i;
        pDict.Visible = i == 0; pHist.Visible = i == 1; pDicts.Visible = i == 2; pSet.Visible = i == 3; pSaved.Visible = i == 4; pQuiz.Visible = i == 5;
        for (int k = 0; k < 4; k++)
        {
            if (navBox[k] == null) continue;
            bool on = k == i;
            navBox[k].BackColor = on ? Color.FromArgb(52, 120, 246) : Side;
            if (navIcon[k] != null) { navIcon[k].BackColor = navBox[k].BackColor; navIcon[k].ForeColor = on ? Color.White : Th.UiText; }
            if (navText[k] != null) { navText[k].BackColor = navBox[k].BackColor; navText[k].ForeColor = on ? Color.White : Th.UiText; }
        }
        if (i == 4) RefreshSaved();
        if (i == 5) NewQuestion();
        if (i == 1) RefreshHist();
        if (i == 2) RefreshDicts();
        if (i == 3) LoadSettings();
        if (i == 0) box.Focus();
    }

    void SetCount(string t)
    {
        lblStatus.Text = t ?? "";
        PlaceStatus();
    }

    // Wide: icon + text side by side. Narrow: icons only, text hidden.
    void LayoutNav()
    {
        try
        {
            if (navHost == null) return;
            bool iconsOnly = strip.Width < 780;
            int x = 10;
            if (lblTitle != null)
            {
                lblTitle.Visible = !iconsOnly && strip.Width >= 620;
                if (lblTitle.Visible) x = 10 + lblTitle.Width + 16;
            }
            for (int i = 0; i < 4; i++)
            {
                if (navBox[i] == null) continue;
                // Icons only, always: the names live in the tooltips, so the chrome line stays one short row.
                navText[i].Visible = false;
                navBox[i].Size = new Size(30, 24);
                navBox[i].Location = new Point(x, 1);
                x += navBox[i].Width + 2;
            }
            int room = Math.Max(28, strip.Width - 200);
            navHost.Width = Math.Min(x + 4, room);
        }
        catch { }
    }

    void PlaceStatus()
    {
        try { lblStatus.Visible = strip.Width > 900; lblStatus.Location = new Point(Math.Max(180, strip.Width - lblStatus.Width - 210), 7); } catch { }
    }

    public void ShowPacks()
    {
        ShowMain();
        using (var f = new PackManagerForm(() => { reload(); RefreshDicts(); })) f.ShowDialog(this);
    }

    public void ShowMain()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        box.Focus();
    }

    public void Lookup(string text)
    {
        ShowMain();
        Select(0);
        if (tabs[active].R != null) NewTab();
        SetBox(text);
        DoSearch(false, true);
    }

    // A toolbar button whose face is a PNG icon, with the old glyph as the fallback.
    Button BtnIcon(string icon, string glyph, int w, EventHandler click, string tip = null)
    {
        var b = Btn(glyph, w, click, tip);
        Icons.Apply(b, icon, 16);
        return b;
    }

    Button Btn(string t, int w, EventHandler click, string tip = null)
    {
        var b = new Btn3D { Text = t, Size = new Size(w, 26), FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Th.UiText, Font = new Font("Segoe UI Emoji", 9f), Margin = new Padding(3, 0, 0, 0) };
        b.FlatAppearance.BorderSize = 0;
        b.Click += click;
        if (tip != null) tt.SetToolTip(b, tip);
        return b;
    }

    void BuildDict()
    {
        var top = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Bg };
        box.Location = new Point(10, 6);
        box.Size = new Size(500, 26);
        box.Font = new Font("Segoe UI", 11f);
        box.BackColor = Field;
        box.ForeColor = Th.UiText;
        box.BorderStyle = BorderStyle.FixedSingle;
        box.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        box.TextChanged += (o, e) => { if (settingText) return; liveT.Stop(); idleT.Stop(); if ((box.Text ?? "").Trim().Length >= 2) liveT.Start(); idleT.Start(); };
        box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DoSearch(false, true); } };
        top.Controls.Add(box);
        var go = Btn("Search", 74, (o, e) => DoSearch(false, true));
        go.Location = new Point(524, 6);
        go.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        top.Controls.Add(go);
        lblCount.Visible = false;
        var clr = Btn("\u2715", 28, (o, e) => { SetBox(""); DoSearch(false, false); box.Focus(); }, "Clear the search box");
        clr.Location = new Point(400, 6);
        top.Controls.Add(clr);
        tt.SetToolTip(go, "Search now (Enter). Results also appear while you type");
        tt.SetToolTip(box, "Type a word: results appear as you type. Enter also pronounces it");
        top.Resize += (o, e) => { go.Left = top.Width - go.Width - 12; clr.Left = go.Left - clr.Width - 4; box.Width = Math.Max(120, clr.Left - 8 - box.Left); };
        view.Dock = DockStyle.Fill;
        ApplyCardLook();
        view.IsSaved = h => IsSaved(h);
        view.OnSpeakWord = h => speak(new Result { Word = h });
        view.OnSaveWord = (h, m) => { save(new Result { Word = h, Translation = string.IsNullOrEmpty(m) ? null : m }); RefreshStar(); };
        view.OnToggleSave = h => ToggleSaved(h);
        view.OnCtrlWheel = d => Zoom(d > 0 ? 0.1 : -0.1);
        pDict.Controls.Add(view);
        pDict.Controls.Add(top);
        tabBar.Dock = DockStyle.Top;
        tabBar.Height = 26;
        tabBar.BackColor = Side;
        tabBar.Padding = new Padding(6, 1, 0, 0);
        tabBar.Visible = false;
        pDict.Controls.Add(tabBar);
        sugBar.Dock = DockStyle.Top;
        sugBar.AutoSize = true;
        sugBar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        sugBar.BackColor = Bg;
        sugBar.WrapContents = true;
        sugBar.Padding = new Padding(12, 2, 12, 2);
        sugBar.Visible = false;
        pDict.Controls.Add(sugBar);
        sugBar.SendToBack();
        top.SendToBack();
        tabBar.SendToBack();
        view.BringToFront();
        RebuildTabs();
    }

    // The offscreen render uses this to picture the compact card without touching the saved settings.
    internal void SelfTestCardMode(string mode)
    {
        view.Mode = mode;
        if (cur != null) view.Render(cur);
    }

    // The word card and the popup share these settings.
    static Color SafeColor(string hex)
    {
        try { return string.IsNullOrWhiteSpace(hex) ? Color.White : ColorTranslator.FromHtml(hex); }
        catch { return Color.White; }
    }

    void ApplyCardLook()
    {
        view.Mode = S.CardMode ?? "full";
        view.FontName = S.CardFont ?? "Segoe UI";
        view.TextScale = S.CardSize <= 0 ? 1.15 : S.CardSize;
        try { view.MainColor = string.IsNullOrWhiteSpace(S.CardColor) ? (Color?)null : ColorTranslator.FromHtml(S.CardColor); }
        catch { view.MainColor = null; }
    }

    void RebuildTabs()
    {
        tabBar.SuspendLayout();
        foreach (Control c in tabBar.Controls.Cast<Control>().ToList()) { tabBar.Controls.Remove(c); c.Dispose(); }
        for (int i = 0; i < tabs.Count; i++)
        {
            int k = i;
            var t = tabs[i];
            var title = t.Title.Length > 16 ? t.Title.Substring(0, 15) + "\u2026" : t.Title;
            var pn = new Panel { Size = new Size(140, 24), Margin = new Padding(0, 0, 4, 0), BackColor = k == active ? Color.FromArgb(52, 120, 246) : Field };
            var bt = new Button { Text = title, Location = new Point(0, 0), Size = new Size(114, 24), FlatStyle = FlatStyle.Flat, ForeColor = k == active ? Color.White : Th.UiText, BackColor = pn.BackColor, TabStop = false, TextAlign = ContentAlignment.MiddleLeft };
            bt.FlatAppearance.BorderSize = 0;
            bt.Click += (o, e) => SwitchTab(k);
            tt.SetToolTip(bt, "Show this tab");
            var x = new Button { Text = "\u2715", Location = new Point(114, 0), Size = new Size(26, 24), FlatStyle = FlatStyle.Flat, ForeColor = k == active ? Color.White : Th.UiText, BackColor = pn.BackColor, TabStop = false };
            x.FlatAppearance.BorderSize = 0;
            x.Click += (o, e) => CloseTab(k);
            tt.SetToolTip(x, "Close this tab (Ctrl+W)");
            pn.Controls.Add(bt);
            pn.Controls.Add(x);
            tabBar.Controls.Add(pn);
        }
        var plus = new Button { Text = "+", Size = new Size(30, 24), FlatStyle = FlatStyle.Flat, ForeColor = Th.UiText, BackColor = Field, TabStop = false, Margin = new Padding(0) };
        plus.FlatAppearance.BorderSize = 0;
        plus.Click += (o, e) => NewTab();
        tt.SetToolTip(plus, "New tab (Ctrl+T)");
        tabBar.Controls.Add(plus);

        // When tabs run off the strip, the arrow opens a list of every open tab.
        var all = new Button { Text = "\u25BE", Size = new Size(28, 24), FlatStyle = FlatStyle.Flat, ForeColor = Th.UiText, BackColor = Field, TabStop = false, Margin = new Padding(0) };
        all.FlatAppearance.BorderSize = 0;
        all.Click += (o, e) =>
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false, BackColor = Field, ForeColor = Th.UiText };
            for (int i = 0; i < tabs.Count; i++)
            {
                int k = i;
                string label = (i == active ? "\u2713  " : "     ") + (string.IsNullOrEmpty(tabs[i].Title) ? "(empty tab)" : tabs[i].Title);
                var mi = new ToolStripMenuItem(label) { ForeColor = Th.UiText, BackColor = Field };
                mi.Click += (s2, e2) => SwitchTab(k);
                menu.Items.Add(mi);
            }
            if (tabs.Count > 1)
            {
                menu.Items.Add(new ToolStripSeparator());
                var closeAll = new ToolStripMenuItem("Close all other tabs") { ForeColor = Th.UiText, BackColor = Field };
                closeAll.Click += (s2, e2) => CloseOthers();
                menu.Items.Add(closeAll);
            }
            menu.Show(all, new Point(0, all.Height));
        };
        tt.SetToolTip(all, "All open tabs");
        tabBar.Controls.Add(all);
        tabBar.Visible = true;
        tabBar.ResumeLayout(true);
    }

    void CloseOthers()
    {
        for (int i = tabs.Count - 1; i >= 0; i--) if (i != active) CloseTab(i);
    }

    void SwitchTab(int i)
    {
        if (i < 0 || i >= tabs.Count) return;
        tabs[active].Query = box.Text;
        active = i;
        var t = tabs[i];
        SetBox(t.Query);
        cur = t.R; RefreshStar();
        ApplyCardLook();
        if (t.R != null)
        {
            int n = view.Render(t.R);
            SetCount(n + (n == 1 ? " match" : " matches"));
        }
        else { view.Clear(); SetCount(""); }
        RebuildTabs();
        box.Focus();
    }

    void NewTab()
    {
        tabs[active].Query = box.Text;
        var t = new TabState();
        t.Title = "Search " + (tabs.Count + 1);
        tabs.Add(t);
        SwitchTab(tabs.Count - 1);
    }

    void CloseTab(int i)
    {
        if (tabs.Count == 1) { tabs[0] = new TabState(); active = 0; SwitchTab(0); return; }
        tabs.RemoveAt(i);
        if (active >= tabs.Count) active = tabs.Count - 1;
        else if (i < active) active--;
        var keep = active;
        active = Math.Min(keep, tabs.Count - 1);
        var t = tabs[active];
        SetBox(t.Query);
        cur = t.R; RefreshStar();
        if (t.R != null) { int n = view.Render(t.R); SetCount(n + (n == 1 ? " match" : " matches")); }
        else { view.Clear(); SetCount(""); }
        RebuildTabs();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) != 0) { Zoom(e.Delta > 0 ? 0.1 : -0.1); return; }
        base.OnMouseWheel(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.D0)) { view.Zoom = 1.0; S.Zoom = 1.0; S.Save(); if (cur != null) view.Render(cur); return true; }
        if (keyData == (Keys.Control | Keys.T)) { Select(0); NewTab(); return true; }
        if (keyData == (Keys.Control | Keys.M)) { SetCompact(!S.Compact); return true; }
        if (keyData == (Keys.Control | Keys.W)) { CloseTab(active); return true; }
        if (keyData == (Keys.Control | Keys.F)) { Select(0); box.Focus(); box.SelectAll(); return true; }
        if (keyData == Keys.F5) { try { reload(); RefreshDicts(); } catch { } return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.C)) { CopyEntry(); return true; }
        if (keyData == (Keys.Control | Keys.R)) { RandomWord(); return true; }
        if (keyData == (Keys.Control | Keys.D)) { ShowWordOfDay(); return true; }
        if (keyData == (Keys.Control | Keys.I)) { ImportWords(); return true; }
        if (keyData == (Keys.Alt | Keys.Left)) { HistoryBack(); return true; }
        if (keyData == (Keys.Alt | Keys.Right)) { HistoryForward(); return true; }
        if (keyData == Keys.Escape)
        {
            if (box.Focused && box.Text.Length > 0) { box.Clear(); return true; }
            if (pDict.Visible) { Hide(); return true; }
            Select(0);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void Zoom(double d)
    {
        view.Zoom = Math.Max(0.7, Math.Min(2.4, view.Zoom + d));
        S.Zoom = view.Zoom;
        S.Save();
        zoomChanged(view.Zoom);
        if (cur != null) view.Render(cur);
    }

    static Result WithRelated(Result r, string w, int n)
    {
        var r2 = new Result { Word = r.Word, Phonetic = r.Phonetic, Lemma = r.Lemma, Translation = r.Translation, Arabic = r.Arabic, Loading = r.Loading, Audio = r.Audio, Tr = r.Tr };
        r2.Offline.AddRange(r.Offline);
        r2.Examples.AddRange(r.Examples);
        r2.Defs.AddRange(r.Defs);
        foreach (var e in Dicts.PrefixEntries(w, n))
            if (!r2.Offline.Any(x => x.Head == e.Head && x.Dict == e.Dict)) r2.Offline.Add(e);
        return r2;
    }

    void SetBox(string t)
    {
        settingText = true;
        box.Text = t;
        settingText = false;
        liveT.Stop();
        idleT.Stop();
    }

    void UpdateSug(string w)
    {
        sugBar.SuspendLayout();
        foreach (Control c in sugBar.Controls.Cast<Control>().ToList()) { sugBar.Controls.Remove(c); c.Dispose(); }
        var list = w.Length == 0 ? new List<string>() : RankNear(w, 4);
        foreach (var s in list)
        {
            var word = s;
            var b = new Button { Text = word, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Color.FromArgb(97, 175, 239), Margin = new Padding(4, 2, 0, 2), Height = 28, TabStop = false };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (o, e) => { SetBox(word); DoSearch(false, true); };
            tt.SetToolTip(b, "Search for " + word);
            sugBar.Controls.Add(b);
        }
        sugBar.Visible = list.Count > 0;
        sugBar.ResumeLayout(true);
    }

    // The strip under the search box offers the next word he might want, not every string that
    // starts with what he typed: the headword itself is noise, a place name is not a form of the
    // word, true derivatives come before compounds, and four chips is what he asked for.
    List<string> RankNear(string w, int max)
    {
        var head = (w ?? "").Trim().ToLowerInvariant();
        var outp = new List<string>();
        if (head.Length == 0) return outp;
        var scored = new List<Tuple<int, int, string>>();
        foreach (var c in Dicts.PrefixWords(w, 40))
        {
            if (string.IsNullOrEmpty(c)) continue;
            var low = c.ToLowerInvariant();
            if (low == head) continue;
            int score = 1;
            if (low.StartsWith(head))
            {
                var tail = low.Substring(head.Length);
                if (tail == "y" || tail == "ing") score = 5;
                else if (tail == "ed" || tail == "er") score = 4;
                else if (tail == "est" || tail == "ly" || tail == "ness" || tail == "ment" || tail == "ful" || tail == "less" || tail == "able") score = 3;
                else if (tail == "s" || tail == "es") score = 2;
            }
            scored.Add(Tuple.Create(score, low.Length, c));
        }
        scored.Sort((a, b) => a.Item1 != b.Item1 ? b.Item1.CompareTo(a.Item1)
            : a.Item2 != b.Item2 ? a.Item2.CompareTo(b.Item2)
            : string.CompareOrdinal(a.Item3, b.Item3));
        // True derivations fill the strip first; a compound such as waterway or waterbird, and a
        // lookalike such as waterloo, only appear when there are fewer than four real forms.
        foreach (var t in scored)
        {
            if (outp.Count >= max) break;
            outp.Add(t.Item3);
        }
        return outp;
    }

    // With an empty search box, offer the words looked up most recently.
    void UpdateRecent()
    {
        sugBar.SuspendLayout();
        foreach (Control c in sugBar.Controls.Cast<Control>().ToList()) { sugBar.Controls.Remove(c); c.Dispose(); }
        var list = History.Search("").Take(12).ToList();
        foreach (var it in list)
        {
            var word = it.Word;
            var b = new Button { Text = word, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Color.FromArgb(97, 175, 239), Margin = new Padding(4, 2, 0, 2), Height = 26, TabStop = false };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (o, e) => { SetBox(word); DoSearch(false, true); };
            tt.SetToolTip(b, "Look up " + word + " again (last searched " + it.Time.ToString("g") + ")");
            sugBar.Controls.Add(b);
        }
        sugBar.Visible = list.Count > 0;
        sugBar.ResumeLayout(true);
    }

    void ApplyMode()
    {
        bool c = S.Compact;
        side.Visible = !c;
        tabBar.Visible = !c;
        if (c && !compactApplied) { MinimumSize = new Size(160, 120); Size = new Size(460, 500); Select(0); }
        else if (!c && compactApplied) { MinimumSize = new Size(160, 120); Size = new Size(980, 680); }
        compactApplied = c;
        if (btnMode != null)
        {
            btnMode.Text = c ? "\u25A3" : "\u25AD";
            tt.SetToolTip(btnMode, c ? "Switch to full mode (tabs, history, settings). Ctrl+M" : "Switch to compact mode (small window). Ctrl+M");
        }
    }

    void SetCompact(bool c)
    {
        S.Compact = c;
        S.Save();
        ApplyMode();
        loading = true; cbCompact.Checked = c; loading = false;
        changed();
    }

    public void RefreshMode() { ApplyMode(); }

    async void DoSearch(bool live = false, bool enter = false)
    {
        liveT.Stop();
        if (!live) idleT.Stop();
        var w = (box.Text ?? "").Trim();
        if (w.Length == 0)
        {
            gen++;
            view.Clear();
            SetCount("");
            cur = null;
            tabs[active].R = null;
            UpdateRecent();
            return;
        }
        if (live && w.Length < 2) return;
        int my = ++gen;
        UpdateSug(w);
        ApplyCardLook();
        if (!live && (S.Online || enter)) { SetCount("searching..."); view.Render(new Result { Word = w, Loading = true }); }
        Result r;
        try { r = await global::Lookup.Run(w, live ? S.Offline() : S, new[] { w }); }
        catch { r = new Result { Word = w }; }
        if (my != gen) return;
        try { r = WithRelated(r, w, live ? 15 : 8); } catch { }
        cur = r;
        tabs[active].Query = w;
        if (w.Length > 0) tabs[active].Title = w;   // never blank the tab name
        tabs[active].R = r;
        RebuildTabs();
        int n = view.Render(r);
        SetCount(n + (n == 1 ? " match" : " matches"));
        RefreshStar();
        if (live) return;
        if (n == 0 && !live) FuzzyHint(w);
        if (n > 0)
        {
            Lookups.Remember(w);
            NavRemember(w);
            S.LastQuery = w; S.Save();
            if (S.AutoSpeak && (enter || w != lastSpoken)) { lastSpoken = w; speak(r); }
        }
    }

    void BuildDicts()
    {
        var hint = new Label { Text = "Dictionary files in your dictionaries folder. Supported: Lingvo DSL (.dsl, .dsl.dz), .tsv, .txt, .csv, .json, StarDict (.ifo with .idx and .dict/.dict.dz), XDXF (.xdxf). You can also drop files or a folder on this window. Babylon .bgl, MDict and SQLite are not supported yet. Add a folder below and VidLingo Dictionary scans it, including subfolders, and reloads when files change.", Location = new Point(16, 8), Size = new Size(700, 50), ForeColor = Dim };
        hint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        pDicts.Controls.Add(hint);
        lv.View = View.Details;
        lv.FullRowSelect = true;
        lv.BackColor = Field;
        lv.ForeColor = Th.UiText;
        lv.BorderStyle = BorderStyle.None;
        lv.Columns.Add("File", 380);
        lv.Columns.Add("Type", 150);
        lv.Columns.Add("Size", 80);
        lv.Columns.Add("Folder", 300);
        lv.Location = new Point(16, 60);
        lv.Size = new Size(700, 220);
        lv.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        pDicts.Controls.Add(lv);
        pDicts.Controls.Add(new Label { Text = "Watched folders (any location, scanned recursively):", Location = new Point(16, 290), AutoSize = true, ForeColor = Dim });
        lbFolders.Location = new Point(16, 314);
        lbFolders.Size = new Size(700, 100);
        lbFolders.BackColor = Field;
        lbFolders.ForeColor = Th.UiText;
        lbFolders.BorderStyle = BorderStyle.None;
        lbFolders.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        pDicts.Controls.Add(lbFolders);
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 100, Padding = new Padding(12, 8, 0, 0), BackColor = Bg };
        row.Controls.Add(Btn("Choose folder...", 140, (o, e) => AddFolder(), "Pick your main dictionaries folder, anywhere. VidLingo Dictionary scans it and all subfolders, loads every dictionary and reloads when files change"));
        row.Controls.Add(Btn("Remove folder", 130, (o, e) => RemoveFolder(), "Stop watching the selected folder (files are not deleted)"));
        row.Controls.Add(Btn("Add dictionary...", 160, (o, e) => AddDict(), "Copy one or more dictionary files into VidLingo Dictionary's own folder"));
        row.Controls.Add(Btn("Remove selected", 150, (o, e) => RemoveDict(), "Delete the selected file from VidLingo Dictionary's own folder"));
        row.Controls.Add(Btn("Open folder", 120, (o, e) => { Directory.CreateDirectory(Dicts.DirPath); System.Diagnostics.Process.Start("explorer.exe", Dicts.DirPath); }, "Open VidLingo Dictionary's own dictionaries folder in Explorer"));
        row.Controls.Add(Btn("Reload", 100, (o, e) => { reload(); RefreshDicts(); }, "Rescan all folders now"));
        row.Controls.Add(Btn("Download data", 150, (o, e) =>
        {
            if (PackInstall.InstallWithDialog(this)) { reload(); RefreshDicts(); }
        }, "Download the offline English-Arabic data (about 26 MB) from the release page"));
        row.Controls.Add(Btn("Install from zip...", 160, (o, e) => { PackInstall.InstallFromZipDialog(this); reload(); RefreshDicts(); }, "Install a dictionary pack from a zip file you downloaded by hand"));
        row.Controls.Add(Btn("Packs...", 110, (o, e) => ShowPacks(), "Add, remove or update dictionary packs (shared with HoverDict)"));
        lblDicts.AutoSize = true;
        lblDicts.ForeColor = Dim;
        lblDicts.Margin = new Padding(14, 10, 0, 0);
        row.Controls.Add(lblDicts);
        pDicts.Controls.Add(row);
        row.SendToBack();
    }

    void OnDragEnter(object o, DragEventArgs e)
    {
        bool ok = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText) || e.Data.GetDataPresent(DataFormats.Text);
        e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None;
    }

    void CopyInto(string src)
    {
        if (Directory.Exists(src))
        {
            foreach (var f in Directory.GetFiles(src)) CopyInto(f);
            return;
        }
        try { File.Copy(src, Path.Combine(Dicts.DirPath, Path.GetFileName(src)), true); } catch { }
    }

    void OnDragDrop(object o, DragEventArgs e)
    {
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (files == null || files.Length == 0)
        {
            // Text dragged from another program: look the word up.
            string text = null;
            try
            {
                if (e.Data.GetDataPresent(DataFormats.UnicodeText)) text = e.Data.GetData(DataFormats.UnicodeText) as string;
                else if (e.Data.GetDataPresent(DataFormats.Text)) text = e.Data.GetData(DataFormats.Text) as string;
            }
            catch { }
            if (string.IsNullOrWhiteSpace(text)) return;
            var w = text.Trim();
            int sp = w.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
            if (sp > 0) w = w.Substring(0, sp);
            if (w.Length > 80) w = w.Substring(0, 80);
            Select(0);
            SetBox(w);
            DoSearch(false, true);
            return;
        }
        bool installedPack = false;
        Directory.CreateDirectory(Dicts.DirPath);
        foreach (var f in files)
        {
            if (Directory.Exists(f)) { if (!S.DictFolders.Contains(f)) S.DictFolders.Add(f); }
            else if (f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                try { Packs.InstallZip(f); installedPack = true; }
                catch (Exception ex) { MessageBox.Show(this, "That zip could not be installed as a dictionary pack:\r\n\r\n" + ex.Message + "\r\n\r\nIt was copied into the dictionaries folder instead.", "Install pack", MessageBoxButtons.OK, MessageBoxIcon.Warning); CopyInto(f); }
            }
            else CopyInto(f);
        }
        S.Save();
        reload();
        Select(2);
        if (installedPack) { try { VidPack.Reopen(); reload(); } catch { } }
    }

    static bool _sharedReady;

    // Publishes the words this app already saved into the shared store the other apps read.
    void SyncShared()
    {
        if (_sharedReady) return;
        _sharedReady = true;
        try
        {
            bool exists = File.Exists(SharedVocab.FilePath);
            if (!exists)
            {
                foreach (var p in LoadSaved())
                {
                    string w = p.Length > 0 ? p[0].Trim() : "";
                    if (w.Length == 0) continue;
                    string ar = p.Length > 1 ? p[1] : "";
                    SharedVocab.Update(w, "en", x => { x.Saved = true; if (x.Ar.Length == 0) x.Ar = ar; });
                }
                SharedVocab.ImportHoverDict();
            }
        }
        catch { }
    }

    List<string[]> LoadSaved()
    {
        var l = new List<string[]>();
        var f = Path.Combine(Settings.Dir, "saved.tsv");
        try
        {
            if (File.Exists(f))
                foreach (var line in File.ReadAllLines(f))
                {
                    var p = line.TrimStart('\uFEFF').Split('\t');
                    if (p.Length >= 1 && p[0].Length > 0) l.Add(p);
                }
        }
        catch { }
        return l;
    }

    bool IsSaved(string w)
    {
        return w != null && LoadSaved().Any(p => string.Equals(p[0], w, StringComparison.OrdinalIgnoreCase));
    }

    void RefreshStar()
    {
        if (starBtn == null) return;
        bool s = cur != null && IsSaved(cur.Word);
        starBtn.Text = s ? "\u2605" : "\u2606";
        Icons.Apply(starBtn, s ? "star-on" : "star-off", 16);
        starBtn.ForeColor = s ? Color.FromArgb(255, 200, 87) : Color.White;
    }

    // Saves the word if it is not saved yet, removes it if it is. Returns the new state.
    bool ToggleSaved(string word)
    {
        try
        {
            var sf = Path.Combine(Settings.Dir, "saved.tsv");
            if (File.Exists(sf))
            {
                var lines = File.ReadAllLines(sf).ToList();
                int idx = lines.FindIndex(l => l.TrimStart('\uFEFF').Split('\t')[0].Equals(word, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                {
                    lines.RemoveAt(idx);
                    File.WriteAllLines(sf, lines, new System.Text.UTF8Encoding(true));
                    try { Srs.Forget(word); } catch { }
                    try { SharedVocab.Update(word, "en", x => { x.Saved = false; }); } catch { }
                    RefreshSaved();
                    SetCount("removed: " + word);
                    return false;
                }
            }
        }
        catch { }
        save(new Result { Word = word });
        try { SharedVocab.Update(word, "en", x => { x.Saved = true; }); } catch { }
        RefreshSaved();
        SetCount("saved: " + word);
        return true;
    }

    void RefreshSaved()
    {
        lvs.Items.Clear();
        var all = LoadSaved();
        for (int ix = 0; ix < all.Count; ix++)
        {
            var p = all[ix];
            bool ar = Util.IsArabic(p[0]);
            if (favFilter == "en" && ar) continue;
            if (favFilter == "ar" && !ar) continue;
            var li = new ListViewItem(p[0]);
            li.Tag = ix;
            li.SubItems.Add(p.Length > 1 ? p[1] : "");
            li.SubItems.Add(p.Length > 2 ? p[2] : "");
            lvs.Items.Add(li);
        }
    }

    void DeleteSaved()
    {
        if (lvs.SelectedItems.Count == 0) return;
        int idx = (int)lvs.SelectedItems[0].Tag;
        var l = LoadSaved();
        if (idx < l.Count)
        {
            l.RemoveAt(idx);
            try { File.WriteAllLines(Path.Combine(Settings.Dir, "saved.tsv"), l.Select(p => string.Join("\t", p)), new System.Text.UTF8Encoding(true)); } catch { }
        }
        RefreshSaved();
        RefreshStar();
    }

    void BuildSaved()
    {
        var top = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = Bg };
        var b1 = Btn("Open", 90, (o, e) => { if (lvs.SelectedItems.Count > 0) Lookup(lvs.SelectedItems[0].Text); }, "Look up the selected word");
        b1.Location = new Point(12, 10);
        var b2 = Btn("Delete", 90, (o, e) => DeleteSaved(), "Remove the selected word from favourites");
        b2.Location = new Point(110, 10);
        var b3 = Btn("Export...", 110, (o, e) => ExportSaved(), "Export favourites as Anki TSV, CSV or Excel");
        b3.Location = new Point(208, 10);
        var b4 = Btn("Review due", 130, (o, e) => ReviewDue(), "Review the saved words that are due today (spaced repetition)");
        b4.Location = new Point(650, 10);
        top.Controls.Add(b1); top.Controls.Add(b2); top.Controls.Add(b3); top.Controls.Add(b4);
        string[][] fl = { new[] { "all", "All" }, new[] { "en", "English" }, new[] { "ar", "Arabic" } };
        for (int q = 0; q < 3; q++)
        {
            var code = fl[q][0];
            var fb = Btn(fl[q][1], 90, (o, e) => { favFilter = code; RefreshSaved(); }, "Show " + fl[q][1] + " words");
            fb.Location = new Point(340 + q * 96, 10);
            top.Controls.Add(fb);
        }
        lvs.View = View.Details;
        lvs.FullRowSelect = true;
        lvs.BackColor = Field;
        lvs.ForeColor = Th.UiText;
        lvs.BorderStyle = BorderStyle.None;
        lvs.Columns.Add("Word", 220);
        lvs.Columns.Add("Meaning", 480);
        lvs.Columns.Add("Saved", 110);
        lvs.Dock = DockStyle.Fill;
        lvs.Font = new Font("Segoe UI", 11f);
        lvs.DoubleClick += (o, e) => { if (lvs.SelectedItems.Count > 0) Lookup(lvs.SelectedItems[0].Text); };
        pSaved.Controls.Add(lvs);
        pSaved.Controls.Add(top);
        top.SendToBack();
        lvs.BringToFront();
    }

    void BuildHist()
    {
        var top = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = Bg };
        boxh.Location = new Point(16, 14);
        boxh.Size = new Size(340, 30);
        boxh.Font = new Font("Segoe UI", 11f);
        boxh.BackColor = Field;
        boxh.ForeColor = Th.UiText;
        boxh.BorderStyle = BorderStyle.FixedSingle;
        boxh.TextChanged += (o, e) => RefreshHist();
        top.Controls.Add(boxh);
        var clear = Btn("Clear history", 130, (o, e) =>
        {
            if (MessageBox.Show(this, "Delete all search history?", "Clear history", MessageBoxButtons.YesNo) == DialogResult.Yes) { History.Clear(); RefreshHist(); }
        }, "Delete all search history");
        clear.Location = new Point(366, 12);
        top.Controls.Add(clear);
        var exp = Btn("Export saved words...", 190, (o, e) => ExportSaved(), "Export saved words as Anki TSV or CSV");
        exp.Location = new Point(504, 12);
        top.Controls.Add(exp);
        var expH = Btn("Export history (CSV)...", 200, (o, e) => ExportHistory(), "Export your search history as CSV");
        expH.Location = new Point(704, 12);
        top.Controls.Add(expH);
        lvh.View = View.Details;
        lvh.FullRowSelect = true;
        lvh.BackColor = Field;
        lvh.ForeColor = Th.UiText;
        lvh.BorderStyle = BorderStyle.None;
        lvh.Columns.Add("Word", 300);
        lvh.Columns.Add("Times", 80);
        lvh.Columns.Add("Last searched", 200);
        lvh.Dock = DockStyle.Fill;
        lvh.Font = new Font("Segoe UI", 11f);
        lvh.DoubleClick += (o, e) => { if (lvh.SelectedItems.Count > 0) Lookup(lvh.SelectedItems[0].Text); };
        pHist.Controls.Add(lvh);
        pHist.Controls.Add(top);
        top.SendToBack();
        lvh.BringToFront();
    }

    void RefreshHist()
    {
        lvh.Items.Clear();
        // Recently added words first: what he saved, newest first, so the list answers
        // "what did I add lately" as well as "what did I look up".
        try
        {
            var sv = SharedVocab.Load();
            var saved = sv.Values
                .Where(w => w != null && !string.IsNullOrEmpty(w.Word) && (w.Saved || !string.IsNullOrEmpty(w.State)))
                .OrderByDescending(w => w.Added).Take(60).ToList();
            foreach (var w in saved)
            {
                if (boxh.Text.Length > 0 && w.Word.IndexOf(boxh.Text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var li = new ListViewItem(w.Word);
                li.SubItems.Add("saved");
                li.SubItems.Add(w.Added > 0 ? "added " + DateTimeOffset.FromUnixTimeMilliseconds(w.Added).LocalDateTime.ToString("yyyy-MM-dd HH:mm") : "added");
                li.ForeColor = Color.FromArgb(255, 200, 87);
                lvh.Items.Add(li);
            }
        }
        catch { }
        foreach (var it in History.Search(boxh.Text).Take(2000))
        {
            var li = new ListViewItem(it.Word);
            li.SubItems.Add(it.Count.ToString());
            li.SubItems.Add(it.Time.ToString("yyyy-MM-dd HH:mm"));
            lvh.Items.Add(li);
        }
    }

    void ExportHistory()
    {
        using (var d = new SaveFileDialog())
        {
            d.Filter = "CSV (*.csv)|*.csv";
            d.FileName = "hoverdict-history";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var lines = new List<string> { "word,times,last_searched" };
                foreach (var it in History.Search("")) lines.Add("\"" + it.Word.Replace("\"", "\"\"") + "\"," + it.Count + "," + it.Time.ToString("yyyy-MM-dd HH:mm"));
                File.WriteAllLines(d.FileName, lines, new System.Text.UTF8Encoding(true));
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Export failed"); }
        }
    }

    void BuildQuiz()
    {
        qInfo.Location = new Point(24, 16);
        qInfo.AutoSize = true;
        qInfo.ForeColor = Dim;
        qInfo.Text = "Quiz: pick the right meaning";
        qWord.Location = new Point(24, 52);
        qWord.AutoSize = true;
        qWord.MaximumSize = new Size(800, 0);
        qWord.Font = new Font("Segoe UI", 24f, FontStyle.Bold);
        qWord.ForeColor = Th.Head;
        pQuiz.Controls.Add(qInfo);
        pQuiz.Controls.Add(qWord);
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            var b = Btn("", 620, (o, e) => AnswerQ(k), "Choose this meaning");
            b.Size = new Size(640, 44);
            b.Location = new Point(24, 140 + i * 54);
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.Font = new Font("Segoe UI", 11f);
            qOpt[i] = b;
            pQuiz.Controls.Add(b);
        }
        var nx = Btn("Next \u25B6", 120, (o, e) => NewQuestion(), "Next question");
        nx.Location = new Point(24, 366);
        pQuiz.Controls.Add(nx);
        var sp = Btn("\U0001F50A", 44, (o, e) => { if (qSpeak != null) speak(new Result { Word = qSpeak }); }, "Pronounce the word");
        sp.Location = new Point(154, 366);
        pQuiz.Controls.Add(sp);
    }

    void NewQuestion()
    {
        var l = LoadSaved().Where(p => p.Length > 1 && p[1].Trim().Length > 0).ToList();
        foreach (var b in qOpt) { b.Visible = l.Count >= 4; b.Enabled = true; b.BackColor = Field; b.ForeColor = Th.UiText; }
        if (l.Count < 4)
        {
            qSpeak = null;
            qWord.Font = new Font("Segoe UI", 12f);
            qWord.Text = "Save at least 4 words with the star (with meanings) to start the quiz.";
            return;
        }
        qWord.Font = new Font("Segoe UI", 24f, FontStyle.Bold);
        qWord.ForeColor = Th.Head;
        var q = l[rnd.Next(l.Count)];
        var opts = l.Where(p => p[1] != q[1]).Select(p => p[1]).Distinct().OrderBy(x => rnd.Next()).Take(3).ToList();
        opts.Add(q[1]);
        if (opts.Count < 4) { qWord.Font = new Font("Segoe UI", 12f); qWord.Text = "Not enough different meanings yet. Save more words."; foreach (var b in qOpt) b.Visible = false; return; }
        opts = opts.OrderBy(x => rnd.Next()).ToList();
        qAnswer = q[1];
        qSpeak = q[0];
        qWord.Text = q[0];
        for (int i = 0; i < 4; i++)
        {
            qOpt[i].Tag = opts[i];
            qOpt[i].Text = opts[i].Length > 80 ? opts[i].Substring(0, 79) + "\u2026" : opts[i];
        }
        qInfo.Text = "Score " + qCorrect + "/" + qTotal + "   Pick the right meaning";
    }

    void AnswerQ(int i)
    {
        if (!qOpt[i].Enabled) return;
        bool ok = (qOpt[i].Tag as string) == qAnswer;
        qTotal++;
        if (ok) qCorrect++;
        foreach (var b in qOpt)
        {
            b.Enabled = false;
            if ((b.Tag as string) == qAnswer) { b.BackColor = Color.FromArgb(46, 160, 90); b.ForeColor = Color.White; }
        }
        if (!ok) { qOpt[i].BackColor = Color.FromArgb(200, 70, 70); qOpt[i].ForeColor = Color.White; }
        qInfo.Text = "Score " + qCorrect + "/" + qTotal + (ok ? "   Correct" : "   Wrong");
        if (S.AutoSpeak && qSpeak != null) speak(new Result { Word = qSpeak });
    }

    void ExportSaved()
    {
        var src = Path.Combine(Settings.Dir, "saved.tsv");
        if (!File.Exists(src)) { MessageBox.Show(this, "No saved words yet. Use the star button on a result.", "Export"); return; }
        using (var d = new SaveFileDialog())
        {
            d.Filter = "Excel (*.xlsx)|*.xlsx|Anki / TSV (*.tsv)|*.tsv|CSV (*.csv)|*.csv";
            d.FileName = "vidlingo-saved-words";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var lines = File.ReadAllLines(src);
                if (d.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                {
                    var rows = new List<string[]>();
                    foreach (var l in lines)
                    {
                        var c = l.TrimStart('\uFEFF').Split('\t');
                        if (c.Length == 0 || c[0].Length == 0) continue;
                        rows.Add(c);
                    }
                    Xlsx.Write(d.FileName, "Vocabulary", new[] { "Word", "Meaning", "Saved" }, rows);
                }
                else
                {
                    if (d.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                        lines = lines.Select(l => string.Join(",", l.Split('\t').Select(c => "\"" + c.Replace("\"", "\"\"") + "\""))).ToArray();
                    File.WriteAllLines(d.FileName, lines, new System.Text.UTF8Encoding(true));
                }
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Export failed"); }
        }
    }

    void ReviewDue()
    {
        List<KeyValuePair<string, string>> due;
        try { due = Srs.Due(); } catch { due = new List<KeyValuePair<string, string>>(); }
        if (due.Count == 0)
        {
            MessageBox.Show(this, "Nothing is due today. Words you save come back for review the next day, then after 1, 6, 15 days and so on.", "Review", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using (var f = new SrsReviewForm(due, w => { try { speak(new Result { Word = w }); } catch { } }))
            f.ShowDialog(this);
    }

    void RefreshDicts()
    {
        lv.Items.Clear();
        try
        {
            Directory.CreateDirectory(Dicts.DirPath);
            foreach (var f in Dicts.Files())
            {
                var name = Path.GetFileName(f);
                if (name == "README.txt") continue;
                var ext = Path.GetExtension(f).ToLowerInvariant();
                string type = ext == ".dsl" || f.EndsWith(".dsl.dz", StringComparison.OrdinalIgnoreCase) ? "Lingvo DSL" : ext == ".ifo" ? "StarDict" : (ext == ".idx" || ext == ".dict" || ext == ".dz" || ext == ".gz") ? "StarDict data" : (ext == ".xdxf" || ext == ".xml") ? "XDXF" : ext == ".json" ? "JSON" : (ext == ".tsv" || ext == ".txt" || ext == ".csv") ? "Word list" : ext == ".bgl" ? "Babylon (not supported yet)" : "Unknown";
                var it = new ListViewItem(name);
                it.SubItems.Add(type);
                it.SubItems.Add((new FileInfo(f).Length / 1024) + " KB");
                it.SubItems.Add(Path.GetDirectoryName(f));
                it.Tag = f;
                lv.Items.Add(it);
            }
        }
        catch { }
        lbFolders.Items.Clear();
        foreach (var r in S.DictFolders) lbFolders.Items.Add(r);
        lblDicts.Text = Dicts.Count + " entries loaded";
    }

    void AddDict()
    {
        using (var d = new OpenFileDialog())
        {
            d.Multiselect = true;
            d.Filter = "Dictionaries|*.dsl;*.dz;*.tsv;*.txt;*.csv;*.json;*.ifo;*.idx;*.dict;*.xdxf;*.xml;*.bgl|All files|*.*";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            Directory.CreateDirectory(Dicts.DirPath);
            foreach (var f in d.FileNames)
            {
                try { File.Copy(f, Path.Combine(Dicts.DirPath, Path.GetFileName(f)), true); } catch { }
            }
        }
        reload();
        RefreshDicts();
    }

    void AddFolder()
    {
        using (var d = new FolderBrowserDialog())
        {
            d.Description = "Choose a folder with dictionaries. Subfolders are included.";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            if (!S.DictFolders.Contains(d.SelectedPath)) S.DictFolders.Add(d.SelectedPath);
            S.Save();
        }
        reload();
        RefreshDicts();
    }

    void RemoveFolder()
    {
        var it = lbFolders.SelectedItem as string;
        if (it == null) return;
        S.DictFolders.Remove(it);
        S.Save();
        reload();
        RefreshDicts();
    }

    void RemoveDict()
    {
        if (lv.SelectedItems.Count == 0) return;
        var f = lv.SelectedItems[0].Tag as string;
        if (f == null) return;
        if (!f.StartsWith(Dicts.DirPath, StringComparison.OrdinalIgnoreCase)) { MessageBox.Show(this, "This file is in a watched folder. Remove the folder from the list, or delete the file yourself. VidLingo Dictionary never deletes files outside its own folder.", "Remove dictionary"); return; }
        if (MessageBox.Show(this, "Remove " + Path.GetFileName(f) + " from VidLingo Dictionary?", "Remove dictionary", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        try { File.Delete(f); } catch { }
        reload();
        RefreshDicts();
    }

    Label Lbl(string t, int y)
    {
        var l = new Label { Text = t, Location = new Point(24, y + 4), AutoSize = true, ForeColor = Th.UiText };
        pSet.Controls.Add(l);
        return l;
    }

    void BuildSettings()
    {
        cbEnabled.Text = "Hover lookup enabled";
        cbEnabled.Location = new Point(24, 20);
        cbEnabled.AutoSize = true;
        pSet.Controls.Add(cbEnabled);
        Lbl("Trigger key", 64);
        cbTrig.Location = new Point(220, 64); cbTrig.Width = 220; cbTrig.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var t in Trigs) cbTrig.Items.Add(t[1]);
        pSet.Controls.Add(cbTrig);
        Lbl("Translate to", 110);
        cbLang.Location = new Point(220, 110); cbLang.Width = 220; cbLang.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var t in Langs) cbLang.Items.Add(t[1]);
        pSet.Controls.Add(cbLang);
        Lbl("Hover delay (ms)", 156);
        nudDwell.Location = new Point(220, 156); nudDwell.Width = 100; nudDwell.Minimum = 100; nudDwell.Maximum = 3000; nudDwell.Increment = 50;
        pSet.Controls.Add(nudDwell);
        Lbl("Hover panel", 312);
        cbPanel.Location = new Point(220, 312); cbPanel.Width = 320; cbPanel.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var t in Panels) cbPanel.Items.Add(t[1]);
        pSet.Controls.Add(cbPanel);
        cbPanel.SelectedIndexChanged += (o, e) => Apply();
        cbTr.Text = "Online: also translate definitions and example sentences into the target language";
        cbAuto.Text = "Pronounce the word automatically when I search";
        cbAuto.Location = new Point(24, 352); cbAuto.AutoSize = true;
        pSet.Controls.Add(cbAuto);
        cbAuto.CheckedChanged += (o, e) => Apply();
        cbCompact.Text = "Compact window (small, like Verbace). Ctrl+M toggles";
        cbCompact.Location = new Point(24, 436); cbCompact.AutoSize = true;
        pSet.Controls.Add(cbCompact);
        cbCompact.CheckedChanged += (o, e) => Apply();
        cbTr.Location = new Point(24, 396); cbTr.AutoSize = true;
        pSet.Controls.Add(cbTr);
        cbTr.CheckedChanged += (o, e) => Apply();
        cbOnline.Text = "Use online sources too (optional extras, needs internet)";
        cbOnline.Location = new Point(24, 276); cbOnline.AutoSize = true;
        pSet.Controls.Add(cbOnline);
        cbOcr.Text = "Read words from the screen (OCR)";
        cbOcr.Location = new Point(24, 204); cbOcr.AutoSize = true;
        pSet.Controls.Add(cbOcr);
        cbStart.Text = "Start with Windows";
        cbStart.Location = new Point(24, 240); cbStart.AutoSize = true;
        pSet.Controls.Add(cbStart);
        var note = new Label { Text = "Settings apply immediately. Data folder: " + Settings.Dir, Location = new Point(24, 476), AutoSize = true, ForeColor = Dim };
        pSet.Controls.Add(note);
        var attr = new Label { Text = "Offline data: Wiktionary (Arabic and English editions) via kaikki.org (CC BY-SA 4.0), WordNet 3.0 (Princeton), Tatoeba EN-AR sentence pairs (CC BY 2.0 FR), Arabic WordNet (CC BY-SA 3.0), CMUdict (BSD). Online extras: dictionaryapi.dev, MyMemory, Tatoeba (CC BY 2.0 FR).", Location = new Point(24, 506), Size = new Size(700, 50), ForeColor = Dim };
        pSet.Controls.Add(attr);
        pSet.AutoScroll = true;
        Lbl("Theme", 580);
        cbTheme.Location = new Point(220, 580); cbTheme.Width = 260; cbTheme.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var t in Themes) cbTheme.Items.Add(t[1]);
        pSet.Controls.Add(cbTheme);
        var bcol = Btn("Custom colours...", 170, (o, e) => PickColors(), "Choose background and accent colours for the Custom theme");
        bcol.Location = new Point(490, 576);
        pSet.Controls.Add(bcol);
        Lbl("Voice (Windows)", 626);
        cbVoice.Location = new Point(220, 626); cbVoice.Width = 360; cbVoice.DropDownStyle = ComboBoxStyle.DropDownList;
        cbVoice.Items.Add("(Windows default)");
        foreach (var vn in App.VoiceNames()) cbVoice.Items.Add(vn);
        pSet.Controls.Add(cbVoice);
        Lbl("Speech speed", 672);
        nudRate.Location = new Point(220, 672); nudRate.Width = 80; nudRate.Minimum = -10; nudRate.Maximum = 10;
        pSet.Controls.Add(nudRate);
        Lbl("Audio folder", 718);
        tbAudio.Location = new Point(220, 718); tbAudio.Width = 360;
        pSet.Controls.Add(tbAudio);
        var bb = Btn("Browse...", 100, (o, e) => { using (var d = new FolderBrowserDialog()) { if (d.ShowDialog(this) == DialogResult.OK) tbAudio.Text = d.SelectedPath; } }, "Pick a folder with pronunciation files named like the word (hello.mp3). Subfolders are searched");
        bb.Location = new Point(590, 714);
        pSet.Controls.Add(bb);
        Lbl("External TTS command", 764);
        tbTts.Location = new Point(220, 764); tbTts.Width = 420;
        pSet.Controls.Add(tbTts);
        pSet.Controls.Add(new Label { Text = "Order: audio folder, online audio, external command, then the Windows voice. In the command, {word} is replaced by the word, for example: mytts.exe --say {word}", Location = new Point(24, 800), Size = new Size(640, 44), ForeColor = Dim });
        // One-file backup: words with their states, settings, lists and review data.
        pSet.Controls.Add(new Label { Text = "Backup", Location = new Point(24, 848), AutoSize = true, ForeColor = Dim, Font = new Font("Segoe UI", 9f, FontStyle.Bold) });
        var bBak = Btn("Back up everything...", 190, (o, e) => BackupAll(), "Save every saved word with its state, your settings, the saved-words list, history and review data into one file you can keep or move to another PC");
        bBak.Location = new Point(24, 872);
        pSet.Controls.Add(bBak);
        var bRes = Btn("Restore backup...", 190, (o, e) => RestoreBackup(), "Merge a backup file back in. Nothing is deleted and the newer copy of each word wins");
        bRes.Location = new Point(222, 872);
        pSet.Controls.Add(bRes);
        pSet.Controls.Add(new Label { Text = "The backup is one file with your saved words, their states, settings, history and review data. Restoring merges it in and never deletes anything.", Location = new Point(24, 906), Size = new Size(700, 40), ForeColor = Dim });

        // Word card: the entry pane and the hover popup read these four settings.
        pSet.Controls.Add(new Label { Text = "Word card", Location = new Point(24, 952), AutoSize = true, ForeColor = Dim, Font = new Font("Segoe UI", 9f, FontStyle.Bold) });
        Lbl("Card mode", 988);
        cbCardMode.Location = new Point(220, 988); cbCardMode.Width = 260; cbCardMode.DropDownStyle = ComboBoxStyle.DropDownList;
        cbCardMode.Items.Add("Full: everything the card knows");
        cbCardMode.Items.Add("Compact: the meaning only");
        pSet.Controls.Add(cbCardMode);
        Lbl("Card font", 1034);
        cbCardFont.Location = new Point(220, 1034); cbCardFont.Width = 260; cbCardFont.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var fam in new[] { "Segoe UI", "Tahoma", "Arial", "Calibri", "Verdana", "Times New Roman", "Georgia", "Arabic Typesetting", "Traditional Arabic", "Simplified Arabic" }) cbCardFont.Items.Add(fam);
        pSet.Controls.Add(cbCardFont);
        var bCardCol = Btn("Text colour...", 120, (o, e) =>
        {
            using (var d = new ColorDialog { FullOpen = true, Color = SafeColor(S.CardColor) })
                if (d.ShowDialog(this) == DialogResult.OK) { S.CardColor = ColorTranslator.ToHtml(d.Color); S.Save(); ApplyCardLook(); if (cur != null) view.Render(cur); }
        }, "Colour of the word and its meanings on the card and in the popup");
        bCardCol.Location = new Point(490, 1030);
        pSet.Controls.Add(bCardCol);
        var bCardColReset = Btn("Default", 90, (o, e) => { S.CardColor = ""; S.Save(); ApplyCardLook(); if (cur != null) view.Render(cur); }, "Go back to the theme colour");
        bCardColReset.Location = new Point(616, 1030);
        pSet.Controls.Add(bCardColReset);
        Lbl("Card text size", 1080);
        nudCardSize.Location = new Point(220, 1080); nudCardSize.Width = 80; nudCardSize.DecimalPlaces = 2; nudCardSize.Increment = 0.05M;
        nudCardSize.Minimum = 0.8M; nudCardSize.Maximum = 2.0M;
        pSet.Controls.Add(nudCardSize);
        pSet.Controls.Add(new Label { Text = "Full shows the meanings, definitions, examples, synonyms and forms. Compact shows the headword and the meaning only. Every lookup is written to the history and the memorisation list either way.", Location = new Point(24, 1116), Size = new Size(700, 44), ForeColor = Dim });
        tt.SetToolTip(cbCardMode, "How much the word card and the hover popup show");
        tt.SetToolTip(cbCardFont, "Font of the word card and the hover popup");
        tt.SetToolTip(nudCardSize, "Text size on the card and in the popup, 1.00 is the default");
        cbCardMode.SelectedIndexChanged += (o, e) => Apply();
        cbCardFont.SelectedIndexChanged += (o, e) => Apply();
        nudCardSize.ValueChanged += (o, e) => Apply();
        tt.SetToolTip(cbTheme, "Dark, Light, Verbace-like or your own colours");
        tt.SetToolTip(cbVoice, "Which installed Windows voice pronounces words");
        tt.SetToolTip(nudRate, "Windows voice speed, -10 slow to 10 fast");
        tt.SetToolTip(tbAudio, "Folder with audio files like hello.mp3 (from another program's audio pack, for example)");
        tt.SetToolTip(tbTts, "Optional program to run for pronunciation. {word} is replaced by the word");
        cbTheme.SelectedIndexChanged += (o, e) => Apply();
        cbVoice.SelectedIndexChanged += (o, e) => Apply();
        nudRate.ValueChanged += (o, e) => Apply();
        tbAudio.Leave += (o, e) => Apply();
        tbTts.Leave += (o, e) => Apply();
        cbEnabled.CheckedChanged += (o, e) => Apply();
        cbTrig.SelectedIndexChanged += (o, e) => Apply();
        cbLang.SelectedIndexChanged += (o, e) => Apply();
        nudDwell.ValueChanged += (o, e) => Apply();
        cbOcr.CheckedChanged += (o, e) => Apply();
        cbOnline.CheckedChanged += (o, e) => Apply();
        cbStart.CheckedChanged += (o, e) => { if (!loading) App.SetStartup(cbStart.Checked); };
        tt.SetToolTip(cbEnabled, "Turn hover lookup on or off");
        tt.SetToolTip(cbTrig, "Which key you hold while the mouse rests on a word");
        tt.SetToolTip(cbLang, "Language for translations");
        tt.SetToolTip(nudDwell, "How long the mouse must rest before lookup");
        tt.SetToolTip(cbPanel, "How the hover panel closes");
        tt.SetToolTip(cbOcr, "Read words from any window by screen recognition");
        tt.SetToolTip(cbStart, "Start VidLingo Dictionary when Windows starts");
        tt.SetToolTip(cbOnline, "Optional extra sources. Off keeps everything offline");
        tt.SetToolTip(cbTr, "Needs online sources on. Sends text to MyMemory");
        tt.SetToolTip(cbAuto, "Speak the word after you press Enter or stop typing");
        tt.SetToolTip(cbCompact, "Small window with search and results only");
    }

    void BackupAll()
    {
        using (var d = new SaveFileDialog { Filter = "VidLingo backup (*.vlbak)|*.vlbak|JSON (*.json)|*.json", FileName = "vidlingo-backup-" + DateTime.Now.ToString("yyyy-MM-dd") + ".vlbak" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                int n = Backup.Make(d.FileName, S);
                MessageBox.Show(this, "Backup written to:\r\n" + d.FileName + "\r\n\r\n" + n + " saved words with their states, your settings, the saved-words list, history and review data.", "Backup");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Backup failed"); }
        }
    }

    void RestoreBackup()
    {
        using (var d = new OpenFileDialog { Filter = "VidLingo backup (*.vlbak;*.json)|*.vlbak;*.json|All files (*.*)|*.*" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            if (MessageBox.Show(this, "Restore from\r\n" + d.FileName + "\r\n\r\nWords are merged, so each word keeps whichever copy was changed last. Settings are replaced by the backup's. Nothing is deleted.", "Restore backup", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try
            {
                Settings restored;
                var report = Backup.Restore(d.FileName, S, out restored);
                loading = true; LoadSettings(); loading = false;
                try { Th.Apply(S.Theme, S.CustomBg, S.CustomAccent); } catch { }
                try { if (cur != null) view.Render(cur); } catch { }
                MessageBox.Show(this, report + "\r\n\r\nRestart VidLingo Dictionary so every restored setting takes effect.", "Restore backup");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Restore failed"); }
        }
    }

    void PickColors()
    {
        using (var d = new ColorDialog())
        {
            d.FullOpen = true;
            d.Color = ColorTranslator.FromHtml(S.CustomBg);
            d.AllowFullOpen = true;
            if (d.ShowDialog(this) != DialogResult.OK) return;
            S.CustomBg = ColorTranslator.ToHtml(d.Color);
            d.Color = ColorTranslator.FromHtml(S.CustomAccent);
            if (d.ShowDialog(this) == DialogResult.OK) S.CustomAccent = ColorTranslator.ToHtml(d.Color);
        }
        S.Theme = "custom";
        S.Save();
        Th.Apply(S.Theme, S.CustomBg, S.CustomAccent);
        loading = true; cbTheme.SelectedIndex = 3; loading = false;
    }

    void LoadSettings()
    {
        loading = true;
        cbTheme.SelectedIndex = Math.Max(0, Array.FindIndex(Themes, t => t[0] == S.Theme));
        cbVoice.SelectedIndex = Math.Max(0, string.IsNullOrEmpty(S.Voice) ? 0 : cbVoice.Items.IndexOf(S.Voice));
        nudRate.Value = Math.Max(nudRate.Minimum, Math.Min(nudRate.Maximum, S.SpeechRate));
        tbAudio.Text = S.AudioFolder ?? "";
        tbTts.Text = S.TtsCommand ?? "";
        cbEnabled.Checked = S.Enabled;
        cbOcr.Checked = S.Ocr;
        cbOnline.Checked = S.Online;
        cbTr.Checked = S.TranslateSentences;
        cbAuto.Checked = S.AutoSpeak;
        cbCompact.Checked = S.Compact;
        cbStart.Checked = App.StartupOn();
        nudDwell.Value = Math.Max(nudDwell.Minimum, Math.Min(nudDwell.Maximum, S.DwellMs));
        cbTrig.SelectedIndex = Math.Max(0, Array.FindIndex(Trigs, t => t[0] == S.Trigger));
        cbLang.SelectedIndex = Math.Max(0, Array.FindIndex(Langs, t => t[0] == S.Target));
        cbPanel.SelectedIndex = Math.Max(0, Array.FindIndex(Panels, t => t[0] == S.PanelMode));
        cbCardMode.SelectedIndex = (S.CardMode == "compact") ? 1 : 0;
        int fi = cbCardFont.Items.IndexOf(S.CardFont ?? "Segoe UI");
        cbCardFont.SelectedIndex = fi >= 0 ? fi : 0;
        nudCardSize.Value = Math.Max(nudCardSize.Minimum, Math.Min(nudCardSize.Maximum, (decimal)(S.CardSize <= 0 ? 1.15 : S.CardSize)));
        loading = false;
    }

    void Apply()
    {
        if (loading) return;
        S.Enabled = cbEnabled.Checked;
        S.Ocr = cbOcr.Checked;
        S.Online = cbOnline.Checked;
        S.TranslateSentences = cbTr.Checked;
        S.AutoSpeak = cbAuto.Checked;
        S.Voice = cbVoice.SelectedIndex > 0 ? cbVoice.Text : "";
        S.SpeechRate = (int)nudRate.Value;
        S.AudioFolder = tbAudio.Text.Trim();
        S.TtsCommand = tbTts.Text.Trim();
        bool themeChg = false;
        if (cbTheme.SelectedIndex >= 0 && Themes[cbTheme.SelectedIndex][0] != S.Theme) { S.Theme = Themes[cbTheme.SelectedIndex][0]; themeChg = true; }
        bool modeChg = cbCompact.Checked != S.Compact;
        S.Compact = cbCompact.Checked;
        S.DwellMs = (int)nudDwell.Value;
        if (cbTrig.SelectedIndex >= 0) S.Trigger = Trigs[cbTrig.SelectedIndex][0];
        if (cbPanel.SelectedIndex >= 0) S.PanelMode = Panels[cbPanel.SelectedIndex][0];
        if (cbLang.SelectedIndex >= 0) S.Target = Langs[cbLang.SelectedIndex][0];
        bool cardChg = false;
        string mode = cbCardMode.SelectedIndex == 1 ? "compact" : "full";
        if (mode != S.CardMode) { S.CardMode = mode; cardChg = true; }
        string fam2 = cbCardFont.SelectedIndex >= 0 ? cbCardFont.Text : "Segoe UI";
        if (fam2 != S.CardFont) { S.CardFont = fam2; cardChg = true; }
        double sz = (double)nudCardSize.Value;
        if (Math.Abs(sz - S.CardSize) > 0.001) { S.CardSize = sz; cardChg = true; }
        S.Save();
        if (cardChg) { ApplyCardLook(); if (cur != null) view.Render(cur); }
        if (modeChg) ApplyMode();
        if (themeChg) Th.Apply(S.Theme, S.CustomBg, S.CustomAccent);
        changed();
    }
}
