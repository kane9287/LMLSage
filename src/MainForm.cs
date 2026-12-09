// Main window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LmlSage
{
    public partial class MainForm : Form
    {
        // state
        Settings settings; readonly string dataDir; LmlStore store; Analysis analysis; SageMemory memory; WebFetcher web;
        List<OrderRule> rules = new List<OrderRule>();
        bool dirty, analyzing, reanalyzeQueued, busyWeb;
        readonly List<string> pendingChanges = new List<string>();
        readonly ToolTip tipMain = new ToolTip();
        Button btUndo, btRedo, btRevert; Label lblMoveHint;
        int dropIndex = -1;
        sealed class ModDrag { }

        // ---- undo / redo of in-Sage edits (order, enabled, overwrite, display name)
        sealed class ListState
        {
            public List<ModEntry> Order; public Dictionary<ModEntry, Tuple<bool, bool, string>> Flags; public string What;
            public static ListState Of(LmlStore st, string what) { return new ListState { What = what, Order = st.Mods.ToList(), Flags = st.Mods.ToDictionary(m => m, m => Tuple.Create(m.Enabled, m.Overwrite, m.Name)) }; }
            public void ApplyTo(LmlStore st)
            {
                st.Mods.Clear(); st.Mods.AddRange(Order);
                foreach (var kv in Flags) { kv.Key.Enabled = kv.Value.Item1; kv.Key.Overwrite = kv.Value.Item2; kv.Key.Name = kv.Value.Item3; }
            }
            public bool SameAs(ListState o) { return o != null && Order.SequenceEqual(o.Order) && Flags.All(kv => { Tuple<bool, bool, string> v; return o.Flags.TryGetValue(kv.Key, out v) && v.Equals(kv.Value); }); }
        }
        readonly Stack<ListState> undo = new Stack<ListState>(), redo = new Stack<ListState>();
        ListState lastState, appliedState;
        readonly Timer analyzeTimer = new Timer { Interval = 450 };

        // controls
        ToolStrip tools; StatusStrip status; ToolStripStatusLabel stLeft, stMid, stRight, stLml;
        BackupManager backups;
        InfoBar banner; FileSystemWatcher watcher; string loadedHash; DateTime ignoreWatchUntil; bool lmlMissing; string lmlManager;
        readonly Timer watchTimer = new Timer { Interval = 1200 }, procTimer = new Timer { Interval = 2500 };

        ListView lvMods, lvFind, lvFiles, lvConf, lvGfx, lvRules;
        TextBox tbSearch; RichTextBox rtFind, rtRule, rtLog, rtModHead; FlowLayoutPanel fpActions;
        DropButton cbFindFilter, cbConfFilter; DarkTabs tabs; TabPage tpDoctor, tpDetails, tpConf, tpGfx, tpAdvisor, tpLog;
        Label lblAdvisor, lblGfx; ToolStripButton btSave;
        ContextMenuStrip cmMods, cmFiles;

        public MainForm(string gameArg)
        {
            dataDir = Util.AppDataDir();
            Diag.Start(dataDir); Diag.LogTaskErrors(); Diag.Step("data folder " + dataDir);
            settings = Settings.Load(dataDir); Diag.Step("settings loaded (skin " + settings.Skin + ")");
            Theme.SetSkin(settings.Skin); Theme.Compact = settings.CompactRows;
            memory = SageMemory.Load(Path.Combine(dataDir, "memory.xml"));
            web = new WebFetcher(Path.Combine(dataDir, "cache")) { NexusApiKey = settings.NexusKey, CacheTtl = TimeSpan.FromHours(Math.Max(0, settings.CacheHours)) };
            WebFetcher.KeySet = !string.IsNullOrWhiteSpace(settings.NexusKey);
            Text = "Sage"; Font = Theme.UiFont; Theme.DarkTitleBar(this); BackColor = Theme.Bg; ForeColor = Theme.Text;
            Size = new Size(1480, 900); MinimumSize = new Size(1000, 620); StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.Dpi;
            try { Icon = Theme.AppIcon ?? Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            KeyPreview = true;
            BuildUi(); Diag.Step("window built");
            ApplyQol(); RestoreWindow();
            tabs.SelectedIndexChanged += (s, e) => { if (tabs.SelectedTab == tpKeys && keyBinds.Count == 0 && !keysScanning && store != null) ScanKeys(); };
            FormClosed += (s, e) => SaveWindowState();
            Diag.Watch(this);
            analyzeTimer.Tick += (s, e) => { analyzeTimer.Stop(); Analyze(); };
            watchTimer.Tick += (s, e) => { watchTimer.Stop(); ExternalChange(); };
            procTimer.Tick += (s, e) => { UpdateLmlState(); UpdateWatcherButton(); };
            procTimer.Start();
            Shown += (s, e) =>
            {
                Diag.Step("window shown");
                string previousFreeze = null;
                try { if (File.Exists(Diag.FreezeLog)) { previousFreeze = Path.Combine(dataDir, "freeze_" + File.GetLastWriteTime(Diag.FreezeLog).ToString("yyyyMMdd_HHmmss") + ".log"); File.Move(Diag.FreezeLog, previousFreeze); } } catch { previousFreeze = null; }
                string g = gameArg;
                lmlManager = Lml.FindManager(settings.GameDir, settings.LmlManagerExe);
                if (!GameLocator.IsGameDir(g)) g = Lml.GameFromManagerIni(lmlManager);
                if (!GameLocator.IsGameDir(g)) g = settings.GameDir;
                if (!GameLocator.IsGameDir(g)) { var c = GameLocator.Candidates(); g = c.FirstOrDefault(); }
                if (!GameLocator.IsGameDir(g)) { OpenSettings(); g = settings.GameDir; }
                Diag.Step("game folder: " + g);
                if (GameLocator.IsGameDir(g)) { settings.GameDir = g; settings.Save(); Safe("loading the game folder", LoadGame); }
                Safe("start tab", SelectStartTab);
                Safe("start-up flight", StartupFlourish);
                if (previousFreeze != null)
                    ShowBanner("Sage stopped responding last time. Where it got stuck was saved to " + Path.GetFileName(previousFreeze) + " — please attach it to a bug report.",
                        new[] { Tuple.Create("Open folder", (Action)(() => OpenPath(dataDir))), Tuple.Create("Report on GitHub", (Action)(() => SettingsDialog.Open("https://github.com/rams95blue/LMLSage/issues/new"))) });
            };
            FormClosing += (s, e) =>
            {
                if (!dirty) return;
                var r = MessageBox.Show(this, "Save your load order changes before closing?\n\n" + string.Join("\n", pendingChanges.Take(15)), "Unsaved changes", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) e.Cancel = true; else if (r == DialogResult.Yes && !SaveOrder()) e.Cancel = true;
            };
            KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.S) { ApplyClicked(); e.Handled = true; }
                else if (e.KeyCode == Keys.F5) { ReloadPrompt(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.F) { tbSearch.Focus(); e.Handled = true; }
                else if (e.Control && !(ActiveControl is TextBoxBase) && (e.KeyCode == Keys.Z && !e.Shift)) { Undo(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.Control && !(ActiveControl is TextBoxBase) && (e.KeyCode == Keys.Y || e.KeyCode == Keys.Z && e.Shift)) { Redo(); e.Handled = true; e.SuppressKeyPress = true; }
            };
        }

        // ================================================================== UI construction
        void BuildUi()
        {
            tools = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Renderer = Theme.Renderer(), Padding = new Padding(6, 4, 6, 4), Font = Theme.UiFont, BackColor = Theme.Panel, ImageScalingSize = new Size(16, 16) };
            var logo = logoItem = new ToolStripLabel("Sage") { Margin = new Padding(4, 0, 12, 0), Tag = "caption", ToolTipText = "Sage " + AppInfo.Version + " — addon for Lenny's Mod Loader\nClick: next skin · right-click: all skins" };
            logo.MouseEnter += (s, e) => tools.Cursor = Cursors.Hand; logo.MouseLeave += (s, e) => tools.Cursor = Cursors.Default;
            logo.MouseUp += (s, e) => { if (e.Button == MouseButtons.Left) SwitchSkin(Theme.Skins[(Theme.SkinIndex + 1) % Theme.Skins.Count].Name, true); else if (e.Button == MouseButtons.Right) SkinMenu(); };
            if (Theme.Owl != null) { logo.Image = Theme.Owl; logo.ImageScaling = ToolStripItemImageScaling.None; logo.TextImageRelation = TextImageRelation.ImageBeforeText; }
            btSave = Btn("Apply", "Write Sage's fixes to lml\\mods.xml (Ctrl+S). Backed up and verified first.", (s, e) => ApplyClicked());
            var btAnalyze = Btn("Analyze", "Run the doctor again", (s, e) => Analyze());
            var btRefresh = Btn("Refresh", "Re-read mods.xml and every mod folder from disk, then analyze again (F5)", (s, e) => ReloadPrompt());
            var btWise = Feature(Btn("Wise fix", "One click: the fixes Sage is sure about, after a full backup (you see the list first)", (s, e) => WiseFix()), "wise");
            var btCulprit = Feature(Btn("Find the culprit", "Track a bug down to the mod (or plugin) behind it: Sage turns half the suspects off, you play, you answer, it halves again", (s, e) => StartBisect(null)), "troubleshoot");
            btWatcher = Feature(Btn("Watcher", "Sage Watcher: debug data while you play (crashes, the plugin that crashed, hangs, stutter, memory). Click to turn it on or off and see what it logged", (s, e) => WatcherDialog()), "watcher");
            var btSort = Btn("Sort", "Sort the load order with the shared rules, Sage's own rules and authors' instructions (preview first)", (s, e) => SortLoadOrder());
            var btLml = Btn("LML Manager", "Open Lenny's Mod Manager to install, update and reorder mods. Sage refreshes when it saves.", (s, e) => OpenLmlManager());
            var btBackups = Btn("Backups", "Restore, compare or make backups", (s, e) => ShowBackups());
            var trouble = new ToolStripDropDownButton(Theme.Caps("Troubleshoot")) { ShowDropDownArrow = true, ToolTipText = "Tools for tracking down a bug" };
            trouble.DropDownItems.Add("Find the culprit (guided)…", null, (s, e) => StartBisect(null));
            var byCat = new ToolStripMenuItem("By mod category") { ForeColor = Theme.Text };
            byCat.DropDownItems.Add("(loading)"); byCat.DropDownOpening += (s, e) => FillCategoryMenu(byCat);
            trouble.DropDownItems.Add(byCat);
            trouble.DropDownItems.Add(new ToolStripSeparator());
            trouble.DropDownItems.Add("Mark this setup as known good…", null, (s, e) => MarkKnownGood());
            trouble.DropDownItems.Add("What changed since known good?", null, (s, e) => ShowKnownGoodDiff());
            trouble.DropDownItems.Add(new ToolStripSeparator());
            trouble.DropDownItems.Add("Which mod provides this file?…   Ctrl+Shift+F", null, (s, e) => ShowWhoProvides());
            trouble.DropDownItems.Add("Merge duplicate XML files…", null, (s, e) => ShowMergeCandidates());
            trouble.DropDownItems.Add("Merge all duplicate XML files (default choices)…", null, (s, e) => MergeAll());
            trouble.DropDownItems.Add("Sage Watcher (debug data while you play)…", null, (s, e) => WatcherDialog());
            trouble.DropDownItems.Add(new ToolStripSeparator());
            trouble.DropDownItems.Add("Share my setup (file)…", null, (s, e) => ExportSetup());
            trouble.DropDownItems.Add("Copy my setup as text", null, (s, e) => CopySetupText());
            trouble.DropDownItems.Add("Compare with a shared setup…", null, (s, e) => CompareSetup());
            foreach (ToolStripItem i in trouble.DropDownItems) i.ForeColor = Theme.Text;
            var more = new ToolStripDropDownButton(Theme.Caps("More")) { ShowDropDownArrow = true };
            more.DropDownItems.Add("Reload  (F5)", null, (s, e) => ReloadPrompt());
            var prof = new ToolStripMenuItem("Profiles"); prof.DropDownOpening += (s, e) => { FillProfiles(prof); ThemeMenu(prof); }; prof.DropDownItems.Add("(loading)"); more.DropDownItems.Add(prof);
            more.DropDownItems.Add("Export report…", null, (s, e) => ExportReport());
            more.DropDownItems.Add("Check for updates (Sage and mods)", null, (s, e) => CheckEverything());
            more.DropDownItems.Add("Check for mod updates only", null, (s, e) => CheckModUpdates(false));
            more.DropDownItems.Add("Shared rules: update now", null, (s, e) => LoadShared(true, true));
            more.DropDownItems.Add(new ToolStripSeparator());
            more.DropDownItems.Add("Open game folder", null, (s, e) => OpenPath(store != null ? store.GameDir : null));
            more.DropDownItems.Add("Open lml folder", null, (s, e) => OpenPath(store != null ? store.LmlDir : null));
            more.DropDownItems.Add("Open ModManager.log", null, (s, e) => OpenPath(store != null ? Path.Combine(store.GameDir, "ModManager.log") : null));
            more.DropDownItems.Add("Launch Red Dead Redemption 2", null, (s, e) => LaunchGame());
            more.DropDownItems.Add(new ToolStripSeparator());
            more.DropDownItems.Add("Settings…", null, (s, e) => OpenSettings());
            more.DropDownItems.Add("About Sage…", null, (s, e) => ShowAbout());
            foreach (ToolStripItem i in more.DropDownItems) i.ForeColor = Theme.Text;
            var help = BuildHelpMenu();
            tools.Items.AddRange(new ToolStripItem[] { logo, btLml, btRefresh, btAnalyze, btSort, btSave, btBackups, trouble, more, help, new ToolStripSeparator(), btWise, btCulprit, btWatcher });
            ThemeMenu(trouble); ThemeMenu(more);
            foreach (ToolStripItem it in tools.Items) it.ForeColor = Theme.Text;
            UpdateLogo();

            status = new StatusStrip { Renderer = Theme.Renderer(), BackColor = Theme.Panel2, SizingGrip = false };
            stLeft = new ToolStripStatusLabel("Ready") { ForeColor = Theme.Text };
            stMid = new ToolStripStatusLabel("") { Spring = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Muted };
            stRight = new ToolStripStatusLabel("") { ForeColor = Theme.Muted };
            stLml = new ToolStripStatusLabel("") { ForeColor = Theme.Muted, Margin = new Padding(12, 0, 4, 0) };
            status.Items.AddRange(new ToolStripItem[] { stLeft, stMid, stLml, stRight });

            var split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 640, BackColor = Theme.Face, SplitterWidth = 5, FixedPanel = FixedPanel.None };
            split.Panel1.BackColor = Theme.Face; split.Panel2.BackColor = Theme.Face;

            // ---- left: mod list
            var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8), BackColor = Theme.Face };
            var top = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = Theme.Face };
            tbSearch = new TextBox { Dock = DockStyle.Fill, BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f) };
            SetCue(tbSearch, "Filter mods…  (Ctrl+F)  ·  Ctrl+K finds anything");
            tbSearch.TextChanged += (s, e) => { FillMods(); UpdateUndoButtons(); };
            tbSearch.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { tbSearch.Text = ""; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down && lvMods.Items.Count > 0) { lvMods.Focus(); if (lvMods.SelectedItems.Count == 0) { lvMods.Items[0].Selected = true; lvMods.FocusedItem = lvMods.Items[0]; } e.SuppressKeyPress = true; }
            };
            cbCat = new DropButton { Dock = DockStyle.Right, Width = 190, Caption = "" };
            cbCat.Items.Add("All categories"); cbCat.SelectedIndex = 0;
            cbCat.SelectedIndexChanged += (s, e) => { if (suppressCat) return; catFilter = cbCat.SelectedIndex <= 0 ? null : Categories.All[cbCat.SelectedIndex - 1]; FillMods(); UpdateUndoButtons(); };
            tipMain.SetToolTip(cbCat, "Show only mods of one category (worked out from the files each mod changes)");
            top.Controls.Add(tbSearch); top.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 6, BackColor = Theme.Face }); top.Controls.Add(cbCat);
            lvMods = new ListView { Dock = DockStyle.Fill, View = View.Details, AllowDrop = true, MultiSelect = true, HideSelection = false };
            Theme.DarkList(lvMods, PaintModCell);
            lvMods.Columns.Add("#", 38, HorizontalAlignment.Right); lvMods.Columns.Add("On", 38); lvMods.Columns.Add("Mod", 236); lvMods.Columns.Add("Ver", 58); lvMods.Columns.Add("Wins", 54, HorizontalAlignment.Right);
            lvMods.Columns.Add("Lost", 52, HorizontalAlignment.Right); lvMods.Columns.Add("Notes", 180); lvMods.Columns.Add("Overwrite", 72);
            lvMods.SelectedIndexChanged += (s, e) => { ShowModDetails(); TintRelated(); UpdateHeaders(); };
            lvMods.ItemDrag += (s, e) => { if (store != null && e.Button == MouseButtons.Left && lvMods.SelectedItems.Count > 0) lvMods.DoDragDrop(new ModDrag(), DragDropEffects.Move); };
            lvMods.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(typeof(ModDrag)) ? DragDropEffects.Move : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            lvMods.DragOver += (s, e) => ModsDragOver(e);
            lvMods.DragLeave += (s, e) => SetDropIndex(-1);
            lvMods.DragDrop += (s, e) =>
            {
                if (e.Data.GetDataPresent(typeof(ModDrag))) { int at = dropIndex; SetDropIndex(-1); DropSelectionAt(at); return; }
                if (MessageBox.Show(this, "Installing is done by LML's own Mod Manager (it handles install.xml, resource groups and 'Download with Mod Manager').\n\nOpen it now? Sage will analyze the new mod automatically once LML saves.", "Install with LML", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) OpenLmlManager();
            };
            lvMods.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.A) { lvMods.BeginUpdate(); foreach (ListViewItem i in lvMods.Items) i.Selected = true; lvMods.EndUpdate(); e.Handled = true; }
                else if ((e.Control || e.Alt) && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
                {
                    bool up = e.KeyCode == Keys.Up;
                    MoveSel(e.Shift ? (up ? int.MinValue : int.MaxValue) : (up ? -1 : 1));
                    e.Handled = true; e.SuppressKeyPress = true;
                }
                else if ((e.Control || e.Alt) && (e.KeyCode == Keys.Home || e.KeyCode == Keys.End)) { MoveSel(e.KeyCode == Keys.Home ? int.MinValue : int.MaxValue); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Space && !e.Control) { ToggleSel(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.O && e.Control) { ToggleOverwrite(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.G && e.Control) { MoveToPosition(); e.Handled = true; e.SuppressKeyPress = true; }
            };
            cmMods = new ContextMenuStrip { Renderer = Theme.Renderer() };
            cmMods.Opening += (s, e) => BuildModMenu(e);
            lvMods.ContextMenuStrip = cmMods;
            // load-order bar under the list
            var moveBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 32, BackColor = Theme.Face, Padding = new Padding(0, 4, 0, 0), WrapContents = false };
            Func<string, int, string, EventHandler, Button> mb = (t, w, tip, h) => { var b = MkButton(t, h); b.AutoSize = false; b.MinimumSize = Size.Empty; b.Size = new Size(w, 25); b.Margin = new Padding(0, 0, 3, 0); tipMain.SetToolTip(b, tip); moveBar.Controls.Add(b); return b; };
            mb("Top", 44, "Move selected mods to the top — lowest priority  (Ctrl+Shift+↑)", (s, e) => MoveSel(int.MinValue));
            mb("▲", 30, "Move selected mods up one place  (Ctrl+↑ or Alt+↑)", (s, e) => MoveSel(-1));
            mb("▼", 30, "Move selected mods down one place — higher priority  (Ctrl+↓ or Alt+↓)", (s, e) => MoveSel(1));
            mb("Bottom", 60, "Move selected mods to the bottom — highest priority, wins conflicts  (Ctrl+Shift+↓)", (s, e) => MoveSel(int.MaxValue));
            mb("#…", 34, "Move selected mods to position number…  (Ctrl+G)", (s, e) => MoveToPosition());
            Button btColour = null;
            btColour = mb("Colour", 62, "Colour-tag the selected mods, name the colours, or set rules that colour mods by name", (s, e) => ShowColourMenu(btColour));
            btColour.Margin = new Padding(0, 0, 12, 0);
            btUndo = mb("Undo", 50, "Undo  (Ctrl+Z)", (s, e) => Undo());
            btRedo = mb("Redo", 50, "Redo  (Ctrl+Y)", (s, e) => Redo());
            btRevert = mb("Revert", 60, "Drop every change not yet applied to mods.xml", (s, e) => RevertUnapplied());
            lblMoveHint = new Label { AutoSize = true, ForeColor = Theme.Muted, BackColor = Theme.Face, Margin = new Padding(8, 6, 0, 0), Text = "lower = wins" };
            moveBar.Controls.Add(lblMoveHint);
            left.Controls.Add(Theme.Sunk(lvMods)); left.Controls.Add(MkSpacer(4)); left.Controls.Add(top); left.Controls.Add(moveBar);
            split.Panel1.Controls.Add(left);

            // ---- right: tabs
            tabs = new DarkTabs { Dock = DockStyle.Fill };
            tpDoctor = new TabPage("Doctor"); tpDetails = new TabPage("Mod details"); tpConf = new TabPage("Conflicts"); tpGfx = new TabPage("Graphics stack"); tpAdvisor = new TabPage("Advisor"); tpPlugins = new TabPage("Plugins"); tpKeys = new TabPage("Keys"); tpLog = new TabPage("Activity");
            // all pages are added here, in order (TabPages.Insert before the window exists puts a page at the end on Windows)
            foreach (var tp in new[] { tpDoctor, tpDetails, tpConf, tpGfx, tpAdvisor, tpPlugins, tpKeys, tpLog }) { tp.BackColor = Theme.Face; tp.ForeColor = Theme.Text; tp.Font = Theme.UiFont; tp.Padding = new Padding(8); tabs.TabPages.Add(tp); }
            BuildDoctor(); BuildDetails(); BuildConflicts(); BuildGraphics(); BuildAdvisor();
            rtLog = MkRich(); rtLog.Font = Theme.Mono; tpLog.Controls.Add(Theme.Sunk(rtLog));
            AddHeader(tpDoctor, "doctor", "Doctor", "Checks your setup for conflicts, broken files, graphics mix-ups and crash clues.");
            AddHeader(tpDetails, "details", "Mod details", "Select a mod to see every file it installs and who wins it.");
            AddHeader(tpConf, "conflicts", "Conflicts", "Game files that more than one mod changes, and whose copy the game uses.");
            AddHeader(tpGfx, "graphics", "Graphics stack", "Every graphics-related game file, and which mod's copy the game uses.");
            AddHeader(tpAdvisor, "advisor", "Advisor", "Load-order advice from mod authors and the community.");
            AddHeader(tpLog, "activity", "Activity", "What Sage did this session.");
            BuildPlugins(); BuildKeys();
            split.Panel2.Controls.Add(tabs);

            banner = new InfoBar();
            bisectBar = new InfoBar();
            Controls.Add(split); Controls.Add(bisectBar); Controls.Add(banner); Controls.Add(tools); Controls.Add(status);
            Load += (s, e) => { try { split.SplitterDistance = (int)(ClientSize.Width * 0.44); } catch { } };
        }

        ToolStripButton btWatcher;

        /// A toolbar button that stands out: its owl, bold, in the skin's accent colour.
        ToolStripButton Feature(ToolStripButton b, string owl)
        {
            try { var im = Theme.OwlArt(owl); if (im != null) { b.Image = new Bitmap(im, new Size(20, 20)); b.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText; b.ImageScaling = ToolStripItemImageScaling.None; } } catch { }
            b.Font = new Font(Theme.UiFont, FontStyle.Bold); b.ForeColor = Theme.Text; b.Tag = "feature"; b.Padding = new Padding(4, 1, 6, 1); b.Margin = new Padding(3, 1, 3, 1);
            return b;
        }

        void UpdateWatcherButton()
        {
            if (btWatcher == null) return;
            bool on = store != null && Watcher.Installed(store.GameDir);
            string t = Theme.Caps(on ? "Watcher: on" : "Watcher");
            if (btWatcher.Text != t) btWatcher.Text = t;
            string tag = on ? "feature-on" : "feature"; if (!tag.Equals(btWatcher.Tag)) { btWatcher.Tag = tag; btWatcher.Invalidate(); }
        }

        ToolStripButton Btn(string text, string tip, EventHandler h) { var b = new ToolStripButton(Theme.Caps(text)) { ToolTipText = tip, ForeColor = Theme.Text, Margin = new Padding(2, 0, 2, 0) }; b.Click += h; return b; }
        Button MkButton(string text, EventHandler h) { var b = new RetroButton { Text = text, AutoSize = true, Margin = new Padding(0, 0, 6, 0) }; b.Click += h; return b; }
        Control MkSpacer(int h) { return new Panel { Dock = DockStyle.Top, Height = h, BackColor = Theme.Face }; }
        static string LineAt(RichTextBox rt, Point p)
        {
            int ci = rt.GetCharIndexFromPosition(p); int li = rt.GetLineFromCharIndex(ci);
            return li >= 0 && li < rt.Lines.Length ? rt.Lines[li] : null;
        }
        RichTextBox MkRich() { var r = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Text, Font = Theme.UiFont, DetectUrls = true, WordWrap = true }; Theme.DarkScroll(r); return r; }
        static void SetCue(TextBox tb, string cue) { if (Environment.OSVersion.Platform != PlatformID.Win32NT) return; tb.HandleCreated += (s, e) => { try { SendMessage(tb.Handle, 0x1501, (IntPtr)1, cue); } catch { } }; }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        void BuildDoctor()
        {
            var sp = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 330, BackColor = Theme.Face, SplitterWidth = 5 };
            sp.Panel1.BackColor = Theme.Face; sp.Panel2.BackColor = Theme.Face;
            cbFindFilter = new DropButton { Dock = DockStyle.Top, Caption = "Show" };
            cbFindFilter.Items.AddRange(new object[] { "Medium and above", "Everything", "Graphics only", "Conflicts only", "Load order", "Mod files", "Environment", "Logs", "Muted findings" });
            cbFindFilter.SelectedIndex = 0; cbFindFilter.SelectedIndexChanged += (s, e) => FillFindings();
            lvFind = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = false };
            Theme.DarkList(lvFind, (g, item, col, r, sel) =>
            {
                if (col != 0) return false;
                var f = item.Tag as Finding; if (f == null) return false;
                Theme.Badge(g, r, f.Sev.ToString().ToUpperInvariant(), Theme.Sev[(int)f.Sev], sel); return true;
            });
            lvFind.Columns.Add("Severity", 80); lvFind.Columns.Add("Area", 90); lvFind.Columns.Add("Finding", 620);
            lvFind.SelectedIndexChanged += (s, e) => ShowFinding();
            cbFindFilter.Dock = DockStyle.Left; cbFindFilter.Width = 260;
            var fbar = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = Theme.Face };
            btFindMod = MkButton("", (s, e) => { tbFindMod = null; findCat = null; FillFindings(); }); btFindMod.Dock = DockStyle.Left; btFindMod.Visible = false; btFindMod.AutoSize = false; btFindMod.Width = 280;
            tipMain.SetToolTip(btFindMod, "Click to show findings for all mods again");
            fbar.Controls.Add(btFindMod); fbar.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 6, BackColor = Theme.Face }); fbar.Controls.Add(cbFindFilter);
            cbFindFilter.SelectedIndexChanged += (s, e) => { if (tbFindMod != null || findCat != null) { tbFindMod = null; findCat = null; FillFindings(); } };
            sp.Panel1.Controls.Add(Theme.Sunk(lvFind)); sp.Panel1.Controls.Add(MkSpacer(6)); sp.Panel1.Controls.Add(fbar);
            rtFind = MkRich();
            fpActions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, MinimumSize = new Size(0, 40), BackColor = Theme.Face, Padding = new Padding(0, 6, 0, 2) };
            sp.Panel2.Controls.Add(Theme.Sunk(rtFind)); sp.Panel2.Controls.Add(fpActions);
            tpDoctor.Controls.Add(sp);
        }

        void BuildDetails()
        {
            rtModHead = MkRich(); rtModHead.Dock = DockStyle.Top; rtModHead.Height = 150; rtModHead.DetectUrls = false;
            // links drawn in the theme's accent colour (the built-in URL style is unreadable on dark backgrounds)
            rtModHead.MouseMove += (s, e) => { string l = LineAt(rtModHead, e.Location); rtModHead.Cursor = l != null && l.StartsWith("http") ? Cursors.Hand : Cursors.IBeam; };
            rtModHead.MouseUp += (s, e) => { if (e.Button != MouseButtons.Left || rtModHead.SelectionLength > 0) return; string l = LineAt(rtModHead, e.Location); if (l != null && l.StartsWith("http")) SettingsDialog.Open(l.Trim()); };
            lvFiles = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = true };
            Theme.DarkList(lvFiles);
            lvFiles.Columns.Add("Game file / asset", 340); lvFiles.Columns.Add("Family", 140); lvFiles.Columns.Add("Status", 260); lvFiles.Columns.Add("Source in mod", 260);
            cmFiles = new ContextMenuStrip { Renderer = Theme.Renderer() };
            cmFiles.Items.Add("Exclude selected file(s) from this mod (reversible)", null, (s, e) => ExcludeSelectedFiles());
            cmFiles.Items.Add("Restore all excluded files of this mod", null, (s, e) => RestoreExcluded(CurrentMod()));
            cmFiles.Items.Add(new ToolStripSeparator());
            cmFiles.Items.Add("Show in Explorer", null, (s, e) => { var it = lvFiles.SelectedItems.Cast<ListViewItem>().FirstOrDefault(); var p = it != null ? it.Tag as Provider : null; if (p != null) SelectInExplorer(p.Source); });
            lvFiles.ContextMenuStrip = cmFiles;
            tpDetails.Controls.Add(Theme.Sunk(lvFiles)); tpDetails.Controls.Add(MkSpacer(6)); tpDetails.Controls.Add(Theme.Sunk(rtModHead));
        }

        void BuildConflicts()
        {
            cbConfFilter = new DropButton { Dock = DockStyle.Top, Caption = "Show" };
            cbConfFilter.SelectedIndexChanged += (s, e) => { if (!suppressConf) FillConflicts(); };
            lvConf = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = false };
            Theme.DarkList(lvConf);
            lvConf.Columns.Add("Game file / asset", 330); lvConf.Columns.Add("Family", 150); lvConf.Columns.Add("Impact", 70); lvConf.Columns.Add("Used (wins)", 200); lvConf.Columns.Add("Overridden", 330);
            lvConf.DoubleClick += (s, e) => { var it = lvConf.SelectedItems.Cast<ListViewItem>().FirstOrDefault(); var t = it != null ? it.Tag as Target : null; if (t != null) SelectMod(t.Winner.Mod); };
            cbConfFilter.Dock = DockStyle.Left; cbConfFilter.Width = 300;
            var cbar = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = Theme.Face }; cbar.Controls.Add(cbConfFilter);
            tpConf.Controls.Add(Theme.Sunk(lvConf)); tpConf.Controls.Add(MkSpacer(6)); tpConf.Controls.Add(cbar);
        }

        void BuildGraphics()
        {
            lblGfx = new Label { Dock = DockStyle.Top, Height = 48, ForeColor = Theme.Muted, BackColor = Theme.Face, Text = "Every graphics-related game file, and which mod's copy the game will actually use." };
            lvGfx = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = false };
            Theme.DarkList(lvGfx);
            lvGfx.Columns.Add("Family", 150); lvGfx.Columns.Add("Game file", 330); lvGfx.Columns.Add("Used", 210); lvGfx.Columns.Add("Overridden", 330);
            lvGfx.DoubleClick += (s, e) => { var it = lvGfx.SelectedItems.Cast<ListViewItem>().FirstOrDefault(); var t = it != null ? it.Tag as Target : null; if (t != null) SelectMod(t.Winner.Mod); };
            tpGfx.Controls.Add(Theme.Sunk(lvGfx)); tpGfx.Controls.Add(lblGfx);
        }

        void BuildAdvisor()
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, BackColor = Theme.Face, Padding = new Padding(0, 2, 0, 4) };
            Action<string, string, EventHandler> ab = (t, tip, h) => { var b = MkButton(t, h); b.Margin = new Padding(0, 0, 5, 4); tipMain.SetToolTip(b, tip); bar.Controls.Add(b); };
            ab("Scan readmes", "Read the readme/txt files inside each mod folder (offline)", (s, e) => MineInstructions(false, false));
            ab("Ask the web (all)", "Read each mod's Nexus page, file notes, comments and linked forum threads. Faster and more complete with a Nexus API key (Settings).", (s, e) => MineInstructions(true, false));
            ab("…selected", "Same, only for the mods selected on the left", (s, e) => MineInstructions(true, true));
            ab("Paste notes…", "Paste text Sage can't fetch (a sticky post, a Discord answer…) for the selected mod", (s, e) => PasteNotes(CurrentMod()));
            ab("Preview reorder", "Show the load order that satisfies the ticked rules", (s, e) => PreviewReorder(false));
            ab("Apply reorder", "Reorder the list to satisfy the ticked rules (what-if until Apply; Undo works)", (s, e) => PreviewReorder(true));
            ab("Share rule…", "Propose the selected rule for the shared rule list on GitHub (opens a prefilled issue)", (s, e) => SuggestRule());
            ab("Add advice…", "Write your own advice (a tip, or which mod goes below which) — and share it on Sage's Nexus page if you like", (s, e) => AddAdvice());
            ab("Community tips", "Read the " + TipTag + " posts other players left on Sage's Nexus page; you decide which to keep", (s, e) => ScanCommunityTips(false));
            ab("Your advice…", "See, keep, reject, share or delete your advice and the community tips", (s, e) => ManageAdvice());
            lblAdvisor = new Label { Dock = DockStyle.Top, Height = 24, ForeColor = Theme.Muted, BackColor = Theme.Face, Text = "Advice from mod authors (pages, readmes, file notes) and the community (Nexus comments, forum threads), merged by consensus. Tick the rules you trust." };
            var sp = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 300, BackColor = Theme.Face, SplitterWidth = 5 };
            sp.Panel1.BackColor = Theme.Face; sp.Panel2.BackColor = Theme.Face;
            lvRules = new ListView { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, MultiSelect = false };
            Theme.DarkList(lvRules, (g, item, col, r, sel) =>
            {
                if (col != 1 || item.SubItems.Count < 2) return false;
                string t = item.SubItems[1].Text; if (t != "OK" && t != "VIOLATED" && t != "MISSING" && t != "TIP" && t != "CHECK") return false;
                Theme.Badge(g, r, t, t == "OK" ? Theme.Good : t == "TIP" || t == "CHECK" ? Theme.Accent : Theme.Bad, sel); return true;
            });
            lvRules.Columns.Add("Rule", 430); lvRules.Columns.Add("Now", 80); lvRules.Columns.Add("Conf.", 52); lvRules.Columns.Add("Source", 260);
            lvRules.ItemChecked += (s, e) => { var r = e.Item.Tag as OrderRule; if (r == null || fillingRules) return; r.Decision = e.Item.Checked; memory.Decisions[r.Id] = e.Item.Checked; SaveMemory(); TipDecided(r); };
            lvRules.SelectedIndexChanged += (s, e) => ShowRule();
            rtRule = MkRich();
            rtRule.LinkClicked += (s, e) => SettingsDialog.Open(e.LinkText);
            rtFind.LinkClicked += (s, e) => SettingsDialog.Open(e.LinkText);
            HookLinks(rtFind); HookLinks(rtRule);
            sp.Panel1.Controls.Add(Theme.Sunk(lvRules)); sp.Panel2.Controls.Add(Theme.Sunk(rtRule));
            keyTip = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Theme.Panel2, Padding = new Padding(10, 5, 6, 5), Visible = false };
            keyTip.Paint += (s, e) => { using (var b = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(b, 0, 0, 4, keyTip.Height); };
            var ktLbl = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Text, BackColor = Theme.Panel2, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
                Text = "Tip: a free Nexus API key lets the Advisor read author pages and file notes without being blocked — far more load-order tips." };
            var ktFlow = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Theme.Panel2 };
            var ktAdd = MkButton("Add API key…", (s, e) => OpenSettings()); ((RetroButton)ktAdd).Primary = true; ktFlow.Controls.Add(ktAdd);
            ktFlow.Controls.Add(MkButton("Get one (free)", (s, e) => SettingsDialog.Open("https://www.nexusmods.com/users/myaccount?tab=api")));
            var ktX = MkButton("✕", (s, e) => { keyTip.Visible = false; keyTipDismissed = true; }); ktX.AutoSize = false; ktX.MinimumSize = Size.Empty; ktX.Size = new Size(28, 26); ktFlow.Controls.Add(ktX);
            tipMain.SetToolTip(ktX, "Hide this tip for now");
            keyTip.Controls.Add(ktLbl); keyTip.Controls.Add(ktFlow);
            tpAdvisor.Controls.Add(sp); tpAdvisor.Controls.Add(lblAdvisor); tpAdvisor.Controls.Add(bar); tpAdvisor.Controls.Add(MkSpacer(6)); tpAdvisor.Controls.Add(keyTip);
        }

        // ================================================================== loading & analysis
        void LoadGame()
        {
            var missing = Lml.MissingCore(settings.GameDir);
            lmlMissing = missing.Count > 0;
            if (lmlMissing)
            {
                var r = MessageBox.Show(this, "Sage is an addon for Lenny's Mod Loader, and LML isn't installed in\n" + settings.GameDir + "\n\nMissing: " + string.Join(", ", missing) +
                    "\n\nInstall LML (copy its ModLoader folder next to RDR2.exe), then reopen Sage.\n\nYes = open the LML download page\nNo = choose another game folder\nCancel = continue in read-only mode",
                    "Lenny's Mod Loader required", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                if (r == DialogResult.Yes) SettingsDialog.Open(Lml.DownloadUrl);
                else if (r == DialogResult.No) { OpenSettings(); return; }
            }
            Diag.Step("LoadGame: " + settings.GameDir);
            lmlManager = Lml.FindManager(settings.GameDir, settings.LmlManagerExe);
            var lmlCands = Lml.FindLmlDirs(settings.GameDir, settings.LmlDirOverride); Diag.Step("lml folders found: " + lmlCands.Count);
            var pick = lmlCands.FirstOrDefault();
            foreach (var c in lmlCands) Log("lml candidate: " + c.Dir + " — " + c.Why + ", " + c.Mods + " mod folder(s), score " + c.Score + (c.IsLoadedByLml ? " (the one LML loads)" : ""));
            store = new LmlStore(settings.GameDir, pick != null ? pick.Dir : null);
            try { store.Load(); }
            catch (Exception ex) { MessageBox.Show(this, "Could not read the lml folder:\n" + ex.Message, "Sage"); return; }
            Diag.Step("mods.xml read: " + store.Mods.Count + " mods");
            dirty = false; pendingChanges.Clear(); ResetHistory(); UpdateTitle();
            try { bisect = backups != null ? Bisect.Load(Bisect.PathFor(backups.Root)) : null; } catch (Exception ex) { bisect = null; Log("Culprit-finder state couldn't be read and was ignored: " + ex.Message); }
            UpdateBisectBar();
            plugins = Plugins.Scan(store.GameDir); Diag.Step("plugins listed: " + plugins.Count); FillPlugins();
            gameBuild = Updates.GameBuild(store.GameDir, null); Diag.Step("game build " + gameBuild);
            if (backups != null)
            {
                DateTime? seen; gameChangedFrom = Updates.TrackGameBuild(backups.Root, gameBuild, out seen);
                DateTime? w; int n; modUpdates = Updates.Load(Path.Combine(backups.Root, "updates.txt"), out w, out n); updatesChecked = w;
            }
            if (shared == null && settings.SharedRules) LoadShared(true, false);
            Log("Loaded " + store.Mods.Count + " mods from " + store.LmlDir);
            Log(lmlManager != null ? "LML Mod Manager: " + lmlManager : "LML Mod Manager (ModManager.UI.exe) not found — set it in Settings to open it from Sage.");
            loadedHash = FileHash(store.ModsXmlPath);
            StartWatcher();
            HideBanner();
            try
            {
                backups = new BackupManager(dataDir, store);
                var b0 = backups.BackupModsXml("session", "Sage started", true);
                if (b0 != null) Log("Backup: " + Path.GetFileName(b0) + " (verified)");
            }
            catch (Exception ex) { Log("Backup at start failed: " + ex.Message); ShowBanner("Sage could not make its start-up backup: " + ex.Message + " — Apply is disabled until backups work.", new[] { Tuple.Create("Open backup folder", (Action)(() => OpenPath(Path.Combine(dataDir, "backups")))) }); backups = null; }
            if (pick == null)
                ShowBanner("No lml folder was found in " + settings.GameDir + ". LML loads mods from an 'lml' folder next to RDR2.exe.", new[] { Tuple.Create("Locate lml folder…", (Action)LocateLml), Tuple.Create("Settings", (Action)OpenSettings) });
            else if (!pick.IsLoadedByLml)
                ShowBanner("Your mods are in " + pick.Dir + " — but LML only loads " + Path.Combine(settings.GameDir, "lml") + ". Move that folder there.", new[] { Tuple.Create("Open folder", (Action)(() => OpenPath(pick.Dir))), Tuple.Create("Locate lml folder…", (Action)LocateLml) });
            else if (store.LoadWarnings.Any(w => w.StartsWith("mods.xml could not be parsed")))
                ShowBanner("lml\\mods.xml is damaged and could not be read.", new[] { Tuple.Create("Restore last good backup", (Action)RestoreLastGood), Tuple.Create("Backups…", (Action)ShowBackups) });
            if (lmlMissing) ShowBanner("Lenny's Mod Loader is not installed in this game folder — Sage is read-only until it is.", new[] { Tuple.Create("Get LML", (Action)(() => SettingsDialog.Open(Lml.DownloadUrl))), Tuple.Create("Settings", (Action)OpenSettings) });
            foreach (var w in store.LoadWarnings) Log("  ! " + w);
            if (store.Mods.Any(m => m.NewlyDiscovered)) Log("  " + store.Mods.Count(m => m.NewlyDiscovered) + " installed mod(s) are not in mods.xml yet; LML's Mod Manager adds them when you open it.");
            rules = new List<OrderRule>();
            FillMods(); Diag.Step("mod list filled"); Analyze();
            stRight.Text = settings.GameDir;
        }

        void ReloadPrompt()
        {
            if (dirty && MessageBox.Show(this, "Discard unsaved changes and reload from disk?", "Reload", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            LoadGame();
        }

        void Analyze()
        {
            if (store == null) return;
            if (analyzing) { reanalyzeQueued = true; return; }
            analyzing = true; stLeft.Text = "Analyzing…";
            var snapshot = store.Frozen();
            Diag.Step("analysis started");
            Task.Run(() => Analyzer.Run(snapshot, msg => { Diag.Step("analysis: " + msg); BeginInvoke(new Action(() => stMid.Text = msg)); }))
                .ContinueWith(t =>
                {
                    analyzing = false;
                    if (t.Exception != null) { Diag.Step("analysis failed: " + t.Exception.GetBaseException()); Log("Analysis failed: " + t.Exception.GetBaseException()); stLeft.Text = "Analysis failed"; return; }
                    analysis = t.Result; Diag.Step("analysis done: " + analysis.Findings.Count + " findings");
                    Advisor.GameDir = store.GameDir;
                    Safe("rules", () => { rules = Advisor.Consolidate(rules.Concat(Advisor.BuiltinRules(analysis).Where(b => !rules.Any(r => r.Id == b.Id)))); ApplyDecisions(); });
                    Safe("advice", () => { rules.RemoveAll(r => r.Source == "You" || (r.Source ?? "").StartsWith(TipTag)); rules.AddRange(TipRules()); });
                    Safe("known good", AddKnownGoodFinding);
                    Safe("game build", () => { if (gameBuild == null && analysis.VfsLog != null && !string.IsNullOrEmpty(analysis.VfsLog.GameVersion) && backups != null) { gameBuild = analysis.VfsLog.GameVersion; DateTime? seen; gameChangedFrom = Updates.TrackGameBuild(backups.Root, gameBuild, out seen); } });
                    Safe("session findings", AddSessionFindings); Safe("shared rules", () => MergeShared(false));
                    Safe("categories", () => { cats = Categories.Compute(analysis); FillCatCombo(); });
                    Safe("mod list", FillMods); Safe("Doctor list", FillFindings); Safe("conflicts", FillConflicts); Safe("graphics", FillGraphics);
                    Safe("advisor", FillRules); Safe("plugins", FillPlugins); Safe("keys", KeysFromAnalysis); Safe("mod card", ShowModDetails);
                    Safe("status", () =>
                    {
                        stLeft.Text = string.Format("{0} critical · {1} high · {2} medium   │", analysis.Count(Severity.Critical), analysis.Count(Severity.High), analysis.Count(Severity.Medium));
                        UpdateHeaders();
                        stMid.Text = analysis.Store.Mods.Count(m => m.Enabled) + " of " + analysis.Store.Mods.Count + " mods enabled · " + analysis.Targets.Count + " game files touched · " + analysis.Conflicts.Count() + " contested";
                    });
                    Diag.Step("results shown");
                    if (reanalyzeQueued) { reanalyzeQueued = false; Analyze(); }
                    else if (!autoChecksDone) { autoChecksDone = true; Safe("update checks", AutoChecks); Safe("first steps", MaybeShowFirstSteps); }
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // Background work always uses Task.Run: Task.Factory.StartNew inside a continuation that runs on the
        // window's thread would inherit that scheduler and run the "background" work on the window's thread
        // (that froze 0.2 while it checked Nexus for mod updates).

        /// Runs one step of updating the window; an error is written to the Activity tab and startup.log
        /// instead of silently stopping every step after it (which looked like a hang).
        void Safe(string what, Action a)
        {
            try { a(); }
            catch (Exception ex)
            {
                Diag.Step("ERROR in " + what + ": " + ex);
                try { Log("Couldn't update " + what + ": " + ex.GetType().Name + ": " + ex.Message + " (details in SageData\\startup.log)"); } catch { }
            }
        }

        void QueueAnalyze() { if (settings.AutoAnalyze) { analyzeTimer.Stop(); analyzeTimer.Start(); } }

        // ================================================================== mod list
        void FillMods()
        {
            if (store == null) return;
            var selected = new HashSet<string>(lvMods.SelectedItems.Cast<ListViewItem>().Select(i => ((ModEntry)i.Tag).Folder));
            int topIndex = lvMods.TopItem != null ? lvMods.TopItem.Index : 0;
            lvMods.BeginUpdate(); lvMods.SelectedItems.Clear(); lvMods.Items.Clear();
            string q = tbSearch.Text.Trim();
            for (int i = 0; i < store.Mods.Count; i++)
            {
                var m = store.Mods[i];
                if (catFilter != null && (!cats.ContainsKey(m) || !cats[m].Member.Contains(catFilter))) continue;
                bool cm; if (ColorSearch(q, m, out cm)) { if (!cm) continue; }
                else if (q.Length > 0 && m.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && m.Folder.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && (m.Info == null || m.Info.Author.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                var st = analysis != null && analysis.Store.Root == store ? analysis.StatsOf(m) : null;
                var it = new ListViewItem((i + 1).ToString()) { Tag = m, UseItemStyleForSubItems = true };
                it.SubItems.Add(m.Enabled ? "✓" : "–");
                it.SubItems.Add(m.DisplayName);
                it.SubItems.Add(m.Info != null ? Util.Clip(m.Info.Version, 10) : "");
                it.SubItems.Add(st != null && m.Enabled ? st.Wins.ToString() : "");
                it.SubItems.Add(st != null && m.Enabled && st.Losses > 0 ? st.Losses.ToString() : "");
                it.SubItems.Add(Notes(m, st));
                it.SubItems.Add(m.Overwrite ? "✓" : "");
                it.ForeColor = !m.Enabled ? Theme.Muted : m.FolderMissing || (m.Info != null && m.Info.ParseError != null) ? Theme.Bad : Theme.Text;
                it.BackColor = ModRowBack(m);
                int mc = ColorOf(m);
                it.ToolTipText = m.Folder + (m.Info != null && m.Info.Author.Length > 0 ? "\nby " + m.Info.Author : "") + (mc >= 0 ? "\ncolour: " + ColorName(mc) : "");
                if (selected.Contains(m.Folder)) it.Selected = true;
                lvMods.Items.Add(it);
            }
            lvMods.EndUpdate();
            try { if (lvMods.Items.Count > 0) lvMods.TopItem = lvMods.Items[Math.Min(topIndex, lvMods.Items.Count - 1)]; } catch { }
            TintRelated();
        }

        string Notes(ModEntry m, ModStats st)
        {
            if (m.FolderMissing) return "✖ folder missing";
            if (m.Info != null && m.Info.ParseError != null) return "✖ install.xml error";
            if (m.NewlyDiscovered) return "★ new";
            if (st == null || !m.Enabled) return "";
            var n = new List<string>();
            if (st.Targets > 0 && st.Wins == 0) n.Add("✖ no effect");
            if (st.Missing > 0)
            {
                string w; int risk = st.MissingEntries.Count == 0 ? 2 : st.MissingEntries.Max(e => Doctor.MissingRisk(store.LmlDir, m, st, e, out w));
                n.Add(risk == 2 ? "⚠ " + st.Missing + " missing" : "◌ " + st.Missing + " trimmed");
            }
            int ex = ModEditor.CountExcluded(m, store.LmlDir); if (ex > 0) n.Add("✂ " + ex + " excluded");
            var upd = modUpdates.FirstOrDefault(u => u.Folder == m.Folder); if (upd != null) n.Add("↑ " + upd.Latest);
            if (analysis != null && analysis.Findings.Any(f => f.Area == "Graphics" && f.Sev >= Severity.High && f.Mods.Contains(m.Folder))) n.Add("◐ graphics");
            return string.Join("  ", n);
        }

        void TintRelated()
        {
            var cur = CurrentMod();
            if (analysis == null || analysis.Store.Root != store) return;
            var st = cur != null ? analysis.StatsOf(cur) : null;
            lvMods.BeginUpdate();
            foreach (ListViewItem it in lvMods.Items)
            {
                var m = (ModEntry)it.Tag;
                Color bg = ModRowBack(m);
                if (st != null && m != cur)
                {
                    if (st.Beats.Contains(m)) bg = Color.FromArgb(32, 58, 47);      // selected mod overrides this one
                    else if (st.LosesTo.Contains(m)) bg = Color.FromArgb(66, 36, 40); // this one overrides the selected mod
                }
                if (it.BackColor != bg) it.BackColor = bg;
            }
            lvMods.EndUpdate();
        }

        ModEntry CurrentMod() { var it = lvMods.SelectedItems.Cast<ListViewItem>().FirstOrDefault(); return it != null ? (ModEntry)it.Tag : null; }
        List<ModEntry> SelectedMods() { return lvMods.SelectedItems.Cast<ListViewItem>().Select(i => (ModEntry)i.Tag).ToList(); }

        void SelectMod(ModEntry m)
        {
            if (m == null) return;
            if (tbSearch.Text.Length > 0) tbSearch.Text = "";
            foreach (ListViewItem it in lvMods.Items) it.Selected = it.Tag == m;
            var sel = lvMods.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Tag == m);
            if (sel != null) { sel.EnsureVisible(); lvMods.Focus(); }
            tabs.SelectedTab = tpDetails;
        }

        void ToggleSel() { var sel = SelectedMods(); if (sel.Count == 0) return; bool v = !sel[0].Enabled; foreach (var m in sel) m.Enabled = v; MarkDirty((v ? "Enabled " : "Disabled ") + sel.Count + " mod(s)"); FillMods(); QueueAnalyze(); }
        void ToggleOverwrite() { var sel = SelectedMods(); if (sel.Count == 0) return; bool v = !sel[0].Overwrite; foreach (var m in sel) m.Overwrite = v; MarkDirty("Overwrite flag " + (v ? "on" : "off") + " for " + sel.Count + " mod(s)"); FillMods(); QueueAnalyze(); }

        void BuildModMenu(System.ComponentModel.CancelEventArgs e)
        {
            cmMods.Items.Clear();
            var m = CurrentMod(); if (m == null) { e.Cancel = true; return; }
            cmMods.Items.Add(ColorMenu(SelectedMods()));
            cmMods.Items.Add(new ToolStripSeparator());
            cmMods.Items.Add("Open folder", null, (s, a) => OpenPath(m.FullPath(store.LmlDir)));
            cmMods.Items.Add("Open install.xml", null, (s, a) => OpenPath(Util.ResolveCI(m.FullPath(store.LmlDir), "install.xml")));
            var urls = UrlsFor(m);
            if (urls.Count > 0) foreach (var u in urls) { var uu = u; cmMods.Items.Add("Open " + Util.Clip(u, 70), null, (s, a) => SettingsDialog.Open(uu)); }
            cmMods.Items.Add("Find on Nexus…", null, (s, a) => FindOnNexus(m));
            cmMods.Items.Add("Web pages for instructions…", null, (s, a) => EditUrls(m));
            cmMods.Items.Add("Show its Doctor findings", null, (s, a) => { tbFindMod = m.Folder; tabs.SelectedTab = tpDoctor; FillFindings(); });
            cmMods.Items.Add("Aliases (names authors use for it)…", null, (s, a) => EditAliases(m));
            cmMods.Items.Add("Paste author notes / comments…", null, (s, a) => PasteNotes(m));
            cmMods.Items.Add(new ToolStripSeparator());
            cmMods.Items.Add(m.Enabled ? "Disable (what-if)" : "Enable", null, (s, a) => ToggleSel());
            cmMods.Items.Add(m.Overwrite ? "Clear LML Overwrite flag" : "Set LML Overwrite flag", null, (s, a) => ToggleOverwrite());
            cmMods.Items.Add("Rename (name in mods.xml only)…", null, (s, a) => { var n = Prompt.Text(this, "Rename", "Display name for " + m.Folder + ":", m.Name); if (!string.IsNullOrWhiteSpace(n)) { m.Name = n.Trim(); MarkDirty("Renamed " + m.Folder); FillMods(); } });
            cmMods.Items.Add("Move to top\tCtrl+Shift+↑", null, (s, a) => MoveSel(int.MinValue));
            cmMods.Items.Add("Move up\tCtrl+↑", null, (s, a) => MoveSel(-1));
            cmMods.Items.Add("Move down\tCtrl+↓", null, (s, a) => MoveSel(1));
            cmMods.Items.Add("Move to bottom (wins)\tCtrl+Shift+↓", null, (s, a) => MoveSel(int.MaxValue));
            cmMods.Items.Add("Move to position #…\tCtrl+G", null, (s, a) => MoveToPosition());
            cmMods.Items.Add("Move directly below…", null, (s, a) => MoveRelative(m, true));
            cmMods.Items.Add("Move directly above…", null, (s, a) => MoveRelative(m, false));
            if (ModEditor.CountExcluded(m, store.LmlDir) > 0) cmMods.Items.Add("Restore excluded files", null, (s, a) => RestoreExcluded(m));
            if (store.Mods.Any(x => x.FolderMissing)) cmMods.Items.Add("Remove entries whose folder is missing", null, (s, a) => { store.RemoveMissing(); MarkDirty("Removed missing entries"); FillMods(); QueueAnalyze(); });
            cmMods.Items.Add(new ToolStripSeparator());
            cmMods.Items.Add("Install / update / remove mods in LML Mod Manager…", null, (s, a) => OpenLmlManager());
            foreach (ToolStripItem i in cmMods.Items) i.ForeColor = Theme.Text;
            e.Cancel = false;
        }

        void MoveRelative(ModEntry m, bool below)
        {
            using (var f = new Form { Text = (below ? "Move below…" : "Move above…"), Font = Theme.UiFont, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(420, 520), FormBorderStyle = FormBorderStyle.SizableToolWindow })
            {
                var lb = new ListBox { Dock = DockStyle.Fill, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, IntegralHeight = false };
                lb.Items.AddRange(store.Mods.Where(x => x != m).Cast<object>().ToArray());
                lb.DoubleClick += (s, e) => f.DialogResult = DialogResult.OK;
                Dialogs.Dress(f, "advisor", below ? "Move below…" : "Move above…", "Pick the mod it should go " + (below ? "below" : "above") + ". Double-click to choose."); f.Controls.Add(lb); Theme.Apply(f);
                if (f.ShowDialog(this) != DialogResult.OK || lb.SelectedItem == null) return;
                var t = (ModEntry)lb.SelectedItem;
                store.Mods.Remove(m); store.Mods.Insert(store.Mods.IndexOf(t) + (below ? 1 : 0), m);
                MarkDirty("Moved " + m.DisplayName + (below ? " below " : " above ") + t.DisplayName); FillMods(); SelectMod(m); QueueAnalyze();
            }
        }

        // ================================================================== details
        void ShowModDetails()
        {
            var m = CurrentMod();
            lvFiles.BeginUpdate(); lvFiles.Items.Clear();
            rtModHead.Clear();
            if (m == null || store == null) { lvFiles.EndUpdate(); return; }
            var st = analysis != null ? analysis.StatsOf(m) : new ModStats();
            AppendRt(rtModHead, m.DisplayName + "\n", Theme.Title, Theme.Accent);
            var info = m.Info ?? new InstallInfo();
            AppendRt(rtModHead, "#" + (store.Mods.IndexOf(m) + 1) + " · lml\\" + m.Folder.Replace('/', '\\') + "   " + (m.Enabled ? "enabled" : "disabled") + (m.Overwrite ? " · Overwrite flag" : "") + "\n", Theme.UiFont, Theme.Muted);
            if (info.Author.Length > 0 || info.Version.Length > 0) AppendRt(rtModHead, "by " + info.Author + (info.Version.Length > 0 ? "   v" + info.Version : "") + "\n", Theme.UiFont, Theme.Text);
            foreach (var u in UrlsFor(m)) AppendRt(rtModHead, u + "\n", new Font(Theme.UiFont, FontStyle.Underline), Theme.Accent);
            if (info.ParseError != null) AppendRt(rtModHead, "install.xml error: " + info.ParseError + "\n", Theme.UiFont, Theme.Bad);
            AppendRt(rtModHead, string.Format("{0} game files · wins {1} · overridden on {2} · {3} not in folder · {4} streamed assets · {5} data files{6}\n", st.Targets, st.Wins, st.Losses, st.Missing, st.StreamAssets, st.DataFiles, st.Bytes > 0 ? " · " + Util.HumanSize(st.Bytes) + " on disk" : ""), Theme.UiFont, Theme.Text);
            if (st.Beats.Count > 0) AppendRt(rtModHead, "Overrides: " + string.Join(", ", st.Beats.Select(x => x.DisplayName)) + "\n", Theme.UiFont, Theme.Good);
            if (st.LosesTo.Count > 0) AppendRt(rtModHead, "Overridden by: " + string.Join(", ", st.LosesTo.Select(x => x.DisplayName)) + "\n", Theme.UiFont, Theme.Bad);
            if (info.Groups.Count > 0) AppendRt(rtModHead, "Option groups: " + string.Join(", ", info.Groups.Select(g => g.Name + (m.DisabledGroupNames().Contains(g.Name) ? " (off)" : ""))) + "  — toggle them in LML's own Mod Manager.\n", Theme.UiFont, Theme.Muted);
            if (analysis != null)
            {
                foreach (var t in analysis.Targets.Where(t => t.Providers.Any(p => p.Mod == m)).OrderBy(t => t.Winner.Mod == m ? 1 : 0).ThenBy(t => t.Class.Family).ThenBy(t => t.Display))
                {
                    var mine = t.Providers.Last(p => p.Mod == m);
                    string stTxt; Color c;
                    var others = t.DistinctMods().Where(x => x != m).ToList();
                    if (t.Winner.Mod != m) { stTxt = "overridden by " + t.Winner.Mod.DisplayName; c = Theme.Bad; }
                    else if (others.Count > 0) { stTxt = "wins over " + string.Join(", ", others.Select(x => x.DisplayName)); c = Theme.Good; }
                    else { stTxt = "unique"; c = Theme.Text; }
                    var it = new ListViewItem(t.Display) { Tag = mine, ForeColor = c, BackColor = Theme.Panel, UseItemStyleForSubItems = true };
                    it.SubItems.Add(t.Class.Family); it.SubItems.Add(stTxt); it.SubItems.Add(Util.NormRel(mine.Entry.FilePath));
                    it.ToolTipText = t.Class.Why;
                    lvFiles.Items.Add(it);
                }
                foreach (var me in st.MissingEntries)
                {
                    string why; int risk = Doctor.MissingRisk(store.LmlDir, m, st, me, out why);
                    lvFiles.Items.Add(new ListViewItem(new[] { Util.NormRel(me.FilePath) + (me.Line > 0 ? "  (install.xml line " + me.Line + ")" : ""), "", risk == 2 ? "not in folder — matters" : "not in folder (removed option)", why }) { ForeColor = risk == 2 ? Theme.Sev[2] : Theme.Muted, BackColor = Theme.Panel });
                }
            }
            lvFiles.EndUpdate();
        }

        // ---- clickable mod names inside the detail text
        readonly Dictionary<RichTextBox, List<Tuple<int, int, ModEntry>>> rtLinks = new Dictionary<RichTextBox, List<Tuple<int, int, ModEntry>>>();

        void Linkify(RichTextBox rt, IEnumerable<string> preferFolders)
        {
            var links = new List<Tuple<int, int, ModEntry>>(); rtLinks[rt] = links;
            if (store == null) return;
            string text = rt.Text;
            var pref = new HashSet<string>(preferFolders ?? new string[0], StringComparer.OrdinalIgnoreCase);
            // longest names first so "Terrain Textures Overhaul - South" wins over "Terrain Textures Overhaul"
            foreach (var m in store.Mods.Where(x => !x.FolderMissing).OrderByDescending(x => pref.Contains(x.Folder)).ThenByDescending(x => x.DisplayName.Length))
            {
                string n = m.DisplayName; if (n.Length < 3) continue;
                bool quotedOnly = !pref.Contains(m.Folder) || n.Length < 5;
                int i = 0;
                while ((i = text.IndexOf(n, i, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    int end = i + n.Length;
                    bool quoted = i > 0 && end < text.Length && (text[i - 1] == '"' || text[i - 1] == '“') && (text[end] == '"' || text[end] == '”');
                    bool wordEdge = (i == 0 || !char.IsLetterOrDigit(text[i - 1])) && (end >= text.Length || !char.IsLetterOrDigit(text[end]));
                    if ((quoted || (!quotedOnly && wordEdge)) && !links.Any(l => i < l.Item1 + l.Item2 && end > l.Item1))
                        links.Add(Tuple.Create(i, n.Length, m));
                    i = end;
                }
            }
            int keepS = rt.SelectionStart;
            foreach (var l in links)
            {
                rt.Select(l.Item1, l.Item2);
                var f = rt.SelectionFont ?? Theme.UiFont;
                rt.SelectionFont = new Font(f, f.Style | FontStyle.Underline);
                rt.SelectionColor = Theme.Accent;
            }
            rt.Select(keepS, 0);
        }

        Tuple<int, int, ModEntry> LinkAt(RichTextBox rt, Point p)
        {
            List<Tuple<int, int, ModEntry>> links; if (!rtLinks.TryGetValue(rt, out links) || links.Count == 0) return null;
            int ci = rt.GetCharIndexFromPosition(p);
            var cp = rt.GetPositionFromCharIndex(ci);
            if (Math.Abs(cp.Y - p.Y) > rt.Font.Height + 6) return null;
            return links.FirstOrDefault(l => ci >= l.Item1 && ci < l.Item1 + l.Item2);
        }

        void HookLinks(RichTextBox rt)
        {
            rt.MouseMove += (s, e) => rt.Cursor = LinkAt(rt, e.Location) != null ? Cursors.Hand : Cursors.IBeam;
            rt.MouseUp += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || rt.SelectionLength > 0) return;
                var l = LinkAt(rt, e.Location); if (l == null) return;
                ShowModCard(l.Item3, rt.PointToScreen(e.Location));
            };
        }

        void ShowModCard(ModEntry m, Point screen)
        {
            if (m == null || store == null) return;
            int pos = store.Mods.IndexOf(m) + 1;
            var st = analysis != null && analysis.Store.Root == store ? analysis.StatsOf(m) : new ModStats();
            var facts = new List<KeyValuePair<string, string>>();
            Action<string, string> fact = (k, v) => facts.Add(new KeyValuePair<string, string>(k, v));
            fact("Position", "#" + pos + " of " + store.Mods.Count + (pos == store.Mods.Count ? " (bottom — wins everything it touches)" : "") + (m.Enabled ? "" : " · DISABLED") + (m.Overwrite ? " · Overwrite on" : ""));
            if (m.Info != null)
            {
                fact("Version", m.Info.Version + (m.Info.Author.Length > 0 ? "   by " + m.Info.Author : ""));
            }
            fact("Folder", "lml\\" + m.Folder);
            Categories.Info cinfo; if (cats.TryGetValue(m, out cinfo)) fact("Category", string.Join(", ", cinfo.Member));
            if (analysis != null)
            {
                var fam = analysis.Targets.Where(t => t.Providers.Any(p => p.Mod == m)).GroupBy(t => t.Class.Family).OrderByDescending(g => g.Count()).Take(4).Select(g => g.Key + " (" + g.Count() + ")");
                fact("Changes", string.Join(", ", fam));
                fact("Result", st.Wins + " file(s) used, " + st.Losses + " overridden" + (st.LosesTo.Count > 0 ? " by " + string.Join(", ", st.LosesTo.Take(3).Select(x => x.DisplayName)) + (st.LosesTo.Count > 3 ? " +" + (st.LosesTo.Count - 3) : "") : ""));
                if (st.Missing > 0) { string w; int r = st.MissingEntries.Count == 0 ? 2 : st.MissingEntries.Max(e => Doctor.MissingRisk(store.LmlDir, m, st, e, out w)); fact("Not in folder", st.Missing + (r == 2 ? " — includes files it relies on" : " — removed options, harmless")); }
                var fs = analysis.Findings.Where(f => f.Mods.Contains(m.Folder) && !memory.Muted.Contains(f.Key)).ToList();
                if (fs.Count > 0) fact("Doctor", fs.Count + " finding(s), worst: " + fs.Max(f => f.Sev));
            }
            if (st.TextureBytes > 0) fact("Textures", Util.HumanSize(st.TextureBytes) + " in " + st.TextureFiles + " .ytd file(s) used by the game");
            var mu = modUpdates.FirstOrDefault(u => u.Folder == m.Folder);
            if (mu != null) fact("Update", mu.Latest + " on Nexus (you have " + mu.Installed + ")");
            var rel = rules.Where(r => r.Mod == m.Folder || r.Other == m.Folder).ToList();
            if (rel.Count > 0) fact("Advisor", rel.Count + " rule(s), " + rel.Count(r => Advisor.Satisfied(r, store.Mods) == false) + " not met");
            var buttons = new List<KeyValuePair<string, Action>>
            {
                new KeyValuePair<string, Action>("Show in list", () => SelectMod(m)),
                new KeyValuePair<string, Action>("Open folder", () => OpenPath(Path.Combine(store.LmlDir, m.Folder))),
            };
            if (mu != null) buttons.Add(new KeyValuePair<string, Action>("Get update", () => SettingsDialog.Open(mu.Url + "?tab=files")));
            if (m.Info != null && !string.IsNullOrEmpty(m.Info.Link)) buttons.Add(new KeyValuePair<string, Action>("Mod page", () => SettingsDialog.Open(m.Info.Link)));
            if (analysis != null && analysis.Findings.Any(f => f.Mods.Contains(m.Folder))) buttons.Add(new KeyValuePair<string, Action>("Its findings", () => { tbFindMod = m.Folder; tabs.SelectedTab = tpDoctor; FillFindings(); }));
            new ModCard(m.DisplayName, facts, buttons).ShowNear(screen, this);
        }

        static void AppendRt(RichTextBox rt, string text, Font f, Color c) { rt.SelectionStart = rt.TextLength; rt.SelectionLength = 0; rt.SelectionFont = f; rt.SelectionColor = c; rt.AppendText(text); }

        void ExcludeSelectedFiles()
        {
            var m = CurrentMod(); if (m == null || analysis == null) return;
            var keys = lvFiles.SelectedItems.Cast<ListViewItem>().Select(i => i.Tag as Provider).Where(p => p != null).Select(p => analysis.Targets.First(t => t.Providers.Contains(p)).Key).Distinct().ToList();
            if (keys.Count == 0) return;
            if (MessageBox.Show(this, "Exclude " + keys.Count + " file(s) from " + m.DisplayName + "?\n\n" + string.Join("\n", keys.Take(12).Select(Analyzer.Display)) + "\n\nThe entries are commented out in its install.xml (a backup is kept in SageData). Streamed files inside folders are moved to SageData\\excluded. Use 'Restore excluded files' to undo.", "Exclude files", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            DoExclude(m, keys);
        }

        bool PreExcludeSnapshot(string what)
        {
            if (backups == null) { MessageBox.Show(this, "Backups are unavailable, so Sage won't edit install.xml files.", "Exclude"); return false; }
            try { Log("Snapshot: " + Path.GetFileName(backups.Snapshot("pre-exclude", what)) + " (verified)"); return true; }
            catch (Exception ex) { MessageBox.Show(this, "Snapshot failed, nothing was changed:\n" + ex.Message, "Exclude"); return false; }
        }

        void DoExclude(ModEntry m, IEnumerable<string> keys)
        {
            if (!PreExcludeSnapshot("Exclude files from " + m.DisplayName)) return;
            try
            {
                foreach (var l in ModEditor.Exclude(m, keys, store.LmlDir, dataDir)) Log("  " + m.DisplayName + ": " + l);
                ReparseMod(m); QueueAnalyze(); Analyze();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Exclude failed"); }
        }

        void RestoreExcluded(ModEntry m)
        {
            if (m == null) return;
            try { foreach (var l in ModEditor.RestoreAll(m, store.LmlDir, dataDir)) Log("  " + m.DisplayName + ": " + l); ReparseMod(m); Analyze(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Restore failed"); }
        }

        void ReparseMod(ModEntry m)
        {
            string ix = Util.ResolveCI(m.FullPath(store.LmlDir), "install.xml");
            if (ix != null) m.Info = InstallParser.ParseFile(ix);
        }

        // ================================================================== doctor
        void FillFindings()
        {
            if (btFindMod != null)
            {
                var fm = tbFindMod != null && store != null ? store.Mods.FirstOrDefault(x => x.Folder == tbFindMod) : null;
                btFindMod.Visible = fm != null || findCat != null;
                if (fm != null) btFindMod.Text = "✕  only: " + Util.Clip(fm.DisplayName, 30); else if (findCat != null) btFindMod.Text = "✕  only: " + findCat + " mods";
            }
            lvFind.BeginUpdate(); lvFind.Items.Clear();
            if (analysis != null)
                foreach (var f in analysis.Findings.Where(FindingVisible))
                {
                    var it = new ListViewItem(f.Sev.ToString().ToUpperInvariant()) { Tag = f, UseItemStyleForSubItems = false, BackColor = Theme.Panel };
                    it.SubItems[0].ForeColor = Theme.Sev[(int)f.Sev]; it.SubItems[0].Font = Theme.UiBold;
                    it.SubItems.Add(f.Area).ForeColor = Theme.Muted;
                    it.SubItems.Add(f.Title).ForeColor = Theme.Text;
                    foreach (ListViewItem.ListViewSubItem si in it.SubItems) si.BackColor = Theme.Panel;
                    lvFind.Items.Add(it);
                }
            lvFind.EndUpdate();
            tpDoctor.Text = analysis == null ? "Doctor" : "Doctor (" + analysis.Findings.Count(f => f.Sev >= Severity.High && !memory.Muted.Contains(f.Key)) + ")";
            tabs.Invalidate();
            if (lvFind.Items.Count > 0) lvFind.Items[0].Selected = true; else { rtFind.Clear(); fpActions.Controls.Clear(); }
        }

        string tbFindMod; Button btFindMod;

        bool FindingVisible(Finding f)
        {
            if (findCat != null)
            {
                var inCat = new HashSet<string>(ModsIn(findCat).Select(m => m.Folder));
                if (!f.Mods.Any(inCat.Contains)) return false;
            }
            if (tbFindMod != null)
            {
                if (!f.Mods.Contains(tbFindMod)) return false;
                if (!memory.Muted.Contains(f.Key)) return true;
            }
            bool muted = memory.Muted.Contains(f.Key);
            if (cbFindFilter.SelectedIndex == 8) return muted;
            if (muted) return false;
            switch (cbFindFilter.SelectedIndex)
            {
                case 0: return f.Sev >= Severity.Medium;
                case 2: return f.Area == "Graphics" || (f.Area == "Conflict" && f.Title.IndexOf("lighting", StringComparison.OrdinalIgnoreCase) >= 0) || f.Title.IndexOf("weather", StringComparison.OrdinalIgnoreCase) >= 0 || f.Title.IndexOf("render", StringComparison.OrdinalIgnoreCase) >= 0;
                case 3: return f.Area == "Conflict";
                case 4: return f.Area == "Load order";
                case 5: return f.Area == "Mod files";
                case 6: return f.Area == "Environment";
                case 7: return f.Area == "Logs";
                default: return true;
            }
        }

        void ShowFinding()
        {
            var it = lvFind.SelectedItems.Cast<ListViewItem>().FirstOrDefault(); var f = it != null ? it.Tag as Finding : null;
            rtFind.Clear(); fpActions.Controls.Clear();
            if (f == null) return;
            AppendRt(rtFind, f.Title + "\n", Theme.Title, Theme.Sev[(int)f.Sev]);
            AppendRt(rtFind, f.Sev + " · " + f.Area + "\n\n", Theme.UiFont, Theme.Muted);
            AppendRt(rtFind, (f.Detail ?? "") + "\n", Theme.UiFont, Theme.Text);
            if (!string.IsNullOrEmpty(f.Fix)) AppendRt(rtFind, "\n➜ " + f.Fix + "\n", Theme.UiBold, Theme.Good);
            rtFind.SelectionStart = 0; rtFind.ScrollToCaret();
            bool firstAct = true;
            foreach (var a in f.Actions)
            {
                var act = a;
                var ab = MkButton(act.Label, (s, e) => RunAction(act)); ((RetroButton)ab).Primary = firstAct; firstAct = false;
                tipMain.SetToolTip(ab, "Fix: " + act.Label + (act.Kind == "exclude" || act.Kind == "excludeMany" ? " (edits install.xml; a safety snapshot is made first)" : " (what-if until Apply; Undo works)"));
                fpActions.Controls.Add(ab);
            }
            bool isMuted = memory.Muted.Contains(f.Key);
            var mb = MkButton(isMuted ? "Unmute" : "Mute (intended)", (s, e) => { if (isMuted) memory.Muted.Remove(f.Key); else memory.Muted.Add(f.Key); SaveMemory(); FillFindings(); });
            tipMain.SetToolTip(mb, isMuted ? "Show this finding again" : "Hide this finding; Doctor filter → Muted shows it again");
            fpActions.Controls.Add(mb);
            foreach (var folder in f.Mods.Distinct().Take(6))
            {
                var m = store.Mods.FirstOrDefault(x => x.Folder == folder); if (m == null) continue;
                var b = MkButton("→ " + Util.Clip(m.DisplayName, 30), (s, e) => SelectMod(m)); tipMain.SetToolTip(b, "Select " + m.DisplayName + " in the list and open Mod details"); fpActions.Controls.Add(b);
            }
            Linkify(rtFind, f.Mods);
        }

        void RunAction(FixAction a)
        {
            var m = store.Mods.FirstOrDefault(x => x.Folder.Equals(a.Mod ?? "", StringComparison.OrdinalIgnoreCase));
            var o = store.Mods.FirstOrDefault(x => x.Folder.Equals(a.Other ?? "", StringComparison.OrdinalIgnoreCase));
            switch (a.Kind)
            {
                case "disable": if (m != null) { m.Enabled = false; MarkDirty("Disabled " + m.DisplayName); } break;
                case "enable": if (m != null) { m.Enabled = true; MarkDirty("Enabled " + m.DisplayName); } break;
                case "moveAfter": if (m != null && o != null) { store.Mods.Remove(m); store.Mods.Insert(store.Mods.IndexOf(o) + 1, m); MarkDirty("Moved " + m.DisplayName + " below " + o.DisplayName); } break;
                case "moveBefore": if (m != null && o != null) { store.Mods.Remove(m); store.Mods.Insert(store.Mods.IndexOf(o), m); MarkDirty("Moved " + m.DisplayName + " above " + o.DisplayName); } break;
                case "moveBottom": if (m != null) { store.Mods.Remove(m); store.Mods.Add(m); MarkDirty("Moved " + m.DisplayName + " to bottom"); } break;
                case "removeMissing": store.RemoveMissing(); MarkDirty("Removed missing entries"); break;
                case "exclude":
                    if (m != null && a.Other != null)
                    {
                        var keys = a.Other.Split('\n').Where(k => k.Length > 0).ToList();
                        var chosen = ExcludeWizard(m, keys);
                        if (chosen != null && chosen.Count > 0) DoExclude(m, chosen);
                        return;
                    }
                    break;
                case "mergeXml": MergeXml(a.Other); return;
                case "pluginOff": PluginOffAction(a.Other); return;
                case "iniSet": IniSetAction(a.Other); return;
                case "iniKey": case "keyChange": KeyChangeAction(a.Other); return;
                case "openKeys": OpenKeysTab(a.Other); return;
                case "updIgnore": MarkUpToDate(a.Mod, a.Other); return;
                case "excludeMany":
                    {
                        var byMod = (a.Other ?? "").Split('\n').Where(l => l.Contains("\t")).Select(l => l.Split('\t')).GroupBy(p => p[0]).ToList();
                        var lines = byMod.Select(g => "• " + (store.Mods.First(x => x.Folder == g.Key).DisplayName) + ": " + string.Join(", ", g.Select(p => Path.GetFileName(Analyzer.Display(p[1]))).Take(6)) + (g.Count() > 6 ? ", …" : ""));
                        if (MessageBox.Show(this, a.Label + "?\n\nThese entries are commented out in each mod's install.xml (backups kept, reversible per mod via right-click → Restore excluded files):\n\n" + string.Join("\n", lines) + "\n\nEverything else in those mods keeps working.", "One lighting source", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                        if (!PreExcludeSnapshot(a.Label)) return;
                        foreach (var g in byMod)
                        {
                            var mm = store.Mods.FirstOrDefault(x => x.Folder == g.Key); if (mm == null) continue;
                            try { foreach (var l in ModEditor.Exclude(mm, g.Select(p => p[1]), store.LmlDir, dataDir)) Log("  " + mm.DisplayName + ": " + l); ReparseMod(mm); }
                            catch (Exception ex) { Log("Exclude failed for " + mm.DisplayName + ": " + ex.Message); }
                        }
                        FillMods(); Analyze(); return;
                    }
            }
            FillMods(); Analyze();
        }

        /// Shows the exact install.xml lines that would be commented out, each with a tick box. Null = cancelled.
        List<string> ExcludeWizard(ModEntry m, List<string> keys)
        {
            var prev = ModEditor.PreviewExclude(m, keys, store.LmlDir);
            using (var f = new Form { Text = "Exclude files — " + m.DisplayName, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(900, 440), Font = Theme.UiFont, MinimizeBox = false, Padding = new Padding(12) })
            {
                var l = new Label { Dock = DockStyle.Top, Height = 48, UseMnemonic = false, Text = "These lines of " + m.DisplayName + "'s install.xml will be turned into comments, so LML skips them. The rest of the mod keeps working. A copy of install.xml is kept; right-click the mod → Restore excluded files to undo." };
                var cl = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, Font = Theme.Mono, HorizontalScrollbar = true };
                foreach (var p in prev) cl.Items.Add(Analyzer.Display(p.Item1) + (p.Item2 > 0 ? "   — install.xml line " + p.Item2 + ":  " : "   — ") + p.Item3, true);
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
                var cancel = new RetroButton { Text = "Cancel", AutoSize = true }; cancel.Click += (s, e) => f.Close();
                var ok = new RetroButton { Text = "Exclude the ticked lines", AutoSize = true, Primary = true, Margin = new Padding(0, 0, 8, 0) }; ok.Click += (s, e) => { f.DialogResult = DialogResult.OK; f.Close(); };
                bar.Controls.Add(cancel); bar.Controls.Add(ok);
                f.Controls.Add(Theme.Sunk(cl)); f.Controls.Add(l); f.Controls.Add(bar);
                Dialogs.Dress(f, "details", "Exclude files", m.DisplayName + ": skip the ticked files and keep the rest of the mod."); Theme.Apply(f); f.CancelButton = cancel;
                if (f.ShowDialog(this) != DialogResult.OK) return null;
                return prev.Where((p, i) => cl.GetItemChecked(i)).Select(p => p.Item1).ToList();
            }
        }

        // ================================================================== conflicts & graphics
        bool suppressConf;
        void FillConflicts()
        {
            if (analysis == null) return;
            var fams = new[] { "All contested files", "Only medium+ impact" }.Concat(analysis.Conflicts.Select(t => t.Class.Family).Distinct().OrderBy(x => x)).ToList();
            if (cbConfFilter.Items.Count != fams.Count || !fams.SequenceEqual(cbConfFilter.Items.Cast<string>()))
            {
                string prev = cbConfFilter.SelectedItem as string;
                suppressConf = true; cbConfFilter.Items.Clear(); cbConfFilter.Items.AddRange(fams.Cast<object>().ToArray());
                int keep = prev != null ? fams.IndexOf(prev) : -1; cbConfFilter.SelectedIndex = -1; cbConfFilter.SelectedIndex = keep >= 0 ? keep : 1; suppressConf = false;
            }
            string fsel = cbConfFilter.SelectedItem as string ?? "";
            lvConf.BeginUpdate(); lvConf.Items.Clear();
            foreach (var t in analysis.Conflicts.OrderByDescending(t => t.Class.ConflictSeverity).ThenBy(t => t.Class.Family).ThenBy(t => t.Display))
            {
                if (fsel == "Only medium+ impact" && t.Class.ConflictSeverity < Severity.Medium) continue;
                if (fsel != "All contested files" && fsel != "Only medium+ impact" && t.Class.Family != fsel) continue;
                var it = new ListViewItem(t.Display) { Tag = t, BackColor = Theme.Panel, UseItemStyleForSubItems = false };
                it.SubItems.Add(t.Class.Family);
                it.SubItems.Add(t.Class.ConflictSeverity.ToString()).ForeColor = Theme.Sev[(int)t.Class.ConflictSeverity];
                it.SubItems.Add(t.Winner.Mod.DisplayName).ForeColor = Theme.Good;
                it.SubItems.Add(string.Join(" · ", t.DistinctMods().Where(m => m != t.Winner.Mod).Select(m => m.DisplayName))).ForeColor = Theme.Bad;
                foreach (ListViewItem.ListViewSubItem si in it.SubItems) si.BackColor = Theme.Panel;
                it.ToolTipText = t.Class.Why;
                lvConf.Items.Add(it);
            }
            lvConf.EndUpdate();
        }

        void FillGraphics()
        {
            if (analysis == null) return;
            lvGfx.BeginUpdate(); lvGfx.Items.Clear();
            var gfx = analysis.Targets.Where(t => t.Kind == "R" && t.Class.Graphics).OrderBy(t => t.Class.Family).ThenBy(t => t.Winner.Mod.DisplayName).ThenBy(t => t.Display).ToList();
            foreach (var t in gfx)
            {
                var it = new ListViewItem(t.Class.Family) { Tag = t, BackColor = Theme.Panel, UseItemStyleForSubItems = false };
                it.SubItems.Add(t.Display); it.SubItems.Add(t.Winner.Mod.DisplayName).ForeColor = Theme.Good;
                it.SubItems.Add(string.Join(" · ", t.DistinctMods().Where(m => m != t.Winner.Mod).Select(m => m.DisplayName))).ForeColor = Theme.Bad;
                foreach (ListViewItem.ListViewSubItem si in it.SubItems) si.BackColor = Theme.Panel;
                it.SubItems[0].ForeColor = Theme.Muted;
                lvGfx.Items.Add(it);
            }
            lvGfx.EndUpdate();
            var owners = gfx.GroupBy(t => t.Winner.Mod).OrderByDescending(g => g.Count()).Select(g => g.Key.DisplayName + " (" + g.Count() + ")");
            var gAsi = analysis.AsiFiles.Select(Path.GetFileName).Where(f => Knowledge.GraphicsAsi.IsMatch(f)).ToList();
            lblGfx.Text = "Final graphics files come from: " + string.Join(", ", owners) + (gAsi.Count > 0 ? "\nRendering ASI plugins (outside the load order): " + string.Join(", ", gAsi) : "") + "\nDouble-click a row to open the mod that supplies it.";
        }

        // ================================================================== advisor
        bool fillingRules;
        void ApplyDecisions()
        {
            foreach (var r in rules)
            {
                bool d; if (memory.Decisions.TryGetValue(r.Id, out d)) r.Decision = d;
                else if (r.Decision == null) r.Decision = r.Confidence >= 0.75 && (r.Kind == RuleKind.After || r.Kind == RuleKind.Bottom || r.Kind == RuleKind.Top);
            }
        }

        void FillRules()
        {
            if (store == null) return;
            fillingRules = true;
            Func<string, string> nm = f => { var m = store.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
            lvRules.BeginUpdate(); lvRules.Items.Clear();
            var hidden = new HashSet<string>(store.Mods.Where(m => !m.Enabled).Select(m => m.Folder));
            Func<OrderRule, int> rank = r => { var ok = Advisor.Satisfied(r, store.Mods); return ok == false ? 0 : r.Kind == RuleKind.Tip || r.Kind == RuleKind.RequiresMissing ? 1 : ok == true ? 3 : 2; };
            foreach (var r in rules.Where(r => !hidden.Contains(r.Mod)).OrderBy(rank).ThenByDescending(r => r.Confidence))
            {
                var ok = Advisor.Satisfied(r, store.Mods);
                string badge = r.Kind == RuleKind.Tip ? "TIP" : r.Kind == RuleKind.RequiresMissing ? "CHECK" : ok == null ? "n/a" : ok.Value ? "OK" : r.Kind == RuleKind.RequiresTool || r.Kind == RuleKind.Requires ? "MISSING" : "VIOLATED";
                var it = new ListViewItem(r.Describe(nm)) { Tag = r, Checked = r.Decision == true, BackColor = Theme.Panel, UseItemStyleForSubItems = false };
                it.SubItems.Add(badge).ForeColor = ok == null ? Theme.Muted : ok.Value ? Theme.Good : Theme.Bad;
                it.SubItems.Add((int)(r.Confidence * 100) + "%").ForeColor = Theme.Muted;
                it.SubItems.Add(r.Source).ForeColor = Theme.Muted;
                foreach (ListViewItem.ListViewSubItem si in it.SubItems) si.BackColor = Theme.Panel;
                it.SubItems[0].ForeColor = Theme.Text;
                lvRules.Items.Add(it);
            }
            int need = 300;
            foreach (ListViewItem it in lvRules.Items) need = Math.Max(need, TextRenderer.MeasureText(it.Text, lvRules.Font).Width + 34);
            lvRules.Columns[0].Width = Math.Min(need, 900);
            lvRules.EndUpdate();
            fillingRules = false;
            UpdateHeaders();
            int viol = rules.Count(r => Advisor.Satisfied(r, store.Mods) == false);
            tpAdvisor.Text = viol > 0 ? "Advisor (" + viol + ")" : "Advisor"; tabs.Invalidate();
        }

        void ShowRule()
        {
            var it = lvRules.SelectedItems.Cast<ListViewItem>().FirstOrDefault(); var r = it != null ? it.Tag as OrderRule : null;
            rtRule.Clear(); if (r == null) return;
            Func<string, string> nm = f => { var m = store.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
            AppendRt(rtRule, r.Describe(nm) + "\n", Theme.Title, Theme.Accent);
            AppendRt(rtRule, "Confidence " + (int)(r.Confidence * 100) + "% · " + r.Source + "\n\n", Theme.UiFont, Theme.Muted);
            AppendRt(rtRule, "“" + r.Evidence + "”\n\n", new Font("Segoe UI", 10f, FontStyle.Italic), Theme.Text);
            if (!string.IsNullOrEmpty(r.SourceUrl)) AppendRt(rtRule, r.SourceUrl + "\n", Theme.UiFont, Theme.Accent);
            if (r.AllSources.Count > 1) AppendRt(rtRule, "Sources: " + string.Join(" · ", r.AllSources) + "\n", Theme.UiFont, Theme.Muted);
            if (r.AgainstVotes > 0) AppendRt(rtRule, "⚠ Other sources say the opposite order. Check the evidence before trusting either rule.\n", Theme.UiFont, Theme.Bad);
            if (r.Community) AppendRt(rtRule, "This comes from users, not the mod's author. One comment is weak evidence; agreement between several users counts more.\n", Theme.UiFont, Theme.Muted);
            switch (r.Kind)
            {
                case RuleKind.RequiresTool: AppendRt(rtRule, "\nSage checks the game folder for this tool's files.", Theme.UiFont, Theme.Muted); break;
                case RuleKind.RequiresMissing: AppendRt(rtRule, "\nThe author lists this as needed, and Sage can't match it to an installed mod. If you do have it under another name, right-click that mod → Aliases and add this name.", Theme.UiFont, Theme.Muted); break;
                case RuleKind.Tip: AppendRt(rtRule, "\nA conditional tip that applies to your setup. Read it; it isn't used for reordering.", Theme.UiFont, Theme.Muted); break;
                default: AppendRt(rtRule, "\nTick the rule to use it for Preview/Apply. Your choice is remembered.", Theme.UiFont, Theme.Muted); break;
            }
            Linkify(rtRule, new[] { r.Mod, r.Other });
        }

        void MineInstructions(bool webToo, bool selectedOnly)
        {
            if (store == null || busyWeb) return;
            var targets = selectedOnly ? SelectedMods() : store.Mods.Where(m => !m.FolderMissing).ToList();
            if (targets.Count == 0) { MessageBox.Show(this, "Select one or more mods first.", "Advisor"); return; }
            busyWeb = true; tabs.SelectedTab = tpAdvisor;
            web.NexusApiKey = settings.NexusKey; web.CacheTtl = TimeSpan.FromHours(Math.Max(0, settings.CacheHours));
            Advisor.GameDir = store.GameDir;
            var miner = new Miner(store.Mods, memory.Aliases, Advisor.Relatedness(analysis));
            bool readmes = settings.ScanReadmes || !webToo;
            var urlMap = targets.ToDictionary(m => m, m => UrlsFor(m));
            Log((webToo ? "Reading author pages, Nexus comments and forum threads for " : "Scanning readmes of ") + targets.Count + " mod(s)…" + (webToo && string.IsNullOrEmpty(settings.NexusKey) ? " (no Nexus API key: public pages only, which Nexus may block)" : ""));
            var found = new List<OrderRule>();
            int pagesRead = 0, postsRead = 0, pageErrors = 0, readmesRead = 0;
            var noPage = new List<string>(); var discovered = new List<string>(); string searchError = null; var lastError = "";
            Task.Run(() =>
            {
                int i = 0;
                foreach (var m in targets)
                {
                    i++; var mm = m;
                    BeginInvoke(new Action(() => stMid.Text = "Advisor " + i + "/" + targets.Count + ": " + mm.DisplayName));
                    if (readmes)
                        foreach (var doc in Advisor.LocalDocs(m, store.LmlDir))
                        { readmesRead++; lock (found) found.AddRange(miner.Mine(doc.Value, m, "readme: " + Path.GetFileName(doc.Key) + " (" + m.DisplayName + ")", doc.Key, true)); }
                    string pasted; if (memory.Notes.TryGetValue(m.Folder, out pasted) && pasted.Length > 0) lock (found) found.AddRange(miner.Mine(pasted, m, "your notes (" + m.DisplayName + ")", null, true));
                    if (!webToo) continue;
                    if (urlMap[m].Count == 0 && searchError == null)
                    {   // no <Link> in install.xml and none saved: look the mod up on Nexus by name
                        try
                        {
                            string q = m.Info != null && m.Info.Name.Length > 0 ? m.Info.Name : m.DisplayName;
                            var hit = WebFetcher.BestMatch(web.SearchNexus(q), q, m.Info != null ? m.Info.Author : "");
                            if (hit == null && !string.Equals(q, m.DisplayName, StringComparison.OrdinalIgnoreCase)) hit = WebFetcher.BestMatch(web.SearchNexus(m.DisplayName), m.DisplayName, m.Info != null ? m.Info.Author : "");
                            if (hit != null)
                            {
                                string url = "https://www.nexusmods.com/" + WebFetcher.NexusGame + "/mods/" + hit[0];
                                urlMap[m].Add(url);
                                lock (discovered) discovered.Add(m.DisplayName + " → " + hit[1] + " by " + hit[2] + " (#" + hit[0] + ")");
                                BeginInvoke(new Action(() => { List<string> l; if (!memory.Urls.TryGetValue(mm.Folder, out l)) memory.Urls[mm.Folder] = l = new List<string>(); if (!l.Contains(url)) l.Add(url); Log("  found on Nexus: " + mm.DisplayName + " → " + url); }));
                            }
                        }
                        catch (Exception ex) { searchError = ex.Message; BeginInvoke(new Action(() => Log("  Nexus search unavailable: " + searchError))); }
                    }
                    if (urlMap[m].Count == 0) { lock (noPage) noPage.Add(m.DisplayName); continue; }
                    var queue = new List<string>(urlMap[m]); var done = new HashSet<string>();
                    for (int qi = 0; qi < queue.Count && qi < 8; qi++)
                    {
                        string url = queue[qi]; if (!done.Add(url)) continue;
                        var fr = web.FetchPage(url, true); pagesRead++;
                        if (fr.Error != null) { pageErrors++; lastError = fr.Error; var e2 = fr.Error; BeginInvoke(new Action(() => Log("  " + mm.DisplayName + ": " + e2))); }
                        int? nid = Util.NexusModId(url);
                        bool ownNexus = nid.HasValue && nid == Util.NexusModId(m.Info != null ? m.Info.Link : null) || qi == 0;
                        var got = new List<OrderRule>();
                        if (fr.Posts.Count >= 2)
                        {   // a thread: the opening post / posts by the mod's author count as author advice, the rest as community
                            foreach (var post in fr.Posts)
                            {
                                bool byAuthor = post.Author.Length > 1 && m.Info != null && m.Info.Author.IndexOf(post.Author, StringComparison.OrdinalIgnoreCase) >= 0;
                                var rs = miner.Mine(post.Text, m, (byAuthor ? "author post" : "user " + (post.Author.Length > 0 ? post.Author : "#" + fr.Posts.IndexOf(post))) + " @ " + Util.Clip(fr.Title ?? url, 40), url, byAuthor);
                                foreach (var r in rs) r.Community = !byAuthor;
                                got.AddRange(rs); postsRead++;
                            }
                        }
                        else if (!string.IsNullOrEmpty(fr.Text))
                            got.AddRange(miner.Mine(fr.Text + "\n" + string.Join("\n", fr.Links), m, (nid.HasValue ? "Nexus: " : "Web: ") + (string.IsNullOrEmpty(fr.Title) ? url : Util.Clip(fr.Title, 60)), url, ownNexus));
                        if (nid.HasValue && ownNexus)
                        {   // the mod's Nexus comments (best effort)
                            string note; var posts = web.FetchNexusComments(nid.Value, fr.RawHtml, true, out note);
                            foreach (var post in posts)
                            {
                                bool byAuthor = post.Author.Length > 1 && m.Info != null && m.Info.Author.IndexOf(post.Author, StringComparison.OrdinalIgnoreCase) >= 0;
                                var rs = miner.Mine(post.Text, m, (byAuthor ? "author comment" : "Nexus comment by " + (post.Author.Length > 0 ? post.Author : "user")), url + "?tab=posts", byAuthor);
                                foreach (var r in rs) r.Community = !byAuthor;
                                got.AddRange(rs); postsRead++;
                            }
                            if (note != null && posts.Count == 0) { var n2 = note; BeginInvoke(new Action(() => Log("  " + mm.DisplayName + " comments: " + n2))); }
                        }
                        // follow forum threads linked from the author's page (support / compatibility topics)
                        if (ownNexus)
                            foreach (var l in fr.Links.Where(l => Regex.IsMatch(l, @"forums\.nexusmods\.com/(index\.php\?/)?topic/|rdr2mods\.com/forums/topic/|reddit\.com/r/[^/]+/comments/", RegexOptions.IgnoreCase)).Distinct().Take(3))
                                if (!queue.Contains(l)) queue.Add(l);
                        lock (found) found.AddRange(got);
                        var ver = fr.Version; var c = fr.FromCache; int n = got.Count; string u2 = url;
                        BeginInvoke(new Action(() =>
                        {
                            Log("  " + mm.DisplayName + ": " + n + " rule(s) from " + u2 + (c ? " (cached)" : "") + (fr.Posts.Count >= 2 ? " — " + fr.Posts.Count + " posts" : ""));
                            if (!string.IsNullOrEmpty(ver) && mm.Info != null && mm.Info.Version.Length > 0 && !VersionsEqual(ver, mm.Info.Version)) Log("    ↑ version on page: " + ver + ", installed: " + mm.Info.Version);
                        }));
                    }
                }
            }).ContinueWith(t =>
            {
                busyWeb = false;
                if (t.Exception != null) Log("Advisor error: " + t.Exception.GetBaseException().Message);
                int before = rules.Count;
                rules = Advisor.Consolidate(rules.Concat(found));
                ApplyDecisions(); FillRules();
                int viol = rules.Count(r => Advisor.Satisfied(r, store.Mods) == false);
                stMid.Text = "Advisor: " + rules.Count + " rule(s) (" + Math.Max(0, rules.Count - before) + " new), " + viol + " not met · " + pagesRead + " page(s), " + postsRead + " post(s) read";
                Log("Advisor finished: " + found.Count + " raw finding(s) merged into " + rules.Count + " rule(s); " + pagesRead + " page(s) and " + postsRead + " community post(s) read.");
                if (discovered.Count > 0) SaveMemory();
                ShowAdvisorSummary(webToo, targets.Count, readmesRead, pagesRead, pageErrors, postsRead, found.Count, rules.Count - before, noPage, discovered, searchError, lastError);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void ShowAdvisorSummary(bool web, int mods, int readmes, int pages, int errors, int posts, int raw, int newRules, List<string> noPage, List<string> discovered, string searchError, string lastError)
        {
            rtRule.Clear(); rtLinks.Remove(rtRule);
            AppendRt(rtRule, "Advisor run: " + mods + " mod(s)\n", Theme.Title, Theme.Accent);
            AppendRt(rtRule, "Readmes read: " + readmes + (web ? "   ·   Web pages read: " + (pages - errors) + " of " + pages + "   ·   Community posts: " + posts : "") + "\n", Theme.UiFont, Theme.Text);
            AppendRt(rtRule, "Advice sentences found: " + raw + "   ·   New rules: " + Math.Max(0, newRules) + "\n", Theme.UiFont, Theme.Text);
            if (discovered.Count > 0)
            {
                AppendRt(rtRule, "\nFound on Nexus by name (" + discovered.Count + ", saved; check them via right-click → Web pages):\n", Theme.UiBold, Theme.Good);
                foreach (var d in discovered.Take(20)) AppendRt(rtRule, "  " + d + "\n", Theme.UiFont, Theme.Text);
            }
            if (web && errors > 0)
            {
                AppendRt(rtRule, "\n" + errors + " page(s) could not be read. Last error: " + lastError + "\n", Theme.UiBold, Theme.Sev[2]);
                if (string.IsNullOrEmpty(settings.NexusKey)) AppendRt(rtRule, "Nexus blocks most automated page reads. A free Nexus API key (Settings) makes Sage use the official API instead.\n", Theme.UiFont, Theme.Text);
            }
            if (searchError != null) AppendRt(rtRule, "\nNexus search didn't work (" + searchError + "), so mods without a link were skipped.\n", Theme.UiFont, Theme.Sev[2]);
            if (web && noPage.Count > 0)
            {
                AppendRt(rtRule, "\nNo web page known for " + noPage.Count + " mod(s):\n", Theme.UiBold, Theme.Text);
                AppendRt(rtRule, "  " + string.Join(", ", noPage.Take(40)) + (noPage.Count > 40 ? ", …" : "") + "\n", Theme.UiFont, Theme.Muted);
                AppendRt(rtRule, "Their install.xml has no <Link>, and Sage couldn't match them on Nexus with confidence. Right-click a mod → Find on Nexus… or Web pages… to link it, or Paste notes… with the author's instructions.\n", Theme.UiFont, Theme.Muted);
            }
            if (!web && readmes == 0) AppendRt(rtRule, "\nNone of these mods ships a readme. Use \"Ask the web\" to read their pages.\n", Theme.UiFont, Theme.Muted);
            if (raw == 0 && (pages - errors) + readmes > 0) AppendRt(rtRule, "\nThe pages that were read contain no load-order instructions that mention your other installed mods. That's common: many authors give none.\n", Theme.UiFont, Theme.Muted);
            Linkify(rtRule, new string[0]);
        }

        readonly Dictionary<TabPage, TabHeader> headers = new Dictionary<TabPage, TabHeader>();
        Panel keyTip; bool keyTipDismissed;
        Dictionary<ModEntry, Categories.Info> cats = new Dictionary<ModEntry, Categories.Info>();
        string catFilter;      // mod list category filter
        string findCat;        // Doctor category filter

        void AddHeader(TabPage tp, string theme, string title, string sub)
        {
            var h = new TabHeader(theme, title, sub); headers[tp] = h;
            var page = tp; h.Help = () => ShowTabHelp(page);
            tp.Controls.Add(h);   // added last = docked outermost (top)
        }

        void SetHeader(TabPage tp, string sub) { TabHeader h; if (headers.TryGetValue(tp, out h)) h.Sub = sub; }

        void UpdateHeaders()
        {
            if (keyTip != null) keyTip.Visible = string.IsNullOrWhiteSpace(settings.NexusKey) && !keyTipDismissed;
            if (analysis == null || store == null) return;
            int crit = analysis.Count(Severity.Critical), high = analysis.Count(Severity.High), med = analysis.Count(Severity.Medium);
            SetHeader(tpDoctor, crit + high + med == 0 ? "All clear — nothing above Low. Click any underlined mod name for its card." :
                (crit > 0 ? crit + " critical · " : "") + high + " high · " + med + " medium. Start at the top; click any underlined mod name for its card.");
            SetHeader(tpConf, analysis.Conflicts.Count() + " contested game files across " + store.Mods.Count(m => m.Enabled) + " enabled mods. The bottom-most mod in the list wins.");
            int gfx = analysis.Targets.Count(t => t.Class.Graphics), gc = analysis.Targets.Count(t => t.Class.Graphics && t.IsConflict);
            SetHeader(tpGfx, gfx + " graphics files changed by mods, " + gc + " of them contested.");
            int viol = rules.Count(r => Advisor.Satisfied(r, store.Mods) == false);
            SetHeader(tpAdvisor, rules.Count + " rule(s), " + viol + " not met by your current order." + (string.IsNullOrWhiteSpace(settings.NexusKey) ? " No Nexus API key set." : " Nexus API key set."));
            var cm = CurrentMod();
            if (cm != null) { Categories.Info ci; SetHeader(tpDetails, cm.DisplayName + " — #" + (store.Mods.IndexOf(cm) + 1) + (cats.TryGetValue(cm, out ci) ? " · " + string.Join(", ", ci.Member) : "")); }
        }

        List<ModEntry> ModsIn(string cat) { return store == null ? new List<ModEntry>() : store.Mods.Where(m => !m.FolderMissing && cats.ContainsKey(m) && cats[m].Member.Contains(cat)).ToList(); }

        void FillCategoryMenu(ToolStripMenuItem parent)
        {
            parent.DropDownItems.Clear();
            if (analysis == null) { parent.DropDownItems.Add("(analyze first)").Enabled = false; return; }
            foreach (var c in Categories.All)
            {
                var mods = ModsIn(c); var en = mods.Where(m => m.Enabled).ToList(); var cat = c;
                var it = new ToolStripMenuItem(c + "  (" + mods.Count + ")") { ForeColor = Theme.Text, ToolTipText = Categories.Blurb[c] };
                if (mods.Count == 0) { it.Enabled = false; it.ToolTipText = Categories.Blurb[c] + " — none installed"; parent.DropDownItems.Add(it); continue; }
                var a1 = it.DropDownItems.Add("Find the culprit among these " + en.Count + "…", null, (s, e) => StartBisect(cat)); a1.Enabled = en.Count >= 2;
                it.DropDownItems.Add("Show only these in the list", null, (s, e) => SetCatFilter(cat));
                it.DropDownItems.Add("Their Doctor findings", null, (s, e) => { findCat = cat; tbFindMod = null; tabs.SelectedTab = tpDoctor; FillFindings(); });
                it.DropDownItems.Add("What changed here since known good?", null, (s, e) => ShowKnownGoodDiff(cat));
                foreach (ToolStripItem x in it.DropDownItems) x.ForeColor = Theme.Text;
                parent.DropDownItems.Add(it);
            }
            ThemeMenu(parent);
        }

        /// Dropdown menus don't always inherit the toolbar's renderer; set it everywhere so text stays readable.
        static void ThemeMenu(ToolStripDropDownItem it)
        {
            it.DropDown.Renderer = Theme.Renderer(); it.DropDown.BackColor = Theme.Panel; it.DropDown.ForeColor = Theme.Text;
            foreach (ToolStripItem c in it.DropDownItems) { if (c.Enabled) c.ForeColor = Theme.Text; var dd = c as ToolStripDropDownItem; if (dd != null) ThemeMenu(dd); }
        }

        void SetCatFilter(string cat)
        {
            catFilter = cat;
            if (cbCat != null) { int i = cat == null ? 0 : Array.IndexOf(Categories.All, cat) + 1; if (cbCat.SelectedIndex != i) cbCat.SelectedIndex = i; }
            FillMods(); UpdateUndoButtons();
        }

        void FillCatCombo()
        {
            if (cbCat == null) return;
            int keep = cbCat.SelectedIndex;
            cbCat.Items.Clear(); cbCat.Items.Add("All categories");
            foreach (var c in Categories.All) cbCat.Items.Add(c + (analysis != null ? "  (" + ModsIn(c).Count + ")" : ""));
            suppressCat = true; cbCat.SelectedIndex = Math.Max(0, Math.Min(keep, cbCat.Items.Count - 1)); suppressCat = false;
        }
        DropButton cbCat; bool suppressCat;

        // ---- merge duplicate XML files
        /// The copies of one file to merge: one per enabled mod, highest priority first; Sage's own merged mods aren't sources.
        List<MergeSource> MergeSources(Target t)
        {
            return t.Providers.Where(p => p.Mod.Enabled && p.Source != null && File.Exists(p.Source) && !p.Mod.Folder.StartsWith("Sage Merged", StringComparison.OrdinalIgnoreCase)).GroupBy(p => p.Mod)
                    .Select(g => g.Last()).OrderByDescending(p => store.Mods.IndexOf(p.Mod))
                    .Select(p => new MergeSource { Mod = p.Mod, File = p.Source }).ToList();
        }

        void MergeXml(string targetKey)
        {
            if (analysis == null || store == null) return;
            var t = analysis.Targets.FirstOrDefault(x => x.Key == targetKey);
            if (t == null) { MessageBox.Show(this, "That file isn't in the current analysis any more. Analyze again.", "Merge"); return; }
            var src = MergeSources(t);
            if (src.Count < 2) { MessageBox.Show(this, "Fewer than two enabled mods provide this file, so there's nothing to merge.", "Merge"); return; }
            var notXml = src.Where(x => !XmlMerge.IsTextXml(x.File)).ToList();
            if (notXml.Count > 0) { MessageBox.Show(this, "These copies aren't text XML (binary RSC files can't be merged):\n" + string.Join("\n", notXml.Select(x => x.Mod.DisplayName)), "Merge"); return; }
            string gamePath = Analyzer.Display(t.Key);
            var plan = XmlMerge.LoadPlan(store.LmlDir, gamePath) ?? XmlMerge.DefaultPlan(gamePath, src);
            plan.GamePath = gamePath; plan.Sources = src.Select(x => x.Name).ToList();
            using (var w = new MergeWizard(gamePath, src, plan))
            {
                if (w.ShowDialog(this) != DialogResult.OK) return;
                CreateMerged(null, new List<XmlMerge.MergedFile> { new XmlMerge.MergedFile { GamePath = gamePath, Doc = w.Result.Doc, Sources = src, Plan = w.Plan, Result = w.Result } }, new[] { t });
            }
        }

        /// Merges every duplicate XML file the Doctor found, each with its default (or last saved) plan, into one mod.
        void MergeAll()
        {
            if (analysis == null || store == null) return;
            var keys = analysis.Findings.SelectMany(f => f.Actions).Where(x => x.Kind == "mergeXml").Select(x => x.Other).Distinct().ToList();
            var files = new List<XmlMerge.MergedFile>(); var targets = new List<Target>(); var skipped = new List<string>();
            foreach (var k in keys)
            {
                var t = analysis.Targets.FirstOrDefault(x => x.Key == k); if (t == null) continue;
                var src = MergeSources(t); string gp = Analyzer.Display(k);
                if (src.Count < 2 || src.Any(x => !XmlMerge.IsTextXml(x.File))) { skipped.Add(gp); continue; }
                var plan = XmlMerge.LoadPlan(store.LmlDir, gp) ?? XmlMerge.DefaultPlan(gp, src); plan.GamePath = gp; plan.Sources = src.Select(x => x.Name).ToList();
                var r = XmlMerge.Merge(src, plan);
                if (r.Error != null) { skipped.Add(gp + " (" + r.Error + ")"); continue; }
                files.Add(new XmlMerge.MergedFile { GamePath = gp, Doc = r.Doc, Sources = src, Plan = plan, Result = r }); targets.Add(t);
            }
            if (files.Count == 0) { MessageBox.Show(this, "Nothing to merge." + (skipped.Count > 0 ? "\n\nSkipped:\n" + string.Join("\n", skipped) : ""), "Merge all"); return; }
            if (MessageBox.Show(this, "Merge these " + files.Count + " files into one mod (\"Sage Merged - XML\"), each with its default choices (gameconfig: larger numbers; others: the load-order winner; earlier picks you made are reused)?\n\n" +
                string.Join("\n", files.Select(f => "  " + f.GamePath + "  (" + f.Sources.Count + " mods, " + f.Result.Choices.Count + " decisions)")) +
                (skipped.Count > 0 ? "\n\nSkipped:\n  " + string.Join("\n  ", skipped) : "") + "\n\nTo review a file's decisions one by one, use its Merge… button in the Doctor instead.", "Merge all", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            CreateMerged("Sage Merged - XML", files, targets);
        }

        /// Writes the merged mod, optionally turns the originals' copies off, adds it at the bottom of the list.
        void CreateMerged(string folderName, List<XmlMerge.MergedFile> files, IList<Target> targets)
        {
            if (dirty && MessageBox.Show(this, "Apply your unapplied changes first? The merged mod is added to the list as a new entry.", "Merge", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            if (dirty && !SaveOrder()) return;
            var mods = files.SelectMany(f => f.Sources).Select(x => x.Mod).Distinct().ToList();
            bool gc = files.Any(f => Path.GetFileName(f.GamePath).Equals("gameconfig.xml", StringComparison.OrdinalIgnoreCase));
            string names = string.Join(", ", files.Select(f => Path.GetFileName(f.GamePath)));
            var turnOff = MessageBox.Show(this, "Also turn off " + names + " in the original mods (" + string.Join(", ", mods.Select(m => m.DisplayName).Take(8)) + (mods.Count > 8 ? "…" : "") + ")?\n\n" +
                (gc ? "Strongly recommended: two or more active gameconfig.xml files crash the game." : "Recommended: then only the merged copy is active, whatever the order.") +
                "\nThe entries are commented out in their install.xml (backups kept; right-click a mod → Restore excluded files).", "Merge", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (turnOff == DialogResult.Cancel) return;
            if (backups != null) try { backups.Snapshot("pre-exclude", "Before merging " + names); } catch (Exception ex) { MessageBox.Show(this, "Snapshot failed, nothing was changed:\n" + ex.Message, "Merge"); return; }
            string folder;
            try { folder = XmlMerge.WriteMod(store.LmlDir, folderName, files); }
            catch (Exception ex) { MessageBox.Show(this, "Couldn't write the merged mod: " + ex.Message, "Merge"); return; }
            Log("Merged " + names + " into lml\\" + folder + " (files\\, sources\\, merge.json, merge_report.txt)");
            if (turnOff == DialogResult.Yes)
                foreach (var f in files)
                {
                    var t = targets.FirstOrDefault(x => Analyzer.Display(x.Key) == f.GamePath); if (t == null) continue;
                    foreach (var x in f.Sources)
                        try { foreach (var l in ModEditor.Exclude(x.Mod, new[] { t.Key }, store.LmlDir, dataDir)) Log("  " + x.Mod.DisplayName + ": " + l); }
                        catch (Exception ex) { Log("  exclude failed for " + x.Mod.DisplayName + ": " + ex.Message); }
                }
            // an older Sage merge of the same file would compete with the new one
            var olderMerges = store.Mods.Where(m => m.Enabled && m.Folder.StartsWith("Sage Merged", StringComparison.OrdinalIgnoreCase) && !m.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)
                && analysis.Targets.Any(t => targets.Contains(t) && t.Providers.Any(p => p.Mod == m))).Select(m => m.Folder).ToList();
            LoadGame();
            var nm = store.Mods.FirstOrDefault(x => x.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase));
            foreach (var om in store.Mods.Where(m => olderMerges.Contains(m.Folder))) { om.Enabled = false; MarkDirty("Turned off the older merge \"" + om.Folder + "\" (same file)"); }
            if (nm != null)
            {
                store.Mods.Remove(nm); store.Mods.Add(nm); nm.Enabled = true;
                MarkDirty("Added the merged " + names + " at the bottom");
                FillMods(); Reselect(new[] { nm });
                MessageBox.Show(this, "Created \"" + folder + "\" at the bottom of the list. Press Apply to write it to mods.xml.\n\nInside it: files\\ (the merged files where the game loads them), sources\\ (each mod's original), merge.json (your choices — merging again reopens them) and merge_report.txt (every decision with the line from each mod).", "Merge");
            }
        }

        void ShowMergeCandidates()
        {
            if (analysis == null) { MessageBox.Show(this, "Analyze first.", "Merge duplicate XML files"); return; }
            var cands = analysis.Findings.SelectMany(f => f.Actions).Where(x => x.Kind == "mergeXml").GroupBy(x => x.Other).Select(g => g.First()).ToList();
            if (cands.Count == 0) { MessageBox.Show(this, "No XML/meta file is replaced by two or more enabled mods with different content.\n\n(Graphics files such as timecycles are tuned as a set and aren't offered for merging.)", "Merge duplicate XML files"); return; }
            var menu = new ContextMenuStrip { Renderer = Theme.Renderer(), BackColor = Theme.Panel, ForeColor = Theme.Text };
            foreach (var c in cands) { var key = c.Other; var t = analysis.Targets.FirstOrDefault(x => x.Key == key); menu.Items.Add(Analyzer.Display(key) + (t != null ? "   (" + t.DistinctMods().Count(m => m.Enabled) + " mods)" : ""), null, (s, e) => MergeXml(key)).ForeColor = Theme.Text; }
            menu.Show(Cursor.Position);
        }

        // ================================================================== 0.2: shared rules, sorting, updates, sharing, plugins
        SharedRules.Loaded shared;
        List<ModUpdate> modUpdates = new List<ModUpdate>();
        DateTime? updatesChecked;
        string gameBuild, gameChangedFrom;
        List<PluginInfo> plugins = new List<PluginInfo>();
        bool autoChecksDone, updateCheckRunning, pluginsConfirmed;
        readonly List<Finding> sessionFindings = new List<Finding>();
        TabPage tpPlugins; ListView lvPlugins; bool fillingPlugins; DateTime pluginInput = DateTime.MinValue;

        IEnumerable<int> NexusIdsOf(ModEntry m)
        {
            var ids = new List<int>();
            var l = m.Info != null ? Util.NexusModId(m.Info.Link) : null; if (l.HasValue) ids.Add(l.Value);
            List<string> u;
            if (memory.Urls.TryGetValue(m.Folder, out u)) foreach (var x in u) { var i = Util.NexusModId(x); if (i.HasValue && !ids.Contains(i.Value)) ids.Add(i.Value); }
            return ids;
        }
        int? NexusIdOf(ModEntry m) { foreach (var i in NexusIdsOf(m)) return i; return null; }
        string LinkOf(ModEntry m) { return UrlsFor(m).FirstOrDefault() ?? ""; }

        // ---- shared rules
        void LoadShared(bool online, bool tell)
        {
            if (!settings.SharedRules && !tell) return;
            // the shared list is fetched at most daily, whatever the general cache setting says (a separate fetcher: the shared one's settings stay as they are)
            var w = new WebFetcher(web.CacheDir) { CacheTtl = TimeSpan.FromHours(Math.Max(1, Math.Min(24, settings.CacheHours))), NexusApiKey = web.NexusApiKey };
            Task.Run(() => SharedRules.Load(Util.AppDataDir(), w, online))
                .ContinueWith(t =>
                {
                    if (t.Exception != null) { Log("Shared rules: " + t.Exception.GetBaseException().Message); return; }
                    shared = t.Result;
                    if (shared.Doc == null) { Log("Shared rules: none available" + (shared.Error != null ? " (" + shared.Error + ")" : "")); return; }
                    Log("Shared rules: " + shared.RuleCount + " rule(s) for " + shared.ModCount + " mod(s), list of " + shared.Updated + " (" + shared.Origin + ")" + (shared.Error != null ? " — couldn't download: " + shared.Error : ""));
                    int added = 0; Safe("shared rules", () => added = MergeShared(true));
                    if (tell) MessageBox.Show(this, "Shared rule list " + shared.Updated + " (" + shared.Origin + "): " + shared.RuleCount + " rule(s) in total, " + added + " new for the mods you have installed.\n\nThe list lives on GitHub; anyone can propose rules (Advisor → Share rule…).", "Shared rules");
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        int MergeShared(bool refill)
        {
            if (shared == null || shared.Doc == null || store == null || !settings.SharedRules) return 0;
            var sr = SharedRules.Rules(shared.Doc, store.Mods, NexusIdsOf).Where(n => !rules.Any(r => r.Id == n.Id && r.Shared)).ToList();
            if (sr.Count == 0) return 0;
            Advisor.GameDir = store.GameDir;
            rules = Advisor.Consolidate(rules.Concat(sr)); ApplyDecisions();
            if (refill) FillRules();
            return sr.Count;
        }

        void SuggestRule()
        {
            var r = lvRules.SelectedItems.Cast<ListViewItem>().Select(i => i.Tag as OrderRule).FirstOrDefault();
            if (r == null) { MessageBox.Show(this, "Select a rule in the list first.", "Share rule"); return; }
            if (r.Shared) { MessageBox.Show(this, "This rule is already in the shared list.", "Share rule"); return; }
            Func<string, string> nm = f => { var m = store.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
            if (MessageBox.Show(this, "This opens a prefilled GitHub issue (you need a free GitHub account) proposing:\n\n  " + r.Describe(nm) + "\n\nRules are accepted when they quote the mod author's own instructions, so please check that the source link and quote are right before sending.", "Share rule", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
                SettingsDialog.Open(SharedRules.IssueUrl(r, nm));
        }

        // ---- sort load order
        void SortLoadOrder()
        {
            if (store == null || analysis == null) { MessageBox.Show(this, "Load and analyze a game folder first.", "Sort load order"); return; }
            MergeShared(false);
            var used = rules.Where(r => (r.Kind == RuleKind.After || r.Kind == RuleKind.Top || r.Kind == RuleKind.Bottom) && r.Decision != false &&
                                        (r.Decision == true || r.Shared || r.Builtin || (!r.Community && r.Confidence >= 0.7))).ToList();
            Func<string, string> nm = f => { var m = store.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
            if (used.Count == 0)
            {
                MessageBox.Show(this, "No load-order rules apply to your mods yet.\n\nSage sorts with: the shared rule list from GitHub, its own rules (patches below the mod they patch…), and authors' instructions the Advisor found. Run the Advisor (\"Ask the web\") to find more, and share good ones so everybody gets them.", "Sort load order");
                return;
            }
            var res = Advisor.Reorder(store.Mods, used);
            var before = store.Mods.ToList();
            var moved = res.Order.Where(m => before.IndexOf(m) != res.Order.IndexOf(m) && used.Any(r => r.Mod == m.Folder || r.Other == m.Folder)).ToList();
            var apply = new KeyValuePair<string, Action>("Apply to the list", () =>
            {
                if (moved.Count == 0) return;
                store.Mods = res.Order; MarkDirty("Sorted the load order (" + moved.Count + " mod(s) moved)");
                FillMods(); Reselect(moved); FillRules(); QueueAnalyze();
                foreach (Form f in Application.OpenForms.Cast<Form>().Where(x => x.Text == "Sort load order").ToList()) f.Close();
            });
            TextReport("Sort load order", rt =>
            {
                AppendRt(rt, (moved.Count == 0 ? "Your order already follows every rule below." : moved.Count + " mod(s) move. Nothing is written until you press Apply in the main window; Undo works.") + "\n\n", Theme.Title, Theme.Accent);
                foreach (var m in moved)
                {
                    var why = used.Where(r => (r.Mod == m.Folder || r.Other == m.Folder) && Advisor.Satisfied(r, before) == false).Select(r => r.Describe(nm)).FirstOrDefault()
                           ?? used.Where(r => r.Mod == m.Folder || r.Other == m.Folder).Select(r => r.Describe(nm)).FirstOrDefault() ?? "";
                    AppendRt(rt, "  \"" + m.DisplayName + "\"  #" + (before.IndexOf(m) + 1) + " → #" + (res.Order.IndexOf(m) + 1) + "\n", Theme.UiBold, Theme.Text);
                    if (why.Length > 0) AppendRt(rt, "      because: " + why + "\n", Theme.UiFont, Theme.Muted);
                }
                foreach (var p in res.Problems) AppendRt(rt, "\n⚠ " + p + "\n", Theme.UiFont, Theme.Sev[2]);
                Action<string, IEnumerable<OrderRule>> group = (h, list) =>
                {
                    var l = list.ToList(); if (l.Count == 0) return;
                    AppendRt(rt, "\n" + h + " (" + l.Count + ")\n", Theme.UiBold, Theme.Accent);
                    foreach (var r in l.Take(40)) AppendRt(rt, "   " + r.Describe(nm) + "\n", Theme.UiFont, Advisor.Satisfied(r, res.Order) == false ? Theme.Sev[2] : Theme.Text);
                };
                group("From the shared rule list", used.Where(r => r.Shared));
                group("Sage's own rules", used.Where(r => !r.Shared && r.Builtin));
                group("From authors' pages and readmes", used.Where(r => !r.Shared && !r.Builtin && r.Decision != true));
                group("Rules you ticked", used.Where(r => !r.Shared && !r.Builtin && r.Decision == true));
                AppendRt(rt, "\nUntick a rule in the Advisor to leave it out. Rules from user comments are only used when you tick them.", Theme.UiFont, Theme.Muted);
            }, used.SelectMany(r => new[] { r.Mod, r.Other }).Where(x => x != null).Distinct(), moved.Count > 0 ? new[] { apply } : new KeyValuePair<string, Action>[0]);
        }

        // ---- updates
        void AutoChecks()
        {
            if (settings.TipsScan && store != null) Safe("community tips", () => ScanCommunityTips(true));
            if (!settings.CheckUpdates) return;
            Task.Run(() => { string tag, url; bool newer = Updates.CheckSage(web, out tag, out url); return Tuple.Create(newer, tag, url); })
                .ContinueWith(t =>
                {
                    if (t.Exception != null || !t.Result.Item1 || banner.Visible) return;
                    banner.Msg.Text = "Sage " + t.Result.Item2 + " is available (you have " + AppInfo.Version + ").";
                    banner.Buttons.Controls.Clear();
                    var url = t.Result.Item3;
                    var b1 = new RetroButton { Text = "Download", AutoSize = true, Primary = true, Margin = new Padding(0, 0, 6, 0) }; b1.Click += (s, e) => SettingsDialog.Open(url);
                    var b2 = new RetroButton { Text = "Later", AutoSize = true }; b2.Click += (s, e) => banner.Visible = false;
                    banner.Buttons.Controls.Add(b1); banner.Buttons.Controls.Add(b2); banner.Visible = true;
                    Log("Sage " + t.Result.Item2 + " is available: " + url);
                }, TaskScheduler.FromCurrentSynchronizationContext());
            if (!string.IsNullOrWhiteSpace(settings.NexusKey) && (updatesChecked == null || (DateTime.Now - updatesChecked.Value).TotalHours >= 12)) CheckModUpdates(true);
        }

        void CheckModUpdates(bool silent, bool afterSage = false)
        {
            if (store == null || updateCheckRunning) return;
            if (string.IsNullOrWhiteSpace(settings.NexusKey))
            {
                if (!silent && MessageBox.Show(this, "Checking your mods for updates uses the Nexus API, which needs your free personal API key.\n\nOpen Settings to add it?", "Mod updates", MessageBoxButtons.YesNo) == DialogResult.Yes) OpenSettings();
                return;
            }
            int linked = store.Mods.Count(m => NexusIdOf(m).HasValue);
            if (linked == 0) { if (!silent) MessageBox.Show(this, "None of your mods has a known Nexus page yet. Run the Advisor's \"Ask the web\" once: it finds most of them by name.", "Mod updates"); return; }
            updateCheckRunning = true;
            web.NexusApiKey = settings.NexusKey; web.CacheTtl = TimeSpan.FromHours(Math.Max(1, Math.Min(12, settings.CacheHours)));
            var mods = store.Mods.ToList();
            var ids = mods.ToDictionary(m => m, m => NexusIdOf(m));   // read memory on this thread; the check runs in the background
            Log("Checking " + linked + " linked mod(s) for updates on Nexus…");
            int checkedCount = 0; string error = null;
            bool useCache = silent;   // a check you ask for asks Nexus now
            string lmlDirU = store.LmlDir; var ign = Updates.LoadIgnored(IgnoredUpdatesPath);
            Task.Run(() => Updates.CheckMods(mods, m => { int? v; return ids.TryGetValue(m, out v) ? v : null; }, web, (i, n, name) => BeginInvoke(new Action(() => stMid.Text = "Updates " + i + "/" + n + ": " + name)), out checkedCount, out error, useCache,
                m => Updates.InstalledAt(m.FullPath(lmlDirU)), ign))
                .ContinueWith(t =>
                {
                    updateCheckRunning = false;
                    if (t.Exception != null) { Log("Update check failed: " + t.Exception.GetBaseException().Message); return; }
                    modUpdates = t.Result; updatesChecked = DateTime.Now;
                    if (backups != null) try { Updates.Save(Path.Combine(backups.Root, "updates.txt"), modUpdates, checkedCount); } catch { }
                    Log("Update check: " + checkedCount + " checked, " + modUpdates.Count + " with a newer version" + (Updates.Trusted > 0 ? ", " + Updates.Trusted + " look older by version but the files in your setup are current (installed after the newest upload, or marked up to date)" : "") + (error != null ? " (some failed: " + error + ")" : ""));
                    stMid.Text = modUpdates.Count + " mod update(s) on Nexus";
                    AddSessionFindings(); FillMods(); FillFindings(); UpdateHeaders();
                    if (!silent) MessageBox.Show(this, checkedCount == 0 ? "Couldn't check your mods on Nexus" + (error != null ? ": " + error : ".") + (error != null && error.Contains("401") ? "\n\nYour Nexus API key was refused — paste it again in Settings (Test key shows whose it is)." : "") : modUpdates.Count == 0 ? "All " + checkedCount + " linked mod(s) are up to date." : modUpdates.Count + " mod(s) have a newer version on Nexus. They're marked ↑ in the list and listed in the Doctor.", "Mod updates");
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// Findings that come from outside the analysis itself (game updates, mod updates, plugins off); re-added after each analysis.
        void AddSessionFindings()
        {
            if (analysis == null) return;
            foreach (var f in sessionFindings) analysis.Findings.Remove(f);
            sessionFindings.Clear();
            if (gameChangedFrom != null && gameBuild != null)
                sessionFindings.Add(new Finding
                {
                    Sev = Severity.Medium, Area = "Environment", Title = "The game was updated: " + gameChangedFrom + " → " + gameBuild,
                    Detail = "Since Sage last saw this install, RDR2 changed build. ScriptHookRDR2 and many ASI plugins only work with the builds they were made for; after a game update they are the usual cause of crashes at start-up or in story missions. LML itself normally keeps working (vfs.log says so when it doesn't recognise the build).",
                    Fix = "Update ScriptHookRDR2 and your ASI plugins first. If the game won't start, turn plugins off in the Plugins tab and back on a few at a time, or use Find the culprit with \"Also suspect ASI plugins\"."
                });
            if (modUpdates.Count > 0)
            {
                var f = new Finding
                {
                    Sev = Severity.Info, Area = "Mod files", Title = modUpdates.Count + " mod(s) have a newer version on Nexus",
                    Detail = string.Join("\n", modUpdates.Select(u => "  " + u.Name + ":  " + u.Installed + " → " + u.Latest)) + (updatesChecked.HasValue ? "\n\nChecked " + updatesChecked.Value.ToString("g") + "." : ""),
                    Fix = "Update them with LML's Mod Manager. An update can add or remove files, so look at the Doctor again afterwards. Already have the latest? Authors often forget to raise the version number: \"Mine is current\" stops Sage flagging that version."
                };
                foreach (var u in modUpdates) f.Mods.Add(u.Folder);
                foreach (var u in modUpdates.Take(8)) f.Actions.Add(new FixAction { Kind = "updIgnore", Mod = u.Folder, Other = u.Latest, Label = "Mine is current: " + u.Name });
                sessionFindings.Add(f);
            }
            var off = plugins.Where(p => !p.Enabled).ToList();
            if (off.Count > 0 && bisect == null)
                sessionFindings.Add(new Finding
                {
                    Sev = Severity.Info, Area = "Environment", Title = off.Count + " ASI plugin(s) are turned off by Sage",
                    Detail = string.Join("\n", off.Select(p => "  " + p.RelPath)) + "\n\nThey are kept in " + Plugins.HoldDir + " inside the game folder.",
                    Fix = "Plugins tab → tick them to turn them back on."
                });
            analysis.Findings.InsertRange(0, sessionFindings);
        }

        void ShowAbout()
        {
            string exe = Application.ExecutablePath, hash = "";
            try { using (var sha = System.Security.Cryptography.SHA256.Create()) using (var fs = File.OpenRead(exe)) hash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant(); } catch { }
            var about = TextReport("About Sage", rt =>
            {
                AppendRt(rt, "Sage " + AppInfo.Version + "\n", Theme.Title, Theme.Accent);
                AppendRt(rt, "Doctor · Advisor · Troubleshooter — an addon for Lenny's Mod Loader (Red Dead Redemption 2)\n\n", Theme.UiFont, Theme.Text);
                AppendRt(rt, "Source code, releases, issues:\n", Theme.UiBold, Theme.Text); AppendRt(rt, SharedRules.RepoUrl + "\n\n", Theme.UiFont, Theme.Accent);
                AppendRt(rt, "Nexus page:\n", Theme.UiBold, Theme.Text); AppendRt(rt, "https://www.nexusmods.com/reddeadredemption2/mods/12032\n\n", Theme.UiFont, Theme.Accent);
                AppendRt(rt, "This exe's SHA-256 (compare with SHA256SUMS.txt on the release page):\n", Theme.UiBold, Theme.Text); AppendRt(rt, hash + "\n\n", Theme.Mono, Theme.Text);
                if (shared != null) AppendRt(rt, "Shared rules: list of " + shared.Updated + ", " + shared.RuleCount + " rule(s) (" + shared.Origin + ")\n", Theme.UiFont, Theme.Muted);
                if (gameBuild != null) AppendRt(rt, "Game build: " + gameBuild + "\n", Theme.UiFont, Theme.Muted);
                AppendRt(rt, "\nSage is independent and isn't affiliated with or endorsed by the author of Lenny's Mod Loader.", Theme.UiFont, Theme.Muted);
                AppendRt(rt, "\nCopyright (c) 2026 rams95 · MIT License: use it, change it, fork it and share your version, keeping the copyright notice.\nhttps://github.com/rams95blue/LMLSage/blob/main/LICENSE", Theme.UiFont, Theme.Muted);
            }, new string[0], new KeyValuePair<string, Action>("License", ShowLicense), new KeyValuePair<string, Action>("Check for updates", CheckEverything));
            // the owl idles in the corner of the About page (unless she's resting in the main window's corner)
            try
            {
                var rt = AllControls(about).OfType<RichTextBox>().FirstOrDefault();
                if (rt != null)
                {
                    var owl = new OwlIdle { BackColor = rt.BackColor, Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
                    owl.Location = new Point(rt.ClientSize.Width - owl.Width - 14, rt.ClientSize.Height - owl.Height - 8);
                    owl.Click += (s, e) => { if (settings.OwlSound) Hoot.Play(Theme.Flavor); };
                    rt.Controls.Add(owl);
                }
            }
            catch { }
        }

        static IEnumerable<Control> AllControls(Control c)
        {
            foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; }
        }

        // ---- share a setup
        SharedSetup BuildShared()
        {
            Func<ModEntry, string> cat = m => { Categories.Info ci; return cats.TryGetValue(m, out ci) ? ci.Primary : ""; };
            return SetupShare.Build(analysis, LinkOf, cat, Plugins.Scan(store.GameDir), gameBuild);
        }

        void ExportSetup()
        {
            if (analysis == null) { MessageBox.Show(this, "Analyze first.", "Share my setup"); return; }
            using (var d = new SaveFileDialog { Filter = "Sage setup (*.sage)|*.sage", FileName = "my-rdr2-setup-" + DateTime.Now.ToString("yyyyMMdd") + SetupShare.Extension })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    SetupShare.Export(d.FileName, BuildShared(), Report.Html(analysis, rules), store.GameDir);
                    Log("Exported the setup to " + d.FileName);
                    MessageBox.Show(this, "Saved " + Path.GetFileName(d.FileName) + ".\n\nIt holds your load order (names, versions, links, on/off), your ASI plugin list and the Doctor report — no file paths or account data. Someone with Sage can open it with Troubleshoot → Compare with a shared setup; the report opens in any browser.", "Share my setup");
                }
                catch (Exception ex) { MessageBox.Show(this, "Couldn't save: " + ex.Message, "Share my setup"); }
            }
        }

        void CopySetupText()
        {
            if (analysis == null) { MessageBox.Show(this, "Analyze first.", "Copy my setup"); return; }
            try { Clipboard.SetText(SetupShare.Markdown(BuildShared())); stMid.Text = "Setup copied as text — paste it in a forum post or Discord."; Log("Copied the setup as text."); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Copy my setup"); }
        }

        void CompareSetup()
        {
            if (store == null) return;
            SharedSetup theirs;
            using (var d = new OpenFileDialog { Filter = "Sage setup (*.sage;*.lmlsage;*.json)|*.sage;*.lmlsage;*.json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { theirs = SetupShare.Load(d.FileName); } catch (Exception ex) { MessageBox.Show(this, "Couldn't open it: " + ex.Message, "Compare setups"); return; }
            }
            var c = SetupShare.Compare(theirs, store.Mods, LinkOf, Plugins.Scan(store.GameDir), gameBuild);
            var adopt = new KeyValuePair<string, Action>("Use their order for shared mods", () =>
            {
                var order = SetupShare.AdoptOrder(theirs, store.Mods, LinkOf);
                if (order.SequenceEqual(store.Mods)) { MessageBox.Show(this, "Your shared mods are already in their order.", "Compare setups"); return; }
                store.Mods = order; MarkDirty("Took the load order of a shared setup"); FillMods(); QueueAnalyze();
                MessageBox.Show(this, "Done (what-if): the mods you both have now follow their order; your other mods kept their places. Press Apply to write it, or Undo.", "Compare setups");
            });
            TextReport("Compare with a shared setup", rt =>
            {
                AppendRt(rt, "Their setup: " + theirs.Mods.Count + " mods, exported " + theirs.When + " with Sage " + theirs.Sage + "\n", Theme.Title, Theme.Accent);
                AppendRt(rt, c.Common + " mod(s) in common.\n" + (c.Game.Length > 0 ? c.Game + "\n" : "") + "\n", Theme.UiFont, Theme.Text);
                Action<string, IEnumerable<string>> sect = (h, l) => { var x = l.ToList(); if (x.Count == 0) return; AppendRt(rt, h + " (" + x.Count + ")\n", Theme.UiBold, Theme.Accent); foreach (var y in x.Take(80)) AppendRt(rt, "   " + y + "\n", Theme.UiFont, Theme.Text); AppendRt(rt, "\n", Theme.UiFont, Theme.Text); };
                sect("They have, you don't", c.OnlyTheirs.Select(m => m.Name + (m.Version.Length > 0 ? " " + m.Version : "") + (m.Enabled ? "" : " (off)") + (m.Link.Length > 0 ? "   " + m.Link : "")));
                sect("You have, they don't", c.OnlyMine.Select(m => "\"" + m.DisplayName + "\""));
                sect("Different versions", c.VersionDiffs);
                sect("Different on/off", c.EnabledDiffs);
                sect("Different order", c.OrderDiffs);
                sect("ASI plugins", c.PluginDiffs);
            }, c.OnlyMine.Select(m => m.Folder), c.Common > 1 ? new[] { adopt } : new KeyValuePair<string, Action>[0]);
        }

        // ---- script plugin fixes
        void PluginOffAction(string rel)
        {
            var p = plugins.FirstOrDefault(x => x.Enabled && x.RelPath.Equals(rel, StringComparison.OrdinalIgnoreCase));
            if (p == null) { MessageBox.Show(this, rel + " isn't turned on any more.", "Plugins"); return; }
            if (TogglePlugin(p, false) != null) return;
            plugins = Plugins.Scan(store.GameDir); FillPlugins(); Analyze();
        }

        void IniSetAction(string spec)
        {
            var p = spec.Split('\t'); if (p.Length < 4) return;
            int line; int.TryParse(p[1], out line);
            var b = KeyScan.SettingAt(p[0], line, p[2]);
            if (b == null) { MessageBox.Show(this, "That setting has changed since the check — analyze again.", "Change a script setting"); return; }
            if (GameRunningWarn("changing a mod's settings")) return;
            var choices = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(p[3], "what the Doctor suggests (switches this feature off)") };
            if (b.Raw != p[3]) choices.Add(new KeyValuePair<string, string>(b.Raw, "keep it as it is"));
            using (var w = new SettingWizard(b, "Change a script setting", "Two scripts control the same thing. Switching it off in one of them leaves the other in charge. Pick a value, or type your own.", choices, dataDir))
            {
                if (w.ShowDialog(this) != DialogResult.OK) return;
                Log("Set " + p[2] + "=" + w.Written + " in " + p[0] + " (was " + b.Raw + "; backup in SageData\\ini-backups)");
            }
            Analyze();
        }

        /// True (after telling the user) when RDR2 is running: settings files must not change under a running game.
        bool GameRunningWarn(string what)
        {
            if (!Plugins.GameRunning()) return false;
            MessageBox.Show(this, "Red Dead Redemption 2 is running. Close it before " + what + " — mods read their settings when the game starts.", "Sage", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }

        // ---- plugins tab
        void BuildPlugins()
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = Theme.Face, Padding = new Padding(0, 2, 0, 4) };
            Action<string, string, EventHandler> ab = (t, tip, h) => { var b = MkButton(t, h); b.Margin = new Padding(0, 0, 5, 4); tipMain.SetToolTip(b, tip); bar.Controls.Add(b); };
            ab("Turn off", "Move the selected plugins to the holding folder (Sage can put them back exactly where they were)", (s, e) => SetPlugins(false));
            ab("Turn on", "Put the selected plugins back", (s, e) => SetPlugins(true));
            ab("Rescan", "Look for plugins again", (s, e) => { plugins = Plugins.Scan(store != null ? store.GameDir : null); FillPlugins(); });
            ab("Open game folder", "", (s, e) => OpenPath(store != null ? store.GameDir : null));
            BuildPluginsExtras(bar, ab);
            var info = new Label { Dock = DockStyle.Top, Height = 40, ForeColor = Theme.Muted, BackColor = Theme.Face, UseMnemonic = false,
                Text = "ASI plugins are loaded by an ASI loader (dinput8.dll / version.dll), not by LML. Turning one off moves it into " + Plugins.HoldDir + " in the game folder, keeping its sub-folder, so turning it on puts it back exactly. Close the game first." };
            lvPlugins = new ListView { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, MultiSelect = true, FullRowSelect = true };
            Theme.DarkList(lvPlugins);
            lvPlugins.Columns.Add("Plugin", 260); lvPlugins.Columns.Add("Where", 90); lvPlugins.Columns.Add("Version", 110); lvPlugins.Columns.Add("Size", 80, HorizontalAlignment.Right); lvPlugins.Columns.Add("Notes", 300);
            lvPlugins.MouseDown += (s, e) => pluginInput = DateTime.Now; lvPlugins.KeyDown += (s, e) => pluginInput = DateTime.Now;
            lvPlugins.ItemCheck += (s, e) =>
            {
                // Windows re-sends check states when the list's handle is (re)created: act only on a real click or key press
                if (fillingPlugins || (DateTime.Now - pluginInput).TotalSeconds > 2) return;
                var p = lvPlugins.Items[e.Index].Tag as PluginInfo; if (p == null) return;
                bool want = e.NewValue == CheckState.Checked;
                if (p.Core) { e.NewValue = CheckState.Checked; return; }
                if (want == p.Enabled) return;
                var err = TogglePlugin(p, want);
                if (err != null) e.NewValue = e.CurrentValue;
                BeginInvoke(new Action(FillPlugins));
            };
            lvPlugins.SelectedIndexChanged += (s, e) => ShowPluginDetails();
            lvPlugins.ColumnClick += (s, e) => { if (plugSortCol == e.Column) plugSortDesc = !plugSortDesc; else { plugSortCol = e.Column; plugSortDesc = false; } FillPlugins(); };
            lvPlugins.DoubleClick += (s, e) => { var p = SelectedPlugin(); if (p == null) return; var ini = PluginInis(p).FirstOrDefault(); if (ini != null) OpenPath(ini); };
            rtPlug = MkRich();
            var psplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, BackColor = Theme.Face };
            psplit.Panel1.Controls.Add(Theme.Sunk(lvPlugins)); psplit.Panel2.Controls.Add(Theme.Sunk(rtPlug));
            psplit.HandleCreated += (s, e) => { try { psplit.SplitterDistance = (int)(psplit.Width * 0.64); } catch { } };
            tpPlugins.Controls.Add(psplit); tpPlugins.Controls.Add(info); tpPlugins.Controls.Add(bar);
            ShowPluginDetails();
            AddHeader(tpPlugins, "plugins", "Plugins", "ASI plugins next to the game: turn them off and on safely.");
        }

        string TogglePlugin(PluginInfo p, bool on)
        {
            if (store == null) return "no game";
            if (!pluginsConfirmed && !on)
            {
                if (MessageBox.Show(this, "Turning a plugin off moves its .asi file into " + Plugins.HoldDir + " inside the game folder (a README there lists every move). Turning it on moves it back.\n\nContinue?", "Plugins", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return "cancelled";
                pluginsConfirmed = true;
            }
            var err = Plugins.SetEnabled(store.GameDir, p, on);
            if (err != null) MessageBox.Show(this, p.Name + ": " + err, "Plugins");
            else Log("Plugin " + p.Name + (on ? " turned on" : " turned off (moved to " + Plugins.HoldDir + ")"));
            return err;
        }

        void SetPlugins(bool on)
        {
            if (lvPlugins == null) return;
            foreach (var p in lvPlugins.SelectedItems.Cast<ListViewItem>().Select(i => i.Tag as PluginInfo).Where(p => p != null && !p.Core && p.Enabled != on).ToList())
                if (TogglePlugin(p, on) == "cancelled") break;
            plugins = Plugins.Scan(store != null ? store.GameDir : null); FillPlugins(); AddSessionFindings(); FillFindings();
        }

        void FillPlugins()
        {
            if (lvPlugins == null) return;
            fillingPlugins = true;
            var keepSel = SelectedPlugin();
            lvPlugins.BeginUpdate(); lvPlugins.Items.Clear();
            var items = new List<ListViewItem>();
            foreach (var p in plugins)
            {
                string where = Path.GetDirectoryName(p.RelPath); if (string.IsNullOrEmpty(where)) where = "game folder";
                var notes = new List<string>();
                if (p.Core) notes.Add("Lenny's Mod Loader itself — managed by LML");
                if (!p.Enabled) notes.Add("off (in " + Plugins.HoldDir + ")");
                if (p.Graphics) notes.Add("graphics");
                var sf = analysis != null ? analysis.Scripts.FirstOrDefault(x => x.RelPath.Equals(p.RelPath, StringComparison.OrdinalIgnoreCase)) : null;
                if (sf != null)
                {
                    if (!sf.Valid) notes.Add("⚠ not a valid plugin file");
                    else if (!sf.Is64 && !sf.Managed) notes.Add("⚠ 32-bit — never loads");
                    else
                    {
                        var miss = AsiScan.MissingDlls(sf, store.GameDir); if (miss.Count > 0) notes.Add("⚠ needs " + string.Join(", ", miss));
                        if (sf.Natives.Count > 0) notes.Add((sf.Heavy ? "menu/trainer: " : "controls ") + string.Join(", ", AsiScan.Categories.Where(c => sf.Natives.ContainsKey(c.Key)).Select(c => c.Label.ToLowerInvariant())));
                        string own = Path.GetFileNameWithoutExtension(p.Name);
                        var keys = (analysis.Keys ?? new List<ModBinding>()).Where(k => k.OnKeyboard && k.Owner.Equals(own, StringComparison.OrdinalIgnoreCase)).ToList();
                        if (keys.Count > 0) notes.Add("keys " + string.Join(", ", keys.Select(k => k.Display).Distinct().Take(4)) + (keys.Select(k => k.Display).Distinct().Count() > 4 ? "…" : ""));
                    }
                }
                if (p.Description.Length > 0 && !p.Core) notes.Add(p.Description);
                string nt = string.Join(" · ", notes);
                if (!PluginMatches(p, nt)) continue;
                var it = new ListViewItem(new[] { p.Name, where, p.Version, Util.HumanSize(p.Size), nt }) { Tag = p, Checked = p.Enabled, BackColor = Theme.Panel, ForeColor = p.Enabled ? Theme.Text : Theme.Muted };
                if (keepSel != null && p.RelPath == keepSel.RelPath) it.Selected = true;
                items.Add(it);
            }
            lvPlugins.Items.AddRange(SortPluginItems(items).ToArray());
            lvPlugins.EndUpdate();
            fillingPlugins = false;
            int off = plugins.Count(p => !p.Enabled);
            tpPlugins.Text = "Plugins" + (plugins.Count > 0 ? " (" + plugins.Count + ")" : "");
            SetHeader(tpPlugins, plugins.Count == 0 ? "No ASI plugins found next to the game." : plugins.Count(p => p.Enabled) + " on, " + off + " off. Graphics plugins are marked; vfs.asi is LML itself and stays on.");
        }

        // ================================================================== troubleshooting tools
        InfoBar bisectBar; Bisect bisect;

        Form TextReport(string title, Action<RichTextBox> fill, IEnumerable<string> linkMods, params KeyValuePair<string, Action>[] actions)
        {
            var f = new Form { Text = title, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(760, 560), BackColor = Theme.Face, Font = Theme.UiFont, ShowIcon = false, MinimizeBox = false };
            var rt = MkRich(); fill(rt); HookLinks(rt); Linkify(rt, linkMods);
            string sub = title.StartsWith("What changed") ? "Everything that differs from the setup you marked as known good." : title.StartsWith("Sort") ? "Shared rules, Sage's own rules and authors' instructions." :
                         title.StartsWith("Merge") ? "Combine the copies several mods replace, value by value." : title.StartsWith("Compare") ? "Your setup next to someone else's." : title.StartsWith("About") ? "Version, links and checksum." : title == "License" ? "MIT: use it, change it, fork it, share it — keep this notice." : title.StartsWith("Find") ? "Turn off half the suspects, play, answer, repeat." : "";
            string theme = title.StartsWith("Sort") || title.StartsWith("About") || title == "License" ? "advisor" : title.StartsWith("Merge") || title.StartsWith("Compare") ? "conflicts" : "troubleshoot";
            var hdr = new TabHeader(theme, title, sub);
            var close = MkButton("Close", (s, e) => f.Close()); close.Dock = DockStyle.Right;
            var bar = new Panel { Dock = DockStyle.Bottom, Height = 36, BackColor = Theme.Face, Padding = new Padding(0, 6, 0, 0) }; bar.Controls.Add(close);
            foreach (var a in actions.Reverse())
            {
                var act = a.Value;
                var b = MkButton(a.Key, (s, e) => act()); b.Dock = DockStyle.Right; bar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 6, BackColor = Theme.Face }); bar.Controls.Add(b);
            }
            f.Controls.Add(Theme.Sunk(rt)); f.Controls.Add(bar); f.Controls.Add(hdr); f.Padding = new Padding(10);
            Theme.Apply(f); f.FormClosed += (s, e) => rtLinks.Remove(rt);
            f.Show(this); return f;
        }

        void MarkKnownGood()
        {
            if (store == null || analysis == null || backups == null) { MessageBox.Show(this, "Load and analyze a game folder first.", "Known good"); return; }
            if (dirty && MessageBox.Show(this, "You have changes that aren't applied yet. The known-good mark should describe what the game actually ran with.\n\nApply them first?", "Known good", MessageBoxButtons.YesNo) == DialogResult.Yes && !SaveOrder()) return;
            var note = Prompt.Text(this, "Mark as known good", "Use this when the game has been running fine with the current mods.\nLater, \"What changed since known good?\" lists every difference. Optional note:", "", false);
            if (note == null) return;
            try
            {
                KnownGood.Capture(analysis, note).Save(KnownGood.PathFor(backups.Root));
                backups.Snapshot("manual", "Known good" + (note.Length > 0 ? ": " + note : ""));
                Log("Marked the current setup as known good" + (note.Length > 0 ? " (" + note + ")" : "") + "; a snapshot backup was made too.");
                Analyze();
            }
            catch (Exception ex) { MessageBox.Show(this, "Could not save: " + ex.Message, "Known good"); }
        }

        void AddKnownGoodFinding()
        {
            if (analysis == null || backups == null) return;
            KnownGood kg; try { kg = KnownGood.Load(KnownGood.PathFor(backups.Root)); } catch { return; }
            if (kg == null) return;
            var d = kg.Compare(analysis);
            if (d.Empty) return;
            int g = d.GraphicsChanges;
            analysis.Findings.Insert(0, new Finding
            {
                Sev = g > 0 ? Severity.Medium : Severity.Info, Area = "Load order",
                Title = (g > 0 ? g + " graphics file(s) and " : "") + "setup changes since your known-good mark (" + kg.When.ToString("g") + ")",
                Detail = "Mods added " + d.Added.Count + ", removed " + d.Removed.Count + ", enabled " + d.Enabled.Count + ", disabled " + d.Disabled.Count + ", moved " + d.Moved.Count + ".\n" +
                         "Game files now taken from a different mod: " + d.WinnerChanges.Count + (g > 0 ? " (" + g + " affect graphics)" : "") + "; files edited in place: " + d.FileEdits.Count + ".\n\n" +
                         "If a bug started after the known-good mark, it is almost certainly in this list.",
                Fix = "Troubleshoot → What changed since known good? shows the full list."
            });
        }

        void ShowKnownGoodDiff() { ShowKnownGoodDiff(null); }
        void ShowKnownGoodDiff(string cat)
        {
            if (analysis == null || backups == null) return;
            var kg = KnownGood.Load(KnownGood.PathFor(backups.Root));
            if (kg == null) { MessageBox.Show(this, "No known-good mark yet.\n\nWhen the game runs well, use Troubleshoot → Mark this setup as known good. Later Sage can tell you exactly what changed since then.", "Known good"); return; }
            var d = kg.Compare(analysis);
            if (cat != null)
            {
                var names = new HashSet<string>(ModsIn(cat).Select(m => m.DisplayName));
                Func<string, bool> has = x => names.Any(n => x.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0);
                d.Added = d.Added.Where(has).ToList(); d.Enabled = d.Enabled.Where(has).ToList(); d.Disabled = d.Disabled.Where(has).ToList(); d.Moved = d.Moved.Where(has).ToList(); d.Flags = d.Flags.Where(has).ToList();
                d.WinnerChanges = d.WinnerChanges.Where(w => names.Contains(w[2]) || names.Contains(w[3])).ToList(); d.FileEdits = d.FileEdits.Where(f => names.Contains(f[2])).ToList();
            }
            TextReport("What changed since known good" + (cat != null ? " — " + cat : ""), rt =>
            {
                AppendRt(rt, "Since " + kg.When.ToString("f") + (kg.Note.Length > 0 ? " — " + kg.Note : "") + "\n\n", Theme.Title, Theme.Accent);
                if (d.Empty) { AppendRt(rt, "Nothing changed: same mods, same order, same winning files, no file edits.\nIf the bug is new, look outside lml: ASI plugins, ReShade, game updates, drivers.\n", Theme.UiFont, Theme.Text); return; }
                Action<string, List<string>, Color> sect = (h, l, c) => { if (l.Count == 0) return; AppendRt(rt, h + " (" + l.Count + ")\n", Theme.UiBold, c); foreach (var x in l.Take(60)) AppendRt(rt, "   " + x + "\n", Theme.UiFont, Theme.Text); if (l.Count > 60) AppendRt(rt, "   …\n", Theme.UiFont, Theme.Muted); AppendRt(rt, "\n", Theme.UiFont, Theme.Text); };
                var gfx = d.WinnerChanges.Where(w => w[4] == "1").Select(w => w[0] + "   " + w[2] + "  →  " + w[3]).Concat(d.FileEdits.Where(f => f[3] == "1").Select(f => f[0] + "   edited inside \"" + f[2] + "\"")).ToList();
                sect("Graphics files that changed", gfx, Theme.Sev[3]);
                sect("Mods added", d.Added.Select(x => "\"" + x + "\"").ToList(), Theme.Text);
                sect("Mods removed", d.Removed, Theme.Text);
                sect("Enabled", d.Enabled.Select(x => "\"" + x + "\"").ToList(), Theme.Text);
                sect("Disabled", d.Disabled.Select(x => "\"" + x + "\"").ToList(), Theme.Text);
                sect("Moved", d.Moved, Theme.Text);
                sect("Flags", d.Flags, Theme.Text);
                var other = d.WinnerChanges.Where(w => w[4] != "1").GroupBy(w => w[1]).OrderByDescending(g => g.Count()).Select(g => g.Key + ": " + g.Count() + " file(s), e.g. " + g.First()[0] + "  " + g.First()[2] + " → " + g.First()[3]).ToList();
                sect("Other game files now taken from a different mod", other, Theme.Text);
                sect("Other files edited in place", d.FileEdits.Where(f => f[3] != "1").Select(f => f[0] + " in \"" + f[2] + "\"").ToList(), Theme.Text);
            }, new string[0]);
        }

        void ShowWhoProvides()
        {
            if (analysis == null) { MessageBox.Show(this, "Analyze first.", "Which mod provides this file?"); return; }
            var f = new Form { Text = "Which mod provides this file?", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(900, 520), BackColor = Theme.Face, Font = Theme.UiFont, ShowIcon = false, MinimizeBox = false, Padding = new Padding(10) };
            var tb = new TextBox { Dock = DockStyle.Top, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
            var hint = new Label { Dock = DockStyle.Top, Height = 22, ForeColor = Theme.Muted, Text = "Type part of a file name or game path (e.g. visualsettings, timecycle, player_zero, weapons.ymt). Double-click a row for the winning mod." };
            var lv = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
            Theme.DarkList(lv);
            lv.Columns.Add("File", 330); lv.Columns.Add("Kind", 150); lv.Columns.Add("Used (winner)", 190); lv.Columns.Add("Also provided by (overridden)", 210);
            Action fill = () =>
            {
                string q = tb.Text.Trim().ToLowerInvariant();
                lv.BeginUpdate(); lv.Items.Clear();
                if (q.Length >= 2)
                    foreach (var t in analysis.Targets.Where(t => (t.Display ?? "").ToLowerInvariant().Contains(q) || t.Key.ToLowerInvariant().Contains(q)).OrderByDescending(t => t.IsConflict).ThenBy(t => t.Display).Take(400))
                    {
                        var mods = t.DistinctMods();
                        var it = new ListViewItem(new[] { t.Display, t.Class.Family, t.Winner.Mod.DisplayName, string.Join(", ", mods.Where(m => m != t.Winner.Mod).Reverse().Select(m => m.DisplayName)) }) { Tag = t.Winner.Mod, BackColor = Theme.Panel, UseItemStyleForSubItems = false };
                        if (t.IsConflict) it.SubItems[2].ForeColor = Theme.Accent;
                        lv.Items.Add(it);
                    }
                lv.EndUpdate();
                f.Text = "Which mod provides this file?" + (q.Length >= 2 ? "  — " + lv.Items.Count + (lv.Items.Count == 400 ? "+" : "") + " match(es)" : "");
            };
            tb.TextChanged += (s, e) => fill();
            lv.DoubleClick += (s, e) => { var it = lv.SelectedItems.Cast<ListViewItem>().FirstOrDefault(); if (it != null) ShowModCard((ModEntry)it.Tag, Cursor.Position); };
            f.Controls.Add(Theme.Sunk(lv)); f.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8, BackColor = Theme.Face }); f.Controls.Add(hint); f.Controls.Add(tb);
            f.Controls.Add(new TabHeader("details", "Which mod provides this file?", "Search every game file your mods change."));
            Theme.Apply(f); f.Show(this); tb.Focus();
            var cm = CurrentMod(); if (cm == null) { }
        }

        // ---- find the culprit (binary search)
        void StartBisect(string presetCat)
        {
            if (store == null || analysis == null || backups == null) { MessageBox.Show(this, "Load and analyze a game folder first.", "Find the culprit"); return; }
            if (bisect != null) { UpdateBisectBar(); return; }
            if (dirty)
            {
                var r = MessageBox.Show(this, "You have changes that aren't applied. Apply them first? (No = drop them)", "Find the culprit", MessageBoxButtons.YesNoCancel);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.Yes) { if (!SaveOrder()) return; } else { appliedState.ApplyTo(store); lastState = appliedState; dirty = false; pendingChanges.Clear(); FillMods(); }
            }
            var enabled = store.Mods.Where(m => m.Enabled && !m.FolderMissing).ToList();
            var sel = SelectedMods().Where(m => m.Enabled).ToList();
            List<ModEntry> suspects = null; string scope = null; List<string> asiSuspects = new List<string>(), asiPluginsOn = new List<string>();
            using (var d = new Form { Text = "Find the culprit", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(620, 580), BackColor = Theme.Face, Font = Theme.UiFont, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowIcon = false, Padding = new Padding(14) })
            {
                var hdr = new TabHeader("troubleshoot", "Find the culprit", "Turn off half the suspects, play, answer, repeat.");
                var lbl = new Label { Dock = DockStyle.Top, Height = 92, ForeColor = Theme.Text, UseMnemonic = false, Text =
                    "Each round Sage turns off half of the suspects and writes mods.xml (with a verified backup). You play and tell Sage whether the bug still happens; " +
                    "it halves the suspects again. 60 suspects take about 6 rounds. Patches stay together with the mod they patch.\n" +
                    "For a bug that only happens sometimes, play each round at least as long as it usually takes to show up. Close LML's Mod Manager first." };
                var rCat = new RadioButton { Dock = DockStyle.Top, Height = 26, ForeColor = Theme.Text, Text = "Mods in these categories:", Checked = presetCat != null };
                var list = new CheckedListBox { Dock = DockStyle.Top, Height = 250, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, CheckOnClick = true, IntegralHeight = false };
                foreach (var c in Categories.All)
                {
                    int n = ModsIn(c).Count(m => m.Enabled);
                    list.Items.Add(c + "  (" + n + ")  — " + Categories.Blurb[c], c == presetCat);
                }
                var rAll = new RadioButton { Dock = DockStyle.Top, Height = 26, ForeColor = Theme.Text, Text = "All enabled mods (" + enabled.Count + ")", Checked = presetCat == null };
                var rSel = new RadioButton { Dock = DockStyle.Top, Height = 26, ForeColor = Theme.Text, Text = "The mods selected in the list (" + sel.Count + ")", Enabled = sel.Count >= 2 };
                plugins = Plugins.Scan(store.GameDir);
                var asiOn = plugins.Where(p => p.Enabled && !p.Core).ToList();
                var cbAsi = new CheckBox { Dock = DockStyle.Top, Height = 26, ForeColor = Theme.Text, Text = "Also suspect ASI plugins (" + asiOn.Count + " on) — moved to a holding folder while off", Enabled = asiOn.Count > 0 };
                var count = new Label { Dock = DockStyle.Top, Height = 24, ForeColor = Theme.Accent, TextAlign = ContentAlignment.MiddleLeft };
                Func<List<ModEntry>> pick = () =>
                {
                    if (rAll.Checked) return enabled;
                    if (rSel.Checked) return sel;
                    var chosen = list.CheckedIndices.Cast<int>().Select(i => Categories.All[i]).ToList();
                    return enabled.Where(m => cats.ContainsKey(m) && cats[m].Member.Any(chosen.Contains)).ToList();
                };
                Action upd = () => { int n = pick().Count + (cbAsi.Checked ? asiOn.Count : 0); count.Text = n + " suspect(s) → about " + (int)Math.Ceiling(Math.Log(Math.Max(2, n), 2)) + " round(s)"; };
                cbAsi.CheckedChanged += (s, e2) => upd();
                list.ItemCheck += (s, e2) => { rCat.Checked = true; BeginInvoke(upd); }; rCat.CheckedChanged += (s, e2) => upd(); rAll.CheckedChanged += (s, e2) => upd(); rSel.CheckedChanged += (s, e2) => upd();
                list.Enter += (s, e2) => rCat.Checked = true;
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Face };
                var cancel = MkButton("Cancel", (s, e2) => d.DialogResult = DialogResult.Cancel);
                var ok = MkButton("Start", (s, e2) => { if (pick().Count + (cbAsi.Checked ? asiOn.Count : 0) < 2) { MessageBox.Show(d, "Pick at least 2 suspects: tick one or more categories, or choose all enabled or selected mods.", "Find the culprit"); return; } d.DialogResult = DialogResult.OK; }); ((RetroButton)ok).Primary = true;
                bar.Controls.Add(cancel); bar.Controls.Add(ok);
                foreach (var c in new Control[] { bar, count, cbAsi, rSel, rAll, list, rCat, lbl, hdr }) d.Controls.Add(c);
                Theme.Apply(d); upd();
                if (d.ShowDialog(this) != DialogResult.OK) return;
                suspects = pick();
                asiSuspects = cbAsi.Checked ? asiOn.Select(p => AsiKey + p.RelPath).ToList() : new List<string>();
                asiPluginsOn = asiOn.Select(p => p.RelPath).ToList();
                scope = rAll.Checked ? "all enabled mods" : rSel.Checked ? "selected mods" : string.Join(" + ", list.CheckedIndices.Cast<int>().Select(i => Categories.All[i])) + " mods";
            }
            bisect = new Bisect { Scope = scope + (asiSuspects.Count > 0 ? " + ASI plugins" : ""), Suspects = suspects.Select(m => m.Folder).Concat(asiSuspects).ToList(), OriginallyEnabled = enabled.Select(m => m.Folder).ToList(), PluginsOn = asiSuspects.Count > 0 ? asiPluginsOn : new List<string>() };
            Log("Find the culprit: started with " + bisect.Suspects.Count + " " + bisect.Scope + ".");
            BisectNextRound();
        }

        bool BisectTogether(string a, string b)
        {
            if (a.StartsWith(AsiKey) || b.StartsWith(AsiKey)) return false;
            var ma = store.Mods.FirstOrDefault(x => x.Folder == a); var mb = store.Mods.FirstOrDefault(x => x.Folder == b);
            if (ma == null || mb == null) return false;
            if (Doctor.IsPatchFor(ma, mb)) return true;
            return rules.Any(r => r.Kind == RuleKind.Requires && r.Decision != false && r.Mod == a && r.Other == b);
        }

        const string AsiKey = "asi:";
        string BisectName(string key)
        {
            if (key.StartsWith(AsiKey)) return "plugin " + Path.GetFileName(key.Substring(AsiKey.Length));
            var m = store.Mods.FirstOrDefault(x => x.Folder == key); return m != null ? m.DisplayName : key;
        }

        /// Puts ASI plugins in the state a culprit round needs: originally-on plugins on, except those in `off`.
        void BisectPlugins(Bisect b, HashSet<string> off)
        {
            if (b.PluginsOn.Count == 0) return;
            plugins = Plugins.Scan(store.GameDir);
            foreach (var p in plugins.Where(x => !x.Core && b.PluginsOn.Contains(x.RelPath)))
            {
                bool want = !off.Contains(AsiKey + p.RelPath);
                if (p.Enabled == want) continue;
                var err = Plugins.SetEnabled(store.GameDir, p, want);
                Log(err == null ? "  plugin " + p.Name + (want ? " on" : " off") : "  plugin " + p.Name + ": " + err);
                if (err != null) MessageBox.Show(this, "Couldn't " + (want ? "turn on " : "turn off ") + p.Name + ":\n" + err, "Find the culprit");
            }
            FillPlugins();
        }

        void BisectApply(IEnumerable<string> disabledFolders, string what)
        {
            var off = new HashSet<string>(disabledFolders);
            var on = new HashSet<string>(bisect.OriginallyEnabled);
            BisectPlugins(bisect, off);
            foreach (var m in store.Mods) m.Enabled = on.Contains(m.Folder) && !off.Contains(m.Folder);
            MarkDirty(what); FillMods();
            if (!SaveOrder()) Log("Find the culprit: mods.xml was not written; the round is not active until you press Apply.");
            QueueAnalyze();
        }

        void BisectNextRound()
        {
            if (bisect.Suspects.Count <= 1) { BisectFinish(); return; }
            bisect.Round++;
            bisect.Testing = Bisect.PickHalf(bisect.Suspects, BisectTogether);
            BisectApply(bisect.Testing, "Find the culprit: round " + bisect.Round + " (" + bisect.Testing.Count + " suspects off)");
            try { bisect.Save(Bisect.PathFor(backups.Root)); } catch { }
            UpdateBisectBar();
        }

        void BisectAnswer(bool stillHappens)
        {
            if (bisect == null) return;
            string names = string.Join(", ", bisect.Testing.Select(BisectName).Take(6));
            bisect.History.Add("Round " + bisect.Round + ": " + bisect.Testing.Count + " off (" + names + (bisect.Testing.Count > 6 ? ", …" : "") + ") → bug " + (stillHappens ? "still happened" : "gone"));
            bisect.Suspects = stillHappens ? bisect.Suspects.Except(bisect.Testing).ToList() : bisect.Testing.ToList();
            Log("Find the culprit: " + bisect.History.Last() + "; " + bisect.Suspects.Count + " suspect(s) left.");
            BisectNextRound();
        }

        void BisectFinish()
        {
            string ckey = bisect.Suspects.Count == 1 ? bisect.Suspects[0] : null;
            var culprit = ckey != null && !ckey.StartsWith(AsiKey) ? store.Mods.FirstOrDefault(x => x.Folder == ckey) : null;
            string hist = string.Join("\n", bisect.History);
            DialogResult keep = DialogResult.No;
            if (ckey != null)
                keep = MessageBox.Show(this, "Most likely culprit:\n\n    " + BisectName(ckey) + "\n\n" + hist + "\n\nRestore everything and keep this one turned OFF?\n(Yes = keep it off, No = restore everything as it was)", "Find the culprit — result", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            else
                MessageBox.Show(this, "No single mod was left. That usually means the bug isn't caused by one of the suspects alone (it may need two mods together, or it isn't in lml at all: ASIs, ReShade, the game build).\n\n" + hist + "\n\nYour mods are being restored.", "Find the culprit — result");
            var b = bisect; bisect = null;
            try { File.Delete(Bisect.PathFor(backups.Root)); } catch { }
            BisectRestore(b, keep == DialogResult.Yes && ckey != null ? ckey : null);
            if (culprit != null) { SelectMod(culprit); tbFindMod = culprit.Folder; FillFindings(); }
        }

        void BisectRestore(Bisect b, string keepOff)
        {
            var on = new HashSet<string>(b.OriginallyEnabled);
            BisectPlugins(b, new HashSet<string>(keepOff != null ? new[] { keepOff } : new string[0]));
            foreach (var m in store.Mods) m.Enabled = on.Contains(m.Folder) && m.Folder != keepOff;
            MarkDirty(keepOff == null ? "Find the culprit: restored all mods" : "Find the culprit: restored, culprit kept off"); FillMods();
            SaveOrder(); UpdateBisectBar(); QueueAnalyze();
        }

        void StopBisect()
        {
            if (bisect == null) return;
            if (MessageBox.Show(this, "Stop and turn every suspect back on as it was?", "Find the culprit", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            var b = bisect; bisect = null;
            try { File.Delete(Bisect.PathFor(backups.Root)); } catch { }
            Log("Find the culprit: stopped; restoring.");
            BisectRestore(b, null);
        }

        void UpdateBisectBar()
        {
            if (bisectBar == null) return;
            if (bisect == null) { bisectBar.Visible = false; return; }
            int left = bisect.Suspects.Count, rounds = (int)Math.Ceiling(Math.Log(Math.Max(2, left), 2));
            bisectBar.Msg.Text = "Find the culprit — round " + bisect.Round + ": " + bisect.Testing.Count + " of " + left + " suspects are OFF. Play and try to reproduce the bug. (~" + rounds + " round(s) left)";
            bisectBar.Buttons.Controls.Clear();
            Action<string, Action, bool> add = (t, a, primary) => { var bt = new RetroButton { Text = t, AutoSize = true, Margin = new Padding(0, 0, 6, 0), Primary = primary }; bt.Click += (s, e) => a(); bisectBar.Buttons.Controls.Add(bt); };
            add("Launch game", LaunchGame, false);
            add("Bug still happens", () => BisectAnswer(true), true);
            add("Bug is gone", () => BisectAnswer(false), true);
            add("Which are off?", () => TextReport("Find the culprit — round " + bisect.Round, rt =>
            {
                AppendRt(rt, "Turned OFF for this round:\n", Theme.UiBold, Theme.Accent);
                foreach (var f in bisect.Testing) AppendRt(rt, "   " + (f.StartsWith(AsiKey) ? BisectName(f) : "\"" + BisectName(f) + "\"") + "\n", Theme.UiFont, Theme.Text);
                AppendRt(rt, "\nStill suspected but ON:\n", Theme.UiBold, Theme.Accent);
                foreach (var f in bisect.Suspects.Except(bisect.Testing)) AppendRt(rt, "   " + (f.StartsWith(AsiKey) ? BisectName(f) : "\"" + BisectName(f) + "\"") + "\n", Theme.UiFont, Theme.Text);
                if (bisect.History.Count > 0) { AppendRt(rt, "\nSo far:\n", Theme.UiBold, Theme.Accent); foreach (var h in bisect.History) AppendRt(rt, "   " + h + "\n", Theme.UiFont, Theme.Muted); }
            }, bisect.Suspects.Where(x => !x.StartsWith(AsiKey))), false);
            add("Stop and restore", StopBisect, false);
            bisectBar.Visible = true;
        }

        void PasteNotes(ModEntry m)
        {
            if (m == null) return;
            string cur; memory.Notes.TryGetValue(m.Folder, out cur);
            var t = Prompt.Text(this, "Author notes — " + m.DisplayName, "Paste text Sage can't fetch by itself: the Nexus sticky post, the Requirements list, a forum reply… It is mined like an author page each time the Advisor runs.", cur ?? "", true);
            if (t == null) return;
            memory.Notes[m.Folder] = t; SaveMemory();
            var miner = new Miner(store.Mods, memory.Aliases, Advisor.Relatedness(analysis));
            Advisor.GameDir = store.GameDir;
            rules = Advisor.Consolidate(rules.Concat(miner.Mine(t, m, "your notes (" + m.DisplayName + ")", null, true)));
            ApplyDecisions(); FillRules(); tabs.SelectedTab = tpAdvisor;
        }

        static bool VersionsEqual(string a, string b) { Func<string, string> n = s => Regex.Replace(s.ToLowerInvariant(), @"^v|\s|\.0+$", ""); return n(a) == n(b); }

        List<string> UrlsFor(ModEntry m)
        {
            var l = new List<string>();
            int? id = m.Info != null ? Util.NexusModId(m.Info.Link) : null;
            if (id.HasValue) l.Add("https://www.nexusmods.com/" + WebFetcher.NexusGame + "/mods/" + id.Value);
            List<string> extra; if (memory.Urls.TryGetValue(m.Folder, out extra)) foreach (var u in extra) if (!l.Contains(u)) l.Add(u);
            return l;
        }

        void EditUrls(ModEntry m)
        {
            List<string> cur; memory.Urls.TryGetValue(m.Folder, out cur);
            var t = Prompt.Text(this, "Instruction pages — " + m.DisplayName, "One URL per line: Nexus page, Nexus posts/forum topic, rdr2mods.com page, GitHub readme…", string.Join("\r\n", cur ?? new List<string>()), true);
            if (t == null) return;
            memory.Urls[m.Folder] = t.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.StartsWith("http")).ToList();
            SaveMemory(); ShowModDetails();
        }

        void EditAliases(ModEntry m)
        {
            List<string> cur; memory.Aliases.TryGetValue(m.Folder, out cur);
            var t = Prompt.Text(this, "Aliases — " + m.DisplayName, "Other names/abbreviations authors use for this mod (one per line), e.g. CI, TOR, PDO:", string.Join("\r\n", cur ?? new List<string>()), true);
            if (t == null) return;
            memory.Aliases[m.Folder] = t.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            SaveMemory();
        }

        void FindOnNexus(ModEntry m)
        {
            string q = m.Info != null && m.Info.Name.Length > 0 ? m.Info.Name : m.DisplayName;
            if (string.IsNullOrEmpty(settings.NexusKey)) { SettingsDialog.Open("https://www.nexusmods.com/games/" + WebFetcher.NexusGame + "/mods?keyword=" + Uri.EscapeDataString(q)); return; }
            List<string[]> res;
            try { web.NexusApiKey = settings.NexusKey; res = web.SearchNexus(q); }
            catch (Exception ex) { Log("Nexus search failed: " + ex.Message); SettingsDialog.Open("https://www.nexusmods.com/games/" + WebFetcher.NexusGame + "/mods?keyword=" + Uri.EscapeDataString(q)); return; }
            if (res.Count == 0) { MessageBox.Show(this, "No results for \"" + q + "\".", "Find on Nexus"); return; }
            using (var f = new Form { Text = "Pick the Nexus page for " + m.DisplayName, Font = Theme.UiFont, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(560, 300) })
            {
                var lb = new ListBox { Dock = DockStyle.Fill, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.None };
                foreach (var r in res) lb.Items.Add(r[1] + " — " + r[2] + " (v" + r[3] + ", #" + r[0] + ")");
                lb.DoubleClick += (s, e) => f.DialogResult = DialogResult.OK;
                Dialogs.Dress(f, "advisor", "Pick the Nexus page", "Which of these is " + m.DisplayName + "? Double-click to choose."); f.Controls.Add(lb); Theme.Apply(f);
                if (f.ShowDialog(this) != DialogResult.OK || lb.SelectedIndex < 0) return;
                string url = "https://www.nexusmods.com/" + WebFetcher.NexusGame + "/mods/" + res[lb.SelectedIndex][0];
                List<string> l; if (!memory.Urls.TryGetValue(m.Folder, out l)) memory.Urls[m.Folder] = l = new List<string>();
                if (!l.Contains(url)) l.Insert(0, url); SaveMemory(); ShowModDetails(); Log("Linked " + m.DisplayName + " → " + url);
            }
        }

        void PreviewReorder(bool apply)
        {
            if (store == null) return;
            var accepted = rules.Where(r => r.Decision == true).ToList();
            if (accepted.Count == 0) { MessageBox.Show(this, "Tick at least one rule first.", "Advisor"); return; }
            var res = Advisor.Reorder(store.Mods, accepted);
            rtRule.Clear();
            AppendRt(rtRule, (apply ? "Applied: " : "Preview: ") + (res.Moves.Count == 0 ? "the current order already satisfies the ticked rules." : res.Moves.Count + " mod(s) change position") + "\n\n", Theme.Title, Theme.Accent);
            foreach (var mv in res.Moves) AppendRt(rtRule, "  " + mv + "\n", Theme.Mono, Theme.Text);
            foreach (var p in res.Problems) AppendRt(rtRule, "\n⚠ " + p + "\n", Theme.UiFont, Theme.Sev[2]);
            var unsat = accepted.Where(r => r.Kind == RuleKind.Incompatible || r.Kind == RuleKind.Requires || r.Kind == RuleKind.OverwriteOn).Where(r => Advisor.Satisfied(r, res.Order) == false).ToList();
            Func<string, string> nm = f => { var m = store.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
            foreach (var r in unsat) AppendRt(rtRule, "\nNot fixable by reordering: " + r.Describe(nm), Theme.UiFont, Theme.Sev[3]);
            if (apply && res.Moves.Count > 0)
            {
                store.Mods = res.Order; MarkDirty("Applied " + accepted.Count + " advisor rule(s)");
                FillMods(); FillRules(); QueueAnalyze();
            }
        }

        // ================================================================== saving, backups, profiles
        void MarkDirty(string what)
        {
            if (store != null)
            {
                var now = ListState.Of(store, what);
                if (lastState != null && !lastState.SameAs(now)) { undo.Push(lastState); if (undo.Count > 200) { var keep = undo.Take(200).Reverse().ToList(); undo.Clear(); foreach (var k in keep) undo.Push(k); } redo.Clear(); }
                lastState = now; now.What = what;
            }
            dirty = appliedState == null || !appliedState.SameAs(lastState) || pendingChanges.Count > 0 && lastState == null;
            if (store != null && appliedState != null && appliedState.SameAs(lastState)) { dirty = false; pendingChanges.Clear(); }
            else pendingChanges.Add(what);
            UpdateTitle(); Log("• " + what);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Shift | Keys.F)) { ShowWhoProvides(); return true; }
            if (HelpKeys(keyData)) return true;
            // list moves are handled here so they work the same on every ListView implementation
            if (lvMods != null && lvMods.Focused && store != null)
            {
                Keys k = keyData & Keys.KeyCode; bool ctrl = (keyData & Keys.Control) != 0, alt = (keyData & Keys.Alt) != 0, shift = (keyData & Keys.Shift) != 0;
                if ((ctrl || alt) && (k == Keys.Up || k == Keys.Down)) { MoveSel(shift ? (k == Keys.Up ? int.MinValue : int.MaxValue) : (k == Keys.Up ? -1 : 1)); return true; }
                if ((ctrl || alt) && (k == Keys.Home || k == Keys.End)) { MoveSel(k == Keys.Home ? int.MinValue : int.MaxValue); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void ResetHistory()
        {
            undo.Clear(); redo.Clear();
            lastState = store != null ? ListState.Of(store, "loaded") : null; appliedState = lastState; movedCache = null;
            UpdateUndoButtons();
        }

        void UpdateUndoButtons()
        {
            if (btUndo == null) return;
            btUndo.Enabled = undo.Count > 0; btRedo.Enabled = redo.Count > 0; btRevert.Enabled = dirty;
            tipMain.SetToolTip(btUndo, undo.Count > 0 && lastState != null ? "Undo: " + lastState.What + "  (Ctrl+Z)" : "Undo  (Ctrl+Z)");
            tipMain.SetToolTip(btRedo, redo.Count > 0 ? "Redo: " + redo.Peek().What + "  (Ctrl+Y)" : "Redo  (Ctrl+Y)");
            int changed = ChangedCount();
            lblMoveHint.Text = changed > 0 ? changed + " changed · Apply writes" : (tbSearch.Text.Trim().Length > 0 || catFilter != null ? "filtered: moves skip hidden mods" : "lower = wins");
            lblMoveHint.ForeColor = changed > 0 ? Theme.Accent : Theme.Muted;
        }

        void RestoreState(ListState st, string what)
        {
            var sel = SelectedMods();
            st.ApplyTo(store); lastState = ListState.Of(store, st.What);
            dirty = appliedState == null || !appliedState.SameAs(lastState);
            if (!dirty) pendingChanges.Clear(); else pendingChanges.Add(what);
            Log("• " + what); UpdateTitle(); FillMods(); Reselect(sel); QueueAnalyze();
        }

        void Undo()
        {
            if (store == null || undo.Count == 0) return;
            string what = lastState != null ? lastState.What : "change";
            redo.Push(lastState ?? ListState.Of(store, "")); RestoreState(undo.Pop(), "Undo: " + what);
        }

        void Redo()
        {
            if (store == null || redo.Count == 0) return;
            var r = redo.Pop(); undo.Push(lastState ?? ListState.Of(store, "")); RestoreState(r, "Redo: " + r.What);
        }

        void RevertUnapplied()
        {
            if (store == null || appliedState == null || !dirty) return;
            if (MessageBox.Show(this, "Drop these unapplied changes?\n\n" + string.Join("\n", pendingChanges.Distinct().Take(15)) + "\n\n(You can still Undo this.)", "Revert", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            undo.Push(lastState); redo.Clear();
            RestoreState(appliedState, "Reverted unapplied changes"); pendingChanges.Clear(); dirty = false; UpdateTitle();
        }

        // mods whose relative order changed since the last Apply (moving one mod doesn't mark every mod it shifts)
        HashSet<ModEntry> movedCache; List<ModEntry> movedKey;
        HashSet<ModEntry> MovedSinceApply()
        {
            if (store == null || appliedState == null) return new HashSet<ModEntry>();
            if (movedCache != null && movedKey != null && movedKey.SequenceEqual(store.Mods)) return movedCache;
            var a = appliedState.Order.Where(store.Mods.Contains).ToList(); var b = store.Mods.Where(appliedState.Order.Contains).ToList();
            int n = a.Count, m = b.Count; var dp = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--) for (int j = m - 1; j >= 0; j--) dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            var keep = new HashSet<ModEntry>(); int x = 0, y = 0;
            while (x < n && y < m) { if (a[x] == b[y]) { keep.Add(a[x]); x++; y++; } else if (dp[x + 1, y] >= dp[x, y + 1]) x++; else y++; }
            movedCache = new HashSet<ModEntry>(store.Mods.Where(md => !keep.Contains(md))); movedKey = store.Mods.ToList();
            return movedCache;
        }

        int ChangedCount()
        {
            if (store == null || appliedState == null) return 0;
            return store.Mods.Count(m => IsChanged(m));
        }

        bool IsChanged(ModEntry m)
        {
            if (appliedState == null) return false;
            Tuple<bool, bool, string> f;
            if (!appliedState.Flags.TryGetValue(m, out f)) return true;
            if (f.Item1 != m.Enabled || f.Item2 != m.Overwrite || f.Item3 != m.Name) return true;
            return MovedSinceApply().Contains(m);
        }

        // ---- moving
        void MoveSel(int delta)
        {
            if (store == null) return;
            var sel = SelectedMods(); if (sel.Count == 0) return;
            var visible = new HashSet<ModEntry>(lvMods.Items.Cast<ListViewItem>().Select(i => (ModEntry)i.Tag));
            var selSet = new HashSet<ModEntry>(sel);
            var list = store.Mods; var before = list.ToList();
            var ordered = list.Where(selSet.Contains).ToList();
            string what;
            if (delta == int.MinValue || delta == int.MaxValue)
            {
                foreach (var m in ordered) list.Remove(m);
                if (delta == int.MinValue) list.InsertRange(0, ordered); else list.AddRange(ordered);
                what = (ordered.Count == 1 ? ordered[0].DisplayName : ordered.Count + " mods") + (delta == int.MinValue ? " → top" : " → bottom");
            }
            else
            {
                int steps = Math.Abs(delta);
                for (int k = 0; k < steps; k++)
                {
                    if (delta < 0)
                        foreach (var m in ordered)
                        {
                            int i = list.IndexOf(m), j = i - 1;
                            while (j >= 0 && (!visible.Contains(list[j]) && !selSet.Contains(list[j]))) j--;
                            if (j < 0 || selSet.Contains(list[j])) continue;   // blocked by top or by a selected mod that couldn't move
                            list.RemoveAt(i); list.Insert(j, m);
                        }
                    else
                        for (int q = ordered.Count - 1; q >= 0; q--)
                        {
                            var m = ordered[q]; int i = list.IndexOf(m), j = i + 1;
                            while (j < list.Count && (!visible.Contains(list[j]) && !selSet.Contains(list[j]))) j++;
                            if (j >= list.Count || selSet.Contains(list[j])) continue;
                            list.RemoveAt(i); list.Insert(j, m);
                        }
                }
                what = (ordered.Count == 1 ? ordered[0].DisplayName : ordered.Count + " mods") + (delta < 0 ? " up" : " down");
            }
            if (before.SequenceEqual(list)) { System.Media.SystemSounds.Beep.Play(); return; }
            MarkDirty("Moved " + what);
            FillMods(); Reselect(ordered); QueueAnalyze();
        }

        void Reselect(IEnumerable<ModEntry> mods)
        {
            var set = new HashSet<ModEntry>(mods);
            lvMods.BeginUpdate();
            ListViewItem first = null, last = null;
            foreach (ListViewItem it in lvMods.Items)
            {
                bool s = set.Contains((ModEntry)it.Tag); it.Selected = s;
                if (s) { if (first == null) first = it; last = it; }
            }
            lvMods.EndUpdate();
            if (first != null) { lvMods.FocusedItem = first; last.EnsureVisible(); first.EnsureVisible(); }
            lvMods.Focus();
        }

        void MoveToPosition()
        {
            if (store == null) return;
            var sel = SelectedMods(); if (sel.Count == 0) return;
            var t = Prompt.Text(this, "Move to position", "Move " + (sel.Count == 1 ? sel[0].DisplayName : sel.Count + " selected mods") + " to position (1 – " + store.Mods.Count + "):\n1 = top (lowest priority), " + store.Mods.Count + " = bottom (wins).", (store.Mods.IndexOf(sel[0]) + 1).ToString());
            int pos; if (t == null || !int.TryParse(t.Trim().TrimStart('#'), out pos)) return;
            var ordered = store.Mods.Where(sel.Contains).ToList();
            foreach (var m in ordered) store.Mods.Remove(m);
            pos = Math.Max(1, Math.Min(pos, store.Mods.Count + 1));
            store.Mods.InsertRange(pos - 1, ordered);
            MarkDirty("Moved " + (ordered.Count == 1 ? ordered[0].DisplayName : ordered.Count + " mods") + " to #" + pos);
            FillMods(); Reselect(ordered); QueueAnalyze();
        }

        void ModsDragOver(DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(typeof(ModDrag))) { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; return; }
            e.Effect = DragDropEffects.Move;
            var pt = lvMods.PointToClient(new Point(e.X, e.Y));
            var it = lvMods.GetItemAt(8, pt.Y);
            int idx;
            if (it == null) idx = pt.Y < 30 ? 0 : lvMods.Items.Count;
            else { var b = it.Bounds; idx = it.Index + (pt.Y > b.Top + b.Height / 2 ? 1 : 0); }
            // autoscroll near the edges
            if (pt.Y < 28 && lvMods.TopItem != null && lvMods.TopItem.Index > 0) lvMods.EnsureVisible(lvMods.TopItem.Index - 1);
            else if (pt.Y > lvMods.ClientSize.Height - 20 && it != null && it.Index + 1 < lvMods.Items.Count) lvMods.EnsureVisible(it.Index + 1);
            SetDropIndex(idx);
        }

        void SetDropIndex(int i)
        {
            if (dropIndex == i) return;
            dropIndex = i; lvMods.Invalidate();
        }

        void DropSelectionAt(int viewIndex)
        {
            if (store == null || viewIndex < 0) return;
            var sel = SelectedMods(); if (sel.Count == 0) return;
            // anchor = the first visible, unselected mod at/after the drop point; insert before it (or at the end)
            ModEntry anchor = null;
            for (int i = viewIndex; i < lvMods.Items.Count; i++) { var m = (ModEntry)lvMods.Items[i].Tag; if (!sel.Contains(m)) { anchor = m; break; } }
            var before = store.Mods.ToList();
            var ordered = store.Mods.Where(sel.Contains).ToList();
            foreach (var m in ordered) store.Mods.Remove(m);
            int at = anchor != null ? store.Mods.IndexOf(anchor) : store.Mods.Count;
            store.Mods.InsertRange(at, ordered);
            if (before.SequenceEqual(store.Mods)) return;
            MarkDirty("Dragged " + (ordered.Count == 1 ? ordered[0].DisplayName : ordered.Count + " mods") + " to #" + (at + 1));
            FillMods(); Reselect(ordered); QueueAnalyze();
        }

        bool PaintModCell(Graphics g, ListViewItem item, int column, Rectangle cell, bool selected)
        {
            // drop indicator line + "changed since last Apply" marker in the # column; never replaces the normal painting
            if (column == 2) PaintModColor(g, item, cell);
            if (column == 0 && item.Tag is ModEntry && IsChanged((ModEntry)item.Tag))
                using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, cell.Left, cell.Top + 3, 3, cell.Height - 6);
            if (dropIndex >= 0)
            {
                bool atTop = item.Index == dropIndex, atBottom = dropIndex == lvMods.Items.Count && item.Index == lvMods.Items.Count - 1;
                if (atTop || atBottom)
                    using (var p = new Pen(Theme.Accent, 2)) { int y = atTop ? cell.Top + 1 : cell.Bottom - 1; g.DrawLine(p, cell.Left, y, cell.Right, y); }
            }
            return false;
        }
        void UpdateTitle() { Text = "Sage " + AppInfo.Version + " — addon for Lenny's Mod Loader" + (store != null ? " — " + store.GameDir : "") + (dirty ? "  ● unapplied fixes" : ""); btSave.Font = dirty ? Theme.UiBold : Theme.UiFont; btSave.ForeColor = dirty ? Theme.Accent : Theme.Text; UpdateUndoButtons(); }

        bool SaveOrder()
        {
            if (store == null) return false;
            if (lmlMissing) { MessageBox.Show(this, "Lenny's Mod Loader isn't installed in this game folder, so Sage won't write mods.xml.", "Read-only"); return false; }
            if (Lml.ManagerRunning())
            {
                var r = MessageBox.Show(this, "LML's Mod Manager is open. It keeps its own copy of the list and may overwrite mods.xml when it saves or closes, undoing Sage's changes.\n\nClose LML's Mod Manager first (recommended), then press Apply again.\n\nWrite anyway?", "LML Mod Manager is running", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) return false;
            }
            string now = FileHash(store.ModsXmlPath);
            if (loadedHash != null && now != null && now != loadedHash &&
                MessageBox.Show(this, "mods.xml was changed on disk after Sage loaded it (probably by LML's Mod Manager). Writing now would overwrite those changes.\n\nOverwrite anyway? (Choose No and use Reload to pick up LML's version.)", "mods.xml changed", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
            if (Process.GetProcessesByName("RDR2").Length > 0 && MessageBox.Show(this, "RDR2 is running. LML reads mods.xml at startup, so the change applies on the next launch. Save anyway?", "Game running", MessageBoxButtons.OKCancel) != DialogResult.OK) return false;
            try
            {
                if (backups == null) { MessageBox.Show(this, "Backups are not working, so Sage won't write mods.xml. See the Activity tab.", "Apply blocked", MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; }
                string b = backups.BackupModsXml("apply", string.Join("\n", pendingChanges));   // throws if the backup can't be verified
                ignoreWatchUntil = DateTime.Now.AddSeconds(3);
                store.Signature = settings.SignModsXml ? Signature(b) : null;
                store.Save(null, null);
                loadedHash = FileHash(store.ModsXmlPath);
                Log("Wrote mods.xml (verified)" + (b != null ? "; backup " + Path.GetFileName(b) : ""));
                dirty = false; pendingChanges.Clear(); appliedState = ListState.Of(store, "applied"); lastState = appliedState; movedCache = null; UpdateTitle(); FillMods();
                return true;
            }
            catch (Exception ex) { MessageBox.Show(this, "Could not save mods.xml:\n" + ex.Message, "Save failed", MessageBoxButtons.OK, MessageBoxIcon.Error); return false; }
        }

        void ShowBackups()
        {
            if (backups == null) { MessageBox.Show(this, "Backups are unavailable (see Activity).", "Backups"); return; }
            using (var d = new BackupsDialog(backups, Path.Combine(dataDir, "backups")))
            {
                d.ShowDialog(this);
                if (d.Restored) { foreach (var l in d.RestoreLog) Log("  " + l); dirty = false; pendingChanges.Clear(); LoadGame(); }
            }
        }

        void RestoreLastGood()
        {
            if (backups == null) return;
            var good = backups.List().Where(e => !e.IsSnapshot || true).FirstOrDefault(e => backups.Verify(e));
            if (good == null) { MessageBox.Show(this, "No verified backup found.", "Restore"); return; }
            if (MessageBox.Show(this, "Restore " + good.KindLabel + " from " + good.Time.ToString("yyyy-MM-dd HH:mm") + "?", "Restore", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            try { ignoreWatchUntil = DateTime.Now.AddSeconds(3); foreach (var l in backups.Restore(good)) Log("  " + l); LoadGame(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Restore failed"); }
        }

        void LocateLml()
        {
            using (var fb = new FolderBrowserDialog { Description = "Pick your lml folder (the one with mods.xml and the mod folders)" })
            {
                if (fb.ShowDialog(this) != DialogResult.OK) return;
                var g = Lml.ResolveGameDir(fb.SelectedPath);
                if (g != null && !g.Equals(settings.GameDir, StringComparison.OrdinalIgnoreCase)) settings.GameDir = g;
                settings.LmlDirOverride = fb.SelectedPath; settings.Save(); LoadGame();
            }
        }

        void FillProfiles(ToolStripDropDownItem dd)
        {
            dd.DropDownItems.Clear();
            string dir = Path.Combine(dataDir, "profiles"); Directory.CreateDirectory(dir);
            dd.DropDownItems.Add("Save current as profile…", null, (s, e) =>
            {
                if (store == null) return;
                var n = Prompt.Text(this, "Save profile", "Profile name (e.g. 'Vanilla+ visuals', 'Testing without graphics mods'):", ""); if (string.IsNullOrWhiteSpace(n)) return;
                store.SaveProfile(Path.Combine(dir, Util.SafeFileName(n) + ".xml")); Log("Saved profile " + n);
            });
            var files = Directory.GetFiles(dir, "*.xml").OrderBy(x => x).ToList();
            if (files.Count > 0) dd.DropDownItems.Add(new ToolStripSeparator());
            foreach (var f in files)
            {
                string ff = f;
                dd.DropDownItems.Add("Apply: " + Path.GetFileNameWithoutExtension(f), null, (s, e) =>
                {
                    var notes = store.ApplyProfile(ff); MarkDirty("Applied profile " + Path.GetFileNameWithoutExtension(ff));
                    foreach (var n in notes) Log("  " + n); FillMods(); Analyze();
                });
            }
            foreach (ToolStripItem i in dd.DropDownItems) i.ForeColor = Theme.Text;
        }

        // ================================================================== LML integration
        void OpenLmlManager()
        {
            lmlManager = Lml.FindManager(settings.GameDir, settings.LmlManagerExe);
            if (lmlManager == null)
            {
                using (var od = new OpenFileDialog { Filter = "LML Mod Manager|ModManager.UI.exe", Title = "Locate LML's ModManager.UI.exe" })
                {
                    if (od.ShowDialog(this) != DialogResult.OK) return;
                    lmlManager = od.FileName; settings.LmlManagerExe = od.FileName; settings.Save();
                }
            }
            if (dirty)
            {
                var r = MessageBox.Show(this, "Sage has unapplied fixes. Write them to mods.xml before opening LML's Mod Manager (so it starts from them)?", "Unapplied fixes", MessageBoxButtons.YesNoCancel);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.Yes && !SaveOrder()) return;
            }
            if (Lml.ManagerRunning()) { Log("LML Mod Manager is already running."); return; }
            try { Process.Start(new ProcessStartInfo(lmlManager) { WorkingDirectory = Path.GetDirectoryName(lmlManager) }); Log("Opened LML Mod Manager. Sage will refresh when it saves."); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not start LML Mod Manager"); }
        }

        void UpdateLmlState()
        {
            bool run = Lml.ManagerRunning();
            string ver = analysis != null && analysis.Lml != null ? analysis.Lml.Short : "";
            stLml.Text = lmlMissing ? "LML not installed" : (ver + (run ? "  ·  LML Manager open" : ""));
            stLml.ForeColor = lmlMissing ? Theme.Bad : run ? Theme.Accent : Theme.Muted;
        }

        void StartWatcher()
        {
            try
            {
                if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); }
                if (!Directory.Exists(store.LmlDir)) return;
                watcher = new FileSystemWatcher(store.LmlDir) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size };
                FileSystemEventHandler h = (s, e) =>
                {
                    string n = Path.GetFileName(e.FullPath);
                    bool relevant = n.Equals("mods.xml", StringComparison.OrdinalIgnoreCase) || n.Equals("install.xml", StringComparison.OrdinalIgnoreCase) || (e.ChangeType != WatcherChangeTypes.Changed && Path.GetDirectoryName(e.FullPath).Equals(store.LmlDir, StringComparison.OrdinalIgnoreCase));
                    if (!relevant || n.EndsWith(".sage.tmp") || DateTime.Now < ignoreWatchUntil) return;
                    BeginInvoke(new Action(() => { watchTimer.Stop(); watchTimer.Start(); }));
                };
                watcher.Changed += h; watcher.Created += h; watcher.Deleted += h;
                watcher.Renamed += (s, e) => h(s, e);
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Log("File watching unavailable: " + ex.Message); }
        }

        void ExternalChange()
        {
            if (store == null) return;
            string h = FileHash(store.ModsXmlPath);
            bool modsChanged = h != loadedHash;
            if (modsChanged && backups != null) { try { backups.BackupModsXml("external", "Changed outside Sage (LML Mod Manager?)", true); } catch (Exception ex) { Log("Backup failed: " + ex.Message); } }
            if (!dirty)
            {
                Log((modsChanged ? "mods.xml" : "A mod folder") + " changed outside Sage (LML Mod Manager?) — reloading.");
                LoadGame();
                return;
            }

            ShowBanner((modsChanged ? "mods.xml was changed by another program (LML's Mod Manager?)" : "Mods were added or changed in the lml folder") + " while Sage has unapplied fixes.",
                new[] { Tuple.Create("Reload (drop my fixes)", (Action)(() => { dirty = false; pendingChanges.Clear(); LoadGame(); })), Tuple.Create("Keep my fixes", (Action)HideBanner) });
        }

        void ShowBanner(string text, Tuple<string, Action>[] actions)
        {
            banner.Msg.Text = text; banner.Buttons.Controls.Clear();
            foreach (var a in actions) { var act = a.Item2; var b = new RetroButton { Text = a.Item1, AutoSize = true, Margin = new Padding(0, 0, 6, 0) }; b.Click += (s, e) => act(); banner.Buttons.Controls.Add(b); }
            banner.Visible = true;
        }
        void HideBanner() { if (banner != null) banner.Visible = false; }

        static string FileHash(string path)
        {
            try { if (!File.Exists(path)) return null; using (var md5 = System.Security.Cryptography.MD5.Create()) using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return BitConverter.ToString(md5.ComputeHash(fs)); }
            catch { return null; }
        }

        // ================================================================== skins
        ToolStripLabel logoItem;

        void UpdateLogo()
        {
            if (logoItem == null) return;
            bool box = Theme.CaptionBox;
            logoItem.Text = Theme.Flavor == "hack" ? " [SAGE] " : box ? " Sage " : "Sage";
            logoItem.Font = box ? Theme.UiBold : Theme.Title;
            logoItem.ForeColor = Theme.Flavor == "hack" ? Color.Black : box ? Color.White : Theme.Accent;
        }

        /// Switches skin in place (no restart): every control is re-coloured from the old palette roles to the new ones.
        void SwitchSkin(string name, bool hoot)
        {
            var before = Theme.Snapshot();
            Theme.SetSkin(name);
            var after = Theme.Snapshot();
            settings.Skin = Theme.SkinName; try { settings.Save(); } catch { }
            SuspendLayout();
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) Theme.Remap(f, before, after);
            UpdateLogo();
            foreach (ToolStripItem ti in tools.Items) if ((ti.Tag as string ?? "").StartsWith("feature")) { ti.ForeColor = Theme.Text; ti.Invalidate(); }
            UpdateWatcherButton();
            FillMods(); FillFindings(); FillConflicts(); FillGraphics(); FillRules(); FillPlugins(); FillKeys(); ShowModDetails(); UpdateHeaders();
            ResumeLayout(true); Invalidate(true);
            Log("Skin: " + Theme.SkinName);
            if (hoot && settings.OwlSound) Hoot.Play(Theme.Flavor);
        }

        void SkinMenu()
        {
            var m = new ContextMenuStrip { Renderer = Theme.Renderer(), ShowImageMargin = false, Font = Theme.UiFont, BackColor = Theme.Panel };
            foreach (var k in Theme.Skins)
            {
                string nm = k.Name;
                var it = new ToolStripMenuItem(nm) { Checked = nm == Theme.SkinName, ForeColor = Theme.Text };
                it.Click += (s, e) => SwitchSkin(nm, true);
                m.Items.Add(it);
            }
            m.Items.Add(new ToolStripSeparator());
            var snd = new ToolStripMenuItem("Hoot when switching skins") { Checked = settings.OwlSound, ForeColor = Theme.Text };
            snd.Click += (s, e) => { settings.OwlSound = !settings.OwlSound; try { settings.Save(); } catch { } if (settings.OwlSound) Hoot.Play(Theme.Flavor); };
            m.Items.Add(snd);
            var call = new ToolStripMenuItem("Owl call") { ForeColor = Theme.Text };
            for (int i = 0; i < Hoot.Styles.Length; i++)
            {
                string st = Hoot.Styles[i];
                call.DropDownItems.Add(new ToolStripMenuItem(Hoot.StyleNames[i], null, (s, e) => { settings.HootStyle = st; ApplyQol(); SaveSettingsQuiet(); Hoot.Play(Theme.Flavor); }) { Checked = settings.HootStyle == st, ForeColor = Theme.Text });
            }
            m.Items.Add(call);
            var vol = new ToolStripMenuItem("Owl volume") { ForeColor = Theme.Text };
            foreach (int v in new[] { 5, 10, 20, 30, 50, 75, 100 })
            {
                int vv = v;
                vol.DropDownItems.Add(new ToolStripMenuItem(v + " %" + (v == 10 ? "  (default)" : ""), null, (s, e) => { settings.OwlVolume = vv; ApplyQol(); SaveSettingsQuiet(); Hoot.Play(Theme.Flavor); }) { Checked = settings.OwlVolume == v, ForeColor = Theme.Text });
            }
            m.Items.Add(vol);
            m.Items.Add(new ToolStripMenuItem("Replay the start-up flight", null, (s, e) => { OwlFlight.Fly(this, SageBoxPoint, OwlCaught); if (settings.OwlSound) Hoot.Play(Theme.Flavor); }) { ForeColor = Theme.Text });
            m.Show(Cursor.Position);
        }

        // ================================================================== misc
        void OpenSettings()
        {
            using (var d = new SettingsDialog(settings))
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    bool gameChanged = store == null || !string.Equals(store.GameDir, settings.GameDir, StringComparison.OrdinalIgnoreCase);
                    settings.Save(); web.NexusApiKey = settings.NexusKey; WebFetcher.KeySet = !string.IsNullOrWhiteSpace(settings.NexusKey); web.CacheTtl = TimeSpan.FromHours(Math.Max(0, settings.CacheHours)); UpdateHeaders();
                    ApplyQol(); FillMods();
                    if (d.SkinChanged) SwitchSkin(settings.Skin, true);
                    if (gameChanged) LoadGame();
                }
        }

        void ExportReport()
        {
            if (analysis == null) return;
            using (var sfd = new SaveFileDialog { Filter = "HTML report|*.html", FileName = "Sage_report_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".html" })
                if (sfd.ShowDialog(this) == DialogResult.OK) { File.WriteAllText(sfd.FileName, Report.Html(analysis, rules), Encoding.UTF8); OpenPath(sfd.FileName); }
        }

        void LaunchGame()
        {
            if (store == null) return;
            if (dirty && MessageBox.Show(this, "You have unsaved changes. Save before launching?", "Launch", MessageBoxButtons.YesNo) == DialogResult.Yes && !SaveOrder()) return;
            try
            {
                if (store.GameDir.IndexOf("steamapps", StringComparison.OrdinalIgnoreCase) >= 0) Process.Start("steam://rungameid/1174180");
                else if (File.Exists(Path.Combine(store.GameDir, "PlayRDR2.exe"))) Process.Start(new ProcessStartInfo(Path.Combine(store.GameDir, "PlayRDR2.exe")) { WorkingDirectory = store.GameDir });
                else Process.Start(new ProcessStartInfo(Path.Combine(store.GameDir, "RDR2.exe")) { WorkingDirectory = store.GameDir });
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Launch failed"); }
        }

        void OpenPath(string p) { if (string.IsNullOrEmpty(p) || (!File.Exists(p) && !Directory.Exists(p))) return; try { Process.Start(p); } catch (Exception ex) { Log(ex.Message); } }
        void SelectInExplorer(string p) { try { Process.Start("explorer.exe", "/select,\"" + p + "\""); } catch { } }
        void SaveMemory() { try { memory.Save(); } catch (Exception ex) { Log("Could not save memory.xml: " + ex.Message); } }
        void Log(string s) { if (rtLog == null) return; rtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + s + "\n"); }
    }
}
