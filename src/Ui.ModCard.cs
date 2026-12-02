using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LmlSage
{
    /// Small floating card with a mod's key facts and shortcuts, shown when a mod name is clicked in the Doctor or Advisor text.
    public class ModCard : Form
    {
        public ModCard(string title, IList<KeyValuePair<string, string>> facts, IList<KeyValuePair<string, Action>> buttons)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Line; Padding = new Padding(1); KeyPreview = true; TopMost = false;
            var inner = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel2, Padding = new Padding(12, 10, 12, 10) };
            Controls.Add(inner);
            int y = 10, w = 380;
            var lt = new Label { UseMnemonic = false, Text = title, Font = Theme.Title, ForeColor = Theme.Text, AutoSize = false, Location = new Point(12, y), Size = new Size(w - 24, 24), AutoEllipsis = true };
            inner.Controls.Add(lt); y += 28;
            foreach (var f in facts)
            {
                if (string.IsNullOrEmpty(f.Value)) continue;
                var k = new Label { Text = f.Key, ForeColor = Theme.Muted, Font = Theme.UiFont, AutoSize = false, Location = new Point(12, y), Size = new Size(86, 18) };
                var sz = TextRenderer.MeasureText(f.Value, Theme.UiFont, new Size(w - 112, 1000), TextFormatFlags.WordBreak);
                var v = new Label { UseMnemonic = false, Text = f.Value, ForeColor = Theme.Text, Font = Theme.UiFont, AutoSize = false, Location = new Point(100, y), Size = new Size(w - 112, Math.Max(18, sz.Height + 2)) };
                inner.Controls.Add(k); inner.Controls.Add(v); y += v.Height + 3;
            }
            y += 8;
            var flow = new FlowLayoutPanel { Location = new Point(10, y), Size = new Size(w - 20, 60), BackColor = Theme.Panel2, WrapContents = true, AutoSize = true, MaximumSize = new Size(w - 20, 200) };
            bool first = true;
            foreach (var b in buttons)
            {
                var act = b.Value;
                var btn = new RetroButton { Text = b.Key, Primary = first, Margin = new Padding(0, 0, 6, 6) };
                btn.Click += (s, e) => { Close(); act(); };
                flow.Controls.Add(btn); first = false;
            }
            inner.Controls.Add(flow);
            flow.PerformLayout();
            ClientSize = new Size(w + 2, y + flow.PreferredSize.Height + 12);
            Deactivate += (s, e) => Close();
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }

        public void ShowNear(Point screen, IWin32Window owner)
        {
            var wa = Screen.FromPoint(screen).WorkingArea;
            int x = Math.Min(screen.X + 8, wa.Right - Width - 4), y = screen.Y + 16;
            if (y + Height > wa.Bottom) y = Math.Max(wa.Top, screen.Y - Height - 8);
            Location = new Point(Math.Max(wa.Left, x), y);
            Show(owner); Activate();
        }
    }
}
