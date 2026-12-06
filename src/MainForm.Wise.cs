using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LmlSage
{
    /// "Wise fix": one button that gathers the fixes Sage is sure about into a checklist, makes a full backup, then does
    /// the ticked ones and writes mods.xml. Risky fixes are listed unticked, with the reason.
    public partial class MainForm
    {
        class WiseStep
        {
            public string Title, Why; public bool Safe; public Severity Sev;
            public Action Run;          // changes the list in memory, or a file with its own backup
            public bool FileChange;     // writes a mod's file (merge / INI) rather than the list
        }

        List<WiseStep> WiseSteps()
        {
            var steps = new List<WiseStep>();
            if (analysis == null || store == null) return steps;
            // 1. entries whose folder is gone
            int missing = store.Mods.Count(m => m.FolderMissing);
            if (missing > 0) steps.Add(new WiseStep { Sev = Severity.High, Safe = true, Title = "Remove " + missing + " list entr" + (missing == 1 ? "y" : "ies") + " whose folder is gone", Why = "LML logs an error for each; nothing is lost (the folders don't exist).", Run = () => { store.RemoveMissing(); MarkDirty("Removed missing entries"); } });
            // 2. two or more gameconfig.xml: merge them (larger numbers), the originals' copies turned off
            var gcKeys = analysis.Findings.Where(f => f.Sev == Severity.Critical).SelectMany(f => f.Actions).Where(a => a.Kind == "mergeXml" && Path.GetFileName(Analyzer.Display(a.Other)).Equals("gameconfig.xml", StringComparison.OrdinalIgnoreCase)).Select(a => a.Other).Distinct().ToList();
            foreach (var k in gcKeys)
            {
                var key = k;
                steps.Add(new WiseStep { Sev = Severity.Critical, Safe = true, FileChange = true, Title = "Merge the gameconfig.xml copies into one (larger pools win) and turn the others off", Why = "Two active gameconfig.xml files crash the game at start-up (\"Unknown error FFFFFFFF\").", Run = () => WiseMerge(key) });
            }
            // 3. load-order rules (shared, Sage's own, authors') that the current order breaks
            MergeShared(false);
            var used = rules.Where(r => (r.Kind == RuleKind.After || r.Kind == RuleKind.Top || r.Kind == RuleKind.Bottom) && r.Decision != false && (r.Decision == true || r.Shared || r.Builtin)).ToList();
            if (used.Count > 0)
            {
                var res = Advisor.Reorder(store.Mods, used);
                int moved = res.Order.Where((m, i) => store.Mods.IndexOf(m) != i).Count();
                if (moved > 0) steps.Add(new WiseStep { Sev = Severity.Medium, Safe = true, Title = "Sort the load order (" + moved + " mod(s) move) by " + used.Count + " trusted rule(s)", Why = "Shared rules, Sage's own and rules you ticked — community guesses are left out.", Run = () => { var r2 = Advisor.Reorder(store.Mods, used); store.Mods = r2.Order; MarkDirty("Sorted the load order (Wise fix)"); } });
            }
            // 4. single-click list fixes the Doctor proposes for critical/high findings (moves are safe; turning mods off is not)
            // (not for plain "A overrides B" conflicts: which mod should win there is a matter of taste, so the user decides)
            foreach (var f in analysis.Findings.Where(f => f.Sev >= Severity.High && f.Actions.Count > 0 && f.Area != "Conflict"))
            {
                var a = f.Actions[0];
                bool move = a.Kind == "moveAfter" || a.Kind == "moveBefore" || a.Kind == "moveBottom";
                bool off = a.Kind == "disable";
                if (!move && !off) continue;
                if (steps.Any(s => s.Title == a.Label)) continue;
                var act = a;
                steps.Add(new WiseStep { Sev = f.Sev, Safe = move, Title = a.Label ?? a.Kind, Why = f.Title + (off ? " — turning a mod off is your call, so it isn't ticked." : ""), Run = () => RunListAction(act) });
            }
            // 5. hotkeys two mods share: give one of them a free key (INI change with backup) — not ticked
            if (analysis.Keys != null)
                foreach (var c in KeyScan.Conflicts(analysis.Keys, 0).Where(c => c.BetweenMods).Take(8))
                {
                    var b = c.Bindings.LastOrDefault(x => x.File != null && !x.Manual); if (b == null) continue;
                    var free = KeyScan.FreeKeys(analysis.Keys, 0, b.AllMods & ~b.SectionMods).FirstOrDefault(k => VKeys.Writable(k));
                    string nv = free > 0 ? KeyScan.FormatKey(b, free, b.Mods) : null; if (nv == null) continue;
                    var bb = b; var newv = nv;
                    steps.Add(new WiseStep { Sev = Severity.Medium, Safe = false, FileChange = true, Title = b.Owner + ": " + b.Name + " " + b.Display + " → " + VKeys.Describe(free, b.Mods), Why = c.Title + ". You'll need to learn the new key, so it isn't ticked.", Run = () => { var err = KeyScan.Rewrite(bb, newv, dataDir); Log(err == null ? "Wise fix: " + bb.Owner + " " + bb.Name + " = " + newv : "Wise fix: couldn't change " + bb.Name + ": " + err); } });
                }
            return steps.OrderByDescending(s => s.Sev).ToList();
        }

        void RunListAction(FixAction a)
        {
            var m = store.Mods.FirstOrDefault(x => x.Folder.Equals(a.Mod ?? "", StringComparison.OrdinalIgnoreCase));
            var o = store.Mods.FirstOrDefault(x => x.Folder.Equals(a.Other ?? "", StringComparison.OrdinalIgnoreCase));
            if (m == null) return;
            switch (a.Kind)
            {
                case "disable": m.Enabled = false; MarkDirty("Disabled " + m.DisplayName); break;
                case "moveAfter": if (o != null) { store.Mods.Remove(m); store.Mods.Insert(store.Mods.IndexOf(o) + 1, m); MarkDirty("Moved " + m.DisplayName + " below " + o.DisplayName); } break;
                case "moveBefore": if (o != null) { store.Mods.Remove(m); store.Mods.Insert(store.Mods.IndexOf(o), m); MarkDirty("Moved " + m.DisplayName + " above " + o.DisplayName); } break;
                case "moveBottom": store.Mods.Remove(m); store.Mods.Add(m); MarkDirty("Moved " + m.DisplayName + " to bottom"); break;
            }
        }

        /// gameconfig merge without questions (the Wise fix already asked): larger numbers, originals' copies turned off.
        void WiseMerge(string key)
        {
            var t = analysis.Targets.FirstOrDefault(x => x.Key == key); if (t == null) return;
            var src = MergeSources(t); string gp = Analyzer.Display(key);
            if (src.Count < 2 || src.Any(x => !XmlMerge.IsTextXml(x.File))) { Log("Wise fix: " + gp + " can't be merged automatically (not text XML) — use the Doctor's options."); return; }
            var plan = XmlMerge.LoadPlan(store.LmlDir, gp) ?? XmlMerge.DefaultPlan(gp, src); plan.GamePath = gp; plan.Sources = src.Select(x => x.Name).ToList();
            var r = XmlMerge.Merge(src, plan); if (r.Error != null) { Log("Wise fix: merge failed: " + r.Error); return; }
            string folder = XmlMerge.WriteMod(store.LmlDir, null, new List<XmlMerge.MergedFile> { new XmlMerge.MergedFile { GamePath = gp, Doc = r.Doc, Sources = src, Plan = plan, Result = r } });
            foreach (var x in src) try { foreach (var l in ModEditor.Exclude(x.Mod, new[] { key }, store.LmlDir, dataDir)) Log("  " + x.Mod.DisplayName + ": " + l); } catch (Exception ex) { Log("  exclude failed: " + ex.Message); }
            wiseNewFolders.Add(folder);
            Log("Wise fix: merged " + gp + " from " + src.Count + " mods into lml\\" + folder);
        }

        readonly List<string> wiseNewFolders = new List<string>();

        void WiseFix()
        {
            if (store == null || analysis == null) { MessageBox.Show(this, "Load and analyze a game folder first.", "Wise fix"); return; }
            if (lmlMissing) { MessageBox.Show(this, "Lenny's Mod Loader isn't installed in this game folder.", "Wise fix"); return; }
            var steps = WiseSteps();
            if (steps.Count == 0) { MessageBox.Show(this, "Nothing Sage can fix on its own right now — the Doctor's remaining findings need your judgement.", "Wise fix", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            using (var f = new Form { Text = "Wise fix", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(900, 560), Font = Theme.UiFont, MinimizeBox = false, Padding = new Padding(12) })
            {
                var head = new TabHeader("wise", "Wise fix", "The fixes Sage is sure about are ticked. A full backup is made first; then the ticked ones are done and mods.xml is written.");
                var lv = new ListView { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true };
                Theme.DarkList(lv); lv.Columns.Add("Fix", 470); lv.Columns.Add("Why", 380);
                foreach (var s in steps)
                    lv.Items.Add(new ListViewItem(new[] { "[" + s.Sev + "] " + s.Title, s.Why }) { Tag = s, Checked = s.Safe, ForeColor = s.Safe ? Theme.Text : Theme.Muted });
                var note = new Label { Dock = DockStyle.Bottom, Height = 40, ForeColor = Theme.Muted, UseMnemonic = false, Text = "Undo: Backups → the \"Before Wise fix\" snapshot restores mods.xml and every mod's install.xml. Changed INI files are copied to SageData\\ini-backups first." };
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
                var cancel = new RetroButton { Text = "Cancel", AutoSize = true }; cancel.Click += (s, e) => f.Close();
                var go = new RetroButton { Text = "Back up and fix", AutoSize = true, Primary = true, Margin = new Padding(0, 0, 8, 0) }; go.Click += (s, e) => { f.DialogResult = DialogResult.OK; f.Close(); };
                bar.Controls.Add(cancel); bar.Controls.Add(go);
                f.Controls.Add(Theme.Sunk(lv)); f.Controls.Add(head); f.Controls.Add(note); f.Controls.Add(bar);
                Theme.Apply(f); f.CancelButton = cancel;
                if (f.ShowDialog(this) != DialogResult.OK) return;
                var todo = lv.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (WiseStep)i.Tag).ToList();
                if (todo.Count == 0) return;
                if (GameRunningWarn("fixing the setup")) return;
                if (dirty && MessageBox.Show(this, "You have unapplied changes; they are included in the Wise fix's Apply. Continue?", "Wise fix", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                if (backups == null) { MessageBox.Show(this, "Backups aren't working, so Sage won't change anything. See the Activity tab.", "Wise fix"); return; }
                try { backups.Snapshot("pre-exclude", "Before Wise fix: " + string.Join("; ", todo.Select(s => s.Title)).Replace("\n", " ")); }
                catch (Exception ex) { MessageBox.Show(this, "The backup failed, so nothing was changed:\n" + ex.Message, "Wise fix"); return; }
                Log("Wise fix: backup made; " + todo.Count + " fix(es)");
                wiseNewFolders.Clear();
                foreach (var s in todo.Where(x => x.FileChange)) Safe("wise: " + s.Title, s.Run);
                if (wiseNewFolders.Count > 0)
                {
                    LoadGame();   // pick up the merged mod(s)
                    foreach (var fo in wiseNewFolders) { var nm = store.Mods.FirstOrDefault(x => x.Folder.Equals(fo, StringComparison.OrdinalIgnoreCase)); if (nm != null) { store.Mods.Remove(nm); store.Mods.Add(nm); nm.Enabled = true; MarkDirty("Added " + fo + " at the bottom"); } }
                }
                foreach (var s in todo.Where(x => !x.FileChange)) Safe("wise: " + s.Title, s.Run);
                FillMods();
                if (dirty) SaveOrder();
                Analyze();
                MessageBox.Show(this, "Done: " + todo.Count + " fix(es). The Doctor runs again now.\n\nIf the game behaves worse, Backups → \"Before Wise fix\" puts everything back.", "Wise fix", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}
