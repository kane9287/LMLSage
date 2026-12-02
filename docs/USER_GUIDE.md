# LML Sage 0.1 — Doctor & Advisor addon for Lenny's Mod Loader (RDR2)

**Requires [Lenny's Mod Loader](https://www.rdr2mods.com/downloads/rdr2/tools/76-lennys-mod-loader-rdr/)** (`vfs.asi` + its DLLs next to `RDR2.exe`).

LML installs and loads your mods. Sage tells you what your load order actually does: which mod wins every game file, what that breaks, what the mod authors say about ordering, and one-click fixes. It works through LML's own files (`lml\mods.xml`, each mod's `install.xml`) and never modifies LML itself, whose license forbids that.

## Install

1. Install LML as usual (ModLoader files next to `RDR2.exe`).
2. Copy `LMLSage.exe` into **LML's `ModManager` folder**, next to `ModManager.UI.exe`. Sage then reads the game folder from LML's `modmanager.ini` and finds the Mod Manager on its own.
   - Anywhere else works too; set the paths in **Settings**.
3. Run `LMLSage.exe`. It needs .NET Framework 4.8, which Windows 10/11 already includes, and no extra DLLs.

If LML is missing from the game folder, Sage says what's missing, links the LML download, and stays read-only.

**Finding your folders.** You can point Sage at any folder: the game folder, `ModManager`, `lml`, a single mod folder, or a whole `SteamLibrary`/drive. It walks up and down to find `RDR2.exe`.

- **lml folder:** Sage looks for `lml` in any letter case, then searches below the game folder for any folder holding `mods.xml` or mod folders.
- **Wrong location:** if your mods sit somewhere LML doesn't read (anywhere other than `lml` next to `RDR2.exe`), Sage tells you. **Locate lml folder…** lets you set the folder by hand.

## Supported LML versions
| Version | Build date | Notes |
|---|---|---|
| 0.6.8470.31280 ("beta 11") | Mar 2023 | |
| 0.5.8262.28299 | Aug 2022 | |
| 0.5.8154.2388 | Apr 2022 | |
| 0.5.7872.2247 | Jul 2021 | |
| Community `vfs.asi` rewrites | — | e.g. "LML vfs.asi rewrite" |

- **Shared format:** all four official releases ship the same Mod Manager and `ModManager.Core` (0.5.7837), so `mods.xml` has one format. Per LML's author, upgrading only replaces `vfs.asi`.
- **Identification:** Sage identifies the installed `vfs.asi` from its build timestamp, or from the version info of community builds. The status bar shows the result.
- **Feature gating:** findings adapt to the installed version. For example, typed `<DataFile>` entries and `LML_RPF_MANIFEST` need 0.6.8470+, so on older versions Sage lists the mods whose parts are being ignored.
- **vfs.log:** Sage reads LML's own `vfs.log`:
  - "Game build not recognised" is reported as critical.
  - Crash-guard lines from community builds are traced to the mod that ships the asset (by name hash).
  - Files LML couldn't stream and experimental overwrites are listed.
  - A stale log is flagged.

