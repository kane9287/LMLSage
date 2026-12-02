<p align="center"><img src="docs/lmlsage_nexus_header_1920x550.png" alt="LML Sage" width="100%"></p>

<h3 align="center">Doctor · Advisor · Troubleshooter — a wise companion for Lenny's Mod Loader (Red Dead Redemption 2)</h3>

<p align="center">
  <a href="https://www.nexusmods.com/reddeadredemption2/mods/12032"><b>Download on Nexus Mods</b></a> ·
  <a href="docs/USER_GUIDE.md">User guide</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

---

**LML Sage** is an addon for [Lenny's Mod Loader](https://www.rdr2mods.com/downloads/rdr2/tools/76-lennys-mod-loader-rdr/). LML's own Mod Manager keeps installing and ordering your mods. Sage reads the same setup and tells you what is actually going on:

- which mod's copy of every game file the game really uses
- which mods silently cancel each other out
- why lighting or weather sometimes looks wrong
- what mod authors and other players say about load order

Sage doesn't include, patch or modify any LML file. It reads your setup, and writes `lml\mods.xml` only when you press **Apply**, after a verified backup.

## Screenshots

| | |
|---|---|
| ![Doctor](docs/screenshots/01_doctor_modcard.png) **Doctor** — findings with plain-language fixes; click any mod name for its card | ![Graphics stack](docs/screenshots/02_graphics_stack.png) **Graphics stack** — whose lighting, weather and render files are really used |
| ![Advisor](docs/screenshots/03_advisor.png) **Advisor** — load-order rules from authors and the community | ![Find the culprit](docs/screenshots/09_culprit_round.png) **Find the culprit** — a guided binary search for any bug |
| ![What changed](docs/screenshots/07_what_changed_since_known_good.png) **Known good** — everything that changed since the game last worked | ![Backups](docs/screenshots/10_backups.png) **Backups** — verified copies; the original is pinned |

More in [`docs/screenshots`](docs/screenshots).

## Features

- **Doctor:** follows LML's real rules (folder replacements, streamed assets by hash, data files, resource groups) to find the winning copy of every file. It spots lighting/weather mix-ups, mods with no effect, partly applied mods, patches loaded above their base mod, and clues in `ModManager.log`, `vfs.log` and crash logs.
- **Advisor:** mines readmes, Nexus descriptions, file notes, comments and forum threads for instructions like "load below X" or "requires X". It weighs authors against the community, flags disputes, and can reorder with the fewest moves.
- **Troubleshoot:**
  - **Find the culprit** — choose suspects by Nexus-style category, all mods, or a selection
  - **Known good / What changed**
  - **Which mod provides this file?**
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

## Repository layout

| Path | What |
|---|---|
| `src/` | All C# source (one assembly, `LmlSage` namespace) |
| `assets/` | Icon and owl art embedded in the exe |
| `docs/` | User guide, screenshots, banner |
| `art/` | Owl and banner generators (Python + Pillow) and the editable SVG owl |
| `nexus/` | The Nexus page text (BBCode) and page checklist |
| `tests/` | Developer test harnesses (each has its own `Main`; not part of the app build) |

## Notes

- LML's license forbids reverse engineering or redistributing it, so Sage works only through LML's own files (`lml\mods.xml`, each mod's `install.xml`, the logs) and ships nothing from LML.
- LML Sage is an independent project. It isn't affiliated with or endorsed by the author of Lenny's Mod Loader.

Made by **rams95**.
