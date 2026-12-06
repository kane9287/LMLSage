using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LmlSage
{
    /// The Keys tab ("Keys owl"): every hotkey from every mod's settings on a keyboard, with clashes against the game's own
    /// controls and between mods, and a wizard to change any of them.
    public partial class MainForm
    {
        TabPage tpKeys; KeyboardGrid kgrid; ListView lvKeys; RichTextBox rtKeys; ComboBox cbKeyScope; TextBox tbKeyFind;
        CheckBox ckKeyKb, ckKeyAct, ckKeyPad, ckKeyUnset, ckKeyClash, ckKeyOff;
        List<ModBinding> keyBinds = new List<ModBinding>();
        Dictionary<int, KeySlot> keySlots = new Dictionary<int, KeySlot>();
        bool keysScanning; bool fillingKeys;

        void BuildKeys()
        {

            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = Theme.Face, Padding = new Padding(0, 2, 0, 4) };
            bar.Controls.Add(new Label { Text = "While:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            cbKeyScope = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210, Margin = new Padding(0, 2, 10, 0) };
            cbKeyScope.Items.AddRange(GameControls.Scopes.Cast<object>().ToArray());
            cbKeyScope.SelectedIndex = Math.Max(0, Math.Min(GameControls.Scopes.Length - 1, settings.KeyScope));
            cbKeyScope.SelectedIndexChanged += (s, e) => { settings.KeyScope = cbKeyScope.SelectedIndex; SaveSettingsQuiet(); FillKeys(); };
            tipMain.SetToolTip(cbKeyScope, "Which of the game's own controls count: the ones active on foot, on horseback, in wagons, in menus…");
            bar.Controls.Add(cbKeyScope);
            tbKeyFind = new TextBox { Width = 160, Margin = new Padding(0, 3, 10, 0) };
            tipMain.SetToolTip(tbKeyFind, "Filter by mod, setting, key or game action");
            tbKeyFind.TextChanged += (s, e) => FillKeyList();
            bar.Controls.Add(tbKeyFind);
            Func<string, string, bool, CheckBox> ck = (t, tip, on) => { var c = new CheckBox { Text = t, AutoSize = true, Checked = on, Margin = new Padding(0, 5, 10, 0) }; tipMain.SetToolTip(c, tip); c.CheckedChanged += (s, e) => FillKeyList(); bar.Controls.Add(c); return c; };
            ckKeyKb = ck("Keys", "Keyboard keys and mouse buttons", true);
            ckKeyAct = ck("Game actions", "Settings that point at one of the game's own controls (INPUT_…)", true);
            ckKeyPad = ck("Controller", "Controller buttons", true);
            ckKeyUnset = ck("Not set", "Hotkey settings that are empty or switched off (-1, 0, None)", false);
            ckKeyOff = ck("Plugins that are off", "Settings of plugins you turned off", false);
            ckKeyClash = ck("Only clashes", "Only keys used by two mods, or by a mod and the game", false);
            Action<string, string, EventHandler> ab = (t, tip, h) => { var b = MkButton(t, h); b.Margin = new Padding(0, 0, 5, 4); tipMain.SetToolTip(b, tip); bar.Controls.Add(b); };
            ab("Change…", "Change the selected binding (or double-click it)", (s, e) => { var b = SelectedKey(); if (b != null) ChangeKey(b); });
            ab("Open file", "Open the selected binding's settings file", (s, e) => { var b = SelectedKey(); if (b != null && b.File != null) OpenPath(b.File); });
            ab("Add hard-coded key…", "A mod uses a fixed key with no setting for it? Add it so clashes are found", (s, e) => AddManualKey());
            ab("Rescan", "Read every mod's settings again", (s, e) => ScanKeys());

            kgrid = new KeyboardGrid { Dock = DockStyle.Top, Height = 300, BackColor = Theme.Face };
            kgrid.KeyHovered += vk => { if (vk >= 0) ShowKeySlot(vk); else if (kgrid.Selected >= 0) ShowKeySlot(kgrid.Selected); };
            kgrid.KeyClicked += vk => { FillKeyList(); if (vk >= 0) ShowKeySlot(vk); else rtKeys.Text = KeysSummary(); };

            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, BackColor = Theme.Face };
            lvKeys = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
            Theme.DarkList(lvKeys);
            lvKeys.Columns.Add("Mod", 150); lvKeys.Columns.Add("Setting", 170); lvKeys.Columns.Add("Bound to", 140); lvKeys.Columns.Add("Type", 80); lvKeys.Columns.Add("Status", 200);
            lvKeys.SelectedIndexChanged += (s, e) => { var b = SelectedKey(); if (b != null) ShowKeyBinding(b); };
            lvKeys.DoubleClick += (s, e) => { var b = SelectedKey(); if (b != null) ChangeKey(b); };
            var cm = new ContextMenuStrip { Renderer = Theme.Renderer() };
            cm.Items.Add("Change…", null, (s, e) => { var b = SelectedKey(); if (b != null) ChangeKey(b); });
            cm.Items.Add("Open the file", null, (s, e) => { var b = SelectedKey(); if (b != null && b.File != null) OpenPath(b.File); });
            cm.Items.Add("Copy the line", null, (s, e) => { var b = SelectedKey(); if (b != null) try { Clipboard.SetText(b.Where + "  " + b.Setting + " = " + b.Raw); } catch { } });
            cm.Items.Add("Show this key on the keyboard", null, (s, e) => { var b = SelectedKey(); if (b != null && b.OnKeyboard) { kgrid.Selected = b.Vk; kgrid.Invalidate(); FillKeyList(); ShowKeySlot(b.Vk); } });
            cm.Items.Add("Remove (hand-entered key)", null, (s, e) => { var b = SelectedKey(); if (b != null && b.Manual) RemoveManualKey(b); });
            lvKeys.ContextMenuStrip = cm;
            rtKeys = MkRich(); rtKeys.Text = "Reading mod settings…";
            split.Panel1.Controls.Add(Theme.Sunk(lvKeys)); split.Panel2.Controls.Add(Theme.Sunk(rtKeys));
            tpKeys.Controls.Add(split); tpKeys.Controls.Add(kgrid); tpKeys.Controls.Add(bar);
            AddHeader(tpKeys, "keys", "Keys", "Every mod hotkey on one keyboard — clashes with the game and between mods. Click a key; double-click a row to change it.");
            tpKeys.Resize += (s, e) => { kgrid.Height = Math.Max(200, Math.Min(380, (int)(tpKeys.ClientSize.Width / 25.9f * 7.1f) + 6)); };
            split.HandleCreated += (s, e) => { try { split.SplitterDistance = (int)(split.Width * 0.6); } catch { } };
        }

        void SaveSettingsQuiet() { try { settings.Save(); } catch { } }

        ModBinding SelectedKey() { return lvKeys != null && lvKeys.SelectedItems.Count > 0 ? lvKeys.SelectedItems[0].Tag as ModBinding : null; }

        int KeyScopeNow { get { return cbKeyScope != null && cbKeyScope.SelectedIndex >= 0 ? cbKeyScope.SelectedIndex : 0; } }

        /// Reads every mod's settings in the background, then fills the tab.
        void ScanKeys(Action then = null)
        {
            if (store == null || keysScanning) return;
            keysScanning = true; KeyScan.DataDir = dataDir;
            string g = store.GameDir; var pl = plugins;
            Task.Run(() => KeyScan.Scan(g, pl)).ContinueWith(t =>
            {
                keysScanning = false;
                if (t.Exception != null) { Log("Reading hotkeys failed: " + t.Exception.GetBaseException().Message); return; }
                keyBinds = t.Result; Safe("keys", FillKeys);
                if (then != null) Safe("keys action", then);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// Takes the hotkeys the analysis already read.
        void KeysFromAnalysis()
        {
            if (analysis == null || analysis.Keys == null) return;
            keyBinds = analysis.Keys; FillKeys();
        }

        void FillKeys()
        {
            if (kgrid == null) return;
            int scope = KeyScopeNow;
            keySlots = KeyboardGrid.Caps.ToDictionary(c => c.Vk, c => KeyScan.Slot(c.Vk, keyBinds, scope));
            kgrid.SetSlots(keySlots);
            int clash = keySlots.Values.Count(s => s.State == SlotState.ModMod), shared = keySlots.Values.Count(s => s.State == SlotState.ModGame);
            tpKeys.Text = clash > 0 ? "Keys (" + clash + ")" : "Keys"; tabs.Invalidate();
            SetHeader(tpKeys, keyBinds.Count == 0 ? "No mod hotkeys found in the game folder's settings files yet." :
                keyBinds.Count(b => b.OnKeyboard) + " mod keys · " + clash + " clash between mods · " + shared + " shared with the game. Click a key; double-click a row to change it.");
            FillKeyList();
            if (kgrid.Selected >= 0) ShowKeySlot(kgrid.Selected); else rtKeys.Text = KeysSummary();
        }

        string KeyStatus(ModBinding b, int scope)
        {
            if (b.OwnerOff) return "plugin is off";
            if (b.Kind == BindKind.Unset) return "not set";
            if (b.Kind == BindKind.Controller) return "controller";
            if (b.Kind == BindKind.GameAction)
            {
                if (b.Action == null) return "unknown game action";
                var others = keyBinds.Where(x => x != b && x.Active && x.Kind == BindKind.GameAction && x.Action == b.Action && !x.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase)).Select(x => x.Owner).Distinct().ToList();
                return others.Count > 0 ? "shared with " + string.Join(", ", others.Take(2)) + (others.Count > 2 ? "…" : "") : "uses the game's own control";
            }
            var clash = keyBinds.Where(x => x != b && x.OnKeyboard && KeyScan.SameKey(x.Vk, b.Vk) && x.AllMods == b.AllMods && !x.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase)).Select(x => x.Owner).Distinct().ToList();
            if (clash.Count > 0) return "CLASH with " + string.Join(", ", clash.Take(2)) + (clash.Count > 2 ? "…" : "");
            if (b.AllMods == 0)
            {
                var g = GameControls.OnKey(b.Vk, scope).ToList();
                bool mirror = keyBinds.Any(x => x.Active && x.Kind == BindKind.GameAction && x.Action != null && x.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase) && x.Action.Keys.Any(k => KeyScan.SameKey(k, b.Vk)));
                if (g.Count > 0) return mirror ? "matches the game's " + g[0].Friendly + " (on purpose)" : "game: " + string.Join(", ", g.Take(2).Select(x => x.Friendly));
            }
            if (b.Odd) return "odd key code";
            return "free";
        }

        void FillKeyList()
        {
            if (lvKeys == null || fillingKeys) return;
            fillingKeys = true;
            try
            {
                int scope = KeyScopeNow; string f = (tbKeyFind.Text ?? "").Trim();
                int sel = kgrid.Selected;
                var keep = SelectedKey();
                lvKeys.BeginUpdate(); lvKeys.Items.Clear();
                foreach (var b in keyBinds.OrderBy(b => b.Owner, StringComparer.OrdinalIgnoreCase).ThenBy(b => b.File).ThenBy(b => b.Line))
                {
                    if (b.OwnerOff && !ckKeyOff.Checked) continue;
                    if (b.Kind == BindKind.Unset && !ckKeyUnset.Checked) continue;
                    if ((b.Kind == BindKind.Keyboard || b.Kind == BindKind.Mouse) && !ckKeyKb.Checked) continue;
                    if (b.Kind == BindKind.GameAction && !ckKeyAct.Checked) continue;
                    if (b.Kind == BindKind.Controller && !ckKeyPad.Checked) continue;
                    if (sel >= 0 && !((b.OnKeyboard && KeyScan.SameKey(b.Vk, sel)) || (b.Active && b.Kind == BindKind.GameAction && b.Action != null && b.Action.Keys.Any(k => KeyScan.SameKey(k, sel))))) continue;
                    string status = KeyStatus(b, scope);
                    if (ckKeyClash.Checked && !(status.StartsWith("CLASH") || status.StartsWith("game:") || status.StartsWith("shared"))) continue;
                    if (f.Length > 0 && (b.Owner + " " + b.Setting + " " + b.Raw + " " + b.Display + " " + status).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var it = new ListViewItem(new[] { b.Owner, b.Setting, b.Display, b.KindText, status }) { Tag = b };
                    if (status.StartsWith("CLASH")) it.ForeColor = Theme.Bad;
                    else if (status.StartsWith("game:")) it.ForeColor = Color.FromArgb(226, 164, 52);
                    else if (b.OwnerOff || b.Kind == BindKind.Unset) it.ForeColor = Theme.Muted;
                    if (b == keep) it.Selected = true;
                    lvKeys.Items.Add(it);
                }
                lvKeys.EndUpdate();
            }
            finally { fillingKeys = false; }
        }

        string KeysSummary()
        {
            if (store == null) return "Open a game folder first.";
            if (keyBinds.Count == 0) return keysScanning ? "Reading mod settings…" : "No hotkeys found in the mods' settings files (INI, TXT, TOML, JSON in the game folder).\n\nIf a mod uses a fixed key with no setting, add it with \"Add hard-coded key…\".";
            int scope = KeyScopeNow;
            var conf = KeyScan.Conflicts(keyBinds, scope);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(keyBinds.Select(b => b.Owner).Distinct().Count() + " mods, " + keyBinds.Count(b => b.OnKeyboard) + " keys, " + keyBinds.Count(b => b.Active && b.Kind == BindKind.GameAction) + " game-action bindings, " + keyBinds.Count(b => b.Active && b.Kind == BindKind.Controller) + " controller buttons.");
            sb.AppendLine("The game's own controls: " + GameControls.All.Count + " actions (" + GameControls.Scopes[scope].ToLowerInvariant() + " shown).");
            sb.AppendLine();
            var mm = conf.Where(c => c.BetweenMods).ToList();
            if (mm.Count > 0) { sb.AppendLine("Clashes between mods (red keys):"); foreach (var c in mm) sb.AppendLine("  " + c.Title); sb.AppendLine(); }
            var gg = conf.Where(c => !c.BetweenMods).ToList();
            if (gg.Count > 0) { sb.AppendLine("Mod keys the game also uses (amber keys):"); foreach (var c in gg.Take(30)) sb.AppendLine("  " + c.Title); if (gg.Count > 30) sb.AppendLine("  … " + (gg.Count - 30) + " more"); sb.AppendLine(); }
            if (mm.Count == 0 && gg.Count == 0) sb.AppendLine("No clashes. ");
            sb.AppendLine("Hover a key to see who uses it; click it to list only its bindings. Game controls: femga/rdr3_discoveries.");
            return sb.ToString();
        }

        void ShowKeySlot(int vk)
        {
            KeySlot s; if (!keySlots.TryGetValue(vk, out s)) s = KeyScan.Slot(vk, keyBinds, KeyScopeNow);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(VKeys.Describe(vk, 0) + "  —  " + KeyboardGrid.StateText(s.State));
            sb.AppendLine();
            if (s.Direct.Count > 0)
            {
                sb.AppendLine("Mods bound to it:");
                foreach (var b in s.Direct) sb.AppendLine("  " + b.Owner + "  ·  " + b.Setting + " = " + b.Raw + (b.AllMods != 0 ? "  (" + VKeys.Describe(b.Vk, b.AllMods) + ")" : "") + "   " + b.Where + (b.Note != null ? "  — " + b.Note : ""));
                sb.AppendLine();
            }
            if (s.ViaAction.Count > 0)
            {
                sb.AppendLine("Mods listening to a game action on this key:");
                foreach (var b in s.ViaAction) sb.AppendLine("  " + b.Owner + "  ·  " + b.Setting + " → " + b.Action.Short + "   " + b.Where);
                sb.AppendLine();
            }
            if (s.Game.Count > 0)
            {
                sb.AppendLine("The game (" + GameControls.Scopes[KeyScopeNow].ToLowerInvariant() + "):");
                foreach (var g in s.Game.Take(14)) sb.AppendLine("  " + g.Friendly + "  —  " + GameControls.ContextsText(g) + (g.PadText.Length > 0 ? "  · pad " + g.PadText : ""));
                if (s.Game.Count > 14) sb.AppendLine("  … " + (s.Game.Count - 14) + " more");
                sb.AppendLine();
            }
            switch (s.State)
            {
                case SlotState.ModMod: sb.AppendLine("Two mods react to the same press. Select one of their rows and choose Change… to give it its own key."); break;
                case SlotState.ModGame: sb.AppendLine("A mod and the game share this key. Usually fine for prompts that only show in their own situation; if one press does two things, move the mod's key."); break;
                case SlotState.Free: sb.AppendLine("Nothing uses this key here — a good choice for a mod hotkey."); break;
            }
            rtKeys.Text = sb.ToString();
        }

        void ShowKeyBinding(ModBinding b)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(b.Owner + "  ·  " + b.Setting);
            sb.AppendLine(b.Where + "   " + b.Name + " = " + b.Raw);
            sb.AppendLine();
            sb.AppendLine("Bound to: " + b.Display + "   (" + b.KindText.ToLowerInvariant() + ")");
            if (b.Note != null) sb.AppendLine("Note: " + b.Note);
            if (b.OnKeyboard && System.Text.RegularExpressions.Regex.IsMatch(b.Raw ?? "", @"^\d+$")) sb.AppendLine("Read as: " + KeyScan.CodecText(b.Codec) + (b.Codec == KeyCodec.JavaScript ? " — the file points to a JavaScript key-code table" : b.Codec == KeyCodec.DirectInput ? " — the file talks about scan codes / DirectInput" : ""));
            if (b.OwnerOff) sb.AppendLine("Its plugin is turned off, so it isn't counted in clashes.");
            if (b.Kind == BindKind.GameAction && b.Action != null)
            {
                sb.AppendLine();
                sb.AppendLine("This mod reacts to the game's own " + b.Action.Name + ": by default " + b.Action.KeysText + (b.Action.PadText.Length > 0 ? ", pad " + b.Action.PadText : "") + ".");
                sb.AppendLine("Works " + GameControls.ContextsText(b.Action) + ". If you rebind that control in the game's settings, the mod follows.");
                if (b.PadOnly) sb.AppendLine("The setting's name says it's meant for a controller.");
            }
            if (b.OnKeyboard) { sb.AppendLine(); sb.AppendLine("Status: " + KeyStatus(b, KeyScopeNow)); var g = GameControls.OnKey(b.Vk, KeyScopeNow).ToList(); if (g.Count > 0) sb.AppendLine("In the game " + VKeys.Describe(b.Vk, 0) + " is: " + string.Join(", ", g.Take(6).Select(x => x.Friendly + " (" + GameControls.ContextsText(x) + ")")) + "."); }
            sb.AppendLine();
            sb.AppendLine(b.Manual ? "Entered by hand (right-click → Remove)." : "Double-click to change it: Sage shows the line, checks the new key against the game and the other mods, and keeps a backup.");
            rtKeys.Text = sb.ToString();
            if (b.OnKeyboard && kgrid.Selected < 0) { kgrid.Hover = b.Vk; kgrid.Invalidate(); }
        }

        void ChangeKey(ModBinding b)
        {
            if (b.Manual) { MessageBox.Show(this, "This key was entered by hand — the mod hard-codes it, so there's no setting to change. Remove it and add it again if the mod changed.", "Keys"); return; }
            if (b.File == null || !File.Exists(b.File)) { MessageBox.Show(this, "The settings file isn't there any more — rescan.", "Keys"); return; }
            if (GameRunningWarn("changing a mod's settings")) return;
            using (var w = new KeyWizard(b, keyBinds, KeyScopeNow, dataDir))
            {
                if (w.ShowDialog(this) != DialogResult.OK) return;
                Log("Changed " + b.Owner + "'s " + b.Setting + " in " + Path.GetFileName(b.File) + ": " + b.Raw + " → " + w.Written + " (backup in SageData\\ini-backups)");
            }
            ScanKeys(() => { if (analysis != null) analysis.Keys = keyBinds; });
        }

        /// From a Doctor fix: the binding at file/line/column with the value Sage read there.
        void KeyChangeAction(string spec)
        {
            var p = spec.Split('\t'); if (p.Length < 4) return;
            int line, start; int.TryParse(p[1], out line); int.TryParse(p[2], out start);
            Func<ModBinding> find = () => keyBinds.FirstOrDefault(b => b.File != null && b.File.Equals(p[0], StringComparison.OrdinalIgnoreCase) && b.Line == line && b.Start == start && b.Raw == p[3])
                                        ?? keyBinds.FirstOrDefault(b => b.File != null && b.File.Equals(p[0], StringComparison.OrdinalIgnoreCase) && b.Line == line);
            var hit = find();
            if (hit != null) { ChangeKey(hit); return; }
            ScanKeys(() => { var h = find(); if (h != null) ChangeKey(h); else MessageBox.Show(this, "That setting has changed since the check — look at the Keys tab.", "Keys"); });
        }

        void OpenKeysTab(string vk)
        {
            tabs.SelectedTab = tpKeys;
            int k; if (!string.IsNullOrEmpty(vk) && int.TryParse(vk, out k)) { kgrid.Selected = k; kgrid.Invalidate(); FillKeyList(); ShowKeySlot(k); }
            else { kgrid.Selected = -1; ckKeyClash.Checked = true; FillKeyList(); rtKeys.Text = KeysSummary(); }
        }

        void AddManualKey()
        {
            var owners = plugins.Select(p => Path.GetFileNameWithoutExtension(p.Name)).Concat(keyBinds.Select(b => b.Owner));
            using (var d = new ManualKeyDialog(owners))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                KeyScan.DataDir = dataDir;
                var list = KeyScan.ManualEntries(); list.Add(d.Entry); KeyScan.SaveManual(list);
                Log("Added a hard-coded key: " + d.Entry.Owner + " " + VKeys.Describe(d.Entry.Vk, d.Entry.Mods));
            }
            ScanKeys();
        }

        void RemoveManualKey(ModBinding b)
        {
            KeyScan.DataDir = dataDir;
            var list = KeyScan.ManualEntries();
            list.RemoveAll(e => e.Owner == b.Owner && e.Vk == b.Vk && e.Mods == b.Mods);
            KeyScan.SaveManual(list); ScanKeys();
        }
    }
}
