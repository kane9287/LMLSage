// Backups window: list, verify, compare, restore, snapshot now, delete.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LmlSage
{
    public class BackupsDialog : Form
    {
        readonly BackupManager bm; readonly string legacyDir;
        readonly ListView lv = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = false };
        readonly RichTextBox info = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None };
        public bool Restored; public List<string> RestoreLog = new List<string>();

        public BackupsDialog(BackupManager bm, string legacyDir)
        {
            this.bm = bm; this.legacyDir = legacyDir;
            Text = "Backups"; Font = Theme.UiFont; StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(900, 620); MinimumSize = new Size(700, 420);
            Theme.DarkList(lv);
            lv.Columns.Add("When", 140); lv.Columns.Add("Type", 130); lv.Columns.Add("Content", 120); lv.Columns.Add("Mods", 50, HorizontalAlignment.Right); lv.Columns.Add("Size", 70, HorizontalAlignment.Right); lv.Columns.Add("Check", 70); lv.Columns.Add("Note", 300);
            lv.SelectedIndexChanged += (s, e) => ShowInfo();
            info.BackColor = Theme.Panel; info.ForeColor = Theme.Text; Theme.DarkScroll(info);
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 340, BackColor = Theme.Face, SplitterWidth = 5 };
            split.Panel1.Controls.Add(Theme.Sunk(lv)); split.Panel2.Controls.Add(Theme.Sunk(info));
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(8, 7, 8, 4), BackColor = Theme.Face };
            Func<string, EventHandler, RetroButton> B = (t, h) => { var b = new RetroButton { Text = t, AutoSize = true, Margin = new Padding(0, 0, 6, 0) }; b.Click += h; bar.Controls.Add(b); return b; };
            B("Restore…", (s, e) => DoRestore()).Primary = true;
            B("Compare with current", (s, e) => ShowInfo(true));
            B("Verify all", (s, e) => { foreach (ListViewItem it in lv.Items) bm.Verify((BackupEntry)it.Tag); Fill(); });
            B("Snapshot now", (s, e) => { try { bm.Snapshot("manual", "Manual snapshot"); Fill(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Snapshot failed"); } });
            B("Delete", (s, e) => DoDelete());
            B("Open folder", (s, e) => { try { System.Diagnostics.Process.Start(bm.Root); } catch { } });
            var head = new Label { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0), ForeColor = Theme.Muted,
                Text = "Sage backs up mods.xml when it starts, before every Apply and whenever LML's Mod Manager changes it. Snapshots also hold every install.xml and lml.ini. Each copy is checksum-verified; the first one is pinned." };
            Controls.Add(split); Controls.Add(head); Controls.Add(bar);
            Controls.Add(new TabHeader("backups", "Backups", "Verified copies of mods.xml and full snapshots. Nothing is restored without checking it first.") { Padding = new Padding(8) });
            Theme.Apply(this);
            Fill();
        }

        void Fill()
        {
            lv.BeginUpdate(); lv.Items.Clear();
            foreach (var e in bm.List(legacyDir))
            {
                var it = new ListViewItem(e.Time.ToString("yyyy-MM-dd HH:mm:ss")) { Tag = e, UseItemStyleForSubItems = false, BackColor = Theme.Panel, ForeColor = Theme.Text };
                it.SubItems.Add(e.KindLabel).ForeColor = e.Kind == "original" ? Theme.Accent : Theme.Text;
                it.SubItems.Add(e.IsSnapshot ? "Full snapshot" : "mods.xml");
                it.SubItems.Add(e.Mods >= 0 ? e.Mods.ToString() : "");
                it.SubItems.Add(Util.HumanSize(e.Size));
                var chk = it.SubItems.Add(e.Verified == null ? "–" : e.Verified.Value ? "OK" : "DAMAGED"); chk.ForeColor = e.Verified == false ? Theme.Bad : e.Verified == true ? Theme.Good : Theme.Muted;
                it.SubItems.Add(e.Reason ?? "").ForeColor = Theme.Muted;
                foreach (ListViewItem.ListViewSubItem si in it.SubItems) si.BackColor = Theme.Panel;
                lv.Items.Add(it);
            }
            lv.EndUpdate();
            if (lv.Items.Count > 0) lv.Items[0].Selected = true;
        }

        BackupEntry Sel() { return lv.SelectedItems.Count > 0 ? (BackupEntry)lv.SelectedItems[0].Tag : null; }

        void ShowInfo(bool compare = false)
        {
            var e = Sel(); info.Clear(); if (e == null) return;
            info.AppendText(e.KindLabel + " · " + e.Time.ToString("yyyy-MM-dd HH:mm:ss") + "\n" + e.Path + "\n" + (e.Sha256 != null ? "sha256 " + e.Sha256 + "\n" : ""));
            if (!string.IsNullOrEmpty(e.Reason)) info.AppendText("\nNote: " + e.Reason + "\n");
            if (compare || true)
            {
                try { info.AppendText("\nRestoring this would:\n  " + string.Join("\n  ", bm.Compare(e))); }
                catch (Exception ex) { info.AppendText("\nCannot compare: " + ex.Message); }
            }
        }

        void DoRestore()
        {
            var e = Sel(); if (e == null) return;
            if (Lml.ManagerRunning() && MessageBox.Show(this, "LML's Mod Manager is open and may overwrite the restored file when it saves. Restore anyway?", "Restore", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            string what = e.IsSnapshot ? "mods.xml, install.xml files and lml.ini (only files that differ)" : "mods.xml";
            if (MessageBox.Show(this, "Restore " + what + " from " + e.KindLabel.ToLowerInvariant() + " of " + e.Time.ToString("yyyy-MM-dd HH:mm") + "?\n\nThe backup is verified first, and a full safety snapshot of the current state is taken, so this can be undone from this window.", "Restore", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try { RestoreLog = bm.Restore(e); Restored = true; MessageBox.Show(this, string.Join("\n", RestoreLog.Take(25)), "Restored"); Close(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Restore failed — nothing was changed", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void DoDelete()
        {
            var e = Sel(); if (e == null) return;
            if (e.Kind == "original") { MessageBox.Show(this, "The original backup is pinned and kept forever.", "Delete"); return; }
            if (MessageBox.Show(this, "Delete this backup?", "Delete", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            try { if (e.Kind == "legacy") { File.Delete(e.Path); if (File.Exists(e.Path + ".txt")) File.Delete(e.Path + ".txt"); } else bm.Delete(e); Fill(); } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        }
    }
}
