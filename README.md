# VidLingo Dictionary

Free, open-source English-Arabic dictionary for Windows 10/11. Look up a word **anywhere on your screen** by hovering over it, or search as you type. Works offline.

**UNTESTED on Windows.** The builds on the releases page are produced by GitHub Actions and have never been run on a real Windows machine. Please test and report problems.

## What it does

- **Hover lookup, system wide.** Hold Ctrl (or Alt, Shift, or nothing at all - your choice) and rest the mouse on a word in any program: browser, PDF, video subtitle, chat. A popup opens next to the cursor with the meaning, definitions, examples, synonyms, antonyms and word forms. The word on screen is read with the Windows OCR engine, so it works with text that cannot be selected.
- **Offline English-Arabic and Arabic-English.** Arabic meaning for English words, English meaning for Arabic words, with pronunciation (IPA), examples, synonyms, antonyms and word forms. The data comes from Wiktionary, WordNet, Arabic WordNet and Tatoeba.
- **Search as you type** in English and in Arabic, with prefix suggestions. Type Arabic with or without the diacritics.
- **Star and save** words you want to keep, with a filter for English and Arabic words.
- **Review with spaced repetition.** Saved words come back the next day, then after 1, 6, 15 days and so on. Grade each word Again / Good / Easy (keys 1, 2, 3, space to reveal).
- **Quiz.** Multiple choice from your saved words.
- **Export** your vocabulary to Excel (.xlsx), Anki (TSV) or CSV.
- **History** of everything you looked up, searchable and exportable.
- **Your own dictionaries too.** Add Lingvo DSL (.dsl, .dsl.dz), StarDict, XDXF, TSV, CSV, JSON or plain word lists, from any folder.
- Compact and full popup modes, pin, themes (dark, light, and your own colours), auto-pronounce, tray icon.

## Install

1. Download `VidLingoDictionary-Setup-v1.2.0.exe` from the releases page and run it. Needs .NET Framework 4.8, which is part of Windows 10 (version 1903 and later) and Windows 11.
2. On first run the app offers to download the offline dictionary data (about 26 MB). You can also download `vidlingo-dictionary-1.2.0.zip` from the releases page and use **Install from zip...** on the Dictionaries tab.
3. Hold **Ctrl** and rest the mouse on a word to look it up.

The portable zip (`VidLingoDictionary-v1.2.0-win-x64-portable.zip`) needs no installer: unzip anywhere and run `VidLingoDictionary.exe`.

## Saved words and the shared list
Saved words and their state (Known, Review later, Don't learn, Special) live in one file that VidLingo, VidLingo Dictionary and HoverDict all read and write: `%APPDATA%\VidLingoDictionaries\shared-vocab.json`. A word saved or marked in one app shows up, with its colour, in the others. Words already saved in each app are imported automatically on first run, nothing is lost, and the file is written safely (temporary file, then replace) with last write winning.

## Backup, restore and moving to another PC

**Settings > Back up everything...** writes one file (`.vlbak`, plain JSON) holding every saved word with its state, your settings, the saved-words list, the search history and the review data. **Restore backup...** merges a backup back in: each word keeps whichever copy was changed last, the saved-words and history lists are merged line by line, settings come from the backup, and nothing is ever deleted. Restoring into a fresh install is how you move everything to another PC.

## Adding your own dictionaries

Drag dictionary files or whole folders onto the window, or use **Dictionaries > Choose folder...** to watch any folder on the device: it is scanned together with all its subfolders and reloaded when files change. **Add dictionary...** copies single files into the app's own folder, and a `.zip` dropped on the window installs as a dictionary pack.

## The word card

The word card follows the VidLingo video player: a small ENGLISH to ARABIC tab, a dark rounded card, the word with a pronounce button, the word chip and the IPA, then one section per part of speech, with the Arabic meanings in bold and the English definitions under them, followed by examples, synonyms, antonyms and word forms. Ctrl + mouse wheel zooms, Ctrl+0 resets.

## Dictionary packs (shared with HoverDict)

**Dictionaries tab > Packs...** (or **Dictionary packs...** in the tray menu) lists the packs installed on this machine and the packs offered by the shared catalog, and can install, update or remove them. Packs are plain zips (`manifest.json` plus `.tsv.gz` files with `head`, `text`, `extra` columns) and live in `%APPDATA%\VidLingoDictionaries\packs\<id>\`, the same folder HoverDict uses, so a pack installed in one app is there in the other. Each app keeps its own saved words and settings.

The catalog is the one HoverDict publishes: https://github.com/rhp-build-ssb3fb/hover-dict/releases/download/packs/index.json. At the time of writing it offers:

- **FreeDict English-Arabic 0.6.3** (optional, GPL-2.0-or-later, about 700 KB). The app shows the licence note before installing it. It is not bundled.
- **koreader-dicts English-Arabic** (optional, CC BY-SA 4.0, about 12 MB, StarDict, upstream zip). Installed as-is; the app writes the pack manifest for it.

You can also install any pack zip you have by hand with **Install from zip...** on the Dictionaries tab.

## Data and licences

The application is GPL-3.0-or-later (see LICENSE). The dictionary data is derived from Wiktionary (CC BY-SA 4.0), WordNet, Arabic WordNet and Tatoeba (CC BY 2.0 FR) and is shared under CC BY-SA 4.0. See THIRD_PARTY_NOTICES.md.

## Build from source

The build runs on GitHub Actions (.github/workflows/build.yml): it downloads the Wiktionary extract and Tatoeba sentence pairs, builds `dict.db` with `tools/build_dict.py`, publishes the app for .NET Framework 4.8, and creates the installer, the portable zip and the data pack.

This project reuses the hover engine and dictionary readers of HoverDict (also GPL-3.0-or-later), with the VidLingo dictionary engine and data pack.
