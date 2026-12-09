# Changelog

## 0.31 (build 2026.12.08)

Changes since 0.3.

- **More keys on the Keys tab.** A run of three or more settings set to F-key numbers is read as hotkeys, even when their names don't say "key": EnhancedBrawling's brawling-style switcher (`Player = 112`, `Player_Winter1 = 113`, `Bruiser = 114`, `Micah_Finale = 118`…) now shows as F1, F2, F3, F7, F8, F9 and F10, with its clashes.
- **Find anything (Ctrl+K).** Type a few letters of any button, menu entry, tab, mod or help topic and press Enter.
- **Help on every tab.** Press **F1**, or click "? Help" at the top right of a tab: what it shows and what to do there, with a link to the right part of the guide.
- **Help menu.** *First steps* (a checklist with a button for each step; it opens once on the first run), *Keyboard shortcuts* (Ctrl+/), the user guide, and *Ask for help*, which opens a GitHub issue form with your Sage, LML and Windows versions filled in (no folder names) and offers to save your Doctor report.
- **Every window in Sage's style.** Messages now use the current skin, with an owl, clickable links and *Copy text*, instead of plain Windows boxes; the dialogs that had no header got one; **Esc** closes any window.
- **MIT License.** Sage is open source under the MIT License: fork it, change it and share your version, keeping the notice. The license is in the release zip and in Sage.exe (About → License); `THIRD_PARTY_NOTICES.md` credits the game data from other projects.
- Screenshots retaken, with new ones for Keys, Wise fix, Watcher, Find anything, help, First steps, Add advice, messages and shortcuts.

## 0.3 (build 2026.12.06)

Everything since 0.1 in one release (the 0.2 builds were never published on Nexus).

