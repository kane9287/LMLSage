<p align="center"><img src="docs/sage_nexus_header_1920x550.png" alt="Sage" width="100%"></p>

<p align="center"><img src="art/owl_hover.gif" alt="the Sage owl" width="150"></p>

<h3 align="center">Doctor · Advisor · Troubleshooter — a wise companion for Lenny's Mod Loader (Red Dead Redemption 2)</h3>

<p align="center">
  <a href="https://www.nexusmods.com/reddeadredemption2/mods/12032"><b>Download on Nexus Mods</b></a> ·
  <a href="docs/USER_GUIDE.md">User guide</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="https://github.com/rams95blue/LMLSage/releases">Releases</a>
</p>

---

**Sage** is an addon for [Lenny's Mod Loader](https://www.rdr2mods.com/downloads/rdr2/tools/76-lennys-mod-loader-rdr/). LML's own Mod Manager keeps installing and ordering your mods. Sage reads the same setup and tells you what is actually going on:

- which mod's copy of every game file the game really uses
- which mods silently cancel each other out
- why lighting or weather sometimes looks wrong
- what mod authors and other players say about load order
- setups that crash the game, such as two `gameconfig.xml` files (*"Unknown error: FFFFFFFF"*)

Sage doesn't include, patch or modify any LML file. It reads your setup, and writes `lml\mods.xml` only when you press **Apply**, after a verified backup.

## Screenshots

| | |
|---|---|
| ![Doctor](docs/screenshots/01_doctor_modcard.png) **Doctor** — findings with plain-language fixes; click any mod name for its card | ![Graphics stack](docs/screenshots/02_graphics_stack.png) **Graphics stack** — whose lighting, weather and render files are really used |
| ![Advisor](docs/screenshots/03_advisor.png) **Advisor** — load-order rules from authors and the community | ![Find the culprit](docs/screenshots/09_culprit_round.png) **Find the culprit** — a guided binary search for any bug |
| ![gameconfig warning](docs/screenshots/11_gameconfig_crash_warning.png) **Crash quirks** — two or more gameconfig.xml files flagged before the FFFFFFFF crash | ![Merge](docs/screenshots/12_merge_gameconfig.png) **Merge** — every value decision shown before writing |
| ![Script conflicts](docs/screenshots/13_script_conflicts.png) **Script conflicts** — scripts fighting over the clock, with the INI switch to turn one off | ![Plugins](docs/screenshots/14_plugins_tab.png) **Plugins** — what each plugin controls, its hotkeys, and why it won't load |
| ![Underground skin](docs/screenshots/15_underground_skin.png) **Underground** — Multiple skins; click the Sage box to switch skins | ![Backups](docs/screenshots/10_backups.png) **Backups** — verified copies; the original is pinned |
| ![What changed](docs/screenshots/07_what_changed_since_known_good.png) **Known good** — everything that changed since the game last worked | ![Keys](docs/screenshots/16_keys_tab.png) **Keys** — every mod hotkey on one keyboard, clashes in red |
| ![Wise fix](docs/screenshots/17_wise_fix.png) **Wise fix** — the fixes Sage is sure about, after a full backup | ![Watcher](docs/screenshots/18_watcher.png) **Sage Watcher** — debug data while you play, with an idling owl in game |
| ![Find anything](docs/screenshots/19_find_anything.png) **Find anything (Ctrl+K)** — any button, menu entry, tab, mod or help topic | ![First steps](docs/screenshots/21_first_steps.png) **First steps** — what to do first, a button for each step |
| ![Help](docs/screenshots/20_help_for_this_tab.png) **F1** — what this tab shows and what to do there | ![Add advice](docs/screenshots/22_add_advice.png) **Advice** — your own tips and rules; share them on GitHub or Nexus |

More in [`docs/screenshots`](docs/screenshots).

## Features

- **Doctor:** follows LML's real rules (folder replacements, streamed assets by hash, data files, resource groups) to find the winning copy of every file. It spots lighting/weather mix-ups, mods with no effect, partly applied mods, patches loaded above their base mod, and clues in `ModManager.log`, `vfs.log` and crash logs.
- **Advisor:** mines readmes, Nexus descriptions, file notes, comments and forum threads for instructions like "load below X" or "requires X". It weighs authors against the community, flags disputes, and can reorder with the fewest moves.
- **Troubleshoot:**
  - **Find the culprit** — choose suspects by Nexus-style category, all mods, or a selection
  - **Known good / What changed**
  - **Which mod provides this file?**
- **Crash quirks:** warns about two or more active `gameconfig.xml` files (the *FFFFFFFF* start-up crash), a gameconfig written for another game build, the same ASI plugin in two folders, paths too long for Windows, and a read-only `mods.xml`.
- **Script conflicts:** reads ASI plugins and .NET scripts without running them. It flags scripts that fight over the same thing (weather, time, screen effects, population…), the same hotkey in two scripts, and plugins that can never load (32-bit, missing DLLs, an outdated ScriptHookRDR2). Fixes: change the hotkey or switch the feature off in the script's INI, or turn the plugin off.
- **Keys tab:** every hotkey from every mod's settings (INI, TXT, TOML, JSON; key codes, names, mouse buttons, lists, game actions by name or hash, controller buttons) on a full keyboard and mouse, coloured by who uses each key. The game's own 670 controls come from [femga/rdr3_discoveries](https://github.com/femga/rdr3_discoveries). A wizard changes any binding: it shows the line, takes the key you press, checks it live against the game and the other mods, and rewrites only that value (with a backup), in the file's own notation: Windows key codes, JavaScript keyCodes, DirectInput scan codes or `DIK_` names, .NET `Keys.` names, or numbers a comment calls key codes.
- **Merge wizard:** when several mods replace the same XML/meta file, every place their copies differ is listed with the line from each mod's file. Pick a strategy (load-order winner, larger or smaller numbers, your own mod priority) and change any single decision (another mod's value, a custom value, or leave an entry out). The merged mod is a full folder: `files\`, `sources\` (originals), `merge.json` (your choices, reloaded next time) and `merge_report.txt`.
- **Wise fix:** one button lists the fixes Sage is sure about, makes a full backup, then applies the ones you leave ticked.
- **Community tips:** reads `#SAGE-TIP#` posts from Sage's Nexus page and [GitHub issues](https://github.com/rams95blue/LMLSage/issues/new?template=sage-tip.yml) into the Advisor; you keep or reject each. A tip must point at a mod (a link to its page, or a mod you have). Write your own advice and share it as a filled-in GitHub issue or a Nexus post.
- **Getting around:** *Find anything* (Ctrl+K) for any button, menu entry, tab, mod or help topic; F1 or "? Help" explains each tab; Help → *First steps*, *Keyboard shortcuts* and *Ask for help* (a GitHub issue form with your versions filled in). Every window and message is drawn in Sage's own style, and Esc closes them.
- **Sage Watcher (optional):** a small ScriptHookRDR2 plugin Sage installs only when you ask. While you play it logs frame times, memory, position, hitches, hangs, serious errors with the plugin they came from, crashes and clean exits, and the Doctor turns that into findings. In game a little pixel owl idles next to a status line; it can fade away, shrink to just the owl, or hide. Source in [`watcher/`](watcher/).
- **Sort:** one click to order your mods by the [shared rule list](rules/lml-rules.json), Sage's own rules and the authors' instructions, with a preview of every move.
- **Updates:** newer versions of your mods (Nexus API key), of Sage, and a reminder after a game update. A mod installed after its newest Nexus upload counts as current even if the author forgot to raise the version number; "Mine is current" silences one for good.
- **Plugins tab:** every ASI plugin, safely turned off/on (files are moved, never deleted), with search, sorting, a details pane (needs, missing DLLs, game systems, settings, hotkeys), plugin profiles and "only essentials on". The culprit finder can include plugins.
- **Colour tags, comfort settings:** colour-code mods (by hand or by name rules), one Sage at a time, remembered window, start tab, owl calls and volume, a start-up owl flight, a note in `mods.xml` saying what Sage changed.
- **Share & compare setups:** export a `.sage` file (paths hidden) or forum text, and compare with someone else's setup.
- **Texture memory:** replacement texture size per mod, with a warning for very large packs.
- **Load-order editing:** multi-select, keyboard moves, drag and drop, undo/redo, change markers.
- **Backups:** SHA-256 verified copies and snapshots. The original `mods.xml` is pinned, and every restore makes a safety snapshot first.
- **Skins:** Retro Dark (Windows 7 Classic) by default, plus Aero, Flat, an LML-style skin, Frontier (saddle leather), Underground (hackscene) and High Contrast, with a themed owl for every part of the app. Click the Sage box to switch skins in place; the owl hoots (synthesised, no sound files).

## Requirements

- Red Dead Redemption 2 (PC) with Lenny's Mod Loader. The four latest releases are supported (0.5.7872 → 0.6 beta 11), plus the community `vfs.asi` rewrite.
- Windows 10/11 with .NET Framework 4.8.

## Building

The app is a single WinForms exe with no dependencies beyond .NET Framework 4.8.

**Windows:** install the [.NET SDK](https://dotnet.microsoft.com/download) or Visual Studio 2019+, then run

```
build.cmd
```

or open `Sage.csproj` in Visual Studio. The output is `bin\Release\net48\Sage.exe`.

**Linux/macOS (Mono):**

```
./build.sh
```

The output is `build/Sage.exe`. The script compiles against Mono's .NET 4.8 *reference* assemblies, so it can't use APIs that Windows doesn't have.

## Contributing load-order rules

`rules/lml-rules.json` is the shared rule list that every copy of Sage downloads. A rule says, for example, that mod A must load below mod B, and it always quotes where that comes from (usually the author's Nexus page):

```json
{ "kind": "after", "mod": "gunslinger-improvements", "other": "catalogue-improvements",
  "source": "https://www.nexusmods.com/reddeadredemption2/mods/7242", "quote": "…" }
```

Kinds are `after`, `before`, `top`, `bottom`, `incompatible`, `requires`, `requires-tool`, `overwrite` and `tip`. Mods are matched by Nexus id first, then by name or folder.

To suggest a rule, select it in Sage's Advisor and press **Share rule…**, which opens a prefilled issue. You can also send a pull request; CI checks the file.

## Verifying downloads

Releases are built from the tagged source by GitHub Actions ([`release.yml`](.github/workflows/release.yml)), after the tests pass. Each release has `SHA256SUMS.txt`:

```
certutil -hashfile Sage.exe SHA256
```

**More → About Sage** shows the SHA-256 of the exe you're running. When the repository has a code-signing certificate (secrets `SIGN_PFX_BASE64` and `SIGN_PFX_PASSWORD`), the release exe is also Authenticode-signed.

To publish a release, push a tag such as `v0.31`.

## Tests

`tests/fixtures/basic` is a tiny synthetic RDR2 + LML install (generated by `tests/make_fixture.py`). It has two gameconfigs, small real Windows plugins (built from `tests/asi_src`) with clashing natives and hotkeys, a lighting/weather mix, a patch above its base, a duplicated plugin, trimmed options and a missing manifest. `tests/Runner.cs` checks the Doctor, merging, shared rules, sorting, categories, the culprit split, plugins, sharing, known good and backups against it:

```
tests/run.sh                                    # Mono
dotnet build tests/Tests.csproj -c Release      # Windows, then run tests\bin\Release\net48\Sage.Tests.exe tests\fixtures\basic
```

## Repository layout

| Path | What |
|---|---|
| `src/` | All C# source (one assembly, `LmlSage` namespace) |
| `assets/` | Icon and owl art embedded in the exe |
| `docs/` | User guide, screenshots, banner |
| `art/` | Owl and banner generators (Python + Pillow), the editable SVG owl, and the flight/hover GIFs (`owl_flight*.gif`, `owl_hover*.gif`) |
| `nexus/` | The Nexus page text (BBCode) and page checklist |
| `rules/` | The shared load-order rule list, the table of contested game functions and the game's controls (`game-controls.json`, from femga/rdr3_discoveries) — all built into the exe |
| `watcher/` | Sage Watcher, the optional debug plugin: C source, import definitions, `build.sh` (clang + lld-link) and the prebuilt `SageWatcher.asi` embedded in the exe |
| `tools/` | `make_natives.py`, which builds `rules/asi-natives.json` from the RDR2 native database |
| `tests/` | Test runner, synthetic fixture, and older developer harnesses in `tests/dev` |
| `.github/workflows/` | CI build + tests, and tagged releases with checksums |

## Notes

- Native names and hashes come from [alloc8or's RDR3 native database](https://github.com/alloc8or/rdr3-nativedb-data).

- LML's license forbids reverse engineering or redistributing it, so Sage works only through LML's own files (`lml\mods.xml`, each mod's `install.xml`, the logs) and ships nothing from LML.
- Sage is an independent project. It isn't affiliated with or endorsed by the author of Lenny's Mod Loader.

## License

Sage is under the [MIT License](LICENSE): use it, change it, fork it and share your version, keeping the copyright notice.
Game data from other projects and the fonts used for the banners are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Made by **rams95**.
