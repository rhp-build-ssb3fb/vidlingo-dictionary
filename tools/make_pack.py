"""Builds the dictionary pack in the format shared with HoverDict.

Usage: python tools/make_pack.py dict.db VERSION out_dir

Writes out_dir/<id>-<version>.zip containing:
  manifest.json           format, id, name, version, built, licence, source_url, lang, counts, files
  vidlingo-en-ar.tsv.gz   head <tab> text <tab> extra  (English word, Arabic meanings, English definition)
  dict.db                 the full records this app reads (definitions, examples, synonyms, antonyms, forms)
"""
import sys, os, io, json, gzip, zlib, sqlite3, zipfile, datetime, collections

db_path, version, out_dir = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(out_dir, exist_ok=True)

pack_id = "vidlingo-dictionary"
tsv_name = "vidlingo-en-ar.tsv.gz"

con = sqlite3.connect(db_path)
con.text_factory = bytes
rows = 0
tmp_tsv = os.path.join(out_dir, tsv_name)

with gzip.open(tmp_tsv, "wt", encoding="utf-8", compresslevel=9) as out:
    out.write("head\ttext\textra\n")
    for w, j in con.execute("SELECT w, j FROM words"):
        try:
            rec = json.loads(zlib.decompress(j).decode("utf-8"))
        except Exception:
            continue
        ar, gl = [], []
        for b in rec.get("p", []) or []:
            ar.extend((b.get("r") or [])[:3])
            gl.extend((b.get("g") or [])[:1])
        ar = list(dict.fromkeys([a for a in ar if a]))
        if not ar:
            continue
        text = "؛ ".join(ar).replace("\n", "\\n")
        extra = (gl[0] if gl else "").replace("\n", "\\n")
        out.write("%s\t%s\t%s\n" % (w.decode("utf-8") if isinstance(w, bytes) else w, text, extra))
        rows += 1

manifest = collections.OrderedDict()
manifest["format"] = 1
manifest["id"] = pack_id
manifest["name"] = "VidLingo English-Arabic dictionary"
manifest["version"] = version
manifest["built"] = datetime.date.today().isoformat()
manifest["licence"] = "CC-BY-SA-4.0"
manifest["licence_note"] = ("Dictionary data derived from Wiktionary (CC BY-SA 4.0), WordNet, Arabic WordNet and Tatoeba (CC BY 2.0 FR). "
                            "Shared under CC BY-SA 4.0. See THIRD_PARTY_NOTICES.md.")
manifest["source_url"] = "https://github.com/rhp-build-ssb3fb/vidlingo-dictionary"
manifest["lang"] = "en-ar"
manifest["optional"] = False
manifest["counts"] = {"words": rows}
manifest["files"] = [
    {"name": tsv_name, "kind": "words", "columns": ["head", "text", "extra"]},
    {"name": "dict.db", "kind": "words", "columns": ["word", "record"]},
]

zip_path = os.path.join(out_dir, "%s-%s.zip" % (pack_id, version))
with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    z.writestr("manifest.json", json.dumps(manifest, ensure_ascii=False, indent=1))
    z.write(tmp_tsv, tsv_name)
    z.write(db_path, "dict.db")

os.remove(tmp_tsv)
print("pack: %s (%d words, %.1f MB)" % (zip_path, rows, os.path.getsize(zip_path) / 1048576.0))