- **Key codes in any notation.** Mods write keys in different codecs, and Sage now reads them all: Windows virtual-key codes, the JavaScript keyCode table (EnhancedBrawling.ini's `KickToChest = 38` is the Up arrow, `71` is G), DirectInput scan codes (as numbers or `DIK_` names), .NET `Keys.` names (`Keys.F7`, `D1`, `NumPad0`) and plain numbers that a comment above them says are key codes. The notation is detected per file, the binding shows *Read as: …*, and a changed key is written back in the file's own notation.
- **Watcher overlay options.** By default a little pixel owl idles in the corner next to the status text (it looks around, blinks and bobs). In the Watcher window you can keep the text on, let it fade away after a number of seconds, show a minimal owl with "SAGE", or show nothing; top-left or top-right. Changes reach the running game within 5 seconds (`SageWatcher.ini`).
- **Featured buttons.** **Wise fix**, **Find the culprit** and **Watcher** sit on the toolbar with their owls, highlighted in the skin's accent colour; the Watcher button shows when it's on.
- **Overwrite** column in the mod list (was *OW*): LML's Overwrite flag, spelled out.
- **Owl volume 10 %** by default (a saved 30 % becomes 10 % once).
- **No API-key prompts when you have a key.** Nexus blocks reading its comment pages even with a key, so Community tips now says so and reads them through your browser: paste the posts, paste the page source (`view-source:`), or open a saved copy of the page.
- **Tips from GitHub issues.** `#SAGE-TIP#` issues and issue comments on Sage's repo are read too (no key needed), and **Add advice…** can share a tip as a GitHub issue through a new `#SAGE-TIP#` issue form, filled in by Sage.
- **Tips must point at a mod:** a link to a mod's page (Nexus, GitHub, rdr2mods.com, GameBanana, ModDB) or a mod you have. A Nexus link to a mod you have counts as naming it. Sharing fills in the mod's page when Sage knows it.
- **Catch the owl.** She flies in from a random side at start-up. Click her in flight and she settles in the window's corner, hovering in her idle loop; click again and she flies up to the Sage box and vanishes. Otherwise she idles in the corner of the About page.
- **Nexus main image** redrawn with large, bold points.
- **Keys tab (the Keys owl).** Every hotkey from every mod's settings (INI, TXT, TOML, JSON — hex, decimal, letters, key names, mouse buttons, key lists, ScriptHook's Hold+Press keys, game actions by `INPUT_` name or hash, controller buttons) on a full keyboard and mouse. Keys are coloured: free, used by the game, one mod, a mod and the game, or two mods (clash). The game's own controls (all 670 actions with their default keys, controller buttons and situations) come from femga/rdr3_discoveries. Pick the situation (on foot, horse, wagon, menus). Double-click any binding to change it: the wizard shows the line in the file, lets you press any key or mouse button (or pick a game action / pad button, or type a custom value), checks the new key live against the game and the other mods, previews the new line and writes only that value, byte for byte, with a backup. Keys a mod hard-codes can be added by hand. The Doctor uses the same scan.
- **One Sage at a time.** Starting Sage again brings the open window to the front.
- **Owls.** Every owl is now transparent (no rounded tile), including the app icon; every window has the owl icon. New owls: Keys, Merge, Wise, Tips, Watcher. At start-up the owl flies a loop over the window and lands on the Sage box (can be turned off). `art/owl_flight.gif` has the same flight for web pages.
- **Owl calls.** Volume, and a choice of call: the classic great horned owl, random real owls (barred, tawny, screech, saw-whet, long-eared) or random funny ones (hiccup, yawn, kazoo, boing, doorbell, cuckoo, slide whistle, chipmunk, opera, sneeze). Right-click the Sage box for quick access.
- **Colour-coded mods.** Right-click → Colour tag; name each colour; rules colour mods automatically by name, folder or author; search with `#name`.
- **mods.xml note.** Apply leaves a comment at the top of mods.xml: Sage version and build, date, counts, the changes, the backup's name. LML ignores it.
- **Settings** in tabs, with more options: window size and position remembered, start tab, ask before Apply, Apply backups kept, compact rows, tooltips, owl volume/call, start-up flight.
- **Merge wizard.** Every place where the copies of an XML/meta file differ is listed, with the line from each mod's file (and its line number). Choose a strategy — the load-order winner, larger numbers, smaller numbers, or your own mod priority list — then change any single decision: another mod's value, a custom value, or leave an added entry out. "Merge all duplicate XML files" does them all at once with the default choices. The merged mod is a complete folder: `files\` (the merged files where the game loads them), `sources\` (each mod's original), `merge.json` (your choices — merging again reopens them), `merge_report.txt` (every decision) and a readme. An older merge of the same file is turned off.
- **Wizards elsewhere.** Switching a script feature off shows the line, suggested values and any value you type, and the line after the change. Excluding files shows the exact install.xml lines that will be commented out, each with a tick box.
- **Wise fix.** One button gathers the fixes Sage is sure about (missing entries, crashing duplicate gameconfig.xml merged, sorting by trusted rules, Doctor fixes that aren't a matter of taste) into a checklist; riskier ones (turning mods off, new hotkeys) are listed unticked. A full backup comes first; then the ticked fixes are done and mods.xml is written.
- **Plugins tab.** Search, sortable columns, a details pane (what the plugin needs, what's missing, game systems it controls, its settings files, hotkeys and Doctor findings), open its INI or folder, find it on Nexus, plugin profiles (save and switch sets), "only essentials on" for crash hunting, copy the list.
- **More Doctor checks.** Plugins' own logs with recent errors, the same mod installed in two folders, and a Sage merged mod that isn't below the mods it merged.
- **Community tips.** The Advisor reads `#SAGE-TIP#` posts on Sage's Nexus page (text, links, the mods named, which goes below which); you keep or reject each. **Add advice…** writes your own (a tip, an order rule, or "these two don't mix") and can share it as a `#SAGE-TIP#` post. **Your advice…** manages both.
- **Sage Watcher** (optional, off by default). A small ScriptHookRDR2 plugin (`watcher/SageWatcher.c`, no CRT, built with clang) that Sage installs only when asked. In game it shows a small owl and "Sage 0.3 (build …) - Watcher collecting debug data", and logs frame times, memory, position, in-game time, hitches, hangs, serious exceptions with their module, crashes with module and offset, and clean exits. The Doctor reads the log: crashes inside a plugin, fragile plugins, sessions that didn't end cleanly, low memory, frequent hitches.
- **Mod updates you already have aren't flagged.** A mod installed after its newest Nexus upload, with the latest version or upload timestamp in its folder name, or whose version matches a current main file, counts as current even if the author didn't raise the version number. **Mine is current** silences one for good.
- **Softer 8-bit owl** in the Underground skin (a NES-style triangle voice, low-passed).
- Audit fixes: the shared-rules download no longer overrides your web-cache setting; *Test key* no longer freezes the Settings window.
- **Check for updates** works again: More → Check for updates asks GitHub (release or VERSION file) and Nexus now, skipping the cache, and says why when it can't; mod checks no longer report "up to date" when Nexus gave no version; Settings can test the Nexus API key.
- **Renamed to Sage** (was LML Sage). The program is now `Sage.exe`; settings and backups in `SageData` carry over.
- **Crash-causing quirks.** The Doctor now checks for setups that are known to break the game:
  - two or more active `gameconfig.xml` files. This is a **critical** warning, because the game typically fails at start-up with *"Unknown error: FFFFFFFF"*. One click merges them, or keeps only the copy that wins.
  - a `gameconfig.xml` written for a different game build
  - the same ASI plugin in two folders (game folder, `scripts\`, `plugins\`) in different versions
  - paths too long for Windows
  - a read-only `mods.xml` or a write-protected `lml` folder
- **Script conflicts.** Sage reads every ASI plugin and .NET script without running it, and reports:
  - two or more scripts that control the same thing: weather, time of day, screen effects, population, wanted level, HUD, camera, player model, cores, slow motion. One script's setting overwrites the other's.
  - the same hotkey used by two scripts, found in their INI files
  - plugins that can never load: 32-bit builds, damaged files, missing DLLs (including the Visual C++ runtime), or ScriptHookRDR2 functions your ScriptHookRDR2.dll doesn't have
  - ScriptHookRDR2 made for a different game build, and .NET scripts without ScriptHookRDR2DotNet

  Fixes include changing a hotkey or switching a feature off in the script's INI (a backup is kept first), or turning the plugin off.
- **Skins on a click.** Click the Sage box in the toolbar to switch skins in place, with no restart. The owl hoots a great horned owl's "hoo — h'hoo-hoo — hooo". The sound is synthesised on the spot, with no sound files, and is a little different each time (an 8-bit hoot in Underground, a canyon echo in Frontier). Right-click for the list of skins or to turn the hoot off. New skins: **Frontier** (saddle leather), **Underground** (hackscene) and **High Contrast**.
- **Start-up fixes.**
  - **The freeze after start-up is fixed.** With a Nexus API key set, the mod update check ran on the window's own thread instead of in the background, so the window hung while it contacted Nexus. All background work now really runs in the background.
  - Reading ASI plugins is now strictly bounded. A packed or damaged plugin could make Sage hang while analysing.
  - Plugin checkboxes only react to real clicks.
  - Each step that shows the results runs on its own. If one fails (for example on a plugin with a malformed DLL name), the rest still appear and the error goes to the Activity tab and `startup.log`, instead of the window staying on "Analyzing…".
  - Data saved by 0.1 and pre-release builds loads safely: old settings, Advisor memory, culprit-finder and known-good files, plugins in the old `LMLSage_disabled_plugins` folder, and `.lmlsage` setup files.
  - Every launch writes `SageData\startup.log`. If the window stops responding for 10 s, `SageData\freeze.log` records where it got stuck, and Sage offers it for a bug report next time.
- **The owl in colour everywhere:** a deep brown horned owl with amber eyes in the app, the icon, the themed owls and the Nexus art. New minimalist wordmark and a new header.
- **Merge duplicate XML files** (Troubleshoot menu, or from a finding). When several mods replace the same XML/meta file, Sage combines them value by value:
  - it starts from the copy the game uses now
  - adds the entries only the other mods have
  - for `gameconfig.xml`, keeps the larger pool size
  - shows every decision before anything is written

  The result is a small mod of its own at the bottom of the list. The originals are untouched unless you choose to turn their copy off.
- **Sort** button. Sorts the load order using the shared rules, Sage's own rules and the authors' instructions. It previews every move with its reason.
- **Shared rule list** on GitHub (`rules/lml-rules.json`). It is fetched at start-up, with a built-in copy used offline. The Advisor's **Share rule…** button opens a prefilled suggestion.
- **Update alerts:**
  - new versions of your mods, using your Nexus API key
  - new versions of Sage, via GitHub releases
  - a game update since your last session
- **Share my setup.** Export a `.sage` file (mod list, order, plugins, report; your folder paths are hidden) or copy the setup as forum text. **Compare** with someone else's file and adopt their order for the mods you share.
- **Plugins tab.** Lists every ASI plugin and turns plugins off/on safely: files are moved to a holding folder and never deleted. The culprit finder can now include plugins as suspects.
- **Texture memory estimate.** Shows the size of replacement textures per mod, with a warning for very large packs.
- **Builds and releases** by GitHub Actions, with a test suite on a synthetic setup, `SHA256SUMS.txt` with every release, and optional code signing. *About* shows the exe's SHA-256.

## 0.1 — initial public release

- **Doctor:**
  - works out which mod wins every game file, following LML's rules
  - lighting/weather mix-ups
  - mods with no effect or only partly applied
  - crash and log clues
  - missing vs. trimmed files
- **Advisor:** load-order rules from readmes, Nexus pages, file notes, comments and forum threads. Authors are weighed against community consensus. Preview or apply a reorder.
- **Troubleshoot:**
  - find the culprit by category, all mods or a selection
  - known good + what changed
  - which mod provides a file
- **Load-order editing:** multi-select, keyboard moves, drag and drop, undo/redo.
- **Backups:** verified backups and snapshots.
- **Look:** skins and themed owl art.
