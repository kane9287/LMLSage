using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LmlSage
{
    /// Ways around Sage: Find anything (Ctrl+K), help for every tab (F1 or the "?" in its header), First steps,
    /// the keyboard shortcuts, and a filled-in GitHub issue to ask for help.
    public partial class MainForm
    {
        const string GuideUrl = "https://github.com/rams95blue/LMLSage/blob/main/docs/USER_GUIDE.md";

        ToolStripDropDownButton BuildHelpMenu()
        {
            var help = new ToolStripDropDownButton(Theme.Caps("Help")) { ShowDropDownArrow = true, ToolTipText = "Find anything, help for this tab, first steps, shortcuts, ask for help" };
            help.DropDownItems.Add("Find anything…   Ctrl+K", null, (s, e) => ShowPalette());
            help.DropDownItems.Add("What's on this tab?   F1", null, (s, e) => ShowTabHelp(tabs.SelectedTab));
            help.DropDownItems.Add("First steps…", null, (s, e) => ShowFirstSteps());
            help.DropDownItems.Add("Keyboard shortcuts…   Ctrl+/", null, (s, e) => ShowShortcuts());
            help.DropDownItems.Add(new ToolStripSeparator());
            help.DropDownItems.Add("User guide (online)", null, (s, e) => SettingsDialog.Open(GuideUrl));
            help.DropDownItems.Add("Ask for help or report a problem (GitHub)…", null, (s, e) => ReportProblem());
            help.DropDownItems.Add("Community tips and your advice…", null, (s, e) => { tabs.SelectedTab = tpAdvisor; ManageAdvice(); });
            help.DropDownItems.Add("Sage's Nexus page", null, (s, e) => SettingsDialog.Open(Updates.NexusPage));
            foreach (ToolStripItem i in help.DropDownItems) i.ForeColor = Theme.Text;
            ThemeMenu(help);
            return help;
        }

        /// F1, Ctrl+K, Ctrl+/ — handled before any control sees them.
        bool HelpKeys(Keys keyData)
        {
            if (keyData == Keys.F1) { ShowTabHelp(tabs.SelectedTab); return true; }
            if (keyData == (Keys.Control | Keys.K) || keyData == (Keys.Control | Keys.Shift | Keys.P)) { ShowPalette(); return true; }
            if (keyData == (Keys.Control | Keys.OemQuestion) || keyData == (Keys.Control | Keys.Divide)) { ShowShortcuts(); return true; }
            return false;
        }

        // ------------------------------------------------------------------ Find anything
        void ShowPalette()
        {
            var items = new List<PaletteItem>();
            Func<string, Image> icon = t => { try { var im = Theme.OwlArt(t); return im; } catch { return null; } };
            Action<ToolStripItemCollection, string> walk = null;
            walk = (col, where) =>
            {
                foreach (ToolStripItem it in col)
                {
                    if (it is ToolStripSeparator || !it.Available && !(it.Owner is ToolStripDropDown)) continue;
                    string text = (it.Text ?? "").Split(new[] { "   " }, StringSplitOptions.None)[0].Replace("&", "").Trim();
                    if (text.Length == 0 || text == "(loading)") continue;
                    var dd = it as ToolStripDropDownItem;
                    if (dd != null && dd.DropDownItems.Count > 0 && !(dd.DropDownItems.Count == 1 && dd.DropDownItems[0].Text == "(loading)"))
                    { walk(dd.DropDownItems, (where.Length > 0 ? where + " → " : "") + Pretty(text)); continue; }
                    if (dd != null && dd.DropDownItems.Count > 0) continue;   // filled when opened (profiles, categories)
                    if (it == logoItem) continue;
                    var target = it;
                    items.Add(new PaletteItem { Text = Pretty(text), Where = where.Length > 0 ? where : (it.ToolTipText ?? "Toolbar").Split('\n')[0], Kind = "Action", Icon = it.Image, Run = () => { if (target.Enabled) target.PerformClick(); else MessageBox.Show(this, "\"" + Pretty(text) + "\" isn't available right now (load a game folder first?).", "Find anything"); } });
                }
            };
            walk(tools.Items, "");
            var tabOwl = new Dictionary<TabPage, string> { { tpDoctor, "doctor" }, { tpDetails, "details" }, { tpConf, "conflicts" }, { tpGfx, "graphics" }, { tpAdvisor, "advisor" }, { tpPlugins, "plugins" }, { tpKeys, "keys" }, { tpLog, "activity" } };
            foreach (TabPage tp in tabs.TabPages)
            {
                var page = tp; string owl; tabOwl.TryGetValue(tp, out owl);
                TabHeader h; headers.TryGetValue(tp, out h);
                items.Add(new PaletteItem { Text = "Go to " + tp.Text, Where = h != null ? h.Sub : "", Kind = "Tab", Icon = owl != null ? icon(owl) : null, Run = () => tabs.SelectedTab = page });
                items.Add(new PaletteItem { Text = "Help: " + StripCount(tp.Text), Where = "What this tab shows and what to do there", Kind = "Help", Icon = icon("tips"), Run = () => ShowTabHelp(page) });
            }
            items.Add(new PaletteItem { Text = "First steps", Where = "What to do first, with buttons", Kind = "Help", Icon = icon("tips"), Run = ShowFirstSteps });
            items.Add(new PaletteItem { Text = "Keyboard shortcuts", Where = "Ctrl+/", Kind = "Help", Icon = icon("tips"), Run = ShowShortcuts });
            items.Add(new PaletteItem { Text = "Ask for help or report a problem", Where = "Opens a filled-in GitHub issue", Kind = "Help", Icon = icon("tips"), Run = ReportProblem });
            items.Add(new PaletteItem { Text = "User guide", Where = "Online, on GitHub", Kind = "Help", Icon = icon("tips"), Run = () => SettingsDialog.Open(GuideUrl) });
            items.Add(new PaletteItem { Text = "Replay the owl's flight", Where = "Catch her as she flies!", Kind = "Action", Icon = icon("tips"), Run = () => { OwlFlight.Fly(this, SageBoxPoint, OwlCaught); if (settings.OwlSound) Hoot.Play(Theme.Flavor); } });
            foreach (var sk in Theme.Skins) { var n = sk.Name; items.Add(new PaletteItem { Text = "Skin: " + n, Where = "Switch the look", Kind = "Action", Run = () => SwitchSkin(n, true) }); }
            if (store != null)
                for (int i = 0; i < store.Mods.Count; i++)
                {
                    var m = store.Mods[i];
                    items.Add(new PaletteItem { Text = m.DisplayName, Where = "#" + (i + 1) + (m.Enabled ? "" : " · off") + (m.Folder != m.DisplayName ? " · " + m.Folder : ""), Kind = "Mod", Run = () => { SelectMod(m); if (tabs.SelectedTab != tpDetails && tabs.SelectedTab != tpDoctor) tabs.SelectedTab = tpDetails; } });
                }
            var prev = ActiveControl;
            using (var p = new PaletteForm(items, this))
            {
                p.ShowDialog(this);
                Activate(); if (prev != null && !prev.IsDisposed && prev.CanFocus) prev.Focus();   // the keyboard goes back where it was
                if (p.Picked != null) Safe("Find anything: " + p.Picked.Text, () => p.Picked.Run());
            }
        }

        static string Pretty(string s) { return s.Length > 0 && s.ToUpperInvariant() == s && s.Any(char.IsLetter) ? s.Substring(0, 1) + s.Substring(1).ToLowerInvariant() : s; }
        static string StripCount(string tab) { int p = tab.IndexOf(" ("); return p > 0 ? tab.Substring(0, p) : tab; }

        // ------------------------------------------------------------------ help for each tab
        static readonly Dictionary<string, string[]> TabHelp = new Dictionary<string, string[]>
        {
            { "Doctor", new[] { "doctor", "What Sage found wrong in your setup, the worst first.",
                "Each line is a finding: a mod overriding another, a broken file, a graphics mix-up, a crash clue. Click one to read what it means and what to do; the buttons under the text fix it (Sage shows what will change and backs up first).\n\n" +
                "Start with CRITICAL and HIGH. MEDIUM and LOW are worth a look but rarely break the game.\n\n" +
                "Not a problem for you? Right-click a finding → Mute, and it stays quiet.\n\n" +
                "In a hurry? Wise fix (toolbar) applies every fix Sage is sure about, after a full backup.", "doctor" } },
            { "Mod details", new[] { "details", "Everything about the mod you select in the list.",
                "Every file the mod installs, which of them the game actually uses (won) and which another mod overrides (lost), plus its readme notes, version and links.\n\n" +
                "Click another mod's name to jump to it. Right-click a mod in the list for colour tags, notes, its Nexus page and more.", "getting-around" } },
            { "Conflicts", new[] { "conflicts", "Game files that more than one mod changes.",
                "For each shared file: every mod that ships it, and the one whose copy wins (the lowest in the load order). Whole-file conflicts on XML can often be merged (Troubleshoot → Merge duplicate XML files).\n\n" +
                "To pick a different winner, move the mod you want lower in the list.", "doctor" } },
            { "Graphics stack", new[] { "graphics", "Every graphics-related file and whose copy the game uses.",
                "Lighting, weather, timecycle and visual settings files, grouped, so you can see when two graphics mods are mixed (half of one, half of the other) — a common cause of odd skies and flickering.", "doctor" } },
            { "Advisor", new[] { "advisor", "Load-order advice from mod authors and the community.",
                "Rules like \"A must be below B\", collected from mod pages, readmes, the shared rule list and #SAGE-TIP# community tips. VIOLATED means your order breaks it.\n\n" +
                "Tick the rules you trust; Preview reorder shows what would move, Apply reorder does it. Add advice… writes your own; Community tips reads the tips other players shared.", "advisor" } },
            { "Plugins", new[] { "plugins", "Script plugins (.asi) next to the game.",
                "Turn plugins off and on safely, see what each needs (ScriptHookRDR2, .NET, other DLLs), which ones clash (same hotkey, same feature) and which are 32-bit or broken. Profiles save and restore a set of plugins.", "plugins-tab" } },
            { "Keys", new[] { "keys", "Every mod hotkey on one keyboard.",
                "Keys used by your mods are coloured; red means a clash (two mods, or a mod and the game). Click a key to see who uses it; double-click a row to change it with the wizard — Sage writes only that value, in the file's own notation, with a backup.\n\n" +
                "Sage reads INI, JSON and XML settings, plus plugins' hard-coded keys when it can. A key that's missing may be built into a plugin's code; tell us on GitHub so Sage learns it.", "keys-tab" } },
            { "Activity", new[] { "activity", "What Sage did this session.",
                "Every load, analysis, change, backup and web check, with times. Useful when you ask for help: copy it into your report.", "getting-around" } },
        };

        void ShowTabHelp(TabPage tp)
        {
            if (tp == null) return;
            string name = StripCount(tp.Text);
            string[] h; if (!TabHelp.TryGetValue(name, out h)) h = new[] { "tips", name, "", "" };
            using (var f = new Form { Text = "Help — " + name, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(620, 360), Font = Theme.UiFont, BackColor = Theme.Face, ShowIcon = false, MinimizeBox = false, MaximizeBox = false, FormBorderStyle = FormBorderStyle.FixedDialog, Padding = new Padding(14) })
            {
                var hdr = new TabHeader(h[0], name, h[1]);
                var body = new Label { Dock = DockStyle.Fill, Text = h[2], UseMnemonic = false, Padding = new Padding(0, 10, 0, 0) };
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Face };
                var close = new RetroButton { Text = "Close", AutoSize = true, Primary = true }; close.Click += (s, e) => f.Close();
                var guide = new RetroButton { Text = "More in the user guide", AutoSize = true, Margin = new Padding(0, 0, 8, 0) }; guide.Click += (s, e) => SettingsDialog.Open(GuideUrl + (h[3].Length > 0 ? "#" + h[3] : ""));
                var find = new RetroButton { Text = "Find anything…", AutoSize = true, Margin = new Padding(0, 0, 8, 0) }; find.Click += (s, e) => { f.Close(); BeginInvoke(new Action(ShowPalette)); };
                bar.Controls.Add(close); bar.Controls.Add(guide); bar.Controls.Add(find);
                f.Controls.Add(body); f.Controls.Add(bar); f.Controls.Add(hdr);
                f.AcceptButton = close; f.CancelButton = close;
                Theme.Apply(f);
                f.ShowDialog(this);
            }
        }

        /// Sage's MIT License (embedded in the exe, so it travels with every copy) and where the rest comes from.
        void ShowLicense()
        {
            string text = "";
            try { using (var st = typeof(MainForm).Assembly.GetManifestResourceStream("LICENSE.txt")) if (st != null) using (var r = new StreamReader(st)) text = r.ReadToEnd(); } catch { }
            TextReport("License", rt =>
            {
                AppendRt(rt, text.Length > 0 ? text : "MIT License — https://github.com/rams95blue/LMLSage/blob/main/LICENSE", Theme.Mono, Theme.Text);
                AppendRt(rt, "\nNot covered by this license: the game-control and native names Sage looks up (from femga/rdr3_discoveries and alloc8or/rdr3-nativedb-data). See https://github.com/rams95blue/LMLSage/blob/main/THIRD_PARTY_NOTICES.md", Theme.UiFont, Theme.Muted);
            }, new string[0]);
        }

        // ------------------------------------------------------------------ keyboard shortcuts
        void ShowShortcuts()
        {
            var rows = new[]
            {
                new[] { "Ctrl+K", "Find anything: actions, tabs, mods, help" },
                new[] { "F1", "What's on this tab" },
                new[] { "Ctrl+/", "This list" },
                new[] { "Ctrl+S", "Apply: write the load order to mods.xml (backed up first)" },
                new[] { "F5", "Reload everything from disk" },
                new[] { "Ctrl+Z  ·  Ctrl+Y", "Undo · redo a change to the list" },
                new[] { "Ctrl+F", "Filter the mod list" },
                new[] { "Ctrl+Shift+F", "Which mod provides this file?" },
                new[] { "Ctrl+↑  ·  Ctrl+↓  (or Alt)", "Move the selected mods up · down one place" },
                new[] { "Ctrl+Shift+↑  ·  Ctrl+Shift+↓", "Move them to the top · bottom" },
                new[] { "Ctrl+Home  ·  Ctrl+End", "Move them to the top · bottom" },
                new[] { "Ctrl+G", "Move them to a position number" },
                new[] { "Space", "Turn the selected mods on or off" },
                new[] { "Ctrl+O", "Toggle LML's Overwrite flag" },
                new[] { "Ctrl+A", "Select every mod" },
                new[] { "Click the Sage box", "Next skin (right-click: every skin)" },
                new[] { "Click the owl as she flies in", "She rests in the corner; click again to send her off" },
            };
            using (var f = new Form { Text = "Keyboard shortcuts", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(640, 560), Font = Theme.UiFont, BackColor = Theme.Face, ShowIcon = false, MinimizeBox = false, MaximizeBox = false, FormBorderStyle = FormBorderStyle.FixedDialog, Padding = new Padding(14) })
            {
                var hdr = new TabHeader("keys", "Keyboard shortcuts", "Sage's own keys. Your mods' keys are on the Keys tab.");
                var lv = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.None, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Text };
                lv.Columns.Add("", 230); lv.Columns.Add("", 370);
                foreach (var r in rows) { var it = new ListViewItem(r[0]) { Font = Theme.UiBold ?? Theme.UiFont, UseItemStyleForSubItems = false }; var si = it.SubItems.Add(r[1]); si.Font = Theme.UiFont; si.ForeColor = Theme.Text; lv.Items.Add(it); }
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Face, Padding = new Padding(0, 6, 0, 0) };
                var close = new RetroButton { Text = "Close", AutoSize = true, Primary = true }; close.Click += (s, e) => f.Close();
                bar.Controls.Add(close);
                f.Controls.Add(Theme.Sunk(lv)); f.Controls.Add(bar); f.Controls.Add(hdr);
                f.AcceptButton = close; f.CancelButton = close;
                Theme.Apply(f); f.ShowDialog(this);
            }
        }

        // ------------------------------------------------------------------ first steps
        void ShowFirstSteps()
        {
            using (var f = new Form { Text = "First steps", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(820, 640), Font = Theme.UiFont, BackColor = Theme.Face, ShowIcon = false, MinimizeBox = false, MaximizeBox = false, FormBorderStyle = FormBorderStyle.FixedDialog, Padding = new Padding(14) })
            {
                var hdr = new TabHeader("tips", "First steps", "A good order to go through Sage. Each step has a button; the ticks follow your setup.");
                var list = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Face };
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Face, Padding = new Padding(0, 6, 0, 0) };
                var close = new RetroButton { Text = "Close", AutoSize = true, Primary = true }; close.Click += (s, e) => f.Close();
                var startup = new CheckBox { Text = "Show this when Sage starts", AutoSize = true, Checked = settings.ShowFirstSteps, Margin = new Padding(0, 5, 16, 0), ForeColor = Theme.Text };
                startup.CheckedChanged += (s, e) => { settings.ShowFirstSteps = startup.Checked; try { settings.Save(); } catch { } };
                bar.Controls.Add(close); bar.Controls.Add(startup);
                Action fill = null;
                fill = () =>
                {
                    list.SuspendLayout(); list.Controls.Clear();
                    int crit = analysis != null ? analysis.Findings.Count(x => x.Sev >= Severity.High && !memory.Muted.Contains(x.Key)) : -1;
                    bool hasBackup = false; try { hasBackup = backups != null && backups.List().Count > 0; } catch { }
                    var steps = new List<Tuple<string, string, int, string, Action>>   // title, text, state (1 done, 0 to do, -1 optional), button, action
                    {
                        Tuple.Create("Point Sage at your game", store != null ? "Reading " + store.Mods.Count + " mod(s) from your game folder." : "Pick the Red Dead Redemption 2 folder (the one with lml\\ in it).", store != null ? 1 : 0, "Settings…", (Action)OpenSettings),
                        Tuple.Create("Read the Doctor", crit < 0 ? "Sage checks your setup as soon as it's loaded." : crit == 0 ? "Nothing high or critical. Nice." : crit + " high or critical finding(s): start with those.", crit == 0 ? 1 : 0, "Open the Doctor", (Action)(() => { f.Close(); tabs.SelectedTab = tpDoctor; })),
                        Tuple.Create("Fix what Sage is sure about", "Wise fix: one click, a full backup first, and you see the list before anything changes.", crit == 0 ? 1 : 0, "Wise fix…", (Action)(() => { f.Close(); BeginInvoke(new Action(WiseFix)); })),
                        Tuple.Create("Keep a backup", hasBackup ? "You have backups; Sage makes one before every change." : "Make a full snapshot before you start changing things.", hasBackup ? 1 : 0, "Backups…", (Action)ShowBackups),
                        Tuple.Create("Apply and play", dirty ? "You have changes that aren't written to mods.xml yet." : "Your load order is written; launch the game and see.", dirty ? 0 : 1, "Apply", (Action)(() => ApplyClicked())),
                        Tuple.Create("Something still wrong?", "Find the culprit turns half the suspects off at a time; the Watcher logs crashes while you play.", -1, "Find the culprit…", (Action)(() => { f.Close(); BeginInvoke(new Action(() => StartBisect(null))); })),
                        Tuple.Create("Check your keys", "The Keys tab shows every mod hotkey and the clashes, with a wizard to change them.", -1, "Open Keys", (Action)(() => { f.Close(); tabs.SelectedTab = tpKeys; })),
                        Tuple.Create("Add a free Nexus API key", string.IsNullOrWhiteSpace(settings.NexusKey) ? "Optional: Sage reads mod pages and update info far more reliably with one." : "Set: Sage reads Nexus mod pages with it.", string.IsNullOrWhiteSpace(settings.NexusKey) ? -1 : 1, "Settings…", (Action)OpenSettings),
                    };
                    int y = 6;
                    foreach (var st in steps)
                    {
                        var row = new Panel { Left = 0, Top = y, Width = list.ClientSize.Width - 20, Height = 60, BackColor = Theme.Panel, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
                        var mark = new Label { Left = 10, Top = 14, Width = 30, Height = 30, Text = st.Item3 == 1 ? "✓" : st.Item3 == 0 ? "●" : "○", Font = new Font(Theme.UiFont.FontFamily, 15f, FontStyle.Bold), ForeColor = st.Item3 == 1 ? Theme.Good : st.Item3 == 0 ? Theme.Accent : Theme.Muted, TextAlign = ContentAlignment.MiddleCenter };
                        var t = new Label { Left = 46, Top = 8, Width = row.Width - 230, Height = 20, Text = st.Item1, Font = Theme.UiBold ?? Theme.UiFont, ForeColor = Theme.Text, UseMnemonic = false };
                        var d = new Label { Left = 46, Top = 27, Width = row.Width - 230, Height = 32, Text = st.Item2, ForeColor = Theme.Muted, UseMnemonic = false };
                        var act = st.Item5;
                        var b = new RetroButton { Text = st.Item4, Width = 160, Left = row.Width - 172, Top = 16, Anchor = AnchorStyles.Right | AnchorStyles.Top, Enabled = store != null || st.Item4 == "Settings…" };
                        b.Click += (s, e) => { act(); if (!f.IsDisposed && f.Visible) fill(); };
                        row.Controls.AddRange(new Control[] { mark, t, d, b });
                        Theme.Apply(row);
                        row.BackColor = Theme.Panel; foreach (var c in new Control[] { mark, t, d }) c.BackColor = Theme.Panel;
                        mark.ForeColor = st.Item3 == 1 ? Theme.Good : st.Item3 == 0 ? Theme.Accent : Theme.Muted; t.ForeColor = Theme.Text; d.ForeColor = Theme.Muted;
                        list.Controls.Add(row); y += 66;
                    }
                    list.ResumeLayout();
                };
                f.Controls.Add(list); f.Controls.Add(bar); f.Controls.Add(hdr);
                f.AcceptButton = close; f.CancelButton = close;
                Theme.Apply(f);
                f.Shown += (s, e) => fill();
                f.ShowDialog(this);
            }
        }

        // ------------------------------------------------------------------ ask for help
        void ReportProblem()
        {
            string lml = (stLml != null ? stLml.Text : "").Split(new[] { "  ·" }, StringSplitOptions.None)[0];
            string env = "Sage " + AppInfo.Version + " (build " + AppInfo.Build + ") · " + (lml.Length > 0 ? lml : "LML unknown") + " · Windows " + Environment.OSVersion.Version +
                         (store != null ? " · " + store.Mods.Count + " mods (" + store.Mods.Count(m => m.Enabled) + " on)" : "") +
                         (analysis != null ? " · " + analysis.Findings.Count(x => x.Sev == Severity.Critical) + " critical / " + analysis.Findings.Count(x => x.Sev == Severity.High) + " high" : "");
            var r = MessageBox.Show(this,
                "Sage opens a new issue on GitHub with your versions already filled in (no folder names or personal data):\n\n" + env +
                "\n\nDescribe what happens there. It helps a lot to attach your Doctor report: More → Export report (Sage can save it now).\n\nSave the report first?",
                "Ask for help", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return;
            if (r == DialogResult.Yes) ExportReport();
            string url = SharedRules.RepoUrl + "/issues/new?template=problem.yml&title=" + Uri.EscapeDataString("Problem: ") + "&versions=" + Uri.EscapeDataString(env);
            SettingsDialog.Open(url);
            Log("Opened a GitHub issue form to ask for help (" + env + ").");
        }

        /// The first run (and whenever "Show this when Sage starts" is ticked): the First steps window, once the folder is read.
        void MaybeShowFirstSteps()
        {
            if (firstStepsShown || !settings.ShowFirstSteps) return;
            firstStepsShown = true;
            bool firstRun = !File.Exists(Path.Combine(dataDir, "firststeps.seen"));
            if (firstRun) { try { File.WriteAllText(Path.Combine(dataDir, "firststeps.seen"), DateTime.Now.ToString("s")); } catch { } settings.ShowFirstSteps = false; try { settings.Save(); } catch { } }
            BeginInvoke(new Action(ShowFirstSteps));
        }
        bool firstStepsShown;
    }
}
