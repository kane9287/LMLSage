# Sage 0.31 — Doctor & Advisor addon for Lenny's Mod Loader (RDR2)

**Requires [Lenny's Mod Loader](https://www.rdr2mods.com/downloads/rdr2/tools/76-lennys-mod-loader-rdr/)** (`vfs.asi` + its DLLs next to `RDR2.exe`).

LML installs and loads your mods. Sage tells you what your load order actually does: which mod wins every game file, what that breaks, what the mod authors say about ordering, and one-click fixes. It works through LML's own files (`lml\mods.xml`, each mod's `install.xml`) and never modifies LML itself, whose license forbids that.

## Install

1. Install LML as usual (ModLoader files next to `RDR2.exe`).
2. Copy `Sage.exe` into **LML's `ModManager` folder**, next to `ModManager.UI.exe`. Sage then reads the game folder from LML's `modmanager.ini` and finds the Mod Manager on its own.
   - Anywhere else works too; set the paths in **Settings**.
3. Run `Sage.exe`. It needs .NET Framework 4.8, which Windows 10/11 already includes, and no extra DLLs.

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

## Getting around

- **Find anything — Ctrl+K** (or Help → Find anything): type a few letters of any button, menu entry, tab, mod or help topic and press Enter. "merge" finds both merge tools, "brawl" jumps to Enhanced Brawling in the list, "skin" lists every skin.
- **F1, or "? Help" at the top right of a tab**: what that tab shows and what to do there, with a link to the right part of this guide.
- **Help → First steps**: a short checklist (point Sage at the game, read the Doctor, Wise fix, keep a backup, Apply) with a button for each step; the ticks follow your setup. It opens once on the first run; tick *Show this when Sage starts* to keep it.
- **Help → Keyboard shortcuts (Ctrl+/)**: every shortcut in one list.
- **Help → Ask for help or report a problem**: opens a GitHub issue form with your Sage, LML and Windows versions already filled in (no folder names), and offers to save your Doctor report to attach.
- Every Sage window wears the same header (its owl, a title and one line about it), every message comes in the current skin with *Copy text*, links in messages are clickable, and **Esc** closes any window.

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

### Quirks that crash the game
The Doctor also knows a few setups that break RDR2 no matter how the load order is set:

