# Sage 0.31 (build 2026.12.06)

Everything since 0.1 in one release (the 0.2 builds were never published on Nexus).

- **Key codes in any notation:** Windows VK, JavaScript keyCodes (EnhancedBrawling), DirectInput scan codes, .NET `Keys.` names and numbers a comment calls key codes; changes are written back in the same notation.
- **Wise fix, Find the culprit and Watcher** are featured toolbar buttons; the mod list's *OW* column is now **Overwrite**; no API-key prompts when a key is set.
- **Community tips from GitHub issues and through your browser** (pasted posts, page source or a saved page) when Nexus won't let programs read its posts; tips must point at a mod; share a tip as a filled-in GitHub issue.
- **Find anything (Ctrl+K)**, **F1** help on every tab, a **Help** menu with First steps, keyboard shortcuts and a filled-in *Ask for help* issue; every window and message now in Sage's own style, and Esc closes them.
- **EnhancedBrawling's F1–F3 / F7–F10 style keys** now show on the Keys tab (runs of F-key numbers are read as hotkeys).
- **Open source under the MIT License:** fork it, change it, share your version (keep the notice).
- **Catch the owl:** click her as she flies in (from a random side) and she rests in the window's corner in her idle loop; click again to send her to the Sage box. She idles on the About page otherwise.
- **Keys tab:** every mod hotkey on a keyboard and mouse, clashes with the game's own controls and between mods, and a wizard that changes any key (shows the line, takes the key you press, checks it live, backup first).
- **Merge wizard:** each difference between the copies with the line from each mod's file; pick values, type your own, leave entries out; strategies; a complete merged-mod folder with your choices saved for next time. **Merge all** for every duplicate file at once.
- **Wise fix:** the fixes Sage is sure about, in one checklist, after a full backup.
- **Plugins tab:** search, sort, details, plugin profiles, "only essentials on".
- **Community tips (#SAGE-TIP#)** from Sage's Nexus page, and your own advice, shareable.
- **Sage Watcher** (optional): debug data while you play (crashes, the plugin that crashed, hangs, hitches, memory), read by the Doctor. A little pixel owl idles in the corner while it collects; let it fade, go minimal or hide it.
- **Updates:** checking works again (GitHub, the repo's VERSION file and Nexus; never the cache when you ask); mods you already have in their latest version aren't flagged when the author forgot to raise the version number; "Mine is current".
- Colour-coded mods, one Sage at a time, settings in tabs, remembered window, start tab, a note in mods.xml on Apply, random owl calls (volume 10 %), a start-up owl flight, transparent owls everywhere.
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

### Install

Download `Sage-0.31.zip` and extract `Sage.exe` anywhere (your game folder is a good place). It needs Windows 10/11 with .NET Framework 4.8.

### Verify the download

Compare the SHA-256 shown in `SHA256SUMS.txt` with yours:

```
certutil -hashfile Sage.exe SHA256
```

or open **More → About Sage**.
