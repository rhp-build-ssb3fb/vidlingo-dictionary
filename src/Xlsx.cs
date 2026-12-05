using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

// Minimal .xlsx writer (one sheet, text cells) so exports open in Excel without any dependency.
public static class Xlsx
{
    static string Esc(string s)
    {
        if (s == null) return "";
        var sb = new StringBuilder(s.Length + 8);
        foreach (var c in s)
        {
            if (c == '&') sb.Append("&amp;");
            else if (c == '<') sb.Append("&lt;");
            else if (c == '>') sb.Append("&gt;");
            else if (c == '"') sb.Append("&quot;");
            else if (c < 0x20 && c != '\t' && c != '\n') sb.Append(' ');
            else sb.Append(c);
        }
        return sb.ToString();
    }

    static string Col(int i)
    {
        var s = "";
        i++;
        while (i > 0) { int m = (i - 1) % 26; s = (char)('A' + m) + s; i = (i - 1) / 26; }
        return s;
    }

    public static void Write(string path, string sheetName, string[] headers, IEnumerable<string[]> rows)
    {
        if (File.Exists(path)) File.Delete(path);
        using (var fs = new FileStream(path, FileMode.Create))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            Action<string, string> add = (name, content) =>
            {
                var e = zip.CreateEntry(name, CompressionLevel.Optimal);
                using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(content);
            };

            add("[Content_Types].xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
            add("_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            add("xl/workbook.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                "<sheets><sheet name=\"" + Esc(string.IsNullOrWhiteSpace(sheetName) ? "Sheet1" : sheetName.Substring(0, Math.Min(28, sheetName.Length))) + "\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            add("xl/_rels/workbook.xml.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
            add("xl/styles.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
                "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
                "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
                "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                "<cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/><xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/></cellXfs></styleSheet>");

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            var all = new List<string[]>();
            if (headers != null) all.Add(headers);
            if (rows != null) foreach (var r in rows) all.Add(r);
            int ncols = 0;
            foreach (var r in all) if (r != null && r.Length > ncols) ncols = r.Length;
            sb.Append("<cols>");
            for (int c = 0; c < ncols; c++) sb.Append("<col min=\"" + (c + 1) + "\" max=\"" + (c + 1) + "\" width=\"28\" customWidth=\"1\"/>");
            sb.Append("</cols><sheetData>");
            for (int ri = 0; ri < all.Count; ri++)
            {
                var r = all[ri];
                sb.Append("<row r=\"" + (ri + 1) + "\">");
                if (r != null)
                    for (int ci = 0; ci < r.Length; ci++)
                    {
                        var v = r[ci];
                        if (string.IsNullOrEmpty(v)) continue;
                        var style = (headers != null && ri == 0) ? " s=\"1\"" : "";
                        sb.Append("<c r=\"" + Col(ci) + (ri + 1) + "\" t=\"inlineStr\"" + style + "><is><t xml:space=\"preserve\">" + Esc(v) + "</t></is></c>");
                    }
                sb.Append("</row>");
            }
            sb.Append("</sheetData></worksheet>");
            add("xl/worksheets/sheet1.xml", sb.ToString());
        }
    }
}
