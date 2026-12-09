using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LmlSage
{
    /// The merge wizard: every place where the copies of one XML/meta file differ, with the line from each mod's file.
    /// Pick a strategy (winner, larger or smaller numbers, your own mod priority), then change any single decision:
    /// another mod's value, a custom value, or leave an added entry out. Recomputed live.
    public class MergeWizard : Form
    {
        readonly IList<MergeSource> sources; readonly string gamePath;
        public MergePlan Plan; public MergeResult Result;
        readonly ComboBox cbStrat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
        readonly ComboBox cbShow = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
        readonly CheckBox ckAdd = new CheckBox { Text = "Add entries only some mods have", AutoSize = true, Checked = true };
        readonly ListBox lbPrio = new ListBox { IntegralHeight = false };
        readonly ListView lv = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = true, HideSelection = false };
        readonly TextBox tbFind = new TextBox { Width = 180 };
        readonly FlowLayoutPanel opts = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        readonly Label lblSum = new Label { Dock = DockStyle.Top, Height = 40, UseMnemonic = false };
        readonly Label lblWhere = new Label { Dock = DockStyle.Top, Height = 22, UseMnemonic = false };
        bool busy;

        public MergeWizard(string gamePath, IList<MergeSource> sources, MergePlan plan)
        {
            this.gamePath = gamePath; this.sources = sources; Plan = plan;
            Text = "Merge " + System.IO.Path.GetFileName(gamePath.Replace('/', '\\'));
            StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(1180, 760); MinimumSize = new Size(900, 600); Font = Theme.UiFont; Padding = new Padding(10);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 0, 0, 6) };
            top.Controls.Add(new Label { Text = "When copies disagree:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            cbStrat.Items.AddRange(new object[] { "Use the load-order winner's value", "Use the larger number", "Use the smaller number", "Use my mod priority (list on the left)" });
            cbStrat.SelectedIndex = (int)Plan.Strategy; cbStrat.SelectedIndexChanged += (s, e) => { Plan.Strategy = (MergeStrategy)cbStrat.SelectedIndex; Recompute(); };
            top.Controls.Add(cbStrat);
            ckAdd.Checked = Plan.AddMissing; ckAdd.Margin = new Padding(14, 5, 0, 0); ckAdd.CheckedChanged += (s, e) => { Plan.AddMissing = ckAdd.Checked; Recompute(); };
            top.Controls.Add(ckAdd);
            top.Controls.Add(new Label { Text = "Show:", AutoSize = true, Margin = new Padding(18, 6, 4, 0) });
            cbShow.Items.AddRange(new object[] { "Every decision", "Values the mods disagree on", "Entries only some mods have", "Ones I changed" });
            cbShow.SelectedIndex = 0; cbShow.SelectedIndexChanged += (s, e) => Fill(); top.Controls.Add(cbShow);
            top.Controls.Add(new Label { Text = "Find:", AutoSize = true, Margin = new Padding(12, 6, 4, 0) });
            tbFind.TextChanged += (s, e) => Fill(); top.Controls.Add(tbFind);

            // left: mod priority
            var left = new Panel { Dock = DockStyle.Left, Width = 230, Padding = new Padding(0, 0, 8, 0) };
            var lh = new Label { Dock = DockStyle.Top, Height = 38, UseMnemonic = false, ForeColor = Theme.Muted, Text = "Mods merged, most important first (the top one is the copy the game uses now)." };
            foreach (var n in Plan.Priority.Where(n => sources.Any(s => s.Name == n)).Concat(sources.Select(s => s.Name).Where(n => !Plan.Priority.Contains(n)))) lbPrio.Items.Add(n);
            var pb = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34 };
            var up = new RetroButton { Text = "▲ Up", AutoSize = true }; up.Click += (s, e) => MovePrio(-1);
            var dn = new RetroButton { Text = "▼ Down", AutoSize = true }; dn.Click += (s, e) => MovePrio(1);
            pb.Controls.Add(up); pb.Controls.Add(dn);
            lbPrio.Dock = DockStyle.Fill;
            left.Controls.Add(Theme.Sunk(lbPrio)); left.Controls.Add(pb); left.Controls.Add(lh);

            // middle: decisions; bottom: the options of the selected one
            Theme.DarkList(lv);
            lv.Columns.Add("Where in the file", 430); lv.Columns.Add("Result", 160); lv.Columns.Add("From", 170); lv.Columns.Add("Why", 260);
            lv.SelectedIndexChanged += (s, e) => ShowOptions();
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            split.Panel1.Controls.Add(Theme.Sunk(lv));
            var detail = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
            lblWhere.Font = Theme.UiBold;
            detail.Controls.Add(opts); detail.Controls.Add(lblWhere);
            split.Panel2.Controls.Add(detail);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
            var cancel = new RetroButton { Text = "Cancel", AutoSize = true }; cancel.Click += (s, e) => Close();
            var ok = new RetroButton { Text = "Create the merged mod…", AutoSize = true, Primary = true, Margin = new Padding(0, 0, 8, 0) };
            ok.Click += (s, e) => { if (Result != null && Result.Error == null) { DialogResult = DialogResult.OK; Close(); } };
            var reset = new RetroButton { Text = "Reset my picks", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
            reset.Click += (s, e) => { Plan.Overrides.Clear(); Recompute(); };
            var keepSel = new RetroButton { Text = "Leave selected entries out", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
            keepSel.Click += (s, e) => { foreach (var c in SelectedChoices().Where(c => c.IsAddition)) SetOverride(new MergeOverride { Id = c.Id, Exclude = true }, false); Recompute(); };
            bar.Controls.AddRange(new Control[] { cancel, ok, reset, keepSel });

            var center = new Panel { Dock = DockStyle.Fill };
            center.Controls.Add(split); center.Controls.Add(lblSum);
            Controls.Add(center); Controls.Add(left); Controls.Add(top); Controls.Add(bar);
            Dialogs.Dress(this, "merge", "Merge", "One file from several mods' copies: pick a winner for every value they disagree on."); Theme.Apply(this);
            Shown += (s, e) => { try { split.SplitterDistance = (int)(split.Height * 0.58); } catch { } };
            Recompute();
        }

        void MovePrio(int d)
        {
            int i = lbPrio.SelectedIndex; if (i < 0) return; int j = i + d; if (j < 0 || j >= lbPrio.Items.Count) return;
            var x = lbPrio.Items[i]; lbPrio.Items.RemoveAt(i); lbPrio.Items.Insert(j, x); lbPrio.SelectedIndex = j;
            Plan.Priority = lbPrio.Items.Cast<string>().ToList();
            if (Plan.Strategy != MergeStrategy.Priority) { cbStrat.SelectedIndex = (int)MergeStrategy.Priority; return; }
            Recompute();
        }

        List<MergeChoice> SelectedChoices() { return lv.SelectedItems.Cast<ListViewItem>().Select(i => (MergeChoice)i.Tag).ToList(); }

        void SetOverride(MergeOverride o, bool recompute = true)
        {
            Plan.Overrides.RemoveAll(x => x.Id == o.Id);
            if (o.Mod != null || o.Custom != null || o.Exclude) Plan.Overrides.Add(o);
            if (recompute) Recompute();
        }

        void Recompute()
        {
            if (busy) return; busy = true;
            try
            {
                Plan.Priority = lbPrio.Items.Cast<string>().ToList();
                Result = XmlMerge.Merge(sources, Plan);
                if (Result.Error != null) { lblSum.Text = "Can't merge: " + Result.Error; lblSum.ForeColor = Theme.Bad; lv.Items.Clear(); return; }
                lblSum.ForeColor = Theme.Text;
                int vals = Result.Choices.Count(c => !c.IsAddition), adds = Result.Choices.Count(c => c.IsAddition);
                lblSum.Text = sources.Count + " copies of " + gamePath + " · " + vals + " value(s) differ, " + adds + " entr" + (adds == 1 ? "y" : "ies") + " only some mods have.\n" +
                    "Result: " + Result.Kept + " kept from the winner, " + Result.Raised + " taken from another mod, " + Result.Custom + " custom, " + Result.Added + " added, " + Result.Excluded + " left out.  Click a row to see each mod's line and choose.";
                Fill();
            }
            finally { busy = false; }
        }

        void Fill()
        {
            if (Result == null || Result.Choices == null) return;
            var keep = new HashSet<string>(SelectedChoices().Select(c => c.Id));
            string f = tbFind.Text.Trim();
            lv.BeginUpdate(); lv.Items.Clear();
            foreach (var c in Result.Choices)
            {
                if (cbShow.SelectedIndex == 1 && c.IsAddition) continue;
                if (cbShow.SelectedIndex == 2 && !c.IsAddition) continue;
                if (cbShow.SelectedIndex == 3 && !c.Overridden) continue;
                if (f.Length > 0 && (c.Where + " " + string.Join(" ", c.Options.Select(o => o.Mod + " " + o.Value))).IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var it = new ListViewItem(new[] { (c.IsAddition ? "+ " : "≠ ") + Short(c.Where), c.IsAddition ? (c.Pick == -1 ? "left out" : "added") : c.Result, c.IsAddition ? c.Options[0].Mod : c.ResultMod, c.Why ?? "" }) { Tag = c };
                if (c.Overridden) it.ForeColor = Theme.Accent; else if (c.IsAddition && c.Pick == -1) it.ForeColor = Theme.Muted;
                if (keep.Contains(c.Id)) it.Selected = true;
                lv.Items.Add(it);
                if (lv.Items.Count >= 3000) break;
            }
            lv.EndUpdate();
            ShowOptions();
        }

        /// "/a/b/Item/PoolSize [PoolName=X]" → "PoolSize [PoolName=X]   ·   /a/b/Item"
        static string Short(string where)
        {
            int br = where.IndexOf(" ["); string path = br > 0 ? where.Substring(0, br) : where, id = br > 0 ? where.Substring(br) : "";
            int sl = path.LastIndexOf('/'); string leaf = sl >= 0 ? path.Substring(sl + 1) : path;
            return leaf + id + "   ·   " + (sl > 0 ? path.Substring(0, sl) : "");
        }

        void ShowOptions()
        {
            opts.SuspendLayout(); opts.Controls.Clear();
            var sel = SelectedChoices();
            if (sel.Count != 1) { lblWhere.Text = sel.Count == 0 ? "Select a row to see the line from each mod's file." : sel.Count + " rows selected."; opts.ResumeLayout(); return; }
            var c = sel[0];
            lblWhere.Text = c.Where;
            int w = Math.Max(400, opts.ClientSize.Width - 30);
            for (int i = 0; i < c.Options.Count; i++)
            {
                var o = c.Options[i]; int idx = i;
                var rb = new RadioButton
                {
                    AutoSize = false, Width = w, Height = 40, Checked = c.Pick == i, UseMnemonic = false,
                    Text = (c.IsAddition ? "Keep it — from " : "") + o.Mod + "   ·   line " + o.LineNo + " of its file\n" + o.Line
                };
                rb.Font = Theme.Mono;
                rb.CheckedChanged += (s, e) => { if (!rb.Checked || busy) return; var o2 = new MergeOverride { Id = c.Id, Mod = c.Options[idx].Mod }; BeginInvoke(new Action(() => SetOverride(o2))); };
                opts.Controls.Add(rb);
            }
            if (c.IsAddition)
            {
                var rbOut = new RadioButton { AutoSize = true, Text = "Leave this entry out of the merged file", Checked = c.Pick == -1 };
                rbOut.CheckedChanged += (s, e) => { if (rbOut.Checked && !busy) BeginInvoke(new Action(() => SetOverride(new MergeOverride { Id = c.Id, Exclude = true }))); };
                opts.Controls.Add(rbOut);
            }
            else
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
                var rbC = new RadioButton { AutoSize = true, Text = "Custom value:", Checked = c.Pick == -2, Margin = new Padding(3, 5, 6, 0) };
                var tb = new TextBox { Width = 220, Text = c.Pick == -2 ? c.Custom : c.Result, Font = Theme.Mono };
                var set = new RetroButton { Text = "Use it", AutoSize = true };
                Action apply = () => { if (tb.Text.Length > 0) SetOverride(new MergeOverride { Id = c.Id, Custom = tb.Text }); };
                set.Click += (s, e) => BeginInvoke(apply);
                tb.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { BeginInvoke(apply); e.SuppressKeyPress = true; } };
                rbC.CheckedChanged += (s, e) => { if (rbC.Checked && !busy) tb.Focus(); };
                row.Controls.Add(rbC); row.Controls.Add(tb); row.Controls.Add(set);
                opts.Controls.Add(row);
                var auto = new LinkLabel { AutoSize = true, Text = "Back to what the strategy picks", Margin = new Padding(3, 8, 0, 0) };
                auto.LinkClicked += (s, e) => BeginInvoke(new Action(() => SetOverride(new MergeOverride { Id = c.Id })));
                if (c.Overridden) opts.Controls.Add(auto);
            }
            Theme.Apply(opts);
            opts.ResumeLayout();
        }
    }
}
