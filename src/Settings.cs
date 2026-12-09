// Settings persistence, game-folder detection and the settings dialog.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LmlSage
{
    public class Settings
    {
        public string GameDir = "";
        public string LmlManagerExe = "";
        public string LmlDirOverride = "";
        public string Skin = "Retro Dark (Windows 7 Classic)";
        public string NexusKey = "";
        public int CacheHours = 24;
        public bool AutoAnalyze = true;
        public bool ScanReadmes = true;
        public bool CheckUpdates = true;     // mod updates (with an API key), Sage updates, at most twice a day
        public bool SharedRules = true;      // download the community rule list from GitHub
        public bool OwlSound = true;         // hoot when the skin is switched from the Sage box
        public int OwlVolume = 10;           // percent
        public string HootStyle = "everything"; // Hoot.Styles (default: a random call, real or funny)
        public bool StartupFlight = true;    // the owl's loop over the window at start-up
        public bool ShowFirstSteps = true;   // the First steps window at start-up (on the first run, then when ticked)
        public bool StartupHoot = true;      // … with a hoot
        public bool RememberWindow = true;
        public string WindowBounds = "";     // x,y,w,h,maximized
        public string StartTab = "Doctor";   // a tab name, or "(last used)"
        public string LastTab = "";
        public bool ConfirmApply = true;     // ask before writing mods.xml
        public bool SignModsXml = true;      // a comment in mods.xml saying Sage wrote it
        public int KeepBackups = 80;         // mods.xml backups from Apply kept (0 = all)
        public bool CompactRows;
        public bool ShowTooltips = true;
        public int DoctorFilter;             // Doctor list filter at start-up
        public int KeyScope;                 // Keys tab: which game controls count
        public bool ColorRowsTint = true;    // colour-coded mods tint the whole row (else a stripe only)
        public bool TipsScan = true;         // Advisor: read #SAGE-TIP# posts from the Sage Nexus page
        public bool Watcher;                 // Sage Watcher ASI (debug data collector) — off by default
        public string WatcherOverlay = "full"; public int WatcherFade = 15; public bool WatcherRight;
        public string File;

        public static Settings Load(string dataDir)
        {
            var s = new Settings { File = Path.Combine(dataDir, "settings.ini") };
            if (!System.IO.File.Exists(s.File)) return s;
            string[] lines;
            try { lines = System.IO.File.ReadAllLines(s.File); } catch { return s; }   // unreadable: start with defaults, never block start-up
            int version = 1;
            foreach (var line in lines)
            {
                int i = line.IndexOf('='); if (i <= 0) continue;
                if (line.StartsWith("SettingsVersion=")) { int.TryParse(line.Substring(16).Trim(), out version); continue; }
                string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                switch (k)
                {
                    case "GameDir": s.GameDir = v; break;
                    case "LmlManagerExe": s.LmlManagerExe = v; break;
                    case "LmlDir": s.LmlDirOverride = v; break;
                    case "Skin": s.Skin = v; break;
                    case "NexusKey": s.NexusKey = Unprotect(v); break;
                    case "CacheHours": int.TryParse(v, out s.CacheHours); break;
                    case "AutoAnalyze": s.AutoAnalyze = v != "0"; break;
                    case "ScanReadmes": s.ScanReadmes = v != "0"; break;
                    case "CheckUpdates": s.CheckUpdates = v != "0"; break;
                    case "SharedRules": s.SharedRules = v != "0"; break;
                    case "OwlSound": s.OwlSound = v != "0"; break;
                    case "OwlVolume": int.TryParse(v, out s.OwlVolume); s.OwlVolume = Math.Max(0, Math.Min(100, s.OwlVolume)); break;
                    case "HootStyle": if (Array.IndexOf(Hoot.Styles, v) >= 0) s.HootStyle = v; break;
                    case "StartupFlight": s.StartupFlight = v != "0"; break;
                    case "ShowFirstSteps": s.ShowFirstSteps = v != "0"; break;
                    case "StartupHoot": s.StartupHoot = v != "0"; break;
                    case "RememberWindow": s.RememberWindow = v != "0"; break;
                    case "WindowBounds": s.WindowBounds = v; break;
                    case "StartTab": s.StartTab = v; break;
                    case "LastTab": s.LastTab = v; break;
                    case "ConfirmApply": s.ConfirmApply = v != "0"; break;
                    case "SignModsXml": s.SignModsXml = v != "0"; break;
                    case "KeepBackups": int.TryParse(v, out s.KeepBackups); s.KeepBackups = Math.Max(0, s.KeepBackups); break;
                    case "CompactRows": s.CompactRows = v == "1"; break;
                    case "ShowTooltips": s.ShowTooltips = v != "0"; break;
                    case "DoctorFilter": int.TryParse(v, out s.DoctorFilter); break;
                    case "KeyScope": int.TryParse(v, out s.KeyScope); break;
                    case "ColorRowsTint": s.ColorRowsTint = v != "0"; break;
                    case "TipsScan": s.TipsScan = v != "0"; break;
                    case "Watcher": s.Watcher = v == "1"; break;
                    case "WatcherOverlay": if (Array.IndexOf(LmlSage.Watcher.Modes, v) >= 0) s.WatcherOverlay = v; break;
                    case "WatcherFade": int.TryParse(v, out s.WatcherFade); s.WatcherFade = Math.Max(1, Math.Min(600, s.WatcherFade)); break;
                    case "WatcherRight": s.WatcherRight = v == "1"; break;
                }
            }
            if (version < 4 && s.HootStyle == "classic") s.HootStyle = "everything";   // random calls are the default from settings version 4 on
            if (version < 5 && s.OwlVolume == 30) s.OwlVolume = 10;                         // 10 % is the default from 0.3 on
            return s;
        }
        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; Sage settings"); sb.AppendLine("SettingsVersion=5");
            sb.AppendLine("GameDir=" + GameDir);
            sb.AppendLine("LmlManagerExe=" + LmlManagerExe);
            sb.AppendLine("LmlDir=" + LmlDirOverride);
            sb.AppendLine("OwlSound=" + (OwlSound ? "1" : "0")); sb.AppendLine("Skin=" + Skin);
            sb.AppendLine("NexusKey=" + Protect(NexusKey));
            sb.AppendLine("CacheHours=" + CacheHours);
            sb.AppendLine("AutoAnalyze=" + (AutoAnalyze ? 1 : 0));
            sb.AppendLine("ScanReadmes=" + (ScanReadmes ? 1 : 0));
            sb.AppendLine("CheckUpdates=" + (CheckUpdates ? 1 : 0));
            sb.AppendLine("SharedRules=" + (SharedRules ? 1 : 0));
            sb.AppendLine("OwlVolume=" + OwlVolume); sb.AppendLine("HootStyle=" + HootStyle);
            sb.AppendLine("StartupFlight=" + (StartupFlight ? 1 : 0)); sb.AppendLine("ShowFirstSteps=" + (ShowFirstSteps ? 1 : 0)); sb.AppendLine("StartupHoot=" + (StartupHoot ? 1 : 0));
            sb.AppendLine("RememberWindow=" + (RememberWindow ? 1 : 0)); sb.AppendLine("WindowBounds=" + WindowBounds);
            sb.AppendLine("StartTab=" + StartTab); sb.AppendLine("LastTab=" + LastTab);
            sb.AppendLine("ConfirmApply=" + (ConfirmApply ? 1 : 0)); sb.AppendLine("SignModsXml=" + (SignModsXml ? 1 : 0)); sb.AppendLine("KeepBackups=" + KeepBackups);
            sb.AppendLine("CompactRows=" + (CompactRows ? 1 : 0)); sb.AppendLine("ShowTooltips=" + (ShowTooltips ? 1 : 0));
            sb.AppendLine("DoctorFilter=" + DoctorFilter); sb.AppendLine("KeyScope=" + KeyScope); sb.AppendLine("ColorRowsTint=" + (ColorRowsTint ? 1 : 0));
            sb.AppendLine("TipsScan=" + (TipsScan ? 1 : 0)); sb.AppendLine("Watcher=" + (Watcher ? 1 : 0)); sb.AppendLine("WatcherOverlay=" + WatcherOverlay); sb.AppendLine("WatcherFade=" + WatcherFade); sb.AppendLine("WatcherRight=" + (WatcherRight ? 1 : 0));
            System.IO.File.WriteAllText(File, sb.ToString());
        }
        // API key is encrypted for the current Windows user (DPAPI); falls back to plain base64 elsewhere.
        static string Protect(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try { return "dpapi:" + Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect(Encoding.UTF8.GetBytes(s), null, System.Security.Cryptography.DataProtectionScope.CurrentUser)); }
            catch { return "b64:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }
        }
        static string Unprotect(string s)
        {
            try
            {
                if (s.StartsWith("dpapi:")) return Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(s.Substring(6)), null, System.Security.Cryptography.DataProtectionScope.CurrentUser));
                if (s.StartsWith("b64:")) return Encoding.UTF8.GetString(Convert.FromBase64String(s.Substring(4)));
            }
            catch { }
            return "";
        }
    }

    /// Sage is an addon: it needs Lenny's Mod Loader in the game folder and works best next to LML's Mod Manager.
    public static partial class Lml
    {
        public const string DownloadUrl = "https://www.rdr2mods.com/downloads/rdr2/tools/76-lennys-mod-loader-rdr/";
        public static readonly string[] CoreFiles = { "vfs.asi", "ModManager.Core.dll", "ModManager.NativeInterop.dll", "NLog.dll" };

        /// Missing core files of LML in the game folder (empty list = LML installed).
        public static List<string> MissingCore(string gameDir)
        {
            return CoreFiles.Where(f => !System.IO.File.Exists(Path.Combine(gameDir, f))).ToList();
        }

        /// LML's Mod Manager (ModManager.UI.exe): Sage folder, sibling ModManager folder, game\ModManager, settings.
        public static string FindManager(string gameDir, string configured)
        {
            var c = new List<string>();
            if (!string.IsNullOrEmpty(configured)) c.Add(configured);
            string exe = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            c.Add(Path.Combine(exe, "ModManager.UI.exe"));
            c.Add(Path.Combine(Path.GetDirectoryName(exe) ?? exe, "ModManager.UI.exe"));
            c.Add(Path.Combine(Path.GetDirectoryName(exe) ?? exe, "ModManager", "ModManager.UI.exe"));
            if (!string.IsNullOrEmpty(gameDir)) { c.Add(Path.Combine(gameDir, "ModManager", "ModManager.UI.exe")); c.Add(Path.Combine(gameDir, "ModManager.UI.exe")); }
            return c.FirstOrDefault(System.IO.File.Exists);
        }

        /// GameFolder from LML's modmanager.ini (the most reliable source when Sage sits in LML's ModManager folder).
        public static string GameFromManagerIni(string managerExe)
        {
            var dirs = new List<string> { AppDomain.CurrentDomain.BaseDirectory };
            if (!string.IsNullOrEmpty(managerExe)) dirs.Insert(0, Path.GetDirectoryName(managerExe));
            foreach (var d in dirs)
            {
                string ini = Path.Combine(d, "modmanager.ini");
                if (!System.IO.File.Exists(ini)) continue;
                var m = Regex.Match(System.IO.File.ReadAllText(ini), @"GameFolder\s*=\s*(.+)");
                if (m.Success && GameLocator.IsGameDir(m.Groups[1].Value.Trim())) return m.Groups[1].Value.Trim();
            }
            return null;
        }

        /// Accepts any folder the user points at (game root, ModManager, lml, a mod folder…) and finds the folder with RDR2.exe.
        public static string ResolveGameDir(string picked)
        {
            if (string.IsNullOrWhiteSpace(picked)) return null;
            try
            {
                picked = Path.GetFullPath(picked.Trim().Trim('"'));
                if (System.IO.File.Exists(picked)) picked = Path.GetDirectoryName(picked);
                // up: the user picked something inside the game folder
                for (var d = new DirectoryInfo(picked); d != null; d = d.Parent)
                    if (GameLocator.IsGameDir(d.FullName)) return d.FullName;
                // down: the user picked a parent (library, "Games", a drive)
                var q = new Queue<KeyValuePair<string, int>>(); q.Enqueue(new KeyValuePair<string, int>(picked, 0));
                int visited = 0;
                while (q.Count > 0 && visited < 4000)
                {
                    var cur = q.Dequeue(); visited++;
                    if (GameLocator.IsGameDir(cur.Key)) return cur.Key;
                    if (cur.Value >= 4) continue;
                    string[] subs; try { subs = Directory.GetDirectories(cur.Key); } catch { continue; }
                    foreach (var sd in subs.OrderBy(x => Path.GetFileName(x).IndexOf("red dead", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1))
                    {
                        string n = Path.GetFileName(sd).ToLowerInvariant();
                        if (n.StartsWith("$") || n == "windows" || n == "system volume information" || n == "x64" || n == "lml") continue;
                        q.Enqueue(new KeyValuePair<string, int>(sd, cur.Value + 1));
                    }
                }
            }
            catch { }
            return null;
        }

        public class LmlCandidate { public string Dir; public int Score; public string Why; public bool IsLoadedByLml; public int Mods; }

        /// Finds lml folders: game\lml in any letter case first, then anything below the game folder that looks like one
        /// (named lml, contains mods.xml with <ModsManager>, or holds sub-folders with install.xml).
        public static List<LmlCandidate> FindLmlDirs(string gameDir, string overrideDir)
        {
            var res = new List<LmlCandidate>();
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir)) return res;
            string canonical = null;
            try { canonical = Directory.GetDirectories(gameDir).FirstOrDefault(d => Path.GetFileName(d).Equals("lml", StringComparison.OrdinalIgnoreCase)); } catch { }
            Action<string, string> add = (dir, why) =>
            {
                if (dir == null || !Directory.Exists(dir) || res.Any(r => r.Dir.Equals(dir, StringComparison.OrdinalIgnoreCase))) return;
                var c = new LmlCandidate { Dir = dir, Why = why, IsLoadedByLml = canonical != null && dir.Equals(canonical, StringComparison.OrdinalIgnoreCase) };
                string mx = Directory.GetFiles(dir).FirstOrDefault(f => Path.GetFileName(f).Equals("mods.xml", StringComparison.OrdinalIgnoreCase));
                if (mx != null) { c.Score += 50; try { if (System.IO.File.ReadAllText(mx).Contains("<ModsManager")) c.Score += 50; } catch { } }
                try { c.Mods = Directory.GetDirectories(dir).Count(sd => System.IO.File.Exists(Path.Combine(sd, "install.xml")) || Directory.GetDirectories(sd).Any(x => System.IO.File.Exists(Path.Combine(x, "install.xml")))); } catch { }
                c.Score += Math.Min(40, c.Mods * 2);
                if (Path.GetFileName(dir).Equals("lml", StringComparison.OrdinalIgnoreCase)) c.Score += 20;
                if (c.IsLoadedByLml) c.Score += 100;
                if (c.Score > 0) res.Add(c);
            };
            if (!string.IsNullOrWhiteSpace(overrideDir)) add(overrideDir.Trim(), "set in Settings");
            add(canonical, "game folder\\lml");
            // breadth-first search below the game folder (skips the big data folders)
            var q = new Queue<KeyValuePair<string, int>>(); q.Enqueue(new KeyValuePair<string, int>(gameDir, 0));
            int visited = 0;
            while (q.Count > 0 && visited < 3000)
            {
                var cur = q.Dequeue(); visited++;
                string[] subs; try { subs = Directory.GetDirectories(cur.Key); } catch { continue; }
                foreach (var sd in subs)
                {
                    string n = Path.GetFileName(sd);
                    if (n.Equals("x64", StringComparison.OrdinalIgnoreCase) || n.Equals("Redistributables", StringComparison.OrdinalIgnoreCase)) continue;
                    bool lmlName = n.Equals("lml", StringComparison.OrdinalIgnoreCase);
                    bool hasMods = false; try { hasMods = Directory.GetFiles(sd, "mods.xml").Length > 0; } catch { }
                    if (lmlName || hasMods) add(sd, lmlName ? "folder named lml" : "contains mods.xml");
                    if (cur.Value < 3 && !lmlName) q.Enqueue(new KeyValuePair<string, int>(sd, cur.Value + 1));
                }
            }
            return res.OrderByDescending(r => r.Score).ToList();
        }

        public static bool ManagerRunning() { try { return System.Diagnostics.Process.GetProcessesByName("ModManager.UI").Length > 0; } catch { return false; } }
    }

    public static class GameLocator
    {
        public static bool IsGameDir(string d) { return !string.IsNullOrEmpty(d) && Directory.Exists(d) && System.IO.File.Exists(Path.Combine(d, "RDR2.exe")); }

        public static List<string> Candidates()
        {
            var res = new List<string>();
            Action<string> add = d => { if (IsGameDir(d) && !res.Contains(d, StringComparer.OrdinalIgnoreCase)) res.Add(d); };
            // 1) LML's own Mod Manager settings (if Sage sits next to / inside the ModManager folder)
            string exe = AppDomain.CurrentDomain.BaseDirectory;
            foreach (var ini in new[] { Path.Combine(exe, "modmanager.ini"), Path.Combine(exe, "..", "ModManager", "modmanager.ini"), Path.Combine(exe, "ModManager", "modmanager.ini") })
                if (System.IO.File.Exists(ini)) { var m = Regex.Match(System.IO.File.ReadAllText(ini), @"GameFolder\s*=\s*(.+)"); if (m.Success) add(m.Groups[1].Value.Trim()); }
            add(exe.TrimEnd('\\', '/')); add(Path.GetDirectoryName(exe.TrimEnd('\\', '/')));
            // 2) Steam libraries
            try
            {
                string steam = Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath") ?? Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
                if (steam != null)
                {
                    var libs = new List<string> { steam.Replace('/', '\\') };
                    string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                    if (System.IO.File.Exists(vdf)) foreach (Match m in Regex.Matches(System.IO.File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\"")) libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                    foreach (var l in libs) add(Path.Combine(l, "steamapps", "common", "Red Dead Redemption 2"));
                }
                add(Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 1174180", "InstallLocation"));
            }
            catch { }
            // 3) Rockstar launcher / Epic
            try { add(Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Rockstar Games\Red Dead Redemption 2", "InstallFolder")); } catch { }
            try
            {
                string epic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
                if (Directory.Exists(epic)) foreach (var f in Directory.GetFiles(epic, "*.item")) { var t = System.IO.File.ReadAllText(f); if (t.Contains("RDR2") || t.Contains("Red Dead Redemption 2")) { var m = Regex.Match(t, "\"InstallLocation\"\\s*:\\s*\"([^\"]+)\""); if (m.Success) add(m.Groups[1].Value.Replace(@"\\", @"\")); } }
            }
            catch { }
            // 4) common spots on every drive
            try { foreach (var d in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady)) foreach (var p in new[] { @"SteamLibrary\steamapps\common\Red Dead Redemption 2", @"Program Files\Rockstar Games\Red Dead Redemption 2", @"Games\Red Dead Redemption 2", @"Epic Games\RedDeadRedemption2" }) add(Path.Combine(d.RootDirectory.FullName, p)); } catch { }
            return res;
        }
        static string Reg(RegistryKey root, string path, string name) { using (var k = root.OpenSubKey(path)) return k == null ? null : k.GetValue(name) as string; }
    }

    public class SettingsDialog : Form
    {
        TextBox tbGame = new TextBox(), tbKey = new TextBox(), tbLml = new TextBox();
        NumericUpDown nuCache = new NumericUpDown { Minimum = 0, Maximum = 720, Width = 80 };
        NumericUpDown nuKeep = new NumericUpDown { Minimum = 0, Maximum = 1000, Width = 80 };
        ComboBox cbSkin = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        ComboBox cbHoot = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
        ComboBox cbStart = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        TrackBar tbVol = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 10, Width = 240, SmallChange = 5, LargeChange = 10 };
        Label lblVol = new Label { AutoSize = true };
        public bool SkinChanged;
        CheckBox cbAuto = C("Re-analyze automatically after every change"), cbReadme = C("Read bundled readme/txt files when looking for author instructions"),
            cbUpdates = C("Check for updates at start-up (Sage itself, and your mods on Nexus with an API key)"), cbShared = C("Use the shared load-order rules from GitHub (downloaded once a day)"),
            cbSound = C("Owl sounds (switching skins from the Sage box)"), cbFlight = C("The owl flies a loop over the window when Sage starts"), cbStartHoot = C("…and hoots when Sage starts"),
            cbWindow = C("Remember the window's size and position"), cbConfirm = C("Ask before Apply writes mods.xml (lists the changes)"),
            cbSign = C("Leave a note at the top of mods.xml saying Sage wrote it (version, date, changes, backup name)"), cbCompact = C("Compact list rows (more mods on screen; applies after a restart)"),
            cbTips = C("Show tooltips"), cbTint = C("Colour-coded mods tint the whole row (otherwise just a stripe)"), cbSageTips = C("Advisor: read #SAGE-TIP# posts from Sage's Nexus page");
        public Settings S;

        static CheckBox C(string t) { return new CheckBox { Text = t, AutoSize = true, Margin = new Padding(0, 4, 0, 4) }; }

        public SettingsDialog(Settings s)
        {
            S = s; Text = "Sage — Settings"; Font = Theme.UiFont; StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ClientSize = new Size(720, 580);
            var tabs = new DarkTabs { Dock = DockStyle.Fill };
            var tpGen = new TabPage("General"); var tpLook = new TabPage("Look and sound"); var tpBeh = new TabPage("Behaviour");
            foreach (var tp in new[] { tpGen, tpLook, tpBeh }) { tp.BackColor = Theme.Face; tp.ForeColor = Theme.Text; tp.Padding = new Padding(12); tabs.TabPages.Add(tp); }

            // ---- General
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 9, AutoSize = true };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            tbLml.Text = s.LmlManagerExe; tbLml.Dock = DockStyle.Fill;
            var browseLml = new RetroButton { Text = "Browse…", Dock = DockStyle.Fill };
            browseLml.Click += (a, b) => { using (var od = new OpenFileDialog { Filter = "LML Mod Manager|ModManager.UI.exe", Title = "Locate LML's ModManager.UI.exe" }) if (od.ShowDialog(this) == DialogResult.OK) tbLml.Text = od.FileName; };
            tbGame.Text = s.GameDir; tbGame.Dock = DockStyle.Fill; tbKey.Text = s.NexusKey; tbKey.Dock = DockStyle.Fill; tbKey.UseSystemPasswordChar = true;
            nuCache.Value = Math.Max(0, Math.Min(720, s.CacheHours));
            var browse = new RetroButton { Text = "Browse…", Dock = DockStyle.Fill };
            browse.Click += (a, b) =>
            {
                using (var fb = new FolderBrowserDialog { Description = "Pick the game folder — or any folder inside or above it (lml, ModManager, SteamLibrary…). Sage finds RDR2.exe.", SelectedPath = tbGame.Text })
                    if (fb.ShowDialog(this) == DialogResult.OK)
                    {
                        Cursor = Cursors.WaitCursor; var g = Lml.ResolveGameDir(fb.SelectedPath); Cursor = Cursors.Default;
                        if (g != null) tbGame.Text = g; else MessageBox.Show(this, "No RDR2.exe found in, above or below:\n" + fb.SelectedPath, "Game folder");
                    }
            };
            var detect = new RetroButton { Text = "Detect", Dock = DockStyle.Fill };
            detect.Click += (a, b) => { var c = GameLocator.Candidates(); if (c.Count > 0) tbGame.Text = c[0]; else MessageBox.Show(this, "No RDR2 install found automatically.", "Detect"); };
            var keyLink = new LinkLabel { Text = "Get a personal API key (nexusmods.com → Site preferences → API)", AutoSize = true };
            keyLink.LinkClicked += (a, b) => Open("https://www.nexusmods.com/users/myaccount?tab=api");
            var test = new RetroButton { Text = "Test key", Dock = DockStyle.Fill };
            test.Click += (a, b) =>
            {
                if (tbKey.Text.Trim().Length == 0) { MessageBox.Show(this, "Paste your key first.", "Nexus API key"); return; }
                test.Enabled = false; test.Text = "Testing…"; string key = tbKey.Text;
                System.Threading.Tasks.Task.Run(() => { string err; var who = Updates.ValidateNexusKey(new WebFetcher(Path.Combine(Path.GetTempPath(), "sage-keytest")), key, out err); return Tuple.Create(who, err); })
                    .ContinueWith(tk =>
                    {
                        test.Enabled = true; test.Text = "Test key";
                        if (IsDisposed) return;
                        var who = tk.Exception == null ? tk.Result.Item1 : null; var err = tk.Exception != null ? tk.Exception.GetBaseException().Message : tk.Result.Item2;
                        MessageBox.Show(this, who != null ? "The key works: it belongs to " + who + "." : "Nexus refused the key: " + err, "Nexus API key", MessageBoxButtons.OK, who != null ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
            };
            int r = 0;
            t.Controls.Add(L("Game folder"), 0, r); t.Controls.Add(tbGame, 1, r); t.Controls.Add(browse, 2, r++);
            t.Controls.Add(new Label(), 0, r); t.Controls.Add(new Label { Text = "The folder with RDR2.exe, vfs.asi and the lml folder.", AutoSize = true, ForeColor = Theme.Muted }, 1, r); t.Controls.Add(detect, 2, r++);
            t.Controls.Add(L("LML Mod Manager"), 0, r); t.Controls.Add(tbLml, 1, r); t.Controls.Add(browseLml, 2, r++);
            t.Controls.Add(L("Nexus API key"), 0, r); t.Controls.Add(tbKey, 1, r); t.Controls.Add(test, 2, r++);
            t.Controls.Add(new Label(), 0, r); t.Controls.Add(keyLink, 1, r++);
            t.Controls.Add(L("Web cache (hours)"), 0, r); t.Controls.Add(nuCache, 1, r++);
            t.Controls.Add(new Label(), 0, r); t.Controls.Add(new Label { Text = "How long fetched pages are reused. \"Check for updates\" always asks the sites again.", AutoSize = true, ForeColor = Theme.Muted }, 1, r++);
            tpGen.Controls.Add(t);

            // ---- Look and sound
            var lk = Flow();
            cbSkin.Items.AddRange(Theme.SkinNames); cbSkin.SelectedIndex = Math.Max(0, Array.IndexOf(Theme.SkinNames, Theme.SkinName));
            lk.Controls.Add(Row("Skin", cbSkin));
            cbHoot.Items.AddRange(Hoot.StyleNames); cbHoot.SelectedIndex = Math.Max(0, Array.IndexOf(Hoot.Styles, s.HootStyle));
            lk.Controls.Add(Row("Owl call", cbHoot));
            tbVol.Value = Math.Max(0, Math.Min(100, s.OwlVolume)); lblVol.Text = tbVol.Value + " %"; tbVol.ValueChanged += (a, b) => lblVol.Text = tbVol.Value + " %";
            var play = new RetroButton { Text = "Play", AutoSize = true };
            play.Click += (a, b) => { double v = Hoot.Volume; string st = Hoot.Style; Hoot.Volume = tbVol.Value / 100.0; Hoot.Style = Hoot.Styles[Math.Max(0, cbHoot.SelectedIndex)]; Hoot.Play(Theme.Flavor); Hoot.Volume = v; Hoot.Style = st; };
            var volRow = Row("Owl volume", tbVol); volRow.Controls.Add(lblVol); volRow.Controls.Add(play); lk.Controls.Add(volRow);
            cbSound.Checked = s.OwlSound; cbFlight.Checked = s.StartupFlight; cbStartHoot.Checked = s.StartupHoot; cbCompact.Checked = s.CompactRows; cbTips.Checked = s.ShowTooltips; cbTint.Checked = s.ColorRowsTint;
            foreach (var c in new[] { cbSound, cbFlight, cbStartHoot, cbTint, cbCompact, cbTips }) lk.Controls.Add(c);
            tpLook.Controls.Add(lk);

            // ---- Behaviour
            var bh = Flow();
            cbStart.Items.Add("(last used)"); cbStart.Items.AddRange(MainForm.TabNames); cbStart.SelectedItem = cbStart.Items.Contains(s.StartTab) ? s.StartTab : "Doctor";
            bh.Controls.Add(Row("Open on tab", cbStart));
            nuKeep.Value = Math.Max(0, Math.Min(1000, s.KeepBackups));
            var kr = Row("Keep Apply backups", nuKeep); kr.Controls.Add(new Label { Text = "(0 = keep all)", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(6, 6, 0, 0) }); bh.Controls.Add(kr);
            cbAuto.Checked = s.AutoAnalyze; cbReadme.Checked = s.ScanReadmes; cbUpdates.Checked = s.CheckUpdates; cbShared.Checked = s.SharedRules;
            cbWindow.Checked = s.RememberWindow; cbConfirm.Checked = s.ConfirmApply; cbSign.Checked = s.SignModsXml; cbSageTips.Checked = s.TipsScan;
            foreach (var c in new[] { cbConfirm, cbSign, cbAuto, cbWindow, cbUpdates, cbShared, cbReadme, cbSageTips }) bh.Controls.Add(c);
            tpBeh.Controls.Add(bh);

            var ok = new RetroButton { Text = "Save", DialogResult = DialogResult.OK, Width = 90, Primary = true }; var cancel = new RetroButton { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 90 };
            var bp = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(10, 6, 10, 6) };
            bp.Controls.Add(cancel); bp.Controls.Add(ok);
            Controls.Add(tabs); Controls.Add(bp); Controls.Add(new TabHeader("settings", "Settings", "Game folder, Nexus key, look, sounds and how Sage behaves."));
            AcceptButton = ok; CancelButton = cancel;
            Theme.Apply(this);
            FormClosing += (a, b) =>
            {
                if (DialogResult != DialogResult.OK) return;
                if (!GameLocator.IsGameDir(tbGame.Text)) { var g = Lml.ResolveGameDir(tbGame.Text); if (g != null) tbGame.Text = g; }
                if (!GameLocator.IsGameDir(tbGame.Text)) { MessageBox.Show(this, "No RDR2.exe found in, above or below that folder.", "Game folder"); b.Cancel = true; return; }
                SkinChanged = (string)cbSkin.SelectedItem != Theme.SkinName; S.Skin = (string)cbSkin.SelectedItem;
                S.GameDir = tbGame.Text.Trim(); S.LmlManagerExe = tbLml.Text.Trim(); S.NexusKey = tbKey.Text.Trim(); S.CacheHours = (int)nuCache.Value;
                S.AutoAnalyze = cbAuto.Checked; S.ScanReadmes = cbReadme.Checked; S.CheckUpdates = cbUpdates.Checked; S.SharedRules = cbShared.Checked;
                S.HootStyle = Hoot.Styles[Math.Max(0, cbHoot.SelectedIndex)]; S.OwlVolume = tbVol.Value; S.OwlSound = cbSound.Checked; S.StartupFlight = cbFlight.Checked; S.StartupHoot = cbStartHoot.Checked;
                S.CompactRows = cbCompact.Checked; S.ShowTooltips = cbTips.Checked; S.ColorRowsTint = cbTint.Checked;
                S.StartTab = (string)cbStart.SelectedItem ?? "Doctor"; S.KeepBackups = (int)nuKeep.Value; S.RememberWindow = cbWindow.Checked; S.ConfirmApply = cbConfirm.Checked; S.SignModsXml = cbSign.Checked; S.TipsScan = cbSageTips.Checked;
            };
        }

        static Label L(string t) { return new Label { Text = t, AutoSize = true, Anchor = AnchorStyles.Left }; }
        static FlowLayoutPanel Flow() { return new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true }; }
        static FlowLayoutPanel Row(string label, Control c)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 6) };
            p.Controls.Add(new Label { Text = label, Width = 130, Margin = new Padding(0, 6, 0, 0) }); c.Margin = new Padding(0, 2, 6, 0); p.Controls.Add(c);
            return p;
        }
        public static void Open(string url) { try { System.Diagnostics.Process.Start(url); } catch { } }
    }

    /// Simple multi-line input / list editors.
    public static class Prompt
    {
        public static string Text(IWin32Window owner, string title, string label, string value, bool multiline = false)
        {
            using (var f = new Form { Text = title, Font = Theme.UiFont, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ClientSize = new Size(560, multiline ? 300 : 130) })
            {
                var l = new Label { Text = label, Dock = DockStyle.Top, Height = 40, Padding = new Padding(10, 10, 10, 0) };
                var tb = new TextBox { Text = value ?? "", Dock = DockStyle.Fill, Multiline = multiline, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None };
                var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 10, 0) }; host.Controls.Add(tb);
                var ok = new RetroButton { Text = "OK", DialogResult = DialogResult.OK, Width = 90, Primary = true }; var cancel = new RetroButton { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 90 };
                var bp = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(10, 6, 10, 6) }; bp.Controls.Add(cancel); bp.Controls.Add(ok);
                f.Controls.Add(host); f.Controls.Add(l); f.Controls.Add(bp); if (!multiline) f.AcceptButton = ok; f.CancelButton = cancel;
                Dialogs.Dress(f, "tips", title, ""); Theme.Apply(f);
                return f.ShowDialog(owner) == DialogResult.OK ? tb.Text : null;
            }
        }
    }
}
