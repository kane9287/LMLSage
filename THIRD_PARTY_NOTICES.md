# Third-party notices

Sage's own code, art (the owls, icons, banners, GIFs) and sounds are under the [MIT License](LICENSE).
The items below come from other people and are **not** covered by that license.

## Game data used by Sage

| File | What it is | Source |
|---|---|---|
| `rules/game-controls.json` | Names, hashes and contexts of Red Dead Redemption 2's own controls (`INPUT_…`), used by the Keys tab | [femga/rdr3_discoveries](https://github.com/femga/rdr3_discoveries), Controls |
| `rules/asi-natives.json` | Names and hashes of the game functions ("natives") that Sage looks for in script plugins | [alloc8or/rdr3-nativedb-data](https://github.com/alloc8or/rdr3-nativedb-data) |

Both projects document the game itself and don't state a license. The names and hashes describe Rockstar's game;
the credit for collecting them goes to those projects. If you reuse these two files, ask their authors.

## Fonts (used only to draw the banners; not included in the repository or in Sage.exe)

`art/brand.py` renders the Nexus/GitHub banners with these fonts, all under the [SIL Open Font License 1.1](https://openfontlicense.org):
Rye (Sorkin Type Co), EB Garamond (The EB Garamond Project Authors) and Montserrat (The Montserrat Project Authors),
from [google/fonts](https://github.com/google/fonts). Fetch them into `art/fonts/` to rebuild the art.

## Software Sage works with (not included)

- **Lenny's Mod Loader** — Sage reads LML's files and never includes, patches or modifies LML; LML's own license forbids that.
- **ScriptHookRDR2** (Alexander Blade) — the optional Sage Watcher plugin calls it at run time; `watcher/scripthook.def` lists only the
  names of the functions it imports. Nothing from the ScriptHookRDR2 SDK is included.
