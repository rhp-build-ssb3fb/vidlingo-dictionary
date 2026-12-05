using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

// Owner-drawn PNG icons, shipped as a base64 bundle (src/icons.b64) and decoded on first use.
// GDI cannot colour an emoji font, so the icons are pictures: the same set serves this app and
// the player. Every helper falls back to the old glyph when a picture is missing, so a bad
// build shows the old look instead of a blank button.
static class Icons
{
    static Dictionary<string, string> data;
    static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

    static void Load()
    {
        if (data != null) return;
        data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var asm = typeof(Icons).Assembly;
            var res = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("icons.b64", StringComparison.OrdinalIgnoreCase));
            if (res == null) return;
            using (var st = asm.GetManifestResourceStream(res))
            using (var sr = new StreamReader(st))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    int sp = line.IndexOf(' ');
                    if (sp <= 0) continue;
                    data[line.Substring(0, sp).Trim()] = line.Substring(sp + 1).Trim();
                }
            }
        }
        catch { }
    }

    public static Image Get(string name, int size)
    {
        string key = name + "-" + size;
        Image im;
        if (cache.TryGetValue(key, out im)) return im;
        Load();
        string b64;
        if (data.TryGetValue(key, out b64))
        {
            try
            {
                using (var ms = new MemoryStream(Convert.FromBase64String(b64)))
                using (var tmp = Image.FromStream(ms))
                    im = new Bitmap(tmp);
            }
            catch { im = null; }
        }
        cache[key] = im;
        return im;
    }

    public static bool Apply(Button b, string name, int size)
    {
        var im = Get(name, size);
        if (b == null || im == null) return false;
        b.Text = "";
        b.Image = im;
        b.ImageAlign = ContentAlignment.MiddleCenter;
        return true;
    }

    public static bool Apply(Label l, string name, int size)
    {
        var im = Get(name, size);
        if (l == null || im == null) return false;
        l.Text = "";
        l.Image = im;
        l.ImageAlign = ContentAlignment.MiddleCenter;
        return true;
    }
}