## Backups (hardened)
- **Per install:** backups are stored per game install in `SageData\backups\<install>\`.
- **Automatic:** a copy of `mods.xml` is taken when Sage starts (if it changed), before every Apply, and whenever LML's Mod Manager changes the file.
- **Full snapshots:** `mods.xml` + every `install.xml` + `lml.ini`, as a zip with a SHA-256 manifest. Taken automatically before any install.xml exclusion, and on demand with **Snapshot now**.
- **Checked:** every copy is checksum-verified right after it's written. If a backup can't be verified, nothing is changed and Apply stays blocked.
- **Pinned original:** the very first copy is kept forever.
- **Retention:** older automatic copies are trimmed per type.
- **Restore:**
  1. Verifies the backup and refuses damaged ones.
  2. Takes a safety snapshot of the current state, so a restore can itself be undone.
  3. Writes only the files that differ.
- **Compare:** shows what a restore would change (re-added/dropped mods, enabled/disabled, which mods move).
- **Safe writes:** every write to `mods.xml`/`install.xml` is atomic, read back and verified, and rolled back automatically if it doesn't match.
- **Damaged mods.xml:** if Sage finds `mods.xml` damaged at start, it offers **Restore last good backup**.

## How it works with LML's Mod Manager

- **LML's Mod Manager stays in charge** of installing, updating and removing mods, resource groups and normal reordering. Use **Open LML Mod Manager** in Sage's toolbar.
- **Sage watches the lml folder.** When LML's manager saves `mods.xml` or a mod is added or changed, Sage reloads and re-analyzes automatically. If Sage has unapplied fixes at that moment, an info bar lets you choose **Reload (drop my fixes)** or **Keep my fixes**.
- **Sage writes only when you click "Apply to mods.xml"**, after a fix or advice:
  - It refuses (or asks) while LML's Mod Manager is open, because that program keeps its own copy of the list and may overwrite `mods.xml` when it saves or closes.
  - It warns if `mods.xml` changed on disk since Sage loaded it.
  - It writes LML's exact format; an unchanged list saves byte-identical.
  - Every apply makes a timestamped backup. **Backups** restores any of them.
- The list on the left mirrors LML's order: top to bottom, and the bottom mod wins. All edits there are **what-if** until you click Apply. Changed rows get a blue marker in the `#` column, and the bar under the list counts them.

## Reordering in Sage

You can select several mods (Ctrl/Shift+click, Ctrl+A). They move as one block and keep their order.

| Action | Button | Keyboard |
|---|---|---|
| Up / down one place | ▲ / ▼ | Ctrl+↑ / Ctrl+↓ (or Alt+↑ / Alt+↓) |
| To the top (lowest priority) | Top | Ctrl+Shift+↑ (or Ctrl+Home) |
| To the bottom (wins conflicts) | Bottom | Ctrl+Shift+↓ (or Ctrl+End) |
| To position number… | #… | Ctrl+G |
| Drag and drop | — | drag the selection; a line shows where it lands |
| Enable / disable | — | Space |
| Overwrite flag | — | Ctrl+O |
| Undo / redo | Undo / Redo | Ctrl+Z / Ctrl+Y (also Ctrl+Shift+Z) |
| Drop everything not yet applied | Revert | — |

- Plain arrow keys still just move the cursor.
- While the filter box has text, moves skip the hidden mods. Press Esc in the filter box to clear it, or ↓ to jump into the list.
- Undo covers order, enabled, overwrite and renames, up to 200 steps. Applying, reloading or a change made in LML's manager starts a new history.
- Analysis runs on a frozen copy of the list, so you can keep moving mods while it works.
- Status bar: shows whether LML's Mod Manager is open.

## Doctor
- Rebuilds LML's virtual file system:
  - `FileReplacement`, plus `FileReplacements` folders expanded per file.
  - `StreamingFiles` folders (non-recursive, like LML) and `StreamingFile`.
  - `DataFile`, honouring `allowDuplicate`, resource groups and disabled groups.
- Streamed assets are matched by RAGE joaat hash, so `foo.ytd` and `0x<hash>.ytd` count as the same asset.
- Ranks every contested file by what it is and spells out the consequence. Classes include visualsettings/timecycles/weather, `gameconfig` pools, content manifests, ped/clothing databases, weapons, animation and textures.
- **Graphics checks:**
  - Lighting/weather assembled from several mods, with a call-out when `visualsettings.dat` comes from a different pack than the weather timecycles.
  - Mods that are only partly applied.
  - `visualsettings.dat` tug-of-war.
  - Timecycle-modifier zone mods.
  - Graphics files in the legacy `lml\stream` / `lml\replace` folders.
  - Rendering ASI plugins and ShaderReplace logs.