| Finding | Why it matters | One-click fix |
|---|---|---|
| **Two or more gameconfig.xml files are active** (Critical) | Only one `gameconfig.xml` may be installed. With two or more, the game usually stops at start-up with *"Unknown error: FFFFFFFF"*. Sage counts every copy: enabled mods, `lml\replace`, `lml\stream`, and loose copies in the game's `x64\data` / `update\common\data`. | **Merge them** or **Keep only the winner's copy** |
| gameconfig.xml written for another game build | Pool layouts change between builds. An old file can crash after a game update. | — |
| Same ASI plugin in two folders, different versions | The ASI loader loads the game folder, `scripts\` and `plugins\`, so both copies run. (Identical copies under different names are reported too.) | Plugins tab |
| Paths longer than 260 characters under `lml` | Windows can't open them, so LML silently skips the file. | Shorten the mod folder name |
| Read-only `mods.xml` / write-protected `lml` | LML and Sage can't save the load order. | Clear the read-only flag / move the game out of Program Files |
| The same XML/meta file replaced by 2+ mods with different content | Only the bottom one is used; the others' changes are lost. | **Merge** |

### Script conflicts (ASI and .NET scripts)
Sage reads each enabled `.asi` plugin and each .NET script in `scripts\` as a file. It never runs, patches or disassembles them. Each file tells it:
- whether the plugin is 64-bit and undamaged
- which DLLs and ScriptHookRDR2 functions it needs
- which game functions ("natives") it calls. Scripts call natives by a 64-bit number, which appears in the file as-is. Sage checks for about 70 natives that two scripts shouldn't both control (`rules/asi-natives.json`, from alloc8or's RDR3 native database).
- its hotkeys, read from its INI file (`Name.ini`, `Name*.ini`, or INIs in a folder named after it)

| Finding | Why it matters | One-click fix |
|---|---|---|
| **Two or more scripts control the same thing**: weather, time of day, screen effects, population density, wanted level & bounty, HUD, camera, player model, cores, slow motion | Scripts keep re-applying their own setting, so they overwrite each other: the weather or time jumps back, a filter flickers, or only one script's setting sticks. Menus and trainers that call almost everything (5+ of these areas) only act when you use them, so they're listed separately and don't count as a clash. | **Set Option=0** in the other script's INI, when Sage finds a matching on/off setting; or **Turn off** the plugin |
| **The same hotkey in two scripts** (`MenuKey=F5` and `ToggleKey=0x74` are the same key) | One key press triggers both. | **Change the key…**: pick a free key; Sage writes it in the INI's own format (F8, VK_F8, 0x77 or 119) |
| 32-bit plugin, damaged file | RDR2 is 64-bit; these never load. | Turn off |
| Needs a DLL that isn't installed (e.g. FancyLib.dll, or the Visual C++ runtime) | Windows refuses to load the plugin, so it silently does nothing. | Link to the VC++ redistributable / turn off |
| Needs ScriptHookRDR2 functions your ScriptHookRDR2.dll doesn't have, or ScriptHookRDR2 isn't installed | Same: the plugin can't load. | Link to ScriptHookRDR2 |
| ScriptHookRDR2 made for another game build | It refuses to start scripts, or crashes. | — |
| .NET scripts without ScriptHookRDR2DotNet | Nothing runs them. | — |

Before changing an INI, Sage copies it to `SageData\ini-backups\<date>`. It changes only that value, keeping comments and spacing. Changes take effect the next time the game starts.

The Plugins tab's Notes column shows the same information for each plugin: what it controls, its keys, and why it won't load.

### Texture memory
Each mod card shows how much replacement texture data (`.ytd`) the mod streams. The Doctor's facts give the total. A Low finding appears above ~1.5 GB, a Medium one above ~3 GB, and any single texture file over 150 MB is called out. Large 4K/8K packs are the usual cause of stutter and of "out of video memory" crashes on 6–8 GB cards.

## Merge duplicate XML files (the merge wizard)
When several mods replace the same text XML or `.meta` file, only the bottom one is used. Troubleshoot → **Merge duplicate XML files…** lists those files; a Doctor finding offers the same with **Merge…**.

The wizard starts from the copy the game uses now and lists **every place the copies differ**: values they disagree on (≠) and entries only some mods have (+). Click a row to see **the line from each mod's file**, with its line number, and choose:
- another mod's value,
- a **custom value** you type,
- or, for an added entry, **leave it out**.

At the top, pick the **strategy** for everything you don't pick by hand: the load-order winner's value, the **larger** number (the default for `gameconfig.xml`: pools that are too small crash the game), the **smaller** number, or **your mod priority** (reorder the mods on the left). Untick *Add entries only some mods have* to keep only what the winner has. Rows you changed are highlighted; *Reset my picks* undoes them.

**Create the merged mod** writes `lml\Sage Merged - <file>`:
- `files\…` — the merged file, in folders that mirror where the game loads it
- `sources\<mod>\` — each mod's original copy, untouched
- `merge.json` — the strategy and every pick you made; merging the same file again reopens them
- `merge_report.txt` — every decision, with each mod's line and what was chosen
- `install.xml` and `readme_sage.txt`

Sage adds it at the bottom of the list and offers to turn the file off in the original mods (strongly recommended for `gameconfig.xml`: two active copies crash the game). An older Sage merge of the same file is turned off. Press **Apply** afterwards.

**Merge all duplicate XML files** does every offered file at once with the default (or last saved) choices into `Sage Merged - XML`. Graphics files (visualsettings, timecycles) aren't offered, because they're tuned as a set. Binary (RSC) files can't be merged.

## Keys tab
Every hotkey from every mod's settings, on one keyboard. Sage reads the INI, TXT, TOML and JSON files in the game folder (and plugin sub-folders) and understands the ways mods write keys: hex (`0x75`), decimal (`88`), letters and names (`G`, `Space`, `NUMPAD9`, `Mouse4`, `` ` ``), lists (`E,R,Space`), combinations (`Ctrl+F5`, ScriptHook's *Hold Key* + *Press Key*), **game actions** by name (`INPUT_JUMP`, `CUT_FREE`) or by hash (`0x760A9C6F` = Interact option 1), controller buttons (`DpadDown`, `RB`) and "not set" (`-1`, `0`, `None`).

The keyboard (with navigation keys, numpad and the mouse) colours each key: free, used by the game, one mod, **a mod and the game** (amber), **two or more mods** (red). *While:* picks which game controls count (on foot, on horseback, in a wagon, in menus, or everything); the game's 670 controls with their default keys, pad buttons and situations come from femga/rdr3_discoveries. Hover a key to see who uses it; click it to list only its bindings.

**Key codes in any notation.** Mods don't all number keys the same way, so Sage works out the notation for each file and shows it as *Read as: …* on the binding:
- Windows virtual-key codes, the usual case (`0x75` and `117` are both F6)
- the JavaScript keyCode table some mods use (EnhancedBrawling.ini: `KickToChest = 38` is the Up arrow, `Kick1NoRagdoll = 71` is G). It's the same as the Windows codes except `59` (;), `61` (=) and `173` (-)
- DirectInput scan codes, as numbers (`59` is F1) or `DIK_` names (`DIK_F2`)
- .NET `Keys.` names (`Keys.F7`, `D1`, `NumPad0`, `OemMinus`)
- a run of three or more settings set to F-key numbers (112 = F1 … 123 = F12), even with plain names: EnhancedBrawling's style switcher (`Player = 112`, `Player_Winter1 = 113`, `Bruiser = 114`, `Micah_Finale = 118`…) is F1, F2, F3, F7, F8, F9 and F10
- plain numbers in a block whose comment says they're key codes ("key codes", "keycode table", "use 38 for Up"…), up to the next blank line or section. Settings with numbers in their name (seconds, distance, FOV, chance…) are never taken for keys.

A key you change is written back in the same notation: a scan code stays a scan code, `DIK_F3` stays a `DIK_` name, `Keys.F8` keeps its prefix.

**Change a key:** double-click a binding. The wizard shows the line from the file, then lets you **press any key, mouse button or turn the wheel** (or click the small keyboard, or *Suggest a free key*), add Ctrl/Shift/Alt where the setting allows it, pick another **game action** for action settings, a controller button, or type any value. A live check tells you if the new key clashes with the game or another mod; a preview shows the new line. Only that value changes, in the file's own style (hex stays hex), byte for byte; a copy goes to `SageData\ini-backups` first.

**Add hard-coded key…** records a key a mod uses without a setting (for example a quiver editor fixed on F9), so the clash checks know about it. The Doctor reports clashes between mods (with a change button for each) and summarises mod keys the game also uses.

## Wise fix
The **Wise fix** button lists the fixes Sage is sure about, ticked: removing entries whose folder is gone, merging crashing duplicate `gameconfig.xml` files, sorting by trusted rules (shared rules, Sage's own, the ones you ticked), and Doctor fixes that aren't a matter of taste. Riskier ones — turning mods off, giving clashing hotkeys new keys — are listed unticked. Plain "mod A overrides mod B" conflicts are left to you. A full snapshot (mods.xml and every install.xml) is made first; then the ticked fixes run and mods.xml is written. Backups → "Before Wise fix" undoes it.

## Surgical exclude
Keep a mod but drop some of its files: use right-click in **Mod details** or a Doctor action. Sage shows the exact `install.xml` lines it will comment out, each with a tick box. Sage comments the entries out of that mod's `install.xml` with a `SAGE-EXCLUDED` marker and keeps a backup. Single streamed files are moved to `SageData\excluded`. Undo with right-click on the mod → **Restore excluded files**.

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

## Sort and the shared rule list
**Sort** (toolbar) computes the order that satisfies the most trustworthy rules, using the fewest moves:
- the shared rule list
- Sage's own rules (patches below their base mod, etc.)
- author instructions found with at least 70% confidence
- any rules you ticked

Rules you rejected are ignored. A preview lists every move and the rule behind it; **Apply to the list** makes the change (then press **Apply** to write `mods.xml`).

The **shared rule list** lives in the GitHub repo as `rules/lml-rules.json`:
- Sage downloads it at start-up, keeps a copy in `SageData`, and falls back to the copy built into the exe when offline.
- Each rule quotes its source, usually the author's Nexus page.
- In the Advisor, **Share rule…** opens a prefilled GitHub issue for the selected rule.
- More → **Shared rules: update now** re-fetches the list.
- Settings → *Use the shared rule list* turns it off.

## Updates
- **Mods:** with a Nexus API key (Settings, *Test key* shows whose it is), Sage checks your mods' Nexus pages for newer versions — at most every 12 hours, or on demand with More → **Check for updates** (asks Nexus now, never the cache). Mods with a newer version get an ↑ in the Notes column and a **Get update** button on their card.
  Authors often forget to raise the version number. So a mod isn't flagged when it was **installed after the newest upload** on Nexus, its folder name carries the latest version or the upload's timestamp, or its version matches a current main file on Nexus. **Mine is current** (in the Doctor finding) stops Sage flagging that version of that mod.
- **Sage:** More → **Check for updates** asks GitHub (the release, or the `VERSION` file) and Sage's Nexus page; a banner appears at start-up when there's a newer one.
- **Game:** when RDR2.exe's version differs from your last session, the Doctor reminds you that script mods, ASI plugins and `gameconfig.xml` often need updating after a game patch.

Settings → *Check for updates* turns all of this off.

## Plugins tab
Lists every ASI plugin the loader will load (game folder, `scripts\`, `plugins\`) with version, size and date. LML's `vfs.asi` is locked. Search with *Find*, sort by any column, and select a plugin to see what it needs (and what's missing), which game systems it controls, its settings files, its hotkeys and its Doctor findings. *Open its INI* (or double-click), *Show in folder*, *Find on Nexus*, *Copy list*.
- **Profiles ▾** saves which plugins are on and switches between sets.
- **Only essentials on** turns everything off except LML and memory/limit fixes (PoolManager, PackfileLimitAdjuster, HeapAdjuster…) for crash hunting; your current set is saved as a profile first.
- **Turn off** moves the file to `Sage_disabled_plugins\` in the game folder. **Turn on** moves it back. Nothing is ever deleted or overwritten, and a journal is kept in that folder.
- Plugins can't be switched while the game is running.
- In **Find the culprit**, tick *Also suspect ASI plugins* to bisect plugins along with mods.

## Advice and community tips
**Add advice…** (Advisor) writes your own advice: a tip about a mod, or "A must be below/above B", or "A and B don't work together". The **Mod link** is filled in from the mod you pick when Sage knows its page. It shows in the Advisor like any rule. To share it, pick **As a GitHub issue** (Sage's `#SAGE-TIP#` issue form opens on GitHub, already filled in: mod link, other mod's link, advice) or **As a post on Sage's Nexus page** (Sage copies a ready post and opens the Posts tab for you to paste). Shared advice needs a link to the mod's page, so other players' Sage can tell which mod you mean.

**Community tips** reads the posts on [Sage's Nexus page](https://www.nexusmods.com/reddeadredemption2/mods/12032?tab=posts) and picks up every `#SAGE-TIP# …`: the text after the tag, its links, the mods it names that you have, and whether it says one goes below/above the other. They appear in the Advisor marked `#SAGE-TIP#`: tick to keep, untick to reject. **Your advice…** lists everything with Keep / Reject / Open link / Share / Delete. Sage reads tips at start-up (Settings → Behaviour can turn that off). Nexus often refuses to let programs read its comment pages, even with an API key; then Sage says so and reads them through your browser instead. Any of these works in the box it opens:
- select the posts on the page, copy and paste them
- view the page source (Ctrl+U, or paste the `view-source:` address Sage copies for you into the address bar), copy all and paste it. Nexus often loads the posts after the page opens, so the source may not hold them; Sage tells you when that happens
- save the page (Ctrl+S, "Webpage, Complete") and pick the saved file with **Open saved page…**: it holds the posts as your browser shows them

**GitHub issues** are read too: every issue (or issue comment) on [Sage's repo](https://github.com/rams95blue/LMLSage/issues) with `#SAGE-TIP#` in it. GitHub lets programs read them without a key, so they come through even when Nexus doesn't.

**A tip must point at a mod.** It needs a link to a mod's page (Nexus, GitHub, rdr2mods.com, GameBanana, ModDB) or the name of a mod you have; anything else is skipped. A Nexus link to a mod you have counts as naming it, so `#SAGE-TIP# https://www.nexusmods.com/reddeadredemption2/mods/123 below Lighting Pack A` becomes an order rule.

To write a tip on Nexus by hand, start the post with `#SAGE-TIP#`, name the mods as they're called on Nexus, and add a link if it helps, for example: `#SAGE-TIP# Weather Pack B must be below Lighting Pack A, see https://…`

## Sage Watcher (debug data while you play)
Troubleshoot → **Sage Watcher…** turns on a small ScriptHookRDR2 plugin (`SageWatcher.asi`, built from [`watcher/SageWatcher.c`](../watcher/SageWatcher.c)). It's off by default. While on, a little pixel owl idles at the top of the screen next to "Sage 0.31 (build …) - Watcher collecting debug data" (or just the owl, or fading away, or nothing: see below), and `SageWatcher.log` next to RDR2.exe records:
- the game build and every DLL/ASI loaded (and any loaded later)
- every 30 s: average frame rate and worst frame, memory (the game's and Windows'), position, in-game time, weather, on foot or mounted, mission, loading or paused
- hitches (frames over 250 ms outside loading screens) and hangs (scripts stopped for 15 s)
- serious errors (access violations…) with the module they came from, and crashes with the module and offset that crashed
- a clean exit, so a session that didn't end cleanly stands out

The Doctor reads it: a crash inside a plugin is critical (with a button to turn it off), a plugin that keeps causing errors, sessions without a clean exit, hangs, Windows running out of memory, frequent hitches. It never changes anything in the game; turn it off when you're done.

**On-screen overlay.** The Watcher window picks what the plugin shows in game:
- **Text with the owl** (default): the status line stays on, with the pixel owl idling beside it (it looks around, blinks and bobs)
- **Fade away**: the same, fading out after the number of seconds you choose (it comes back each time the game starts)
- **Minimal**: just the owl and "SAGE" in the corner, as a sign that debug data is being collected
- **Off**: nothing on screen; logging goes on

*Top-right corner* moves it to the other side. The choice is saved in `SageWatcher.ini` next to the plugin, and a running game picks up a change within 5 seconds. Nothing is drawn on loading screens.

## Share and compare setups
- Troubleshoot → **Share my setup (file)** writes a `.sage` file: a zip with the mod list, order, enabled state, Nexus links, plugins, game/LML version and the HTML report. Your folder paths are replaced by `<game>`.
- **Copy my setup as text** puts a forum-ready list on the clipboard.
- **Compare with a shared setup…** opens someone's `.sage` file and shows:
  - mods only they have and mods only you have
  - version and enabled-state differences
  - the order differences among the mods you share
  - plugin differences

  **Use their order for shared mods** copies their order into your list. Mods only you have keep their place relative to their neighbours.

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
- **Wise fix**, **Find the culprit** and **Watcher** are the featured buttons on the right, each with its owl and in the skin's accent colour. *Find the culprit* asks which mods to suspect; *Watcher* opens the Watcher window and reads **Watcher: on** while the plugin is installed.

The **Overwrite** column in the mod list (formerly *OW*) shows a tick when the mod has LML's Overwrite flag set in `mods.xml` (Ctrl+O toggles it).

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

## Skins (click the Sage box, or Settings → Skin)
- **Retro Dark (Windows 7 Classic)** — default:
  - The Win7 "Windows Classic" look in dark tones.
  - Raised 3D buttons, with a black frame on the default button and a pressed state that sinks.
  - Flat toolbar buttons that pop up on hover, sunken list and text wells, raised column headers and classic tabs.
  - Solid navy selection with a dotted focus rectangle, and a navy title-bar gradient behind the logo.
- **Aero Dark (Windows 7):** glossy gradients, blue-glass selection, glossy tabs.
- **Flat Dark:** minimal flat style with an amber accent.
- **LML Dark.Blue:** matches Lenny's own Mod Manager (MahApps.Metro "Dark.Blue"): charcoal, #119EDA accent, uppercase Metro buttons and headers, light-weight text tabs, and a blue title bar on Windows 11.
- **Frontier (saddle leather):** the Classic bevels in leather browns and parchment text, a gold accent, oxblood selection and Georgia titles.
- **Underground (hackscene):** a cracktro/BBS look: black screen, phosphor-green Consolas text, magenta accents and a magenta-to-cyan `[SAGE]` tag. On Windows 11 the title bar turns black too.
- **High Contrast:** pure black and white, a yellow accent, bright severity colours and slightly larger text.

**Click the blue Sage box** in the toolbar to switch to the next skin. It changes in place, with no restart and no lost work, and the owl hoots. **Right-click** it to pick any skin, or to turn the hoot off.

The hoot is synthesised on the spot, with no sound file, and is a little different every time. By default it's a **random call** from all of them: real owls (great horned, barred, tawny, screech, saw-whet, long-eared) and funny ones (hiccup, yawn, kazoo, boing, doorbell, cuckoo, slide whistle, chipmunk, opera, sneeze). Settings → Look and sound (or right-click the Sage box) picks the classic great horned owl, only real owls, only funny ones, or "surprise me", and the **volume** (10 % by default). Frontier hoots into a canyon; Underground hoots in a soft 8-bit voice.

When Sage starts, the owl flies in from a random side, loops over the window and lands on the Sage box (Settings → Look and sound turns the flight or its hoot off; right-click the Sage box to replay it). **Catch her:** click her while she flies and she settles in the window's bottom-right corner instead, hovering in her idle loop (she follows the window). Click her again and she flies up to the Sage box and vanishes. While she isn't in the corner, she idles in the corner of the About page instead.

## Colour tags
Select mods and press **Colour** under the list (or right-click → Colour tag) to colour-code them. *Colour rules and names…* names each colour (Graphics, Weapons…) and colours mods automatically when their name, folder or author matches a rule (`*` and `?` wildcards, or `re:` for a regular expression); a tag set by hand wins. Search the list with `#name` (`#red`, `#graphics`). Colours show as a stripe, or tint the whole row (Settings).

## Settings
Three tabs. **General:** game folder, LML Mod Manager, Nexus API key (with *Test key*), web cache. **Look and sound:** skin, owl call and volume, start-up flight, row tint, compact rows, tooltips. **Behaviour:** the tab Sage opens on (or the last one used), how many Apply backups to keep, ask before Apply (lists the changes), the note in mods.xml, re-analyze after changes, remember the window, update checks, shared rules, readme scanning, community tips.

Only one Sage runs at a time: starting it again brings the open window to the front.

All skins use a dark title bar and dark scrollbars on Windows 10/11.

## Works on any setup
Nothing in Sage is specific to one mod list. Every check is computed from the install it opens, and the fixes adapt to that context:
- **Lighting base:** "only lighting source" offers complete lighting packs (`visualsettings.dat` plus weather timecycles) as the base. It never strips files from that pack's own patches or same-author add-ons.
- **Intended overrides:** a mod superseded by its own update or patch is reported as low priority, not as a problem. Same-author overrides and compatibility patches are recognised as intended.
- **Fresh installs:** with no `mods.xml` yet, Sage tells you to open LML's Mod Manager, which creates it, instead of writing one itself.
- **LML missing:** reported as a single finding with what's missing and where to get LML.
- **Mute:** silences a finding you've decided is intended. It's remembered per setup, and the "Muted findings" filter brings them back.

## Command line
`Sage.exe --analyze "X:\...\Red Dead Redemption 2" [--html report.html] [--local]` prints the diagnosis. **Report** in the UI exports a shareable HTML file.
`Sage.exe --keys "X:\...\Red Dead Redemption 2" [out.txt]` lists every hotkey Sage finds and the clashes.
`Sage.exe --hoot out.wav [flavor] [seed] [call]` writes an owl call.

## Files Sage creates
In `SageData\` next to the exe: `startup.log` (timed start-up steps) and, if the window ever stopped responding, `freeze_<date>.log` (where it got stuck: attach it to a bug report); settings, backups, INI backups, profiles, web cache, `install.xml` backups, excluded files, the shared-rules copy, update results and the last game build seen.

Also in `SageData\`: `keybinds-manual.json` (hard-coded keys you added), `mod-colors.json`, `plugin-profiles.json`, `advice.json` (your advice and community tips), `updates-ignore.txt` ("Mine is current").

Outside it, only when you ask:
- `lml\Sage Merged - <file>`, a normal LML mod created by **Merge**
- `Sage_disabled_plugins\` in the game folder, holding plugins you turned off
- `SageWatcher.asi` and `SageWatcher.log` next to RDR2.exe, while the Watcher is on
- mod settings files (INI etc.) you change with the key or setting wizards, each backed up first
- a comment at the top of `lml\mods.xml` on Apply (Sage version and build, date, changes, backup name; Settings can turn it off)

Sage never creates anything else inside `lml\`, because LML scans that folder.

## Notes
- Winner prediction follows LML's "lower mod wins". The Overwrite flag is undocumented by LML's author; when a lower mod beats a flagged one, Sage tells you. LML's log notes that data files may load in reversed order, so data-file winners are marked uncertain.
- Sage shows which whole-file replacement is in use and what the other mod loses. Making two of them work together needs a merged file.

## Verifying a download
Every GitHub release has `SHA256SUMS.txt`. Compare it with `certutil -hashfile Sage.exe SHA256`, or open More → **About Sage**, which shows the running exe's SHA-256. Releases are built from the tagged source by GitHub Actions, so anyone can check the build log. When a code-signing certificate is configured, the exe is also Authenticode-signed.

## Build
See the repository README: `build.cmd` on Windows (.NET SDK or Visual Studio, `Sage.csproj`), `build.sh` with Mono elsewhere. `tests/run.sh` (Mono) or `tests/Tests.csproj` runs the test suite on a synthetic setup.

Sage is an independent addon and isn't affiliated with or endorsed by the author of Lenny's Mod Loader.
