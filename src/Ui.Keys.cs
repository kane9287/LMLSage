using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LmlSage
{
    /// A full keyboard (main block, navigation, numpad) plus the mouse, each key coloured by who uses it.
    public class KeyboardGrid : Control
    {
        public class Cap { public int Vk; public string Label; public RectangleF U; }
        public static readonly List<Cap> Caps = BuildLayout();
        const float WU = 25.9f;                  // width in key units
        public bool Compact;                     // the small grid inside the change-key wizard (no legend, no counts)
        Dictionary<int, KeySlot> slots = new Dictionary<int, KeySlot>();
        public int Selected = -1, Hover = -1;
        public int Mark = -1;                    // the key being changed (wizard)
        public event Action<int> KeyClicked, KeyHovered;

        public KeyboardGrid()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public void SetSlots(Dictionary<int, KeySlot> s) { slots = s ?? new Dictionary<int, KeySlot>(); Invalidate(); }

        static List<Cap> BuildLayout()
        {
            var L = new List<Cap>();
            Action<float, float, float, float, int, string> k = (ux, uy, w, h, vk, lab) => L.Add(new Cap { Vk = vk, Label = lab, U = new RectangleF(ux, uy, w, h) });
            // function row
            k(0, 0, 1, 1, 0x1B, "Esc");
            for (int i = 0; i < 12; i++) k(2 + i + (i >= 4 ? 0.5f : 0) + (i >= 8 ? 0.5f : 0), 0, 1, 1, 0x70 + i, "F" + (i + 1));
            k(15.25f, 0, 1, 1, 0x2C, "Prt"); k(16.25f, 0, 1, 1, 0x91, "Scr"); k(17.25f, 0, 1, 1, 0x13, "Pse");
            // number row
            float y = 1.25f; string nums = "`1234567890-=";
            int[] nvk = { 0xC0, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x30, 0xBD, 0xBB };
            for (int i = 0; i < 13; i++) k(i, y, 1, 1, nvk[i], nums[i].ToString());
            k(13, y, 2, 1, 0x08, "Bksp");
            // QWERTY rows
            y = 2.25f; k(0, y, 1.5f, 1, 0x09, "Tab"); string r1 = "QWERTYUIOP[]";
            int[] r1v = { 'Q', 'W', 'E', 'R', 'T', 'Y', 'U', 'I', 'O', 'P', 0xDB, 0xDD };
            for (int i = 0; i < 12; i++) k(1.5f + i, y, 1, 1, r1v[i], r1[i].ToString());
            k(13.5f, y, 1.5f, 1, 0xDC, "\\");
            y = 3.25f; k(0, y, 1.75f, 1, 0x14, "Caps"); string r2 = "ASDFGHJKL;'";
            int[] r2v = { 'A', 'S', 'D', 'F', 'G', 'H', 'J', 'K', 'L', 0xBA, 0xDE };
            for (int i = 0; i < 11; i++) k(1.75f + i, y, 1, 1, r2v[i], r2[i].ToString());
            k(12.75f, y, 2.25f, 1, 0x0D, "Enter");
            y = 4.25f; k(0, y, 2.25f, 1, 0xA0, "Shift"); string r3 = "ZXCVBNM,./";
            int[] r3v = { 'Z', 'X', 'C', 'V', 'B', 'N', 'M', 0xBC, 0xBE, 0xBF };
            for (int i = 0; i < 10; i++) k(2.25f + i, y, 1, 1, r3v[i], r3[i].ToString());
            k(12.25f, y, 2.75f, 1, 0xA1, "Shift");
            y = 5.25f; k(0, y, 1.25f, 1, 0xA2, "Ctrl"); k(1.25f, y, 1.25f, 1, 0x5B, "Win"); k(2.5f, y, 1.25f, 1, 0xA4, "Alt");
            k(3.75f, y, 6.25f, 1, 0x20, "Space"); k(10, y, 1.25f, 1, 0xA5, "Alt"); k(11.25f, y, 1.25f, 1, 0x5C, "Win"); k(12.5f, y, 1.25f, 1, 0x5D, "Menu"); k(13.75f, y, 1.25f, 1, 0xA3, "Ctrl");
            // navigation
            k(15.25f, 1.25f, 1, 1, 0x2D, "Ins"); k(16.25f, 1.25f, 1, 1, 0x24, "Home"); k(17.25f, 1.25f, 1, 1, 0x21, "PgUp");
            k(15.25f, 2.25f, 1, 1, 0x2E, "Del"); k(16.25f, 2.25f, 1, 1, 0x23, "End"); k(17.25f, 2.25f, 1, 1, 0x22, "PgDn");
            k(16.25f, 4.25f, 1, 1, 0x26, "↑"); k(15.25f, 5.25f, 1, 1, 0x25, "←"); k(16.25f, 5.25f, 1, 1, 0x28, "↓"); k(17.25f, 5.25f, 1, 1, 0x27, "→");
            // numpad
            float nx = 18.5f;
            k(nx, 1.25f, 1, 1, 0x90, "Num"); k(nx + 1, 1.25f, 1, 1, 0x6F, "/"); k(nx + 2, 1.25f, 1, 1, 0x6A, "*"); k(nx + 3, 1.25f, 1, 1, 0x6D, "-");
            k(nx, 2.25f, 1, 1, 0x67, "7"); k(nx + 1, 2.25f, 1, 1, 0x68, "8"); k(nx + 2, 2.25f, 1, 1, 0x69, "9"); k(nx + 3, 2.25f, 1, 2, 0x6B, "+");
            k(nx, 3.25f, 1, 1, 0x64, "4"); k(nx + 1, 3.25f, 1, 1, 0x65, "5"); k(nx + 2, 3.25f, 1, 1, 0x66, "6");
            k(nx, 4.25f, 1, 1, 0x61, "1"); k(nx + 1, 4.25f, 1, 1, 0x62, "2"); k(nx + 2, 4.25f, 1, 1, 0x63, "3"); k(nx + 3, 4.25f, 1, 2, 0x10D, "Ent");
            k(nx, 5.25f, 2, 1, 0x60, "0"); k(nx + 2, 5.25f, 1, 1, 0x6E, ".");
            // mouse
            float mx = 23.1f;
            k(mx, 1.25f, 1.35f, 1.5f, 0x01, "Left"); k(mx + 1.45f, 1.25f, 1.35f, 1.5f, 0x02, "Right");
            k(mx + 0.7f, 2.85f, 1.4f, 0.8f, 0x04, "Middle");
            k(mx, 3.75f, 1.35f, 0.75f, 0x100, "Wh ↑"); k(mx + 1.45f, 3.75f, 1.35f, 0.75f, 0x101, "Wh ↓");
            k(mx, 4.6f, 1.35f, 0.75f, 0x05, "M4"); k(mx + 1.45f, 4.6f, 1.35f, 0.75f, 0x06, "M5");
            return L;
        }

        float Unit { get { float hu = Compact ? 6.3f : 7.1f; return Math.Max(4f, Math.Min((Width - 4) / WU, (Height - 4) / hu)); } }
        PointF Origin { get { float s = Unit; return new PointF(Math.Max(2, (Width - WU * s) / 2), 2); } }

        RectangleF Rect(Cap c)
        {
            float s = Unit; var o = Origin; float pad = Math.Max(1.5f, s * 0.06f);
            return new RectangleF(o.X + c.U.X * s + pad, o.Y + c.U.Y * s + pad, c.U.Width * s - 2 * pad, c.U.Height * s - 2 * pad);
        }

        public int KeyAt(Point p) { foreach (var c in Caps) if (Rect(c).Contains(p)) return c.Vk; return -1; }

        public static Color StateColor(SlotState st)
        {
            switch (st)
            {
                case SlotState.Game: return Theme.Blend(Theme.Panel2, Color.FromArgb(80, 120, 190), 0.42f);
                case SlotState.Mod: return Theme.Blend(Theme.Panel2, Color.FromArgb(70, 170, 90), 0.62f);
                case SlotState.ModGame: return Theme.Blend(Theme.Panel2, Color.FromArgb(232, 160, 40), 0.72f);
                case SlotState.ModMod: return Theme.Blend(Theme.Panel2, Color.FromArgb(214, 60, 52), 0.78f);
                default: return Theme.Panel2;
            }
        }

        public static string StateText(SlotState st)
        {
            switch (st)
            {
                case SlotState.Game: return "game"; case SlotState.Mod: return "a mod";
                case SlotState.ModGame: return "mod + game"; case SlotState.ModMod: return "mods clash"; default: return "free";
            }
        }

        static Color Ink(Color bg) { return bg.R * 0.299 + bg.G * 0.587 + bg.B * 0.114 > 150 ? Color.FromArgb(24, 24, 26) : Color.FromArgb(240, 240, 238); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = Unit; var o = Origin;
            using (var small = new Font(Theme.UiFont.FontFamily, Math.Max(6f, s * 0.2f)))
            using (var lab = new Font(Theme.UiFont.FontFamily, Math.Max(6.5f, s * (Compact ? 0.26f : 0.25f)), FontStyle.Bold))
            {
                if (!Compact) TextRenderer.DrawText(g, "MOUSE", small, new Point((int)(o.X + 23.1f * s), (int)(o.Y + 0.35f * s)), Theme.Muted, TextFormatFlags.NoPrefix);
                foreach (var c in Caps)
                {
                    var r = Rect(c);
                    KeySlot sl; slots.TryGetValue(c.Vk, out sl);
                    var st = sl != null ? sl.State : SlotState.Free;
                    var fill = StateColor(st);
                    if (c.Vk == Hover) fill = Theme.Blend(fill, Color.White, 0.18f);
                    float rad = Math.Max(2f, s * 0.12f);
                    using (var path = RoundRect(r, rad))
                    {
                        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                        Color edge = c.Vk == Selected || c.Vk == Mark ? Theme.Accent : Theme.Blend(fill, Color.Black, 0.35f);
                        using (var p = new Pen(edge, c.Vk == Selected || c.Vk == Mark ? Math.Max(2f, s * 0.07f) : 1f)) g.DrawPath(p, path);
                    }
                    var ink = Ink(fill);
                    var labFont = c.Label.Length > 3 && c.U.Width <= 1.01f ? small : lab;
                    var tr = Rectangle.Round(r);
                    if (Compact || sl == null || (sl.Direct.Count + sl.ViaAction.Count) == 0)
                        TextRenderer.DrawText(g, c.Label, labFont, tr, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                    else
                    {
                        var top = new Rectangle(tr.X, tr.Y + 1, tr.Width, (int)(tr.Height * 0.56f));
                        TextRenderer.DrawText(g, c.Label, labFont, top, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                        int n = sl.Owners.Count();
                        var bot = new Rectangle(tr.X + 1, top.Bottom, tr.Width - 2, tr.Bottom - top.Bottom);
                        string sub = n == 1 ? Short(sl.Owners.First(), 40) : n + " mods";
                        while (sub.Length > 2 && TextRenderer.MeasureText(sub, small, Size.Empty, TextFormatFlags.NoPadding).Width > bot.Width - 2) sub = sub.Substring(0, sub.Length - (sub.EndsWith("…") ? 2 : 1)) + "…";
                        TextRenderer.DrawText(g, sub, small, bot, Color.FromArgb(200, ink), TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                    }
                }
                if (!Compact)
                {
                    // legend
                    float ly = o.Y + 6.45f * s; float lx = o.X;
                    foreach (SlotState st in new[] { SlotState.Free, SlotState.Game, SlotState.Mod, SlotState.ModGame, SlotState.ModMod })
                    {
                        var r = new RectangleF(lx, ly, s * 0.45f, s * 0.45f);
                        using (var b = new SolidBrush(StateColor(st))) g.FillRectangle(b, r);
                        using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
                        string t = st == SlotState.Free ? "free" : st == SlotState.Game ? "the game uses it" : st == SlotState.Mod ? "one mod" : st == SlotState.ModGame ? "a mod and the game" : "two or more mods — clash";
                        var sz = TextRenderer.MeasureText(t, small);
                        TextRenderer.DrawText(g, t, small, new Point((int)(lx + s * 0.55f), (int)(ly + s * 0.22f - sz.Height / 2)), Theme.Text, TextFormatFlags.NoPrefix);
                        lx += s * 0.55f + sz.Width + s * 0.5f;
                    }
                }
            }
        }

        static string Short(string owner, int max)
        {
            string s = owner ?? ""; if (s.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            return s.Length <= Math.Max(4, max) ? s : s.Substring(0, Math.Max(3, max - 1)) + "…";
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
            return p;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int k = KeyAt(e.Location);
            if (k != Hover) { Hover = k; Invalidate(); if (KeyHovered != null) KeyHovered(k); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (Hover != -1) { Hover = -1; Invalidate(); if (KeyHovered != null) KeyHovered(-1); } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int k = KeyAt(e.Location);
            if (k < 0) return;
            if (!Compact) Selected = Selected == k ? -1 : k; else Selected = k;
            Invalidate();
            if (KeyClicked != null) KeyClicked(Selected);
        }
    }

    /// Click it, then press any key, mouse button or turn the wheel: reports the key (and Ctrl/Shift/Alt held).
    public class CaptureBox : Control
    {
        public event Action<int, int> Captured;
        public int Vk, Mods;
        int pendingMod; bool otherSince;

        public CaptureBox()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = true; Cursor = Cursors.Hand;
        }

        protected override bool IsInputKey(Keys keyData) { return true; }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) { return false; }   // no menu shortcuts while capturing
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); pendingMod = 0; Invalidate(); }

        static int CurrentMods() { var m = Control.ModifierKeys; return ((m & Keys.Control) != 0 ? 1 : 0) | ((m & Keys.Shift) != 0 ? 2 : 0) | ((m & Keys.Alt) != 0 ? 4 : 0); }

        void Take(int vk, int mods) { Vk = vk; Mods = mods & ~VKeys.ModOf(vk); Invalidate(); if (Captured != null) Captured(Vk, Mods); }

        protected override void WndProc(ref Message m)
        {
            const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105, WM_SYSCHAR = 0x106;
            if (Focused && (m.Msg == WM_KEYDOWN || m.Msg == WM_SYSKEYDOWN))
            {
                int vk = (int)(long)m.WParam & 0xFF; long lp = (long)m.LParam; bool ext = ((lp >> 24) & 1) != 0;
                if (vk == 0x0D && ext) vk = 0x10D;
                if (VKeys.ModOf(vk) != 0) { if (((lp >> 30) & 1) == 0) { pendingMod = vk; otherSince = false; } }
                else { otherSince = true; Take(vk, CurrentMods()); }
                return;
            }
            if (Focused && (m.Msg == WM_KEYUP || m.Msg == WM_SYSKEYUP))
            {
                int vk = (int)(long)m.WParam & 0xFF;
                if (vk == 0x2C) Take(0x2C, CurrentMods());                                   // Print Screen only sends key-up
                else if (VKeys.ModOf(vk) != 0 && pendingMod == vk && !otherSince) Take(vk, 0);   // a modifier pressed on its own
                if (VKeys.ModOf(vk) != 0 && pendingMod == vk) pendingMod = 0;
                return;
            }
            if (Focused && m.Msg == WM_SYSCHAR) return;
            base.WndProc(ref m);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Focused) { Focus(); return; }
            int vk = e.Button == MouseButtons.Left ? 1 : e.Button == MouseButtons.Right ? 2 : e.Button == MouseButtons.Middle ? 4 : e.Button == MouseButtons.XButton1 ? 5 : e.Button == MouseButtons.XButton2 ? 6 : 0;
            if (vk != 0) Take(vk, CurrentMods());
        }

        protected override void OnMouseWheel(MouseEventArgs e) { if (Focused && e.Delta != 0) Take(e.Delta > 0 ? 0x100 : 0x101, CurrentMods()); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Focused ? Theme.Blend(Theme.Panel2, Theme.Accent, 0.12f) : Theme.Panel2);
            using (var p = new Pen(Focused ? Theme.Accent : Theme.Line, Focused ? 2 : 1)) g.DrawRectangle(p, 1, 1, Width - 3, Height - 3);
            string big = Vk > 0 ? VKeys.Describe(Vk, Mods) : "";
            string hint = Focused ? "Press the new key, click a mouse button or turn the wheel" : "Click here, then press the new key";
            var r = ClientRectangle; r.Inflate(-8, -2);
            if (big.Length > 0)
            {
                using (var f = new Font(Theme.UiFont.FontFamily, 13f, FontStyle.Bold)) TextRenderer.DrawText(g, big, f, new Rectangle(r.X, r.Y, r.Width / 2, r.Height), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, hint, Theme.UiFont, new Rectangle(r.X + r.Width / 2, r.Y, r.Width / 2, r.Height), Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
            }
            else TextRenderer.DrawText(g, hint, Theme.UiFont, r, Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// Changes one binding: shows the line in the file, lets the user press/pick the new key (or game action, or pad
    /// button, or type any value), checks it against the game and the other mods as it changes, previews the new line and
    /// writes it with a backup.
    public class KeyWizard : Form
    {
        readonly ModBinding b; readonly List<ModBinding> all; readonly int scope; readonly string backupRoot;
        readonly TextBox tbOld = new TextBox(), tbNew = new TextBox(), tbCustom = new TextBox(), tbFilter = new TextBox();
        readonly Label lblCheck = new Label();
        readonly CheckBox cbCtrl = new CheckBox { Text = "Ctrl" }, cbShift = new CheckBox { Text = "Shift" }, cbAlt = new CheckBox { Text = "Alt" }, cbCustom = new CheckBox { Text = "Write this exact value instead:" };
        readonly RadioButton rbKey = new RadioButton { Text = "A key or mouse button" }, rbAction = new RadioButton { Text = "A game action (INPUT_…)" }, rbPad = new RadioButton { Text = "A controller button" };
        CaptureBox cap; KeyboardGrid mini; ListView lvActions; ComboBox cbPad;
        Panel pKey, pAction, pPad;
        GameControl pickAction;
        int suggest;
        public string Written;   // the new value, once written

        public KeyWizard(ModBinding binding, List<ModBinding> bindings, int scope, string backupRoot)
        {
            b = binding; all = bindings; this.scope = scope; this.backupRoot = backupRoot;
            Text = "Change key — " + b.Owner; StartPosition = FormStartPosition.CenterParent; Font = Theme.UiFont; BackColor = Theme.Face;
            ClientSize = new Size(820, 690); MinimumSize = new Size(700, 600); MinimizeBox = false; KeyPreview = false;
            Padding = new Padding(14);

            var head = new Label { Dock = DockStyle.Top, Height = 26, UseMnemonic = false, ForeColor = Theme.Text, Font = Theme.UiBold,
                Text = b.Owner + "  ·  " + b.Setting };
            var sub = new Label { Dock = DockStyle.Top, Height = 22, UseMnemonic = false, ForeColor = Theme.Muted,
                Text = b.Where + "   ·   now: " + b.Display + (b.Note != null ? "   ·   " + b.Note : "") };
            var l1 = new Label { Dock = DockStyle.Top, Height = 20, Text = "The line in the file:", ForeColor = Theme.Text };
            Mono(tbOld); string oldLine; KeyScan.Preview(b, b.Raw, out oldLine); tbOld.Text = oldLine ?? "(couldn't read the line)";

            var modes = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            foreach (var rb in new[] { rbKey, rbAction, rbPad }) { rb.AutoSize = true; rb.Margin = new Padding(0, 0, 18, 0); rb.CheckedChanged += (s, e) => ModeChanged(); modes.Controls.Add(rb); }
            rbKey.Enabled = b.Kind == BindKind.Keyboard || b.Kind == BindKind.Mouse || b.Kind == BindKind.Unset;
            rbAction.Enabled = b.Kind == BindKind.GameAction || b.Kind == BindKind.Unset;
            rbPad.Enabled = b.Kind == BindKind.Controller || (b.Kind == BindKind.Unset && b.PadOnly);

            // key mode
            pKey = new Panel { Dock = DockStyle.Top, Height = 290 };
            var capRow = new Panel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(0, 4, 0, 4) };
            cap = new CaptureBox { Dock = DockStyle.Fill };
            cap.Captured += (vk, mods) => { SetMods(mods); Pick(vk); };
            var fl = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 270, WrapContents = true, Padding = new Padding(8, 0, 0, 0) };
            foreach (var c in new[] { cbCtrl, cbShift, cbAlt }) { c.AutoSize = true; c.Margin = new Padding(0, 2, 10, 0); c.CheckedChanged += (s, e) => Recheck(); fl.Controls.Add(c); }
            var sug = new RetroButton { Text = "Suggest a free key", AutoSize = true, Margin = new Padding(0, 2, 0, 0) };
            sug.Click += (s, e) => { var free = KeyScan.FreeKeys(all.Where(x => x != b).ToList(), scope, ModsNow()); if (free.Count > 0) { Pick(free[suggest++ % free.Count]); } };
            fl.Controls.Add(sug);
            mini = new KeyboardGrid { Compact = true, Dock = DockStyle.Fill, BackColor = Theme.Face };
            mini.Mark = b.Kind == BindKind.Keyboard || b.Kind == BindKind.Mouse ? b.Vk : -1;
            mini.SetSlots(KeyboardGrid.Caps.ToDictionary(c => c.Vk, c => KeyScan.Slot(c.Vk, all.Where(x => x != b).ToList(), scope)));
            mini.KeyClicked += vk => { if (vk > 0) { cap.Vk = vk; cap.Mods = ModsNow(); cap.Invalidate(); Pick(vk); } };
            capRow.Controls.Add(cap); capRow.Controls.Add(fl);
            pKey.Controls.Add(mini); pKey.Controls.Add(capRow);

            // game action mode
            pAction = new Panel { Dock = DockStyle.Top, Height = 290 };
            var fRow = new Panel { Dock = DockStyle.Top, Height = 32 };
            tbFilter.SetBounds(0, 4, 300, 24); tbFilter.TextChanged += (s, e) => FillActions();
            var fh = new Label { Left = 310, Top = 7, Width = 460, Height = 20, ForeColor = Theme.Muted, Text = "Type to filter: a name (jump, interact, horse…) or a key (G, Space)" };
            fRow.Controls.Add(tbFilter); fRow.Controls.Add(fh);
            lvActions = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
            Theme.DarkList(lvActions);
            lvActions.Columns.Add("Game action", 260); lvActions.Columns.Add("Keyboard", 130); lvActions.Columns.Add("Controller", 110); lvActions.Columns.Add("Works", 260);
            lvActions.SelectedIndexChanged += (s, e) => { if (lvActions.SelectedItems.Count > 0) { pickAction = lvActions.SelectedItems[0].Tag as GameControl; Recheck(); } };
            pAction.Controls.Add(Theme.Sunk(lvActions)); pAction.Controls.Add(fRow);

            // controller mode
            pPad = new Panel { Dock = DockStyle.Top, Height = 80 };
            cbPad = new ComboBox { Left = 0, Top = 6, Width = 260, DropDownStyle = ComboBoxStyle.DropDown };
            cbPad.Items.AddRange(new object[] { "DpadUp", "DpadDown", "DpadLeft", "DpadRight", "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "LS", "RS", "Start", "Back" });
            cbPad.Text = b.Kind == BindKind.Controller ? b.Pad : "";
            cbPad.TextChanged += (s, e) => Recheck();
            var ph = new Label { Left = 270, Top = 8, Width = 500, Height = 60, ForeColor = Theme.Muted, UseMnemonic = false,
                Text = "Write the button the way this mod's file already does (it read \"" + (b.Raw ?? "") + "\"). Sage can't check controller names for every mod — its readme lists the ones it accepts." };
            pPad.Controls.AddRange(new Control[] { cbPad, ph });

            var custom = new Panel { Dock = DockStyle.Top, Height = 34 };
            cbCustom.SetBounds(0, 8, 230, 22); tbCustom.SetBounds(236, 5, 300, 24); tbCustom.Font = Theme.Mono; tbCustom.Text = b.Raw;
            cbCustom.CheckedChanged += (s, e) => Recheck(); tbCustom.TextChanged += (s, e) => { if (tbCustom.Focused) cbCustom.Checked = true; Recheck(); };
            custom.Controls.AddRange(new Control[] { cbCustom, tbCustom });

            lblCheck.Dock = DockStyle.Top; lblCheck.Height = 58; lblCheck.UseMnemonic = false; lblCheck.Padding = new Padding(0, 6, 0, 0);
            var l2 = new Label { Dock = DockStyle.Top, Height = 20, Text = "After the change:", ForeColor = Theme.Text };
            Mono(tbNew);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
            var cancel = new RetroButton { Text = "Cancel", AutoSize = true }; cancel.Click += (s, e) => Close();
            var ok = new RetroButton { Text = "Change it", AutoSize = true, Primary = true, Margin = new Padding(0, 0, 8, 0) }; ok.Click += (s, e) => Commit();
            var note = new Label { AutoSize = false, Width = 520, Height = 30, ForeColor = Theme.Muted, UseMnemonic = false, Text = "A copy of the file goes to SageData\\ini-backups first. The mod picks the change up next time the game starts (or when it reloads its INI)." };
            bar.Controls.AddRange(new Control[] { cancel, ok, note });

            // Dock order: last added = outermost (top)
            foreach (var c in new Control[] { tbNew, l2, lblCheck, custom, pPad, pAction, pKey, modes, tbOld, l1, sub, head }) Controls.Add(c);
            Controls.Add(bar);
            Dialogs.Dress(this, "keys", "Change a key", "Pick the new key; Sage writes only that value, in the file's own notation, after a backup."); Theme.Apply(this);
            mini.BackColor = Theme.Face;
            AcceptButton = null; CancelButton = cancel;

            if (b.Kind == BindKind.GameAction) rbAction.Checked = true;
            else if (b.Kind == BindKind.Controller || (b.Kind == BindKind.Unset && b.PadOnly)) rbPad.Checked = true;
            else rbKey.Checked = true;
            if (b.Kind == BindKind.Keyboard || b.Kind == BindKind.Mouse) { cap.Vk = b.Vk; cap.Mods = b.Mods; SetMods(b.Mods); }
            pickAction = b.Action;
            FillActions();
            ModeChanged();
        }

        static void Mono(TextBox t) { t.Dock = DockStyle.Top; t.ReadOnly = true; t.Font = Theme.Mono; t.Height = 26; t.WordWrap = false; }

        int ModsNow() { return (cbCtrl.Checked ? 1 : 0) | (cbShift.Checked ? 2 : 0) | (cbAlt.Checked ? 4 : 0); }
        void SetMods(int m) { cbCtrl.Checked = (m & 1) != 0; cbShift.Checked = (m & 2) != 0; cbAlt.Checked = (m & 4) != 0; }

        void Pick(int vk) { cap.Vk = vk; cap.Mods = ModsNow(); cap.Invalidate(); mini.Selected = vk; mini.Invalidate(); Recheck(); }

        void ModeChanged()
        {
            pKey.Visible = rbKey.Checked; pAction.Visible = rbAction.Checked; pPad.Visible = rbPad.Checked;
            Recheck();
        }

        void FillActions()
        {
            string f = tbFilter.Text.Trim();
            int fvk = -1, fm; bool keyFilter = f.Length > 0 && VKeys.Parse(f, false, out fvk, out fm);
            if (!keyFilter) fvk = -1;
            lvActions.BeginUpdate(); lvActions.Items.Clear();
            foreach (var g in GameControls.All.OrderByDescending(GameControls.Rank).ThenBy(x => x.Name))
            {
                if (f.Length > 0 && !(g.Name.IndexOf(f.Replace(' ', '_'), StringComparison.OrdinalIgnoreCase) >= 0 || (fvk > 0 && g.Keys.Any(k => KeyScan.SameKey(k, fvk))))) continue;
                var it = new ListViewItem(new[] { g.Name, g.KeysText, g.PadText, GameControls.ContextsText(g) }) { Tag = g };
                if (g == pickAction) it.Selected = true;
                lvActions.Items.Add(it);
                if (lvActions.Items.Count >= 400) break;
            }
            lvActions.EndUpdate();
            if (lvActions.SelectedItems.Count > 0) lvActions.SelectedItems[0].EnsureVisible();
        }

        string NewValue(out string why)
        {
            why = null;
            if (cbCustom.Checked) return tbCustom.Text;
            if (rbKey.Checked)
            {
                if (cap.Vk <= 0) { why = "pick a key"; return null; }
                var v = KeyScan.FormatKey(b, cap.Vk, ModsNow(), StyleHint());
                if (v == null) why = !VKeys.Writable(cap.Vk) ? "this setting stores a key code, and the mouse wheel / Numpad Enter have none" : "this setting holds a single key code: Ctrl/Shift/Alt can't be added to it";
                return v;
            }
            if (rbAction.Checked)
            {
                if (pickAction == null) { why = "pick a game action"; return null; }
                return KeyScan.FormatAction(b, pickAction);
            }
            if (rbPad.Checked) { if (cbPad.Text.Trim().Length == 0) { why = "type a button"; return null; } return cbPad.Text.Trim(); }
            return null;
        }

        /// For a setting with no value yet: write it the way the file's other keys are written.
        string StyleHint()
        {
            if (b.Kind != BindKind.Unset) return null;
            var sib = all.FirstOrDefault(x => x.File == b.File && (x.Kind == BindKind.Keyboard || x.Kind == BindKind.Mouse) && x.Raw.Length > 0 && !x.Raw.Contains("+"));
            return sib != null ? sib.Raw : null;
        }

        void Recheck()
        {
            string why; string nv = NewValue(out why);
            string oldLine; string line = nv != null ? KeyScan.Preview(b, nv, out oldLine) : null;
            tbNew.Text = line ?? (why != null ? "(" + why + ")" : "(couldn't build the new line — the file changed? Rescan.)");
            // live check
            var others = all.Where(x => x != b && x.Active).ToList();
            var sb = new List<string>(); Color col = Theme.Good;
            if (rbKey.Checked && !cbCustom.Checked && cap.Vk > 0)
            {
                int vk = cap.Vk, m = ModsNow();
                var mods = others.Where(x => x.OnKeyboard && KeyScan.SameKey(x.Vk, vk) && x.AllMods == (m | b.SectionMods) && !x.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase)).ToList();
                var same = others.Where(x => x.OnKeyboard && KeyScan.SameKey(x.Vk, vk) && x.AllMods == (m | b.SectionMods) && x.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase)).ToList();
                var game = (m == 0 ? GameControls.OnKey(vk, scope) : Enumerable.Empty<GameControl>()).ToList();
                if (mods.Count > 0) { col = Theme.Bad; sb.Add("Clash: " + VKeys.Describe(vk, m) + " is already " + string.Join("; ", mods.Take(3).Select(x => x.Owner + "'s " + x.Name)) + "."); }
                if (game.Count > 0) { if (mods.Count == 0) col = Color.FromArgb(230, 160, 40); sb.Add("The game uses " + VKeys.Describe(vk, 0) + " for " + string.Join(", ", game.Take(4).Select(x => x.Friendly)) + (game.Count > 4 ? "…" : "") + " (" + GameControls.ContextsText(game[0]) + ")."); }
                if (same.Count > 0) sb.Add("This mod also uses it for " + string.Join(", ", same.Take(3).Select(x => x.Name)) + ".");
                if (m != 0 && GameControls.OnKey(vk, scope).Any()) sb.Add("Note: with " + KeyScan.ModsText(m) + " held the game still sees " + VKeys.Describe(vk, 0) + ".");
                if (sb.Count == 0) sb.Add(VKeys.Describe(vk, m) + " is free: no other mod and no game control uses it here.");
            }
            else if (rbAction.Checked && pickAction != null && !cbCustom.Checked)
            {
                var g = pickAction;
                var direct = others.Where(x => x.OnKeyboard && x.AllMods == 0 && g.Keys.Any(k => KeyScan.SameKey(k, x.Vk)) && !x.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase)).ToList();
                var shared = others.Where(x => x.Kind == BindKind.GameAction && x.Action == g && !x.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase)).Select(x => x.Owner).Distinct().ToList();
                sb.Add(g.Name + ": " + g.KeysText + (g.PadText.Length > 0 ? ", pad " + g.PadText : "") + " — works " + GameControls.ContextsText(g) + ".");
                if (direct.Count > 0) { col = Color.FromArgb(230, 160, 40); sb.Add("Mods with a key on the same button: " + string.Join(", ", direct.Select(x => x.Owner + " (" + x.Name + ")").Take(3)) + "."); }
                if (shared.Count > 0) sb.Add("Also listened to by: " + string.Join(", ", shared.Take(4)) + " — fine when their prompts show in different places.");
            }
            else if (cbCustom.Checked) { col = Theme.Muted; sb.Add("Sage writes exactly what you typed. Make sure the mod understands it (its readme or the comments in the file)."); }
            else if (why != null) { col = Theme.Muted; sb.Add(char.ToUpper(why[0]) + why.Substring(1) + "."); }
            lblCheck.ForeColor = col; lblCheck.Text = string.Join("\n", sb);
        }

        void Commit()
        {
            string why; string nv = NewValue(out why);
            if (nv == null) { MessageBox.Show(this, "Not changed: " + (why ?? "nothing picked") + ".", Text); return; }
            if (nv == b.Raw) { Close(); return; }
            var err = KeyScan.Rewrite(b, nv, backupRoot);
            if (err != null) { MessageBox.Show(this, "Not changed: " + err + ".", Text); return; }
            Written = nv; DialogResult = DialogResult.OK; Close();
        }
    }

    /// A key a mod hard-codes (no setting for it): entered by hand so it shows on the grid and in clash checks.
    public class ManualKeyDialog : Form
    {
        public KeyScan.ManualEntry Entry;
        public ManualKeyDialog(IEnumerable<string> owners)
        {
            Text = "Add a hard-coded key"; StartPosition = FormStartPosition.CenterParent; Font = Theme.UiFont; ClientSize = new Size(560, 250);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; Padding = new Padding(12);
            var l = new Label { Left = 12, Top = 10, Width = 536, Height = 36, UseMnemonic = false, Text = "Some mods use a fixed key with no setting (for example a quiver editor on F9). Add it here so the Keys grid and the clash checks know about it." };
            var lo = new Label { Left = 12, Top = 56, Width = 80, Text = "Mod:" };
            var co = new ComboBox { Left = 96, Top = 52, Width = 300, DropDownStyle = ComboBoxStyle.DropDown }; co.Items.AddRange(owners.Distinct().OrderBy(x => x).Cast<object>().ToArray());
            var lk = new Label { Left = 12, Top = 96, Width = 80, Text = "Key:" };
            var cap = new CaptureBox { Left = 96, Top = 88, Width = 452, Height = 40 };
            var ln = new Label { Left = 12, Top = 142, Width = 80, Text = "What it does:" };
            var tn = new TextBox { Left = 96, Top = 138, Width = 452 };
            var ok = new RetroButton { Text = "Add", AutoSize = true, Primary = true, Left = 380, Top = 200 };
            var cancel = new RetroButton { Text = "Cancel", AutoSize = true, Left = 466, Top = 200 }; cancel.Click += (s, e) => Close();
            ok.Click += (s, e) =>
            {
                if (co.Text.Trim().Length == 0 || cap.Vk <= 0) { MessageBox.Show(this, "Pick the mod and press its key.", Text); return; }
                Entry = new KeyScan.ManualEntry { Owner = co.Text.Trim(), Vk = cap.Vk, Mods = cap.Mods, Note = tn.Text.Trim().Length > 0 ? tn.Text.Trim() : null };
                DialogResult = DialogResult.OK; Close();
            };
            Controls.AddRange(new Control[] { l, lo, co, lk, cap, ln, tn, ok, cancel });
            Dialogs.Dress(this, "keys", "Add a hard-coded key", "A fixed key a mod uses without a setting, so the Keys tab can show its clashes."); Theme.Apply(this); CancelButton = cancel;
        }
    }

    /// Changes one setting in a mod's file, wizard-style: the line as it is, suggested values (and any value you type),
    /// the line as it will be, a backup first.
    public class SettingWizard : Form
    {
        public string Written;
        public SettingWizard(ModBinding b, string title, string why, IList<KeyValuePair<string, string>> choices, string backupRoot)
        {
            Text = title; StartPosition = FormStartPosition.CenterParent; Font = Theme.UiFont; ClientSize = new Size(760, 420); MinimumSize = new Size(600, 380); MinimizeBox = false; Padding = new Padding(14);
            string oldLine; KeyScan.Preview(b, b.Raw, out oldLine);
            var head = new Label { Dock = DockStyle.Top, Height = 24, Font = Theme.UiBold, UseMnemonic = false, Text = b.Where + "   ·   " + b.Name + " = " + b.Raw };
            var whyL = new Label { Dock = DockStyle.Top, Height = 44, UseMnemonic = false, ForeColor = Theme.Muted, Text = why ?? "" };
            var l1 = new Label { Dock = DockStyle.Top, Height = 20, Text = "The line in the file:" };
            var tbOld = new TextBox { Dock = DockStyle.Top, ReadOnly = true, Font = Theme.Mono, Text = oldLine ?? "(couldn't read the line)" };
            var pick = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(0, 8, 0, 4) };
            var tbCustom = new TextBox { Width = 260, Font = Theme.Mono, Text = b.Raw };
            var rbs = new List<RadioButton>();
            var l2 = new Label { Dock = DockStyle.Top, Height = 20, Text = "After the change:" };
            var tbNew = new TextBox { Dock = DockStyle.Top, ReadOnly = true, Font = Theme.Mono };
            RadioButton rbCustom = null;
            Func<string> value = () => { for (int i = 0; i < rbs.Count; i++) if (rbs[i].Checked) return rbs[i] == rbCustom ? tbCustom.Text : choices[i].Key; return null; };
            Action upd = () => { string v = value(); string ol; tbNew.Text = v != null ? (KeyScan.Preview(b, v, out ol) ?? "(the file changed — rescan)") : ""; };
            for (int i = 0; i < choices.Count; i++)
            {
                var rb = new RadioButton { AutoSize = true, UseMnemonic = false, Text = choices[i].Key + (string.IsNullOrEmpty(choices[i].Value) ? "" : "   — " + choices[i].Value), Checked = i == 0 };
                rb.CheckedChanged += (s, e) => upd(); rbs.Add(rb); pick.Controls.Add(rb);
            }
            var crow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            rbCustom = new RadioButton { AutoSize = true, Text = "Another value:", Margin = new Padding(3, 5, 6, 0) };
            rbCustom.CheckedChanged += (s, e) => upd(); tbCustom.TextChanged += (s, e) => { rbCustom.Checked = true; upd(); };
            crow.Controls.Add(rbCustom); crow.Controls.Add(tbCustom); rbs.Add(rbCustom); choices = choices.Concat(new[] { new KeyValuePair<string, string>("", "") }).ToList();
            pick.Controls.Add(crow);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
            var cancel = new RetroButton { Text = "Cancel", AutoSize = true }; cancel.Click += (s, e) => Close();
            var ok = new RetroButton { Text = "Change it", AutoSize = true, Primary = true, Margin = new Padding(0, 0, 8, 0) };
            ok.Click += (s, e) =>
            {
                string v = value(); if (v == null || v == b.Raw) { Close(); return; }
                var err = KeyScan.Rewrite(b, v, backupRoot);
                if (err != null) { MessageBox.Show(this, "Not changed: " + err + ".", Text); return; }
                Written = v; DialogResult = DialogResult.OK; Close();
            };
            var note = new Label { AutoSize = false, Width = 480, Height = 30, ForeColor = Theme.Muted, Text = "A copy of the file goes to SageData\\ini-backups first. Takes effect the next time the game starts." };
            bar.Controls.AddRange(new Control[] { cancel, ok, note });
            foreach (var c in new Control[] { tbNew, l2, pick, tbOld, l1, whyL, head }) Controls.Add(c);
            Controls.Add(bar);
            Dialogs.Dress(this, "keys", "Change a setting", "Sage changes this one line of the file, with a backup first."); Theme.Apply(this); CancelButton = cancel;
            upd();
        }
    }
}
