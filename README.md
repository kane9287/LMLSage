<p align="center"><img src="docs/lmlsage_nexus_header_1920x550.png" alt="LML Sage" width="100%"></p>

<h3 align="center">Doctor · Advisor · Troubleshooter — a wise companion for Lenny's Mod Loader (Red Dead Redemption 2)</h3>

<p align="center">
  <a href="https://www.nexusmods.com/reddeadredemption2/mods/12032"><b>Download on Nexus Mods</b></a> ·
  <a href="docs/USER_GUIDE.md">User guide</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="https://github.com/rams95blue/LMLSage/releases">Releases</a>
</p>

---

**LML Sage** is an addon for [Lenny's Mod Loader](https://www.rdr2mods.com/downloads/rdr2/tools/76-lennys-mod-loader-rdr/). LML's own Mod Manager keeps installing and ordering your mods. Sage reads the same setup and tells you what is actually going on:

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
| ![What changed](docs/screenshots/07_what_changed_since_known_good.png) **Known good** — everything that changed since the game last worked | ![Backups](docs/screenshots/10_backups.png) **Backups** — verified copies; the original is pinned |

More in [`docs/screenshots`](docs/screenshots).

## Features

- **Doctor:** follows LML's real rules (folder replacements, streamed assets by hash, data files, resource groups) to find the winning copy of every file. It spots lighting/weather mix-ups, mods with no effect, partly applied mods, patches loaded above their base mod, and clues in `ModManager.log`, `vfs.log` and crash logs.
- **Advisor:** mines readmes, Nexus descriptions, file notes, comments and forum threads for instructions like "load below X" or "requires X". It weighs authors against the community, flags disputes, and can reorder with the fewest moves.
- **Troubleshoot:**
  - **Find the culprit** — choose suspects by Nexus-style category, all mods, or a selection
  - **Known good / What changed**
  - **Which mod provides this file?**
- **Crash quirks:** warns about two or more active `gameconfig.xml` files (the *FFFFFFFF* start-up crash), a gameconfig written for another game build, the same ASI plugin in two folders, paths too long for Windows, and a read-only `mods.xml`.
- **Merge duplicate XML files:** when several mods replace the same XML/meta file, Sage combines them entry by entry (the larger pool sizes for `gameconfig.xml`) into a small mod of its own. It shows every decision first.
- **Sort:** one click to order your mods by the [shared rule list](rules/lml-rules.json), Sage's own rules and the authors' instructions, with a preview of every move.
- **Updates:** newer versions of your mods (Nexus API key), of Sage, and a reminder after a game update.
- **Plugins tab:** every ASI plugin, safely turned off/on (files are moved, never deleted). The culprit finder can include plugins.
- **Share & compare setups:** export a `.lmlsage` file (paths hidden) or forum text, and compare with someone else's setup.
- **Texture memory:** replacement texture size per mod, with a warning for very large packs.
- **Load-order editing:** multi-select, keyboard moves, drag and drop, undo/redo, change markers.
- **Backups:** SHA-256 verified copies and snapshots. The original `mods.xml` is pinned, and every restore makes a safety snapshot first.
- **Skins:** Retro Dark (Windows 7 Classic) by default, plus Aero, Flat, Metro and an LML-style skin, with a themed owl for every part of the app.

## Requirements

- Red Dead Redemption 2 (PC) with Lenny's Mod Loader. The four latest releases are supported (0.5.7872 → 0.6 beta 11), plus the community `vfs.asi` rewrite.
- Windows 10/11 with .NET Framework 4.8.

## Building

The app is a single WinForms exe with no dependencies beyond .NET Framework 4.8.

**Windows:** install the [.NET SDK](https://dotnet.microsoft.com/download) or Visual Studio 2019+, then run

```
build.cmd
```

or open `LMLSage.csproj` in Visual Studio. The output is `bin\Release\net48\LMLSage.exe`.

**Linux/macOS (Mono):**

```
./build.sh
```

The output is `build/LMLSage.exe`. The script compiles against Mono's .NET 4.8 *reference* assemblies, so it can't use APIs that Windows doesn't have.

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
certutil -hashfile LMLSage.exe SHA256
```

**More → About LML Sage** shows the SHA-256 of the exe you're running. When the repository has a code-signing certificate (secrets `SIGN_PFX_BASE64` and `SIGN_PFX_PASSWORD`), the release exe is also Authenticode-signed.

To publish a release, push a tag such as `v0.2`.

## Tests

`tests/fixtures/basic` is a tiny synthetic RDR2 + LML install (generated by `tests/make_fixture.py`). It has two gameconfigs, a lighting/weather mix, a patch above its base, a duplicated plugin, trimmed options and a missing manifest. `tests/Runner.cs` checks the Doctor, merging, shared rules, sorting, categories, the culprit split, plugins, sharing, known good and backups against it:

```
tests/run.sh                                    # Mono
dotnet build tests/Tests.csproj -c Release      # Windows, then run tests\bin\Release\net48\LMLSage.Tests.exe tests\fixtures\basic
```

## Repository layout

| Path | What |
|---|---|
| `src/` | All C# source (one assembly, `LmlSage` namespace) |
| `assets/` | Icon and owl art embedded in the exe |
| `docs/` | User guide, screenshots, banner |
| `art/` | Owl and banner generators (Python + Pillow) and the editable SVG owl |
| `nexus/` | The Nexus page text (BBCode) and page checklist |
| `rules/` | The shared load-order rule list (also built into the exe) |
| `tests/` | Test runner, synthetic fixture, and older developer harnesses in `tests/dev` |
| `.github/workflows/` | CI build + tests, and tagged releases with checksums |

## Notes

- LML's license forbids reverse engineering or redistributing it, so Sage works only through LML's own files (`lml\mods.xml`, each mod's `install.xml`, the logs) and ships nothing from LML.
- LML Sage is an independent project. It isn't affiliated with or endorsed by the author of Lenny's Mod Loader.

Made by **rams95**.