- **Mod checks:**
  - Mods with no effect.
  - Two editions of one mod enabled.
  - Patches placed above the mod they patch.
  - Missing files and mostly-absent mods.
  - Broken XML (with line numbers), nested mods, duplicate entries, stale entries.
  - Same-author overrides are recognised as intended.
- **Environment checks:**
  - LML core files, and which build is installed (official beta 11 = 0.6.8470.31280 vs a community rebuild).
  - ASI loaders and duplicate ASIs.
  - ReShade.
  - A stale `vfs.log`, and Packfile/Heap adjuster configs.
- **Log evidence:**
  - LML's `ModManager.log`: Sage's predictions are cross-checked against what LML did at the last launch.
  - `ScriptHookRDR2.log` and `asiloader.log`.
  - `PoolManager_Crash.log`, checked against the winning `gameconfig.xml`.
- **One-click fixes:** disable, move below, remove dead entries, **Make X the only lighting source**.

## Surgical exclude
Keep a mod but drop some of its files: use right-click in **Mod details** or a Doctor action. Sage comments the entries out of that mod's `install.xml` with a `SAGE-EXCLUDED` marker and keeps a backup. Single streamed files are moved to `SageData\excluded`. Undo with right-click on the mod → **Restore excluded files**.

## Advisor

The Advisor reads what mod authors **and** users say about each installed mod, then turns that into load-order rules for **your** list.

**What it reads**
- Readme/txt files inside each mod folder (offline).
- The mod's Nexus description. With an API key, it also reads the notes on each download file, which often say things like "use this optional if you have X".
- The mod's Nexus comments, on a best-effort basis (Nexus loads them dynamically).
- Forum, rdr2mods.com and Reddit threads that the author links, plus any URL you add. Up to 5 pages per thread are read.
- **Mods without a link:** most install.xml files have an empty `<Link>`, so Sage looks those mods up on Nexus by name and author.
  - It links a page only when the match is clear, and saves it. Check or change it via right-click → Web pages….
  - It doesn't link anything it isn't sure about.
- **Paste notes…**: text Sage can't fetch, such as a sticky post or a Discord answer. It is mined like an author page every time.

**How it reads**
- It is section-aware:
  - Lines under *Requirements* become requirements, and lines under *Incompatible* become incompatibilities.
  - *Mods using this mod*, *Permissions* and *Credits* are skipped, so a list of mods that depend on X isn't misread as X's requirements.
- It understands:
  - Order instructions: "load after X", "place below X", "priority over CI", "bottom of your LML list".
  - "Addon / compatibility patch for X", "not compatible with X", "requires X", "tick the overwrite box".
  - Conditional tips such as "if you use X, install the optional file". These show as **TIP**, but only when X is installed.
