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
        public string File;

        public static Settings Load(string dataDir)
        {
            var s = new Settings { File = Path.Combine(dataDir, "settings.ini") };
            if (!System.IO.File.Exists(s.File)) return s;
            string[] lines;
            try { lines = System.IO.File.ReadAllLines(s.File); } catch { return s; }   // unreadable: start with defaults, never block start-up
            foreach (var line in lines)
            {
                int i = line.IndexOf('='); if (i <= 0) continue;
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
                }
            }
            return s;
        }
        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; Sage settings");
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
        ComboBox cbSkin = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        public bool SkinChanged;
        CheckBox cbAuto = new CheckBox { Text = "Re-analyze automatically after every change", AutoSize = true };
        CheckBox cbReadme = new CheckBox { Text = "Read bundled readme/txt files when looking for author instructions", AutoSize = true };
        CheckBox cbUpdates = new CheckBox { Text = "Check for updates (your mods on Nexus with an API key, and Sage itself)", AutoSize = true };
        CheckBox cbShared = new CheckBox { Text = "Use the shared load-order rules from GitHub (downloaded once a day)", AutoSize = true };
        public Settings S;

        public SettingsDialog(Settings s)
        {
            S = s; Text = "Sage addon — Settings"; Font = Theme.UiFont; StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ClientSize = new Size(680, 540);
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 3, RowCount = 11 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            tbLml.Text = s.LmlManagerExe; tbLml.Dock = DockStyle.Fill;
            var browseLml = new RetroButton { Text = "Browse…", Dock = DockStyle.Fill };
            browseLml.Click += (a, b) => { using (var od = new OpenFileDialog { Filter = "LML Mod Manager|ModManager.UI.exe", Title = "Locate LML's ModManager.UI.exe" }) if (od.ShowDialog(this) == DialogResult.OK) tbLml.Text = od.FileName; };
            tbGame.Text = s.GameDir; tbGame.Dock = DockStyle.Fill; tbKey.Text = s.NexusKey; tbKey.Dock = DockStyle.Fill; tbKey.UseSystemPasswordChar = true;
            nuCache.Value = Math.Max(0, Math.Min(720, s.CacheHours)); cbAuto.Checked = s.AutoAnalyze; cbReadme.Checked = s.ScanReadmes; cbUpdates.Checked = s.CheckUpdates; cbShared.Checked = s.SharedRules;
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
            t.Controls.Add(new Label { Text = "Game folder", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0); t.Controls.Add(tbGame, 1, 0); t.Controls.Add(browse, 2, 0);
            t.Controls.Add(new Label(), 0, 1); t.Controls.Add(new Label { Text = "The folder with RDR2.exe, vfs.asi and the lml folder.", AutoSize = true, ForeColor = Theme.Muted }, 1, 1); t.Controls.Add(detect, 2, 1);
            t.Controls.Add(new Label { Text = "LML Mod Manager", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2); t.Controls.Add(tbLml, 1, 2); t.Controls.Add(browseLml, 2, 2);
            t.Controls.Add(new Label { Text = "Nexus API key", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 3); t.Controls.Add(tbKey, 1, 3);
            t.Controls.Add(new Label(), 0, 4); t.Controls.Add(keyLink, 1, 4);
            t.Controls.Add(new Label { Text = "Web cache (hours)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 5); t.Controls.Add(nuCache, 1, 5);
            cbSkin.Items.AddRange(Theme.SkinNames); cbSkin.SelectedIndex = Math.Max(0, Array.IndexOf(Theme.SkinNames, Theme.SkinName));
            t.Controls.Add(new Label { Text = "Skin", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 6); t.Controls.Add(cbSkin, 1, 6);
            t.Controls.Add(cbAuto, 1, 7); t.Controls.Add(cbReadme, 1, 8); t.Controls.Add(cbUpdates, 1, 9); t.Controls.Add(cbShared, 1, 10);
            var ok = new RetroButton { Text = "Save", DialogResult = DialogResult.OK, Width = 90, Primary = true }; var cancel = new RetroButton { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 90 };
            var bp = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(10, 6, 10, 6) };
            bp.Controls.Add(cancel); bp.Controls.Add(ok);
            Controls.Add(t); Controls.Add(bp); Controls.Add(new TabHeader("settings", "Settings", "Game folder, LML, Nexus API key and look."));
            AcceptButton = ok; CancelButton = cancel;
            Theme.Apply(this);
            FormClosing += (a, b) =>
            {
                if (DialogResult != DialogResult.OK) return;
                if (!GameLocator.IsGameDir(tbGame.Text)) { var g = Lml.ResolveGameDir(tbGame.Text); if (g != null) tbGame.Text = g; }
                if (!GameLocator.IsGameDir(tbGame.Text)) { MessageBox.Show(this, "No RDR2.exe found in, above or below that folder.", "Game folder"); b.Cancel = true; return; }
                SkinChanged = (string)cbSkin.SelectedItem != Theme.SkinName; S.Skin = (string)cbSkin.SelectedItem;
                S.GameDir = tbGame.Text.Trim(); S.LmlManagerExe = tbLml.Text.Trim(); S.NexusKey = tbKey.Text.Trim(); S.CacheHours = (int)nuCache.Value; S.AutoAnalyze = cbAuto.Checked; S.ScanReadmes = cbReadme.Checked; S.CheckUpdates = cbUpdates.Checked; S.SharedRules = cbShared.Checked;
            };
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
                Theme.Apply(f);
                return f.ShowDialog(owner) == DialogResult.OK ? tb.Text : null;
            }
        }
    }
}
