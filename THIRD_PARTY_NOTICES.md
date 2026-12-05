# Third-party components

VidLingo Dictionary is licensed under GPL-3.0-or-later (see LICENSE). It uses or bundles:

| Component | Use | Licence |
|---|---|---|
| HoverDict | hover lookup engine, dictionary readers and UI this app is built from | GPL-3.0-or-later, https://github.com/rhp-build-ssb3fb/hover-dict |
| Microsoft.Data.Sqlite / SQLitePCLRaw (SQLite) | local dictionary, saved words and review database | MIT / Apache-2.0 |
| System.Text.Json | reading the dictionary records | MIT |
| .NET Framework 4.8 (part of Windows, not redistributed) | application runtime | MIT |
| Windows.Media.Ocr | reading the word under the cursor from the screen (part of Windows, not redistributed) | Windows licence |
| Windows.Media.Playback / System.Speech | pronunciation audio and the Windows speech engine | Windows licence / MIT |
| Wiktionary data via kaikki.org (wiktextract) | Arabic meanings, definitions, IPA, examples, synonyms, antonyms, word forms, audio links | CC BY-SA 4.0 and GFDL. Entries are derived from Wiktionary contributors, https://en.wiktionary.org |
| Princeton WordNet 3.0 (via NLTK) | synonyms, antonyms, fallback definitions | WordNet 3.0 licence (permissive, attribution) |
| Arabic WordNet via Open Multilingual Wordnet | Arabic synonyms and antonyms | CC BY-SA 3.0 |
| Tatoeba | English-Arabic example sentence pairs | CC BY 2.0 FR, https://tatoeba.org |
| CMU Pronouncing Dictionary | pronunciation fallback | BSD, Carnegie Mellon University |
| FreeDict English-Arabic (optional pack, not bundled) | extra English-Arabic entries when the user installs it from the pack catalog | GPL-2.0-or-later, https://freedict.org |
| koreader-dicts en-ar StarDict (optional pack, not bundled) | extra English-Arabic entries when the user installs it | CC BY-SA 4.0, built from omw-arb (Arabic WordNet), Princeton WordNet 3.0 and English Wiktionary via kaikki.org |
| Optional online lookups: dictionaryapi.dev, MyMemory, Tatoeba | only used when a word has no offline entry and online help is switched on | their own terms |

The dictionary data pack (dict.db) is a derived database of the CC BY-SA sources above and is shared under CC BY-SA 4.0.
