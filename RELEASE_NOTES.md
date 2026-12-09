# Sage 0.31 (build 2026.12.08)

Changes since 0.3. Your settings, backups and advice carry over: replace Sage.exe and run it.

- **More keys on the Keys tab.** A run of three or more settings set to F-key numbers is read as hotkeys, even when their names don't say "key": EnhancedBrawling's brawling-style switcher (`Player = 112`, `Player_Winter1 = 113`, `Bruiser = 114`, `Micah_Finale = 118`…) now shows as F1, F2, F3, F7, F8, F9 and F10, with its clashes.
- **Find anything (Ctrl+K).** Type a few letters of any button, menu entry, tab, mod or help topic and press Enter.
- **Help on every tab.** Press **F1**, or click "? Help" at the top right of a tab: what it shows and what to do there, with a link to the right part of the guide.
- **Help menu.** *First steps* (a checklist with a button for each step; it opens once on the first run), *Keyboard shortcuts* (Ctrl+/), the user guide, and *Ask for help*, which opens a GitHub issue form with your Sage, LML and Windows versions filled in (no folder names) and offers to save your Doctor report.
- **Every window in Sage's style.** Messages now use the current skin, with an owl, clickable links and *Copy text*, instead of plain Windows boxes; the dialogs that had no header got one; **Esc** closes any window.
- **MIT License.** Sage is open source under the MIT License: fork it, change it and share your version, keeping the notice. The license is in the release zip and in Sage.exe (About → License); `THIRD_PARTY_NOTICES.md` credits the game data from other projects.

Everything that came with 0.3 is in the [changelog](https://github.com/rams95blue/LMLSage/blob/main/CHANGELOG.md).

### Install

Download `Sage-0.31.zip` (Sage.exe and LICENSE.txt) and extract `Sage.exe` anywhere (your game folder is a good place). It needs Windows 10/11 with .NET Framework 4.8.

### Verify the download

Compare the SHA-256 shown in `SHA256SUMS.txt` with yours:

```
certutil -hashfile Sage.exe SHA256
```

or open **More → About Sage**.
