using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LmlSage
{
    /// Comfort settings (window, start tab, sound, start-up flight), update checks and colour-coded mods.
    public partial class MainForm
    {
        // ------------------------------------------------------------------ settings that act on the window
        void ApplyQol()
        {
            Hoot.Volume = settings.OwlVolume / 100.0; Hoot.Style = settings.HootStyle;
            tipMain.Active = settings.ShowTooltips;
            BackupManager.KeepApply = settings.KeepBackups;
        }

        void RestoreWindow()
        {
            if (!settings.RememberWindow || string.IsNullOrEmpty(settings.WindowBounds)) return;
            var p = settings.WindowBounds.Split(',');
            int x, y, w, h;
            if (p.Length < 4 || !int.TryParse(p[0], out x) || !int.TryParse(p[1], out y) || !int.TryParse(p[2], out w) || !int.TryParse(p[3], out h)) return;
            var r = new Rectangle(x, y, Math.Max(MinimumSize.Width, w), Math.Max(MinimumSize.Height, h));
            // only where a screen still is (a monitor may have been unplugged)
            if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(r.X + 40, r.Y + 10, Math.Max(1, r.Width - 80), 40)))) return;
            StartPosition = FormStartPosition.Manual; Bounds = r;
            if (p.Length > 4 && p[4] == "1") WindowState = FormWindowState.Maximized;
        }

        void SaveWindowState()
        {
            try
            {
                if (settings.RememberWindow)
                {
                    var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                    settings.WindowBounds = r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (WindowState == FormWindowState.Maximized ? 1 : 0);
                }
                if (tabs != null && tabs.SelectedTab != null) settings.LastTab = TabBase(tabs.SelectedTab);
                settings.Save();
            }
            catch { }
        }

        static string TabBase(TabPage tp) { var t = tp.Text; int i = t.IndexOf(" ("); return i > 0 ? t.Substring(0, i) : t; }

        public static readonly string[] TabNames = { "Doctor", "Mod details", "Conflicts", "Graphics stack", "Advisor", "Plugins", "Keys", "Activity" };

        void SelectStartTab()
        {
            string want = settings.StartTab == "(last used)" ? settings.LastTab : settings.StartTab;
            if (string.IsNullOrEmpty(want)) return;
            foreach (TabPage tp in tabs.TabPages) if (TabBase(tp) == want) { tabs.SelectedTab = tp; break; }
            if (cbFindFilter != null && settings.DoctorFilter > 0 && settings.DoctorFilter < cbFindFilter.Items.Count) cbFindFilter.SelectedIndex = settings.DoctorFilter;
        }

        /// Where the owl lands: the Sage box in the toolbar (screen coordinates; asked again as she flies, the window may move).
        Point SageBoxPoint()
        {
            var r = logoItem != null ? logoItem.Bounds : new Rectangle(10, 10, 20, 20);
            return tools.PointToScreen(new Point(r.Left + 10, r.Top + r.Height / 2));
        }

        /// Caught her while she flew: she hoots and settles in the corner.
        void OwlCaught()
        {
            if (settings.OwlSound) Hoot.Play(Theme.Flavor);
            Log("You caught the owl: she's resting in the corner. Click her to send her back to the Sage box.");
        }

        /// The owl's loop over the window, landing on the Sage box, with a hoot.
        void StartupFlourish()
        {
            if (settings.StartupHoot && settings.OwlSound) Hoot.Play(Theme.Flavor);
            if (!settings.StartupFlight || WindowState == FormWindowState.Minimized) return;
            try
            {
                OwlFlight.Fly(this, SageBoxPoint, OwlCaught);
            }
            catch { }
        }

        // ------------------------------------------------------------------ update checks
        /// More → Check for updates: Sage itself (GitHub/Nexus) and, with an API key, your mods. No cache: asks the sites now.
        void CheckEverything()
        {
            stMid.Text = "Checking for updates…";
            var w = web;
            Task.Run(() => Updates.CheckSageFull(w, false)).ContinueWith(t =>
            {
                var r = t.Exception == null ? t.Result : new Updates.SageCheck { Error = t.Exception.GetBaseException().Message };
                string sage = r.Latest == null ? "Sage: couldn't find the latest version (" + r.Error + ")." :
                    r.Newer ? "Sage " + r.Latest + " is available (you have " + AppInfo.Version + ", found on " + r.Source + ")." : "Sage is up to date (" + AppInfo.Version + "; latest on " + r.Source + ": " + r.Latest + ").";
                Log(sage);
                bool mods = !string.IsNullOrWhiteSpace(settings.NexusKey) && store != null;
                var ask = r.Newer ? MessageBoxButtons.YesNo : MessageBoxButtons.OK;
                var res = MessageBox.Show(this, sage + (r.Newer ? "\n\nOpen the download page?" : "") +
                    (mods ? "\n\nYour mods are checked next (Nexus API)." : "\n\nMod updates need a Nexus API key (Settings)."), "Check for updates", ask, MessageBoxIcon.Information);
                if (r.Newer && res == DialogResult.Yes) SettingsDialog.Open(r.Url);
                if (mods) CheckModUpdates(false, true);
                else stMid.Text = "";
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // ------------------------------------------------------------------ colour-coded mods
        public class ColorRule { public string Pattern; public int Color; }
        public class ModColorData
        {
            public Dictionary<string, int> Tags = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public List<ColorRule> Rules = new List<ColorRule>();
            public string[] Labels = new string[ModPalette.Length];
        }

        public static readonly Color[] ModPalette =
        {
            Color.FromArgb(220, 70, 60), Color.FromArgb(236, 140, 40), Color.FromArgb(226, 200, 60), Color.FromArgb(90, 180, 80),
            Color.FromArgb(50, 170, 170), Color.FromArgb(70, 130, 220), Color.FromArgb(150, 100, 210), Color.FromArgb(220, 100, 170), Color.FromArgb(150, 150, 150)
        };
        public static readonly string[] ModPaletteNames = { "Red", "Orange", "Yellow", "Green", "Teal", "Blue", "Purple", "Pink", "Grey" };

        ModColorData modColors;
        string ModColorsPath { get { return Path.Combine(dataDir, "mod-colors.json"); } }

        ModColorData ModColors
        {
            get
            {
                if (modColors != null) return modColors;
                try
                {
                    if (File.Exists(ModColorsPath))
                    {
                        var d = new JavaScriptSerializer().Deserialize<ModColorData>(File.ReadAllText(ModColorsPath));
                        if (d != null)
                        {
                            d.Tags = new Dictionary<string, int>(d.Tags ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase);
                            d.Rules = d.Rules ?? new List<ColorRule>();
                            if (d.Labels == null || d.Labels.Length != ModPalette.Length) { var l = new string[ModPalette.Length]; if (d.Labels != null) Array.Copy(d.Labels, l, Math.Min(l.Length, d.Labels.Length)); d.Labels = l; }
                            modColors = d;
                        }
                    }
                }
                catch { }
                return modColors ?? (modColors = new ModColorData());
            }
        }

        void SaveModColors() { try { File.WriteAllText(ModColorsPath, new JavaScriptSerializer().Serialize(ModColors)); } catch (Exception ex) { Log("Couldn't save mod colours: " + ex.Message); } }

        /// -1 = no colour. A tag set on the mod wins over the name rules.
        int ColorOf(ModEntry m)
        {
            var d = ModColors; int c;
            if (d.Tags.TryGetValue(m.Folder, out c)) return c;
            foreach (var r in d.Rules)
                if (r.Color >= 0 && r.Color < ModPalette.Length && Matches(r.Pattern, m)) return r.Color;
            return -1;
        }

        static bool Matches(string pat, ModEntry m)
        {
            if (string.IsNullOrWhiteSpace(pat)) return false;
            string[] hay = { m.DisplayName ?? "", m.Folder ?? "", m.Info != null ? m.Info.Author ?? "" : "" };
            try
            {
                if (pat.StartsWith("re:")) { var rx = new Regex(pat.Substring(3), RegexOptions.IgnoreCase); return hay.Any(h => rx.IsMatch(h)); }
                if (pat.Contains("*") || pat.Contains("?")) { var rx = new Regex("^" + Regex.Escape(pat).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase); return hay.Any(h => rx.IsMatch(h)); }
            }
            catch { return false; }
            return hay.Any(h => h.IndexOf(pat, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        string ColorName(int c) { if (c < 0) return ""; var l = ModColors.Labels[c]; return string.IsNullOrWhiteSpace(l) ? ModPaletteNames[c] : l + " (" + ModPaletteNames[c].ToLowerInvariant() + ")"; }

        /// The row's background: the theme's, tinted with the mod's colour when that's switched on.
        Color ModRowBack(ModEntry m)
        {
            int c = ColorOf(m);
            return c >= 0 && settings.ColorRowsTint ? Theme.Blend(Theme.Panel, ModPalette[c], 0.16f) : Theme.Panel;
        }

        void PaintModColor(Graphics g, ListViewItem item, Rectangle cell)
        {
            var m = item.Tag as ModEntry; if (m == null) return;
            int c = ColorOf(m); if (c < 0) return;
            using (var b = new SolidBrush(ModPalette[c])) g.FillRectangle(b, cell.Left + 1, cell.Top + 2, 5, cell.Height - 4);
        }

        ToolStripMenuItem ColorMenu(List<ModEntry> sel)
        {
            var root = new ToolStripMenuItem("Colour tag") { ForeColor = Theme.Text };
            for (int i = 0; i < ModPalette.Length; i++)
            {
                int ci = i;
                var bmp = new Bitmap(14, 14); using (var g = Graphics.FromImage(bmp)) { g.Clear(ModPalette[i]); g.DrawRectangle(Pens.Black, 0, 0, 13, 13); }
                var it = new ToolStripMenuItem(ColorName(i), bmp, (s, e) => { foreach (var m in sel) ModColors.Tags[m.Folder] = ci; SaveModColors(); FillMods(); }) { ForeColor = Theme.Text };
                if (sel.Count == 1 && ModColors.Tags.ContainsKey(sel[0].Folder) && ModColors.Tags[sel[0].Folder] == i) it.Checked = true;
                root.DropDownItems.Add(it);
            }
            root.DropDownItems.Add(new ToolStripSeparator());
            root.DropDownItems.Add(new ToolStripMenuItem("No tag (rules decide)", null, (s, e) => { foreach (var m in sel) ModColors.Tags.Remove(m.Folder); SaveModColors(); FillMods(); }) { ForeColor = Theme.Text });
            root.DropDownItems.Add(new ToolStripMenuItem("Colour rules and names…", null, (s, e) => EditColorRules()) { ForeColor = Theme.Text });
            root.DropDownItems.Add(new ToolStripMenuItem("Tint whole rows", null, (s, e) => { settings.ColorRowsTint = !settings.ColorRowsTint; SaveSettingsQuiet(); FillMods(); }) { ForeColor = Theme.Text, Checked = settings.ColorRowsTint });
            return root;
        }

        /// The Colour button under the mod list: the same menu as right-click → Colour tag.
        void ShowColourMenu(Control under)
        {
            var sel = SelectedMods();
            var cm = new ContextMenuStrip { Renderer = Theme.Renderer(), Font = Theme.UiFont, BackColor = Theme.Panel };
            if (sel.Count == 0)
            {
                cm.Items.Add(new ToolStripMenuItem("Select one or more mods first, then pick a colour") { Enabled = false, ForeColor = Theme.Muted });
                cm.Items.Add(new ToolStripMenuItem("Colour rules and names…", null, (s, e) => EditColorRules()) { ForeColor = Theme.Text });
            }
            else foreach (var it in ColorMenu(sel).DropDownItems.Cast<ToolStripItem>().ToList()) cm.Items.Add(it);
            cm.Show(under, new Point(0, -cm.GetPreferredSize(Size.Empty).Height));
        }

        /// Name each colour (Graphics, Weapons…) and colour mods automatically by name, folder or author.
        void EditColorRules()
        {
            var d = ModColors;
            using (var f = new Form { Text = "Mod colours", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(640, 520), Font = Theme.UiFont, MinimizeBox = false, Padding = new Padding(12) })
            {
                var intro = new Label { Dock = DockStyle.Top, Height = 54, UseMnemonic = false, Text = "Give each colour a meaning, then add rules that colour mods automatically. A rule is text found in the mod's name, folder or author; * and ? are wildcards; start with re: for a regular expression. A tag set by hand (right-click a mod) wins over the rules. Search the list with #name, e.g. #graphics." };
                var names = new TableLayoutPanel { Dock = DockStyle.Top, Height = 120, ColumnCount = 6 };
                var tbs = new TextBox[ModPalette.Length];
                for (int i = 0; i < ModPalette.Length; i++)
                {
                    var sw = new Panel { Width = 16, Height = 16, BackColor = ModPalette[i], Margin = new Padding(4, 6, 2, 0) };
                    tbs[i] = new TextBox { Width = 150, Text = d.Labels[i] ?? "", Margin = new Padding(0, 3, 10, 0) };
                    names.Controls.Add(sw); names.Controls.Add(tbs[i]);
                }
                var lv = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
                Theme.DarkList(lv); lv.Columns.Add("Text, wildcard or re:regex", 360); lv.Columns.Add("Colour", 200);
                Action fill = () => { lv.Items.Clear(); foreach (var r in d.Rules) lv.Items.Add(new ListViewItem(new[] { r.Pattern, r.Color >= 0 && r.Color < ModPalette.Length ? ModPaletteNames[r.Color] : "?" }) { Tag = r, ForeColor = r.Color >= 0 && r.Color < ModPalette.Length ? ModPalette[r.Color] : Theme.Text }); };
                fill();
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 6, 0, 0) };
                var tbPat = new TextBox { Width = 220, Margin = new Padding(0, 3, 6, 0) };
                var cbCol = new ComboBox { Width = 110, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 6, 0) }; cbCol.Items.AddRange(ModPaletteNames); cbCol.SelectedIndex = 0;
                var add = new RetroButton { Text = "Add rule", AutoSize = true }; add.Click += (s, e) => { if (tbPat.Text.Trim().Length == 0) return; d.Rules.Add(new ColorRule { Pattern = tbPat.Text.Trim(), Color = cbCol.SelectedIndex }); tbPat.Clear(); fill(); };
                var del = new RetroButton { Text = "Remove", AutoSize = true }; del.Click += (s, e) => { if (lv.SelectedItems.Count > 0) { d.Rules.Remove((ColorRule)lv.SelectedItems[0].Tag); fill(); } };
                var up = new RetroButton { Text = "▲", AutoSize = true }; up.Click += (s, e) => { if (lv.SelectedItems.Count == 0) return; var r = (ColorRule)lv.SelectedItems[0].Tag; int i = d.Rules.IndexOf(r); if (i > 0) { d.Rules.RemoveAt(i); d.Rules.Insert(i - 1, r); fill(); lv.Items[i - 1].Selected = true; } };
                var ok = new RetroButton { Text = "Save", AutoSize = true, Primary = true, Margin = new Padding(20, 0, 0, 0) }; ok.Click += (s, e) => { f.DialogResult = DialogResult.OK; f.Close(); };
                bar.Controls.AddRange(new Control[] { tbPat, cbCol, add, del, up, ok });
                var note = new Label { Dock = DockStyle.Bottom, Height = 22, ForeColor = Theme.Muted, Text = "Rules are tried top to bottom; the first match colours the mod." };
                f.Controls.Add(Theme.Sunk(lv)); f.Controls.Add(names); f.Controls.Add(intro); f.Controls.Add(note); f.Controls.Add(bar);
                Dialogs.Dress(f, "details", "Mod colours", "Name your colours and let rules paint the mod list for you."); Theme.Apply(f);
                if (f.ShowDialog(this) != DialogResult.OK) { modColors = null; return; }
                for (int i = 0; i < ModPalette.Length; i++) d.Labels[i] = tbs[i].Text.Trim().Length > 0 ? tbs[i].Text.Trim() : null;
                SaveModColors(); FillMods();
            }
        }

        /// "#graphics" or "#red" in the search box: mods with that colour.
        bool ColorSearch(string q, ModEntry m, out bool match)
        {
            match = false;
            if (!q.StartsWith("#") || q.Length < 2) return false;
            string w = q.Substring(1).Trim();
            int c = ColorOf(m);
            match = c >= 0 && (ModPaletteNames[c].StartsWith(w, StringComparison.OrdinalIgnoreCase) || (ModColors.Labels[c] ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            return true;
        }
    
        // ------------------------------------------------------------------ Apply
        bool ApplyClicked()
        {
            if (store == null) return false;
            if (settings.ConfirmApply && dirty && pendingChanges.Count > 0)
            {
                var r = MessageBox.Show(this, "Write these changes to lml\\mods.xml?\n\n" + string.Join("\n", pendingChanges.Take(20)) + (pendingChanges.Count > 20 ? "\n… and " + (pendingChanges.Count - 20) + " more" : "") +
                    "\n\nA verified backup is made first. (You can turn this question off in Settings → Behaviour.)", "Apply", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                if (r != DialogResult.OK) return false;
            }
            return SaveOrder();
        }

        /// The note Sage leaves at the top of mods.xml (an XML comment; LML ignores it). Replaced on every Apply.
        string Signature(string backupFile)
        {
            int on = store.Mods.Count(m => m.Enabled);
            var lines = new List<string>
            {
                "Written by Sage " + AppInfo.Version + " (build " + AppInfo.Build + "), the Lenny's Mod Loader companion - " + Updates.NexusPage,
                "When: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  |  " + store.Mods.Count + " mods, " + on + " enabled" + (store.Mods.Any(m => m.Overwrite) ? ", " + store.Mods.Count(m => m.Overwrite) + " with Overwrite" : ""),
                "Previous file kept as: " + (backupFile != null ? Path.GetFileName(backupFile) : "(no backup)") + " in Sage's backups (Sage > Backups to restore it)",
            };
            if (pendingChanges.Count > 0)
            {
                lines.Add("Changes in this Apply:");
                foreach (var c in pendingChanges.Take(12)) lines.Add("  - " + c);
                if (pendingChanges.Count > 12) lines.Add("  ... and " + (pendingChanges.Count - 12) + " more (see the backup's note)");
            }
            if (analysis != null) lines.Add("Doctor before this Apply: " + analysis.Count(Severity.Critical) + " critical, " + analysis.Count(Severity.High) + " high, " + analysis.Count(Severity.Medium) + " medium");
            if (gameBuild != null) lines.Add("Game build: " + gameBuild);
            lines.Add("LML ignores this comment; LML's Mod Manager drops it when it saves the list itself.");
            return LmlStore.CommentSafe(string.Join("\n", lines));
        }
    
    
        string IgnoredUpdatesPath { get { return Path.Combine(dataDir, "updates-ignore.txt"); } }

        /// "My copy is current": this mod's flagged Nexus version (and anything older) won't be reported again.
        void MarkUpToDate(string folder, string version)
        {
            var d = Updates.LoadIgnored(IgnoredUpdatesPath); d[folder] = version ?? ""; Updates.SaveIgnored(IgnoredUpdatesPath, d);
            modUpdates.RemoveAll(u => u.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase));
            if (backups != null) try { Updates.Save(Path.Combine(backups.Root, "updates.txt"), modUpdates, 0); } catch { }
            Log("Marked " + folder + " as up to date (Nexus says " + version + ")");
            AddSessionFindings(); FillFindings(); FillMods();
        }
    
        // ------------------------------------------------------------------ Sage Watcher
        void WatcherDialog()
        {
            if (store == null) { MessageBox.Show(this, "Open a game folder first.", "Sage Watcher"); return; }
            string g = store.GameDir;
            using (var f = new Form { Text = "Sage Watcher", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(760, 560), Font = Theme.UiFont, MinimizeBox = false, Padding = new Padding(12) })
            {
                var head = new TabHeader("watcher", "Sage Watcher", "A small plugin that records what happens while you play, so Sage can tell you what went wrong. Off unless you turn it on.");
                var rt = MkRich();
                Action show = () =>
                {
                    rt.Clear();
                    bool on = Watcher.Installed(g);
                    AppendRt(rt, on ? "ON — SageWatcher.asi is in the game folder.\n" : "OFF\n", Theme.UiBold, on ? Theme.Good : Theme.Muted);
                    AppendRt(rt, "\nWhen it's on, a little owl idles at the top of the screen next to \"Sage " + AppInfo.Version + " (build " + AppInfo.Build + ") - Watcher collecting debug data\" (change that below), and it writes SageWatcher.log next to RDR2.exe: frame rate and the worst frame every 30 s, memory, where you are and the in-game time, long hitches, hangs, serious errors with the plugin they came from, crashes (which module crashed), and whether the game closed normally. It needs ScriptHookRDR2. It never changes anything in the game; turn it off when you're done (it costs a little performance).\n", Theme.UiFont, Theme.Text);
                    var ss = Watcher.Read(g);
                    if (ss.Count > 0)
                    {
                        AppendRt(rt, "\nSessions logged: " + ss.Count + "\n", Theme.UiBold, Theme.Text);
                        foreach (var s in ss.AsEnumerable().Reverse().Take(6))
                            AppendRt(rt, "  " + s.Start.ToString("yyyy-MM-dd HH:mm") + "  " + (int)s.Length.TotalMinutes + " min  " + (s.Fps.Count > 0 ? s.Fps.Average().ToString("0") + " fps  " : "") + (s.Crashed ? "CRASHED: " + s.Crashes[0] : s.Exited ? "closed normally" : "no clean exit") + (s.Exceptions.Count > 0 ? "  · " + s.Exceptions.Count + " errors" : "") + (s.Hitches.Count > 0 ? "  · " + s.Hitches.Count + " hitches" : "") + "\n", Theme.Mono, s.Crashed ? Theme.Bad : Theme.Text);
                        AppendRt(rt, "\nThe Doctor reads this log on every analysis.\n", Theme.UiFont, Theme.Muted);
                    }
                };
                show();
                // the overlay: text + idling owl (default), minimal owl, fade away, or nothing
                var ov = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 70, WrapContents = true, Padding = new Padding(0, 8, 0, 0) };
                var cbMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360, Margin = new Padding(0, 2, 10, 0) }; cbMode.Items.AddRange(Watcher.ModeNames);
                cbMode.SelectedIndex = Math.Max(0, Array.IndexOf(Watcher.Modes, settings.WatcherOverlay));
                var nuFade = new NumericUpDown { Minimum = 1, Maximum = 600, Width = 60, Value = Math.Max(1, Math.Min(600, settings.WatcherFade)), Margin = new Padding(0, 2, 4, 0) };
                var cbRight = new CheckBox { Text = "Top-right corner", AutoSize = true, Checked = settings.WatcherRight, Margin = new Padding(10, 5, 0, 0) };
                Action saveOv = () =>
                {
                    settings.WatcherOverlay = Watcher.Modes[Math.Max(0, cbMode.SelectedIndex)]; settings.WatcherFade = (int)nuFade.Value; settings.WatcherRight = cbRight.Checked; SaveSettingsQuiet();
                    if (Watcher.Installed(g)) Watcher.WriteIni(g, settings.WatcherOverlay, settings.WatcherFade, settings.WatcherRight);
                    nuFade.Enabled = cbMode.SelectedIndex == 2;
                };
                cbMode.SelectedIndexChanged += (s, e) => saveOv(); nuFade.ValueChanged += (s, e) => saveOv(); cbRight.CheckedChanged += (s, e) => saveOv();
                nuFade.Enabled = cbMode.SelectedIndex == 2;
                ov.Controls.Add(new Label { Text = "On screen:", AutoSize = true, Margin = new Padding(0, 6, 6, 0) }); ov.Controls.Add(cbMode);
                ov.Controls.Add(new Label { Text = "fade after", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }); ov.Controls.Add(nuFade); ov.Controls.Add(new Label { Text = "s", AutoSize = true, Margin = new Padding(0, 6, 0, 0) });
                ov.Controls.Add(cbRight);
                ov.Controls.Add(new Label { Text = "Changes reach the game within 5 seconds, even while you play.", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 6, 0, 0) });
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 6, 0, 0) };
                var toggle = new RetroButton { Text = Watcher.Installed(g) ? "Turn it off" : "Turn it on", AutoSize = true, Primary = true, Margin = new Padding(0, 0, 6, 0) };
                toggle.Click += (s, e) =>
                {
                    bool on = Watcher.Installed(g);
                    var err = on ? Watcher.Remove(g) : Watcher.Install(g);
                    if (err != null) { MessageBox.Show(f, (on ? "Couldn't turn it off: " : "Couldn't turn it on: ") + err, "Sage Watcher"); return; }
                    if (!on) Watcher.WriteIni(g, settings.WatcherOverlay, settings.WatcherFade, settings.WatcherRight);
                    settings.Watcher = !on; SaveSettingsQuiet();
                    Log(on ? "Sage Watcher turned off (SageWatcher.asi removed)" : "Sage Watcher turned on (SageWatcher.asi added next to RDR2.exe)");
                    toggle.Text = !on ? "Turn it off" : "Turn it on"; show();
                    plugins = Plugins.Scan(g); FillPlugins();
                };
                var open = new RetroButton { Text = "Open the log", AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
                open.Click += (s, e) => { if (File.Exists(Watcher.LogPath(g))) OpenPath(Watcher.LogPath(g)); else MessageBox.Show(f, "No log yet: turn it on and play a while.", "Sage Watcher"); };
                var clear = new RetroButton { Text = "Clear the log", AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
                clear.Click += (s, e) => { try { if (File.Exists(Watcher.LogPath(g))) File.Delete(Watcher.LogPath(g)); } catch (Exception ex) { MessageBox.Show(f, ex.Message, "Sage Watcher"); } show(); };
                var close = new RetroButton { Text = "Close", AutoSize = true }; close.Click += (s, e) => f.Close();
                bar.Controls.AddRange(new Control[] { toggle, open, clear, close });
                f.Controls.Add(Theme.Sunk(rt)); f.Controls.Add(head); f.Controls.Add(ov); f.Controls.Add(bar);
                Theme.Apply(f); f.CancelButton = close;
                f.ShowDialog(this);
            }
            UpdateWatcherButton();
            Analyze();
        }
    }
}
