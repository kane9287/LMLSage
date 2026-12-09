using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Media;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace LmlSage
{
    /// Every "MessageBox.Show(…)" in Sage lands here (this class sits in Sage's own namespace, so it wins over the
    /// Windows one): the same calls, drawn in the current skin with an owl, clickable links and Ctrl+C to copy.
    /// Falls back to the plain Windows box if anything goes wrong, so a message is never lost.
    public static class MessageBox
    {
        public static DialogResult Show(string text) { return SageBox.Ask(null, text, "Sage", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(string text, string caption) { return SageBox.Ask(null, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(string text, string caption, MessageBoxButtons b) { return SageBox.Ask(null, text, caption, b, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(string text, string caption, MessageBoxButtons b, MessageBoxIcon i) { return SageBox.Ask(null, text, caption, b, i, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(string text, string caption, MessageBoxButtons b, MessageBoxIcon i, MessageBoxDefaultButton d) { return SageBox.Ask(null, text, caption, b, i, d); }
        public static DialogResult Show(IWin32Window owner, string text) { return SageBox.Ask(owner, text, "Sage", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(IWin32Window owner, string text, string caption) { return SageBox.Ask(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons b) { return SageBox.Ask(owner, text, caption, b, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons b, MessageBoxIcon i) { return SageBox.Ask(owner, text, caption, b, i, MessageBoxDefaultButton.Button1); }
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons b, MessageBoxIcon i, MessageBoxDefaultButton d) { return SageBox.Ask(owner, text, caption, b, i, d); }
    }

    public class SageBox : Form
    {
        DialogResult result = DialogResult.None;

        public static DialogResult Ask(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def)
        {
            text = text ?? ""; caption = string.IsNullOrEmpty(caption) ? "Sage" : caption;
            var oc = owner as Control;
            if (oc != null && !oc.IsDisposed && oc.InvokeRequired)
                return (DialogResult)oc.Invoke(new Func<DialogResult>(() => Ask(owner, text, caption, buttons, icon, def)));
            if (Theme.UiFont == null) return System.Windows.Forms.MessageBox.Show(owner, text, caption, buttons, icon, def);
            try
            {
                if (owner == null) owner = Form.ActiveForm;
                using (var f = new SageBox(text, caption, buttons, icon, def, owner != null))
                {
                    Sound(icon);
                    var r = owner != null ? f.ShowDialog(owner) : f.ShowDialog();
                    return f.result != DialogResult.None ? f.result : r;
                }
            }
            catch { return System.Windows.Forms.MessageBox.Show(owner, text, caption, buttons, icon, def); }
        }

        static void Sound(MessageBoxIcon i)
        {
            try
            {
                if (i == MessageBoxIcon.Error) SystemSounds.Hand.Play();
                else if (i == MessageBoxIcon.Warning) SystemSounds.Exclamation.Play();
                else if (i == MessageBoxIcon.Question) SystemSounds.Question.Play();
                else if (i == MessageBoxIcon.Information) SystemSounds.Asterisk.Play();
            }
            catch { }
        }

        /// Which owl answers: a question → the scholar, a warning → the detective, an error → the doctor, anything else → the lantern.
        public static string OwlFor(MessageBoxIcon i)
        {
            return i == MessageBoxIcon.Question ? "advisor" : i == MessageBoxIcon.Warning ? "troubleshoot" : i == MessageBoxIcon.Error ? "doctor" : "tips";
        }

        static readonly Regex Url = new Regex(@"https?://[^\s""<>()]+[^\s""<>().,;:!?]");

        SageBox(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def, bool owned)
        {
            Text = caption; Font = Theme.UiFont; BackColor = Theme.Face; ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog; MinimizeBox = false; MaximizeBox = false; ShowIcon = false;
            ShowInTaskbar = !owned; StartPosition = owned ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            KeyPreview = true; AutoScaleMode = AutoScaleMode.Font;

            const int owlSize = 76, pad = 16, textW = 520;
            var owl = new PictureBox { Image = Theme.OwlArt(OwlFor(icon)), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(owlSize, owlSize), Location = new Point(pad, pad), BackColor = Color.Transparent };
            int x = pad + owlSize + 14;
            var title = new Label { AutoSize = false, Text = caption, Font = Theme.Title, ForeColor = Theme.Text, Location = new Point(x, pad), UseMnemonic = false };
            title.Size = new Size(textW, TextRenderer.MeasureText(caption, Theme.Title, new Size(textW, 200), TextFormatFlags.WordBreak).Height + 2);
            int ty = title.Bottom + 6;
            Control body;
            var measured = TextRenderer.MeasureText(text, Theme.UiFont, new Size(textW, 10000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            if (measured.Height > 420 || text.Length > 2500)
            {
                body = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = Theme.Face, ForeColor = Theme.Text, Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n"), Location = new Point(x, ty), Size = new Size(textW + 40, 400), TabStop = false };
            }
            else
            {
                var ll = new LinkLabel { AutoSize = false, Text = text, Location = new Point(x, ty), Size = new Size(textW, measured.Height + 4), UseMnemonic = false, ForeColor = Theme.Text, LinkColor = Theme.Accent, ActiveLinkColor = Theme.Accent, VisitedLinkColor = Theme.Accent, LinkBehavior = LinkBehavior.HoverUnderline, BackColor = Color.Transparent };
                ll.Links.Clear();
                foreach (Match m in Url.Matches(text)) ll.Links.Add(m.Index, m.Length, m.Value);
                ll.LinkClicked += (s, e) => { var u = e.Link.LinkData as string; if (u != null) SettingsDialog.Open(u); };
                body = ll;
            }
            int contentBottom = Math.Max(owl.Bottom, body.Bottom);

            // buttons
            var names = buttons == MessageBoxButtons.OKCancel ? new[] { "OK", "Cancel" } : buttons == MessageBoxButtons.YesNo ? new[] { "Yes", "No" } :
                        buttons == MessageBoxButtons.YesNoCancel ? new[] { "Yes", "No", "Cancel" } : buttons == MessageBoxButtons.RetryCancel ? new[] { "Retry", "Cancel" } :
                        buttons == MessageBoxButtons.AbortRetryIgnore ? new[] { "Abort", "Retry", "Ignore" } : new[] { "OK" };
            var results = names.Select(n => (DialogResult)Enum.Parse(typeof(DialogResult), n)).ToArray();
            int di = def == MessageBoxDefaultButton.Button2 ? 1 : def == MessageBoxDefaultButton.Button3 ? 2 : 0; if (di >= names.Length) di = 0;
            var bar = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Theme.Face, Size = new Size(x + Math.Max(textW, body.Width) - pad, 34), Location = new Point(pad, contentBottom + 18) };
            var made = new RetroButton[names.Length];
            for (int i = names.Length - 1; i >= 0; i--)
            {
                var r = results[i];
                var b = new RetroButton { Text = names[i], AutoSize = true, Margin = new Padding(8, 0, 0, 0), Primary = i == di };
                b.Click += (s, e) => { result = r; DialogResult = r; Close(); };
                bar.Controls.Add(b); made[i] = b;
            }
            var copy = new LinkLabel { Text = "Copy text", AutoSize = true, LinkColor = Theme.Muted, ActiveLinkColor = Theme.Accent, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(0, 6, 12, 0), TabStop = false };
            copy.LinkClicked += (s, e) => CopyText(caption, text, copy);
            bar.Controls.Add(copy);
            Controls.AddRange(new Control[] { owl, title, body, bar });
            ClientSize = new Size(bar.Right + pad, bar.Bottom + pad);
            AcceptButton = made[di];
            int cancel = Array.IndexOf(results, DialogResult.Cancel); if (cancel < 0 && names.Length == 1) cancel = 0;
            if (cancel >= 0) CancelButton = made[cancel];
            KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.C && !(ActiveControl is TextBoxBase && ((TextBoxBase)ActiveControl).SelectionLength > 0)) { CopyText(caption, text, copy); e.Handled = true; } };
            Shown += (s, e) => made[di].Focus();
            Theme.Apply(this);
        }

        static void CopyText(string caption, string text, LinkLabel l)
        {
            try { Clipboard.SetText(caption + "\r\n\r\n" + text.Replace("\r\n", "\n").Replace("\n", "\r\n")); l.Text = "Copied"; } catch { }
        }
    }

    /// One entry of "Find anything": an action, a tab, a mod or a help topic.
    public class PaletteItem
    {
        public string Text, Where, Kind; public Action Run; public Image Icon;
        public string Haystack { get { return (Text + " " + Where + " " + Kind).ToLowerInvariant(); } }
    }

    /// Ctrl+K: type a few letters of anything (a button, a menu entry, a tab, a mod, a help topic) and press Enter.
    public class PaletteForm : Form
    {
        readonly List<PaletteItem> all;
        readonly TextBox box = new TextBox();
        readonly ListBox list = new ListBox();
        List<PaletteItem> shown = new List<PaletteItem>();
        public PaletteItem Picked;

        public PaletteForm(List<PaletteItem> items, Form host)
        {
            all = items;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; KeyPreview = true;
            BackColor = Theme.Line; Padding = new Padding(1); Font = Theme.UiFont;
            int w = Math.Min(720, Math.Max(480, host.Width - 200));
            Size = new Size(w, 420);
            Location = new Point(host.Left + (host.Width - w) / 2, host.Top + 70);
            var inner = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, Padding = new Padding(10) };
            var head = new Label { Dock = DockStyle.Top, Height = 22, Text = "Find anything: an action, a tab, a mod, a help topic.   ↑ ↓ to choose · Enter to go · Esc to close", ForeColor = Theme.Muted, UseMnemonic = false };
            box.Dock = DockStyle.Top; box.Font = new Font(Theme.UiFont.FontFamily, Theme.UiFont.Size + 3f); box.BorderStyle = BorderStyle.FixedSingle; box.BackColor = Theme.Bg; box.ForeColor = Theme.Text;
            list.Dock = DockStyle.Fill; list.BorderStyle = BorderStyle.None; list.BackColor = Theme.Panel; list.ForeColor = Theme.Text; list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = 40; list.IntegralHeight = false;
            list.DrawItem += DrawRow;
            list.DoubleClick += (s, e) => Go();
            box.TextChanged += (s, e) => Filter();
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { Go(); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up || e.KeyCode == Keys.PageDown || e.KeyCode == Keys.PageUp)
                {
                    if (list.Items.Count == 0) return;
                    int step = e.KeyCode == Keys.Down ? 1 : e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.PageDown ? 10 : -10;
                    list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + step));
                    e.Handled = true; e.SuppressKeyPress = true;
                }
            };
            bool wasActive = false;
            Activated += (s, e) => wasActive = true;
            Deactivate += (s, e) => { if (wasActive && Picked == null) Close(); };   // clicking elsewhere closes it (only once it really had the focus)
            inner.Controls.Add(list); inner.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8, BackColor = Theme.Panel }); inner.Controls.Add(box); inner.Controls.Add(head);
            Controls.Add(inner);
            Shown += (s, e) => { box.Focus(); Filter(); };
        }

        void Filter()
        {
            var words = box.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            shown = all.Where(i => words.All(w => i.Haystack.Contains(w)))
                       .OrderBy(i => words.Length == 0 ? 0 : i.Text.StartsWith(box.Text.Trim(), StringComparison.OrdinalIgnoreCase) ? 0 : words.All(w => i.Text.ToLowerInvariant().Contains(w)) ? 1 : 2)
                       .ThenBy(i => KindRank(i.Kind)).Take(200).ToList();
            list.BeginUpdate(); list.Items.Clear();
            foreach (var i in shown) list.Items.Add(i.Text);
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            list.EndUpdate();
        }

        static int KindRank(string k) { return k == "Action" ? 0 : k == "Tab" ? 1 : k == "Help" ? 2 : 3; }

        void DrawRow(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= shown.Count) return;
            var it = shown[e.Index]; var g = e.Graphics; bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sel ? Theme.Sel : Theme.Panel)) g.FillRectangle(b, e.Bounds);
            int x = e.Bounds.X + 6;
            if (it.Icon != null) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(it.Icon, new Rectangle(x, e.Bounds.Y + 3, 24, 24)); }
            x += 32;
            var kind = new Rectangle(e.Bounds.Right - 90, e.Bounds.Y, 84, e.Bounds.Height);
            TextRenderer.DrawText(g, it.Text, Theme.UiBold ?? Theme.UiFont, new Rectangle(x, e.Bounds.Y, kind.X - x - 8, e.Bounds.Height / 2 + 4), Theme.Text, TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, it.Where ?? "", Theme.UiFont, new Rectangle(x, e.Bounds.Y + e.Bounds.Height / 2 + 1, kind.X - x - 8, e.Bounds.Height / 2 - 2), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, it.Kind, Theme.UiFont, kind, Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        void Go()
        {
            int i = list.SelectedIndex; if (i < 0 || i >= shown.Count) return;
            Picked = shown[i]; Close();
        }
    }
}

namespace LmlSage
{
    public static class Dialogs
    {
        /// Every Sage window closes with Esc (unless it has its own Cancel button, or catches keys itself).
        public static void EscapeCloses(Form f)
        {
            if (f.CancelButton != null || f is OwlFlight || f is PaletteForm || f is KeyWizard || "esc".Equals(f.AccessibleDescription)) return;
            f.AccessibleDescription = "esc"; f.KeyPreview = true;
            f.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape || e.Modifiers != Keys.None || f.CancelButton != null) return;
                var cb = f.ActiveControl as ComboBox; if (cb != null && cb.DroppedDown) return;
                e.Handled = true; e.SuppressKeyPress = true; f.Close();
            };
        }

        /// The art pass for a window: Sage's header (an owl, the title, a line under it) on top, whatever its layout.
        /// Docked layouts just gain the header; hand-placed controls move down to make room. Once per window.
        public static void Dress(Form f, string owl, string title, string sub)
        {
            if (f == null || f.Tag as string == "dressed") return;
            f.Tag = "dressed";
            var h = new TabHeader(owl, title, sub);
            bool padded = f.Padding.Top > 0 || f.Padding.Left > 0;
            var holder = new Panel { Dock = DockStyle.Top, Height = h.Height + (padded ? 6 : 14), BackColor = Theme.Face, Padding = padded ? new Padding(0, 0, 0, 6) : new Padding(12, 10, 12, 4) };
            holder.Controls.Add(h); h.Dock = DockStyle.Fill;
            int dh = holder.Height;
            var placed = f.Controls.Cast<Control>().Where(c => c.Dock == DockStyle.None).ToList();
            if (placed.Count > 0)
            {
                var before = placed.ToDictionary(c => c, c => c.Bounds);
                f.ClientSize = new Size(f.ClientSize.Width, f.ClientSize.Height + dh);   // bottom-anchored controls follow the edge
                foreach (var c in placed)
                {
                    var b = before[c]; bool top = (c.Anchor & AnchorStyles.Top) != 0, bottom = (c.Anchor & AnchorStyles.Bottom) != 0;
                    if (top && bottom) c.Bounds = new Rectangle(c.Left, b.Top + dh, c.Width, b.Height);
                    else if (top) c.Top = b.Top + dh;
                }
            }
            else f.ClientSize = new Size(f.ClientSize.Width, f.ClientSize.Height + dh);   // docked content keeps its room
            f.Controls.Add(holder);   // added last = docked outermost (top)
        }
    }
}