- It checks requirements:
  - Tools (ScriptHookRDR2, Lenny's Mod Loader, an ASI loader, RedLua) are checked against your game folder and shown as **MISSING** if absent.
  - Required mods Sage can't find among your installed mods show as **CHECK**.
- Name matching understands short names and acronyms (`PBW`, `CI`). When a name fits several mods, Sage picks the one that actually shares files with the page's mod. You can add your own aliases.

**How it weighs evidence**
- **Authors** count strongly, whether on their page, in readmes, file notes, or their own posts in the thread.
- **Users** count weakly one by one. Several users saying the same thing raise the confidence.
- The same rule from several places is merged into one row ("3 sources"). Its details list every quote and source.
- When sources give **opposite orders**, both rules are marked **disputed (n for / m against)** and lose confidence.

**After every run** the details pane shows a summary:
- how many readmes, pages and posts were read;
- which pages failed and why;
- which mods were found on Nexus by name;
- which mods still have no known page.

If nothing came back, it tells you why. Usually that's because Nexus blocks page reads without a key, or because mods have no link.

**Using the rules**
- The rules your current order violates come first.
- Tick the ones you trust, then use **Preview** or **Apply reorder**. Apply reorder moves as few mods as possible, and you can still undo it.
- It also flags newer versions on Nexus.

**Nexus API key (recommended)**
- It's free: nexusmods.com → account settings → API Keys → Personal API Key. Paste it in Settings, where it is stored encrypted for your Windows account.
- With a key, Sage uses the official API: no bot-check blocks, the full description, and per-file notes.
- Without a key, Sage reads the public page, and Nexus often blocks that.
- The key doesn't unlock comments; the Nexus API has no comment endpoint.

## Troubleshoot menu

**Find the culprit (guided).** Use it for a bug you can reproduce, even one that only shows up sometimes.
1. Pick the suspects: mods that change graphics, all enabled mods, or the mods you selected.
2. Sage turns half of them off and writes `mods.xml`, with a verified backup.
3. You play, then click **Bug still happens** or **Bug is gone**, and Sage halves the suspects again.

About 6 rounds narrow 60 suspects down to one mod. Patches always stay together with the mod they patch.
- A yellow bar shows the current round, **Which are off?**, **Launch game** and **Stop and restore**.
- You can close Sage between rounds; the session resumes next time.
- At the end Sage names the culprit. It then restores everything, or everything except the culprit if you choose.

**By mod category.** Sage sorts every mod into the Nexus RDR2 categories: Audio, Gameplay, Maps, Miscellaneous, Models and Textures, Player, Scripts, Tools, Transport, User Interface, Utilities, Visuals and Weapons.
- The category comes from what the mod actually changes, with its name as a hint. A mod can belong to more than one category.
- For each category, Troubleshoot → By mod category offers:
  - Find the culprit among these
  - Show only these in the list
  - Their Doctor findings
  - What changed here since known good
- The Find the culprit dialog lets you tick any categories as suspects. Nothing is ticked in advance, because the right suspects depend on your bug: Visuals for lighting or weather glitches, Weapons for weapon bugs, Player for outfit problems, and so on. With nothing ticked it suggests all enabled mods.
- The mod list has a category filter next to the search box.

**Mark this setup as known good / What changed since known good?**
- When the game runs well, mark it. Sage records the order, the enabled mods, and which mod's copy of every game file is used.
- Later, Sage lists everything that changed since then, graphics files first:
  - mods added, removed, enabled, disabled or moved;
  - files now taken from a different mod;
  - files edited inside a mod.
- While a mark exists, the Doctor also shows a finding whenever graphics files changed since it.

**Which mod provides this file? (Ctrl+Shift+F).** Type part of a file name or game path. Sage lists every match with the mod whose copy the game uses and the mods it overrides.

**Clickable mod names.** Mod names in the Doctor and Advisor text are links. Clicking one opens a card with:
- its position, version and author;
- what it changes, how many of its files win and who overrides them;
- buttons: **Show in list**, **Open folder**, **Mod page**, and **Its findings** (filters the Doctor to that mod; click the ✕ chip to clear).

## "Missing on disk" / "trimmed"

This means a mod's install.xml lists a file or folder that isn't in the mod's folder. LML quietly skips it, and `ModManager.log` says "Failed to find…".

Usually it's on purpose. Many RDR2 mods put every option in one install.xml and tell you to delete the folders you don't want, such as outfit pieces, colour variants or modules. Sage sorts these into two groups:

| Shown as | What's missing | What Sage does |
|---|---|---|
| ◌ N trimmed | Removed options: a whole folder, streamed files, optional files, text labels | One summary note (Info). Harmless. |
| ⚠ N missing | Files the rest of the mod relies on: an asset manifest (`.ymf`, `METAPED_ASSETS`, `.ytyp`) while its assets are still there, or a graphics or core data file the mod is meant to set | A Medium finding listing exactly those files. Re-extract the mod, or mute the finding if you meant it. |

## Toolbar

- **Refresh (F5)** re-reads mods.xml and every mod folder from disk, then analyzes again. If you have unapplied edits, Sage asks before dropping them.
- **Analyze** re-runs the checks on what Sage already has loaded.

## Look

- Every tab and dialog has its own owl in its header, with a live one-line status:
  - Doctor (head mirror and stethoscope)
  - Mod details (magnifier)
  - Conflicts (scales)
  - Graphics stack (palette)
  - Advisor (mortarboard and book)
  - Activity (quill)
  - Troubleshoot (deerstalker)
  - Backups (chest)
  - Settings (gear)
- Dropdown menus use the skin's colours in every skin, so text stays readable.
- The Advisor shows a tip to add a free Nexus API key until you set one or dismiss it.
- **Icon:** an original horned-owl mark in a field-journal ink style. It has a detailed version for large sizes and a simplified silhouette for 16–32 px. The editable sources are in `art\owl_detailed.svg` and `art\owl_small.svg`. The Nexus page art and text are in `nexus\`.
- **Window:** a lean toolbar: LML Manager · Refresh · Analyze · Apply · Backups · Troubleshoot · More.

## Skins (Settings → Skin)
- **Retro Dark (Windows 7 Classic)** — default:
  - The Win7 "Windows Classic" look in dark tones.
  - Raised 3D buttons, with a black frame on the default button and a pressed state that sinks.
  - Flat toolbar buttons that pop up on hover, sunken list and text wells, raised column headers and classic tabs.
  - Solid navy selection with a dotted focus rectangle, and a navy title-bar gradient behind the logo.
- **Aero Dark (Windows 7):** glossy gradients, blue-glass selection, glossy tabs.
- **Flat Dark:** minimal flat style with an amber accent.
- **LML Dark.Blue:** matches Lenny's own Mod Manager (MahApps.Metro "Dark.Blue"): charcoal, #119EDA accent, uppercase Metro buttons and headers, light-weight text tabs, and a blue title bar on Windows 11.

All skins use a dark title bar and dark scrollbars on Windows 10/11. Changing the skin restarts the window.

## Works on any setup
Nothing in Sage is specific to one mod list. Every check is computed from the install it opens, and the fixes adapt to that context:
- **Lighting base:** "only lighting source" offers complete lighting packs (`visualsettings.dat` plus weather timecycles) as the base. It never strips files from that pack's own patches or same-author add-ons.
- **Intended overrides:** a mod superseded by its own update or patch is reported as low priority, not as a problem. Same-author overrides and compatibility patches are recognised as intended.
- **Fresh installs:** with no `mods.xml` yet, Sage tells you to open LML's Mod Manager, which creates it, instead of writing one itself.
- **LML missing:** reported as a single finding with what's missing and where to get LML.
- **Mute:** silences a finding you've decided is intended. It's remembered per setup, and the "Muted findings" filter brings them back.

## Command line
`LMLSage.exe --analyze "X:\...\Red Dead Redemption 2" [--html report.html] [--local]` prints the diagnosis. **Report** in the UI exports a shareable HTML file.

## Files Sage creates
Only in `SageData\` next to the exe: settings, backups, profiles, web cache, `install.xml` backups, excluded files. Nothing is ever created inside `lml\`, because LML scans that folder.

## Notes
- Winner prediction follows LML's "lower mod wins". The Overwrite flag is undocumented by LML's author; when a lower mod beats a flagged one, Sage tells you. LML's log notes that data files may load in reversed order, so data-file winners are marked uncertain.
- Sage shows which whole-file replacement is in use and what the other mod loses. Making two of them work together needs a merged file.

## Build
See the repository README: `build.cmd` on Windows (.NET SDK or Visual Studio, `LMLSage.csproj`), `build.sh` with Mono elsewhere.

LML Sage is an independent addon and isn't affiliated with or endorsed by the author of Lenny's Mod Loader.
