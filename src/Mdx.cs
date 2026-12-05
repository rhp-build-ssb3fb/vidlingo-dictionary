using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace VidLingo
{
    /// <summary>
    /// Reads MDict (.mdx) dictionaries. The format work is the same one HoverDict settled: a UTF-16
    /// header, zlib key blocks, zlib record blocks, and Encrypted="2" meaning only that the block
    /// index is scrambled, which is handled by walking the blocks instead of trusting the index.
    /// Each file family then gets its own HTML converter, because Cambridge, Al-Mawrid and proz
    /// share nothing but the word "entry".
    /// </summary>
    public static class Mdx
    {
        public static List<Entry> Read(string path, string name)
        {
            var list = new List<Entry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            byte[] b = File.ReadAllBytes(path);
            int hl = (int)BE(b, 0, 4);
            if (hl <= 0 || hl > 200000 || 4 + hl + 4 > b.Length) throw new Exception("not an MDict file");
            string hdr = Encoding.Unicode.GetString(b, 4, hl);
            string encs = HdrAttr(hdr, "Encoding").ToUpperInvariant();
            string encr = HdrAttr(hdr, "Encrypted");
            // Encrypted="2" is the high bit on the key-block index only: the blocks themselves are
            // plain zlib, so the file reads once the index is rebuilt by walking. A file that wants a
            // registration code says Yes or 1, and that we cannot read.
            if (encr == "Yes" || encr == "1") throw new NotSupportedException("this MDict file needs a registration code");
            bool u16 = encs == "UTF-16" || encs == "UTF-16LE";
            if (!(encs == "" || encs == "UTF-8" || u16)) throw new NotSupportedException("MDict encoding " + encs);
            Encoding enc = u16 ? Encoding.Unicode : Encoding.UTF8;
            double ver;
            double.TryParse(HdrAttr(hdr, "GeneratedByEngineVersion"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ver);
            bool v2 = ver >= 2.0;
            int nw = v2 ? 8 : 4, tw = u16 ? 2 : 1;
            long p = 4 + hl + 4;
            long nBlocks = BE(b, (int)p, nw); p += nw;
            long nEntries = BE(b, (int)p, nw); p += nw;
            long infoRaw = BE(b, (int)p, nw); p += nw;
            long infoSize = BE(b, (int)p, nw); p += nw;
            long blocksSize = BE(b, (int)p, nw); p += nw;
            if (v2) p += 4;
            byte[] info = null;
            if (v2) { try { info = MdxBlock(b, p, infoSize); } catch { info = null; } }
            else { info = new byte[infoSize]; Array.Copy(b, p, info, 0, (int)infoSize); }
            bool haveInfo = info != null && (infoRaw <= 0 || info.Length == infoRaw);
            p += infoSize;
            if (!haveInfo)
            {
                Walk(b, p, nBlocks, nEntries, enc, u16, hdr, name, list, seen);
                return list;
            }
            long keyStart = p;
            int q = 0;
            var blocks = new List<long[]>();
            for (long i = 0; i < nBlocks; i++)
            {
                q += nw;
                for (int k = 0; k < 2; k++)
                {
                    int fl = v2 ? (int)BE(info, q, 2) : info[q];
                    q += v2 ? 2 : 1;
                    q += fl * tw + (v2 ? tw : 0);
                }
                long comp = BE(info, q, nw); q += nw;
                long dec = BE(info, q, nw); q += nw;
                blocks.Add(new[] { comp, dec });
            }
            var keys = new List<KeyValuePair<long, string>>();
            foreach (var bl in blocks)
            {
                var data = MdxBlock(b, p, bl[0]);
                p += bl[0];
                ParseKeys(data, keys, u16, enc, nw, tw);
            }
            p = keyStart + blocksSize;
            long nrb = BE(b, (int)p, nw); p += nw;
            p += nw * 3;
            var rinfo = new List<long[]>();
            for (long i = 0; i < nrb; i++)
            {
                long comp = BE(b, (int)p, nw); p += nw;
                long dec = BE(b, (int)p, nw); p += nw;
                rinfo.Add(new[] { comp, dec });
            }
            var rec = new MemoryStream();
            foreach (var ri in rinfo)
            {
                var d = MdxBlock(b, p, ri[0]);
                p += ri[0];
                rec.Write(d, 0, d.Length);
            }
            Emit(keys, rec.ToArray(), hdr, name, list, seen, enc);
            return list;
        }

        /// <summary>
        /// Writes a small .mdx of our own making, used by the self-test so the reader can be checked
        /// end to end without any of the user's dictionaries. It is built the way the encrypted files
        /// are (Encrypted="2", no usable block index), so reading it exercises the block walk.
        /// </summary>
        public static void WriteSample(string path)
        {
            var rows = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("book", "<link rel=\"stylesheet\" href=\"s.css\"><div class=\"pos-block\"><span class=\"pos\">noun</span><div class=\"def-block\"><b class=\"def\">a set of printed pages held together</b><span class=\"trans\" lang=\"ar\">كِتاب</span><span class=\"eg\">a book about birds</span></div></div>"),
                new KeyValuePair<string, string>("book", "<link rel=\"stylesheet\" href=\"s.css\"><div class=\"pos-block\"><span class=\"pos\">noun</span><div class=\"def-block\"><b class=\"def\">a set of printed pages held together</b><span class=\"trans\" lang=\"ar\">كِتاب</span><span class=\"eg\">a book about birds</span></div></div>"),
                new KeyValuePair<string, string>("book", "<div class=\"pos-block\"><span class=\"pos\">verb</span><div class=\"def-block\"><b class=\"def\">to arrange a seat or a room in advance</b><span class=\"trans\" lang=\"ar\">يَحْجِز</span></div></div>"),
                new KeyValuePair<string, string>("run", "<link rel=\"stylesheet\" href=\"m.css\"><br><div class=\"entry\">run</div><span class=\"Phonetic\">rʌn</span><div class=\"pos\">v. - n.</div><ol><li>«أ» يَجْري. <br>«ب» يُدير<li>يَتَرَشَّح<li>«أ» الجَرْي</ol>"),
                new KeyValuePair<string, string>("سلام", "<link rel=\"stylesheet\" href=\"p.css\"><div class=\"container\"><div class=\"en_entry\">peace</div><div class=\"ar_meaning\">سَلام</div></div>")
            };
            var rec = new MemoryStream();
            var keys = new List<KeyValuePair<long, string>>();
            foreach (var row in rows)
            {
                keys.Add(new KeyValuePair<long, string>(rec.Length, row.Key));
                var bytes = Encoding.UTF8.GetBytes(row.Value);
                rec.Write(bytes, 0, bytes.Length);
            }
            var keyData = new MemoryStream();
            foreach (var k in keys)
            {
                keyData.Write(Big(k.Key, 8), 0, 8);
                var kb = Encoding.UTF8.GetBytes(k.Value);
                keyData.Write(kb, 0, kb.Length);
                keyData.WriteByte(0);
            }
            var keyBlock = Block(keyData.ToArray());
            var recBlock = Block(rec.ToArray());
            string hdr = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Dictionary GeneratedByEngineVersion=\"2.0\" RequiredEngineVersion=\"2.0\" Encrypted=\"2\" Encoding=\"UTF-8\" Format=\"Html\"><Title>Sample MDict</Title></Dictionary>";
            var hb = Encoding.Unicode.GetBytes(hdr);
            using (var fs = File.Create(path))
            {
                fs.Write(Big(hb.Length, 4), 0, 4); fs.Write(hb, 0, hb.Length); fs.Write(Big(0, 4), 0, 4);
                fs.Write(Big(1, 8), 0, 8);            // key blocks
                fs.Write(Big(keys.Count, 8), 0, 8);   // headwords
                fs.Write(Big(keyData.Length, 8), 0, 8);
                fs.Write(Big(0, 8), 0, 8);            // no block index: the reader has to walk
                fs.Write(Big(keyBlock.Length, 8), 0, 8);
                fs.Write(Big(0, 4), 0, 4);
                fs.Write(keyBlock, 0, keyBlock.Length);
                fs.Write(Big(1, 8), 0, 8);            // record blocks
                fs.Write(Big(keys.Count, 8), 0, 8);
                fs.Write(Big(16, 8), 0, 8);
                fs.Write(Big(recBlock.Length, 8), 0, 8);
                fs.Write(Big(recBlock.Length, 8), 0, 8);
                fs.Write(Big(rec.Length, 8), 0, 8);
                fs.Write(recBlock, 0, recBlock.Length);
            }
        }

        static byte[] Block(byte[] raw)
        {
            var z = Zlib(raw);
            var o = new byte[8 + z.Length];
            o[0] = 2;
            var ad = Big(Adler32(raw), 4);
            Array.Copy(ad, 0, o, 4, 4);
            Array.Copy(z, 0, o, 8, z.Length);
            return o;
        }

        static byte[] Zlib(byte[] raw)
        {
            var ms = new MemoryStream();
            ms.WriteByte(0x78); ms.WriteByte(0x9C);
            using (var d = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Compress, true))
                d.Write(raw, 0, raw.Length);
            var ad = Big(Adler32(raw), 4);
            ms.Write(ad, 0, 4);
            return ms.ToArray();
        }

        static byte[] Big(long v, int n)
        {
            var r = new byte[n];
            for (int i = n - 1; i >= 0; i--) { r[i] = (byte)(v & 0xFF); v >>= 8; }
            return r;
        }

        /// <summary>Every headword with its untouched HTML, for checking a converter against the real markup.</summary>
        public static List<KeyValuePair<string, string>> ReadRaw(string path)
        {
            var sink = new List<KeyValuePair<string, string>>();
            rawSink = sink;
            try { Read(path, Path.GetFileNameWithoutExtension(path)); }
            finally { rawSink = null; }
            return sink;
        }

        static void Walk(byte[] b, long p, long nBlocks, long nEntries, Encoding enc, bool u16, string hdr, string name,
                         List<Entry> list, HashSet<string> seen)
        {
            int nw = 8, tw = u16 ? 2 : 1;
            long start = FirstStream(b, p, p + 8192);
            if (start < 0) throw new NotSupportedException("the key blocks could not be located");
            long rp = -1;
            for (long i = start; i + 48 < b.Length; i++)
            {
                long n = BE(b, (int)i, 8);
                if (n <= 0 || n > 100000) continue;
                if (BE(b, (int)i + 8, 8) != nEntries) continue;
                rp = i; break;
            }
            if (rp < 0) throw new NotSupportedException("the record blocks could not be located");
            var keys = new List<KeyValuePair<long, string>>();
            long cur = start;
            for (long i = 0; i < nBlocks; i++)
            {
                var data = Inflate(b, (int)(cur + 8), (int)(rp - cur - 8));
                long end = BlockEnd(b, cur + 8, rp, data);
                if (end < 0) throw new NotSupportedException("a key block has no end");
                ParseKeys(data, keys, u16, enc, nw, tw);
                cur = end;
            }
            if (nEntries > 0 && keys.Count != nEntries)
                throw new NotSupportedException("read " + keys.Count + " of " + nEntries + " headwords");
            long nrb = BE(b, (int)rp, 8);
            long pairs = rp + 32;
            long rc = pairs + 16 * nrb;
            if (nrb <= 0 || rc > b.Length) throw new NotSupportedException("the record blocks could not be located");
            var rec = new MemoryStream();
            for (long i = 0; i < nrb; i++)
            {
                long comp = BE(b, (int)(pairs + i * 16), 8);
                if (comp <= 8 || rc + comp > b.Length) throw new NotSupportedException("a record block runs past the end of the file");
                var d = Inflate(b, (int)(rc + 8), (int)(comp - 8));
                rec.Write(d, 0, d.Length);
                rc += comp;
            }
            Emit(keys, rec.ToArray(), hdr, name, list, seen, enc);
        }

        static List<KeyValuePair<string, string>> rawSink;

        static void Emit(List<KeyValuePair<long, string>> keys, byte[] rb, string hdr, string name,
                         List<Entry> list, HashSet<string> seen, Encoding enc)
        {
            string title = HdrAttr(hdr, "Title").Trim();
            // Some compilers leave the placeholder text in the header ("Title (No HTML code allowed)"),
            // so a title that says nothing falls back to the file name.
            if (title.Length == 0 || title.Length > 120 || title.IndexOf('<') >= 0
                || title.StartsWith("Title", StringComparison.OrdinalIgnoreCase))
                title = Regex.Replace(name ?? "", @"[-_][0-9a-f]{6,}$", "", RegexOptions.IgnoreCase);
            for (int i = 0; i < keys.Count; i++)
            {
                long s = keys[i].Key;
                long e = i + 1 < keys.Count ? keys[i + 1].Key : rb.Length;
                if (s < 0 || e > rb.Length || e <= s) continue;
                string html = enc.GetString(rb, (int)s, (int)(e - s)).Trim('\0', '\r', '\n', ' ');
                string head = CleanHead(keys[i].Value);
                if (head.Length == 0) continue;
                if (html.StartsWith("@@@LINK="))
                {
                    var target = CleanHead(html.Substring(8).Trim());
                    list.Add(new Entry { Dict = title, Head = head, Text = "See: " + target });
                    continue;
                }
                if (rawSink != null) rawSink.Add(new KeyValuePair<string, string>(head, html));
                string text = Convert(head, html);
                if (text.Length == 0) continue;
                // The same headword can appear twice in one file; the card shows the word once.
                string key = head + "\u0001" + text;
                if (!seen.Add(key)) continue;
                list.Add(new Entry { Dict = title, Head = head, Text = text });
            }
        }

        // ---------- the three entry families ----------

        public static string Convert(string head, string html)
        {
            try
            {
                if (html.IndexOf("def-block", StringComparison.OrdinalIgnoreCase) >= 0) return Cambridge(html);
                if (html.IndexOf("Phonetic", StringComparison.OrdinalIgnoreCase) >= 0 || html.IndexOf("class=\"entry\"", StringComparison.OrdinalIgnoreCase) >= 0) return Mawrid(html);
                if (html.IndexOf("ar_meaning", StringComparison.OrdinalIgnoreCase) >= 0 || html.IndexOf("en_entry", StringComparison.OrdinalIgnoreCase) >= 0) return Proz(html);
            }
            catch { }
            return Fallback(html);
        }

        // Every converter drops the stylesheet link the files start with, tolerates unclosed <li> and
        // stray closing tags, and keeps Arabic on its own line so the card can set it right-to-left.
        static string Strip(string h)
        {
            h = Regex.Replace(h, @"<link[^>]*>", " ", RegexOptions.IgnoreCase);
            h = Regex.Replace(h, @"<script[^>]*>.*?</script>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            h = Regex.Replace(h, @"<style[^>]*>.*?</style>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            h = Regex.Replace(h, @"<img[^>]*>", " ", RegexOptions.IgnoreCase);
            h = Regex.Replace(h, @"</?(span|div|b|i|u|font|a|ol|ul|p|br|li|sup|sub|em|strong|tr|td|table|tbody)[^>]*>", "\u0001", RegexOptions.IgnoreCase);
            h = Regex.Replace(h, @"<[^>]+>", " ");
            h = System.Net.WebUtility.HtmlDecode(h);
            h = h.Replace("\u0001", " ");
            return Regex.Replace(h, @"[ \t\r\n\u00A0]+", " ").Trim();
        }

        static bool IsArabic(string s)
        {
            foreach (var ch in s) if (ch >= 0x0600 && ch <= 0x06FF) return true;
            return false;
        }

        static string Join(IEnumerable<string> parts, string sep)
        {
            var l = new List<string>();
            foreach (var p in parts)
            {
                var t = p.Trim();
                if (t.Length > 0 && !l.Contains(t)) l.Add(t);
            }
            return string.Join(sep, l);
        }

        static string Cambridge(string html)
        {
            // One block per part of speech. The card groups senses by the pos line, so the pos, the
            // Arabic and the definitions stay in that order inside each block.
            var sb = new StringBuilder();
            foreach (var block in Regex.Split(html, @"<div[^>]*class=""[^""]*\bpos-block\b", RegexOptions.IgnoreCase).Skip(1))
            {
                var pos = Join(Regex.Matches(block, @"<span[^>]*class=""[^""]*\bpos\b[^""]*""[^>]*>(.*?)</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Select(m => Strip(m.Groups[1].Value)), ", ");
                if (pos.Length > 0) sb.Append(pos).Append('\n');
                var ar = Join(Regex.Matches(block, @"<span[^>]*class=""[^""]*\btrans\b[^""]*""[^>]*>(.*?)</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Select(m => Strip(m.Groups[1].Value)).Where(IsArabic), "، ");
                if (ar.Length > 0) sb.Append(ar).Append('\n');
                foreach (Match d in Regex.Matches(block, @"<b[^>]*class=""[^""]*\bdef\b[^""]*""[^>]*>(.*?)</b>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Take(8))
                {
                    var g = Strip(d.Groups[1].Value);
                    if (g.Length > 0 && g.Length < 300) sb.Append("- ").Append(g).Append('\n');
                }
                foreach (Match e in Regex.Matches(block, @"<span[^>]*class=""[^""]*\beg\b[^""]*""[^>]*>(.*?)</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Take(2))
                {
                    var g = Strip(e.Groups[1].Value);
                    if (g.Length > 0 && g.Length < 300) sb.Append("ex: ").Append(g).Append('\n');
                }
            }
            return sb.ToString().Trim();
        }

        static string Mawrid(string html)
        {
            // Al-Mawrid is an English-Arabic dictionary: the Arabic carries the meaning and the
            // English is only the headword plus idiom examples, so the Arabic leads here.
            var sb = new StringBuilder();
            var pos = Join(Regex.Matches(html, @"<div[^>]*class=""[^""]*\bpos\b[^""]*""[^>]*>(.*?)</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Select(m => Strip(m.Groups[1].Value)), ", ");
            if (pos.Length > 0) sb.Append(pos).Append('\n');
            var senses = new List<string>();
            foreach (var li in Regex.Split(html, @"<li[^>]*>", RegexOptions.IgnoreCase).Skip(1))
            {
                // A list item usually holds several Arabic meanings separated by ؛ or a full stop,
                // so each one becomes its own sense line and the card can page them.
                foreach (var part in Regex.Split(ArabicOnly(Strip(li)), @"[\u061B;\u002E]"))
                {
                    var t = part.Trim(' ', '\u060C', ':', '-');
                    if (t.Length == 0 || !Regex.IsMatch(t, @"[\u0600-\u06FF]")) continue;
                    if (t.Length > 120) t = t.Substring(0, 120).TrimEnd() + "…";
                    if (!senses.Contains(t)) senses.Add(t);
                }
                if (senses.Count >= 12) break;
            }
            foreach (var t in senses) sb.Append(t).Append('\n');
            int shown = 0;
            foreach (Match row in Regex.Matches(html, @"<tr[^>]*>(.*?)(?=<tr|</table|$)", RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                var cells = Regex.Matches(row.Groups[1].Value, @"<td[^>]*>(.*?)(?=<td|$)", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Select(m => Strip(m.Groups[1].Value)).Where(x => x.Length > 0).ToList();
                if (cells.Count < 2) continue;
                var en = cells[0];
                var ar = ArabicOnly(cells[1]);
                if (en.Length == 0 || ar.Length == 0 || en.Length > 60 || ar.Length > 90) continue;
                sb.Append("ex: ").Append(en).Append(" = ").Append(ar).Append('\n');
                if (++shown >= 2) break;
            }
            return sb.ToString().Trim();
        }

        /// <summary>Keeps the Arabic of a mixed line: letter markers, latin residue and the pl. tokens go.</summary>
        static string ArabicOnly(string t)
        {
            t = Regex.Replace(t, @"«[^»]*»", " ");
            t = Regex.Replace(t, @"\.[\u0621-\u064A]»", " ");
            t = Regex.Replace(t, @"\(اد\)", " ");
            t = Regex.Replace(t, @"\bpl\.?:?", " ");
            t = Regex.Replace(t, @"\u0639\u062F\s*:", " ");
            t = Regex.Replace(t, @"[A-Za-z][A-Za-z'’\-]*", " ");
            t = Regex.Replace(t, @"[\[\]]", " ");
            t = Regex.Replace(t, @"[ \t\u00A0]+", " ").Trim();
            t = t.Trim(' ', '.', ',', ';', ':', '-', '\u060C', '\u061B');
            return t;
        }

        static string Proz(string html)
        {
            // proz is a two-cell glossary: an English head and one Arabic meaning.
            var sb = new StringBuilder();
            var ar = Join(Regex.Matches(html, @"<div[^>]*class=""[^""]*\bar_meaning\b[^""]*""[^>]*>(.*?)</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Select(m => Strip(m.Groups[1].Value)), "، ");
            if (ar.Length > 0) sb.Append(ar).Append('\n');
            var en = Join(Regex.Matches(html, @"<div[^>]*class=""[^""]*\ben_entry\b[^""]*""[^>]*>(.*?)</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Select(m => Strip(m.Groups[1].Value)), ", ");
            if (en.Length > 0) sb.Append("- ").Append(en).Append('\n');
            return sb.ToString().Trim();
        }

        static string Fallback(string html)
        {
            var t = Strip(html);
            if (t.Length == 0) return "";
            if (t.Length > 600) t = t.Substring(0, 600);
            return "- " + t;
        }

        // ---------- format plumbing, taken from HoverDict ----------

        static void ParseKeys(byte[] data, List<KeyValuePair<long, string>> keys, bool u16, Encoding enc, int nw, int tw)
        {
            int pos = 0;
            while (pos + nw < data.Length)
            {
                long id = BE(data, pos, nw); pos += nw;
                int e = pos;
                if (u16) { while (e + 1 < data.Length && !(data[e] == 0 && data[e + 1] == 0)) e += 2; }
                else { while (e < data.Length && data[e] != 0) e++; }
                keys.Add(new KeyValuePair<long, string>(id, enc.GetString(data, pos, e - pos)));
                pos = e + tw;
            }
        }

        static byte[] MdxBlock(byte[] b, long off, long comp)
        {
            if (comp < 8 || off + comp > b.Length) throw new Exception("bad block");
            int type = b[off];
            int o = (int)off + 8, n = (int)comp - 8;
            if (type == 0) { var r = new byte[n]; Array.Copy(b, o, r, 0, n); return r; }
            if (type == 2) return Inflate(b, o, n);
            throw new NotSupportedException("this MDict file uses LZO compression");
        }

        static byte[] Inflate(byte[] b, int off, int len)
        {
            // net48 has no ZLibStream, so step over the two zlib header bytes and let DeflateStream
            // stop on its own at the end of the deflate stream; the adler32 tail is left unread.
            var ms = new MemoryStream();
            using (var z = new System.IO.Compression.DeflateStream(new MemoryStream(b, off + 2, len - 2), System.IO.Compression.CompressionMode.Decompress))
                z.CopyTo(ms);
            return ms.ToArray();
        }

        static long FirstStream(byte[] b, long from, long to)
        {
            if (to > b.Length) to = b.Length;
            for (long i = Math.Max(0, from); i + 10 < to; i++)
            {
                if (b[i] != 2 || b[i + 1] != 0 || b[i + 2] != 0 || b[i + 3] != 0) continue;
                long s = i + 8;
                if (s + 1 < b.Length && b[s] == 0x78 && (b[s + 1] == 0x01 || b[s + 1] == 0x9c || b[s + 1] == 0xda)) return i;
            }
            return -1;
        }

        static uint Adler32(byte[] d)
        {
            uint a = 1, b2 = 0;
            for (int i = 0; i < d.Length; i++) { a = (a + d[i]) % 65521; b2 = (b2 + a) % 65521; }
            return (b2 << 16) | a;
        }

        static long BlockEnd(byte[] b, long streamStart, long limit, byte[] data)
        {
            uint ad = Adler32(data);
            byte b0 = (byte)(ad >> 24), b1 = (byte)(ad >> 16), b2 = (byte)(ad >> 8), b3 = (byte)ad;
            if (limit > b.Length) limit = b.Length;
            for (long i = streamStart; i + 4 <= limit; i++)
                if (b[i] == b0 && b[i + 1] == b1 && b[i + 2] == b2 && b[i + 3] == b3) return i + 4;
            return -1;
        }

        static long BE(byte[] b, int p, int n)
        {
            long v = 0;
            for (int i = 0; i < n && p + i < b.Length; i++) v = (v << 8) | b[p + i];
            return v;
        }

        static string HdrAttr(string hdr, string k)
        {
            var mm = Regex.Match(hdr, k + "=\"([^\"]*)\"");
            return mm.Success ? System.Net.WebUtility.HtmlDecode(mm.Groups[1].Value) : "";
        }

        static string CleanHead(string head)
        {
            if (string.IsNullOrEmpty(head)) return "";
            if (head.IndexOf('[') < 0 && head.IndexOf(']') < 0) return head.Trim();
            var c = head.Replace("[", "").Replace("]", "").Trim();
            return c.Length > 0 ? c : head.Trim();
        }
    }
}
