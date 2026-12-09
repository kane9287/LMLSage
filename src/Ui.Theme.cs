using System.Collections.Generic;
using System.Linq;
// Skins: Retro Dark (Windows 7 Classic, default) · Aero Dark (Windows 7) · Flat Dark · LML Dark.Blue (matches LML's MahApps.Metro manager)
//        · Frontier (saddle leather) · Underground (hackscene / cracktro) · High Contrast. Each skin is a drawing style plus a palette.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LmlSage
{
    public enum SkinStyle { Classic, Aero, Flat, Metro }

    public class SkinDef { public string Name, Flavor = ""; public SkinStyle Style; public Action Palette; }

    public static class Theme
    {
        public static readonly List<SkinDef> Skins = new List<SkinDef>
        {
            new SkinDef { Name = "Retro Dark (Windows 7 Classic)", Style = SkinStyle.Classic },
            new SkinDef { Name = "Aero Dark (Windows 7)", Style = SkinStyle.Aero },
            new SkinDef { Name = "Flat Dark", Style = SkinStyle.Flat },
            new SkinDef { Name = "LML Dark.Blue (like Lenny's Mod Manager)", Style = SkinStyle.Metro },
            new SkinDef { Name = "Frontier (saddle leather)", Style = SkinStyle.Classic, Flavor = "western", Palette = () =>
            {
                Face = C(58, 44, 34); Hilite = C(132, 104, 78); Light = C(88, 68, 52); Shadow = C(34, 25, 19); DkShadow = C(14, 10, 8);
                Bg = Face; Panel = C(33, 26, 21); Panel2 = C(44, 35, 28); RowAlt = C(38, 30, 24); Line = C(92, 72, 54);
                Text = C(236, 224, 200); Muted = C(176, 156, 126); Accent = C(222, 172, 92); Sel = C(122, 40, 32);
                CaptionA = C(92, 24, 18); CaptionB = C(170, 112, 52); Good = C(150, 196, 110); Bad = C(240, 110, 90);
                Title = new Font("Georgia", 12f, FontStyle.Bold); Mono = new Font("Courier New", 9f);
                Sev = new[] { C(160, 146, 124), C(120, 170, 210), C(226, 186, 80), C(236, 140, 64), C(238, 84, 70) };
            } },
            new SkinDef { Name = "Underground (hackscene)", Style = SkinStyle.Flat, Flavor = "hack", Palette = () =>
            {
                Bg = C(3, 5, 4); Face = C(5, 9, 6); Panel = C(7, 12, 9); Panel2 = C(12, 22, 15); RowAlt = C(9, 16, 11); Line = C(26, 92, 48);
                Text = C(160, 255, 178); Muted = C(76, 158, 98); Accent = C(255, 46, 196); Sel = C(0, 86, 52);
                Hilite = Line; Light = Line; Shadow = Bg; DkShadow = Bg; Good = C(90, 255, 140); Bad = C(255, 70, 120);
                CaptionA = C(255, 0, 170); CaptionB = C(0, 220, 255);
                UiFont = new Font("Consolas", 9.5f); UiBold = new Font("Consolas", 9.5f, FontStyle.Bold); Mono = new Font("Consolas", 9f);
                Title = new Font("Consolas", 12f, FontStyle.Bold); TabFont = UiFont;
                Sev = new[] { C(90, 150, 110), C(0, 220, 255), C(255, 236, 0), C(255, 140, 0), C(255, 40, 120) };
            } },
            new SkinDef { Name = "High Contrast", Style = SkinStyle.Flat, Flavor = "contrast", Palette = () =>
            {
                Bg = C(0, 0, 0); Face = C(0, 0, 0); Panel = C(0, 0, 0); Panel2 = C(16, 16, 16); RowAlt = C(10, 10, 10); Line = C(200, 200, 200);
                Text = C(255, 255, 255); Muted = C(215, 215, 215); Accent = C(255, 255, 0); Sel = C(26, 60, 170);
                Hilite = Line; Light = Line; Shadow = C(90, 90, 90); DkShadow = Bg; Good = C(60, 255, 60); Bad = C(255, 90, 90);
                UiFont = new Font("Segoe UI", 10f); UiBold = new Font("Segoe UI", 10f, FontStyle.Bold); Title = new Font("Segoe UI", 13f, FontStyle.Bold); TabFont = UiBold;
                Sev = new[] { C(220, 220, 220), C(0, 230, 255), C(255, 255, 0), C(255, 160, 0), C(255, 70, 70) };
            } },
        };
        public static string[] SkinNames { get { return Skins.Select(k => k.Name).ToArray(); } }
        public static SkinStyle Style = SkinStyle.Classic;
        public static int SkinIndex;
        public static string SkinName { get { return Skins[SkinIndex].Name; } }
        public static string Flavor { get { return Skins[SkinIndex].Flavor; } }
        /// The "Sage" box in the toolbar is a filled caption (Windows-Classic style) in these skins.
        public static bool CaptionBox { get { return Style == SkinStyle.Classic || Flavor == "hack"; } }

        public static Color Face, Hilite, Light, Shadow, DkShadow, Bg, Panel, Panel2, RowAlt, Line, Text, Muted, Accent, Good, Bad, Sel, CaptionA, CaptionB;
        public static Color[] Sev;
        public static bool Compact;   // tighter list rows (Settings → Look)
        public static Font UiFont, UiBold, Mono, Title, TabFont;

        static Theme() { SetSkin(SkinNames[0]); }

        public static void SetSkin(string name)
        {
            var names = SkinNames;
            int i = Array.FindIndex(names, n => n.Equals(name ?? "", StringComparison.OrdinalIgnoreCase) || n.StartsWith((name ?? "") + " ", StringComparison.OrdinalIgnoreCase));
            SkinIndex = Math.Max(0, i); Style = Skins[SkinIndex].Style;
            UiFont = new Font("Segoe UI", 9f); UiBold = new Font("Segoe UI", 9f, FontStyle.Bold); Mono = new Font("Consolas", 9f); Title = new Font("Segoe UI", 12f); TabFont = UiFont;
            Good = Color.FromArgb(120, 210, 140); Bad = Color.FromArgb(255, 122, 116);
            Sev = new[] { Color.FromArgb(140, 148, 160), Color.FromArgb(100, 165, 250), Color.FromArgb(236, 190, 60), Color.FromArgb(255, 145, 70), Color.FromArgb(255, 86, 94) };
            CaptionA = Color.FromArgb(10, 36, 106); CaptionB = Color.FromArgb(58, 110, 165);
            switch (Style)
            {
                case SkinStyle.Classic:
                    Face = C(56, 56, 58); Hilite = C(118, 118, 122); Light = C(82, 82, 86); Shadow = C(32, 32, 34); DkShadow = C(8, 8, 10);
                    Bg = Face; Panel = C(28, 28, 30); Panel2 = C(36, 36, 39); RowAlt = C(33, 33, 36); Line = C(70, 70, 74);
                    Text = C(232, 232, 232); Muted = C(160, 160, 164); Accent = C(128, 170, 255); Sel = C(28, 60, 140);
                    Mono = new Font("Lucida Console", 8.5f); Title = new Font("Segoe UI", 11f, FontStyle.Bold);
                    break;
                case SkinStyle.Aero:
                    Bg = C(17, 22, 30); Panel = C(24, 30, 41); Panel2 = C(33, 41, 55); RowAlt = C(27, 34, 46); Line = C(52, 63, 82); Face = Panel;
                    Text = C(226, 232, 240); Muted = C(138, 152, 172); Accent = C(94, 177, 240); Sel = C(48, 92, 138);
                    Hilite = C(90, 104, 128); Light = C(60, 72, 92); Shadow = C(14, 18, 26); DkShadow = C(8, 10, 14);
                    break;
                case SkinStyle.Flat:
                    Bg = C(22, 25, 31); Panel = C(29, 33, 41); Panel2 = C(36, 41, 51); RowAlt = C(32, 36, 45); Line = C(48, 55, 67); Face = Panel;
                    Text = C(222, 227, 234); Muted = C(139, 149, 165); Accent = C(214, 160, 76); Sel = C(58, 66, 82);
                    Hilite = Line; Light = Line; Shadow = Bg; DkShadow = Bg;
                    break;
                case SkinStyle.Metro:   // MahApps.Metro BaseDark + Blue accent (#119EDA), as used by LML's ModManager.UI
                    Bg = C(37, 37, 37); Face = Bg; Panel = C(37, 37, 37); Panel2 = C(51, 51, 51); RowAlt = C(43, 43, 43); Line = C(83, 83, 83);
                    Text = C(255, 255, 255); Muted = C(157, 157, 157); Accent = C(17, 158, 218); Sel = C(17, 158, 218);
                    Hilite = Line; Light = Line; Shadow = C(30, 30, 30); DkShadow = C(20, 20, 20);
                    Title = new Font("Segoe UI Light", 15f); TabFont = new Font("Segoe UI Light", 12.5f);
                    Sev = new[] { Color.FromArgb(157, 157, 157), Color.FromArgb(17, 158, 218), Color.FromArgb(240, 163, 10), Color.FromArgb(250, 104, 0), Color.FromArgb(229, 20, 0) };
                    break;
            }
            if (Skins[SkinIndex].Palette != null) Skins[SkinIndex].Palette();
        }

        // ---------------------------------------------------------------- live skin switching
        static readonly string[] BackRoles = { "Panel", "Panel2", "Face", "Bg", "RowAlt", "Sel", "Line", "CaptionA", "CaptionB", "Text", "Muted", "Accent", "Good", "Bad", "Hilite", "Light", "Shadow", "DkShadow" };
        static readonly string[] ForeRoles = { "Text", "Muted", "Accent", "Good", "Bad", "Line", "Panel", "Panel2", "Face", "Bg", "Sel", "Hilite", "Light", "Shadow", "DkShadow", "RowAlt" };
        static readonly string[] FontRoles = { "UiFont", "UiBold", "Mono", "Title", "TabFont" };

        /// The current palette and fonts by role, for remapping controls built under another skin.
        public static Dictionary<string, object> Snapshot()
        {
            var d = new Dictionary<string, object>();
            foreach (var f in typeof(Theme).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                if (f.FieldType == typeof(Color) || f.FieldType == typeof(Font)) d[f.Name] = f.GetValue(null);
            var sev = Sev; for (int i = 0; i < sev.Length; i++) d["Sev" + i] = sev[i];
            return d;
        }

        static Color Map(Color c, Dictionary<string, object> from, Dictionary<string, object> to, string[] roles)
        {
            if (c.IsEmpty || c.A == 0) return c;
            int argb = c.ToArgb();
            foreach (var r in roles) { object o; if (from.TryGetValue(r, out o) && ((Color)o).ToArgb() == argb) return (Color)to[r]; }
            for (int i = 0; i < 5; i++) if (((Color)from["Sev" + i]).ToArgb() == argb) return (Color)to["Sev" + i];
            return c;
        }

        static Font MapFont(Font f, Dictionary<string, object> from, Dictionary<string, object> to)
        {
            if (f == null) return null;
            foreach (var r in FontRoles) { var o = from[r] as Font; if (o != null && (ReferenceEquals(o, f) || (o.Name == f.Name && o.Size == f.Size && o.Style == f.Style))) return (Font)to[r]; }
            return f;
        }

        /// Re-colours a control tree built under the previous skin: every colour and font that came from a palette role
        /// takes the new skin's value; owner-drawn parts read the palette when they paint.
        public static void Remap(Control c, Dictionary<string, object> from, Dictionary<string, object> to)
        {
            try
            {
                if (c is Form) c.BackColor = Bg;
                else if (!(c is InfoBar)) c.BackColor = Map(c.BackColor, from, to, BackRoles);
                c.ForeColor = Map(c.ForeColor, from, to, ForeRoles);
                if (c.Font != null && c.Parent != null && ReferenceEquals(c.Font, c.Parent.Font)) { } else { var nf = MapFont(c.Font, from, to); if (!ReferenceEquals(nf, c.Font)) c.Font = nf; }
                var bt = c as Button; if (bt != null && !(c is RetroButton)) bt.FlatAppearance.BorderColor = Line;
                var rb = c as RetroButton; if (rb != null) rb.Font = Metro ? UiBold : UiFont;
                var ll = c as LinkLabel; if (ll != null) ll.LinkColor = Accent;
                var ib = c as InfoBar; if (ib != null) { ib.BackColor = Metro ? Color.FromArgb(240, 163, 10) : Color.FromArgb(74, 66, 36); ib.Msg.ForeColor = Metro ? Color.Black : Color.FromArgb(250, 240, 200); }
                var tabs = c as DarkTabs; if (tabs != null) tabs.Restyle();
                var lv = c as ListView;
                if (lv != null)
                {
                    if (lv.OwnerDraw) lv.SmallImageList = new ImageList { ImageSize = new Size(1, Metro ? 26 : 22) };
                    foreach (ListViewItem it in lv.Items)
                    {
                        it.BackColor = Map(it.BackColor, from, to, BackRoles); it.ForeColor = Map(it.ForeColor, from, to, ForeRoles);
                        if (it.Font != null) it.Font = MapFont(it.Font, from, to);
                        foreach (ListViewItem.ListViewSubItem si in it.SubItems) { si.BackColor = Map(si.BackColor, from, to, BackRoles); si.ForeColor = Map(si.ForeColor, from, to, ForeRoles); }
                    }
                }
                var rt = c as RichTextBox; if (rt != null) RemapRtf(rt, from, to);
                var ts = c as ToolStrip; if (ts != null) { ts.Renderer = Renderer(); foreach (ToolStripItem i in ts.Items) RemapItem(i, from, to); }
                if (c.ContextMenuStrip != null) { c.ContextMenuStrip.Renderer = Renderer(); foreach (ToolStripItem i in c.ContextMenuStrip.Items) RemapItem(i, from, to); }
                foreach (Control k in c.Controls) Remap(k, from, to);
                var f = c as Form; if (f != null) TitleBarNow(f);
                c.Invalidate();
            }
            catch { }
        }

        static void RemapItem(ToolStripItem i, Dictionary<string, object> from, Dictionary<string, object> to)
        {
            i.ForeColor = Map(i.ForeColor, from, to, ForeRoles); i.BackColor = Map(i.BackColor, from, to, BackRoles);
            var nf = MapFont(i.Font, from, to); if (!ReferenceEquals(nf, i.Font)) i.Font = nf;
            var dd = i as ToolStripDropDownItem;
            if (dd != null) { dd.DropDown.Renderer = Renderer(); dd.DropDown.BackColor = Map(dd.DropDown.BackColor, from, to, BackRoles); foreach (ToolStripItem k in dd.DropDownItems) RemapItem(k, from, to); }
        }

        /// Rewrites the colour table of a rich text box, so text coloured by role follows the new skin.
        static void RemapRtf(RichTextBox rt, Dictionary<string, object> from, Dictionary<string, object> to)
        {
            try
            {
                string rtf = rt.Rtf; int a = rtf.IndexOf("{\\colortbl"); if (a < 0) return;
                int b = rtf.IndexOf('}', a); if (b < 0) return;
                string tbl = rtf.Substring(a, b - a);
                string nt = System.Text.RegularExpressions.Regex.Replace(tbl, @"\\red(\d+)\\green(\d+)\\blue(\d+)", m =>
                {
                    var c = Map(Color.FromArgb(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)), from, to, ForeRoles);
                    return "\\red" + c.R + "\\green" + c.G + "\\blue" + c.B;
                });
                if (nt != tbl) { int ss = rt.SelectionStart; rt.Rtf = rtf.Substring(0, a) + nt + rtf.Substring(b); rt.SelectionStart = ss; }
            }
            catch { }
        }

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        public static bool Metro { get { return Style == SkinStyle.Metro; } }
        public static string Caps(string s) { return Metro ? (s ?? "").ToUpperInvariant() : s; }

        static bool IsWin { get { return Environment.OSVersion.Platform == PlatformID.Win32NT; } }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        /// Dark title bar; the LML skin also colours the caption with the Metro accent (Windows 11).
        public static void DarkTitleBar(Form f)
        {
            if (!IsWin) return;
            f.HandleCreated += (s, e) => TitleBarNow(f);
        }
        /// Dark caption; LML and Underground colour it (Windows 11), the other skins reset it to the system default.
        public static void TitleBarNow(Form f)
        {
            if (!IsWin || !f.IsHandleCreated) return;
            try
            {
                int on = 1; if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                bool tint = Metro || Flavor == "hack";
                Color capC = Metro ? Accent : Bg;
                int cap = tint ? capC.R | (capC.G << 8) | (capC.B << 16) : unchecked((int)0xFFFFFFFF);
                int txt = tint ? (Metro ? 0xFFFFFF : Text.R | (Text.G << 8) | (Text.B << 16)) : unchecked((int)0xFFFFFFFF);
                DwmSetWindowAttribute(f.Handle, 35, ref cap, 4); DwmSetWindowAttribute(f.Handle, 36, ref txt, 4);
            }
            catch { }
        }
        public static void DarkScroll(Control c)
        {
            if (!IsWin) return;
            c.HandleCreated += (s, e) => { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } };
        }

        // ---------------------------------------------------------------- primitives
        static void Edge(Graphics g, Rectangle r, Color tl, Color br)
        {
            using (var p = new Pen(tl)) { g.DrawLine(p, r.Left, r.Bottom - 1, r.Left, r.Top); g.DrawLine(p, r.Left, r.Top, r.Right - 1, r.Top); }
            using (var p = new Pen(br)) { g.DrawLine(p, r.Right - 1, r.Top, r.Right - 1, r.Bottom - 1); g.DrawLine(p, r.Right - 1, r.Bottom - 1, r.Left, r.Bottom - 1); }
        }
        public static void Raised(Graphics g, Rectangle r) { Edge(g, r, Hilite, DkShadow); Edge(g, Rectangle.Inflate(r, -1, -1), Light, Shadow); }
        public static void Sunken(Graphics g, Rectangle r) { Edge(g, r, Shadow, Hilite); Edge(g, Rectangle.Inflate(r, -1, -1), DkShadow, Light); }
        public static void Thin(Graphics g, Rectangle r, bool sunken) { if (sunken) Edge(g, r, Shadow, Hilite); else Edge(g, r, Hilite, Shadow); }
        public static void Frame(Graphics g, Rectangle r, Color c) { using (var p = new Pen(c)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1); }
        public static void Etch(Graphics g, int x1, int y, int x2) { using (var p = new Pen(Shadow)) g.DrawLine(p, x1, y, x2, y); using (var p = new Pen(Light)) g.DrawLine(p, x1, y + 1, x2, y + 1); }
        public static void Caption(Graphics g, Rectangle r)
        {
            if (r.Width < 2 || r.Height < 2) return;
            using (var b = new LinearGradientBrush(new Rectangle(r.X - 1, r.Y, r.Width + 2, r.Height), CaptionA, CaptionB, 0f)) g.FillRectangle(b, r);
        }
        public static GraphicsPath Round(Rectangle r, int rad)
        {
            var p = new GraphicsPath(); int d = rad * 2;
            if (rad <= 0 || r.Width < d || r.Height < d) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
            return p;
        }
        public static void Gloss(Graphics g, Rectangle r, Color top, Color bottom, int radius, Color border, int glossAlpha = 38)
        {
            if (r.Width <= 1 || r.Height <= 1) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(r, radius))
            {
                using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), top, bottom, 90f)) g.FillPath(b, path);
                var half = new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, Math.Max(1, r.Height / 2 - 1));
                using (var hp = Round(half, Math.Max(0, radius - 1)))
                using (var b = new LinearGradientBrush(new Rectangle(half.X, half.Y - 1, half.Width, half.Height + 2), Color.FromArgb(glossAlpha, 255, 255, 255), Color.FromArgb(glossAlpha / 4, 255, 255, 255), 90f)) g.FillPath(b, hp);
                using (var p = new Pen(border)) g.DrawPath(p, path);
            }
            g.SmoothingMode = SmoothingMode.Default;
        }
        public static void Selection(Graphics g, Rectangle r, bool focused)
        {
            switch (Style)
            {
                case SkinStyle.Aero:
                    Gloss(g, Rectangle.Inflate(r, -1, 0), focused ? C(70, 126, 182) : C(58, 80, 108), focused ? C(40, 86, 136) : C(44, 60, 82), 3, focused ? C(118, 176, 228) : C(86, 110, 140), 30); break;
                case SkinStyle.Metro:
                    using (var b = new SolidBrush(focused ? Sel : C(70, 70, 70))) g.FillRectangle(b, r); break;
                case SkinStyle.Flat:
                    using (var b = new SolidBrush(focused ? Sel : C(44, 50, 62))) g.FillRectangle(b, r);
                    if (focused) using (var b = new SolidBrush(Accent)) g.FillRectangle(b, r.X, r.Y, 3, r.Height); break;
                default:
                    using (var b = new SolidBrush(focused ? Sel : C(62, 62, 68))) g.FillRectangle(b, r); break;
            }
        }
        public static void FocusDots(Graphics g, Rectangle r)
        {
            if (Style != SkinStyle.Classic) return;
            using (var p = new Pen(C(200, 200, 210)) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        public static void Apply(Control root)
        {
            if (root is Form && !(root is MainForm)) Dialogs.EscapeCloses((Form)root);
            foreach (Control c in root.Controls) Apply(c);
            if (root is TextBoxBase) { root.BackColor = Panel2; root.ForeColor = Text; ((TextBoxBase)root).BorderStyle = BorderStyle.FixedSingle; DarkScroll(root); }
            else if (root is ListView || root is ListBox) { root.BackColor = Panel; root.ForeColor = Text; DarkScroll(root); }
            else if (root is ComboBox) { root.BackColor = Panel2; root.ForeColor = Text; ((ComboBox)root).FlatStyle = FlatStyle.Flat; }
            else if (root is RetroButton) { }
            else if (root is Button) { var b = (Button)root; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Line; b.BackColor = Face; b.ForeColor = Text; b.UseVisualStyleBackColor = false; }
            else if (root is CheckBox || root is Label || root is LinkLabel) { root.ForeColor = Text; }
            else if (root is TabPage || root is Panel || root is SplitContainer || root is SplitterPanel || root is FlowLayoutPanel || root is TableLayoutPanel || root is UserControl || root is Form) { if (!(root is Well) && !(root is InfoBar)) root.BackColor = root is Form ? Bg : Face; root.ForeColor = Text; }
            var ll = root as LinkLabel; if (ll != null) { ll.LinkColor = Accent; ll.ActiveLinkColor = Color.White; }
            var f = root as Form; if (f != null) { var ic = AppIcon; if (ic != null) try { f.Icon = ic; } catch { } DarkTitleBar(f); }
        }

        static Icon appIcon; static bool appIconTried;
        /// The Sage owl icon (embedded), for every window's title bar and taskbar button.
        public static Icon AppIcon
        {
            get
            {
                if (!appIconTried)
                {
                    appIconTried = true;
                    try { using (var st = typeof(Theme).Assembly.GetManifestResourceStream("sage.ico")) if (st != null) appIcon = new Icon(st); } catch { }
                    if (appIcon == null) try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
                }
                return appIcon;
            }
        }

        /// Hosts a list/text box in a well: sunken 3D (Classic) or a 1-px frame (other skins).
        public static Control Sunk(Control c)
        {
            var w = new Well { Dock = c.Dock, Height = c.Dock == DockStyle.Fill ? c.Height : c.Height + 4 };
            c.Dock = DockStyle.Fill; w.Controls.Add(c);
            return w;
        }

        /// Optional custom cell painter: return true when the cell was fully drawn.
        public delegate bool CellPainter(Graphics g, ListViewItem item, int column, Rectangle cell, bool selected);

        /// Owner-drawn list that is robust against Windows' partial repaints (hover, tooltips, scrolling):
        /// every paint path draws complete cells, the last column fills the width (no white header strip),
        /// rows are taller, hover is highlighted and painting is double-buffered.
        public static void DarkList(ListView lv, CellPainter custom = null)
        {
            lv.OwnerDraw = true;
            lv.BackColor = Panel; lv.ForeColor = Text; lv.BorderStyle = BorderStyle.None;
            lv.Font = UiFont; lv.FullRowSelect = true; lv.HideSelection = false;
            try { typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(lv, true, null); } catch { }
            lv.SmallImageList = new ImageList { ImageSize = new Size(1, Compact ? 18 : Metro ? 26 : 22) };   // row height
            DarkScroll(lv);
            int hot = -1; bool sizing = false;

            Action fill = () =>
            {
                if (sizing || lv.View != View.Details || lv.Columns.Count == 0 || !lv.IsHandleCreated) return;
                sizing = true;
                try
                {
                    int used = 0; for (int i = 0; i < lv.Columns.Count - 1; i++) used += lv.Columns[i].Width;
                    int w = lv.ClientSize.Width - used; var last = lv.Columns[lv.Columns.Count - 1];
                    int min = (int)(last.Tag is int ? (int)last.Tag : 0); if (!(last.Tag is int)) last.Tag = min = last.Width;
                    last.Width = Math.Max(min, w);
                }
                finally { sizing = false; }
            };
            lv.Resize += (s, e) => fill();
            lv.HandleCreated += (s, e) => fill();
            lv.ColumnWidthChanged += (s, e) => { if (!sizing && e.ColumnIndex < lv.Columns.Count - 1) fill(); };

            lv.DrawColumnHeader += (s, e) =>
            {
                var r = e.Bounds; var g = e.Graphics;
                Color tc = Text;
                switch (Style)
                {
                    case SkinStyle.Classic:
                        using (var b = new SolidBrush(Face)) g.FillRectangle(b, r);
                        using (var p = new Pen(Shadow)) { g.DrawLine(p, r.Right - 1, r.Top + 3, r.Right - 1, r.Bottom - 4); g.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1); }
                        using (var p = new Pen(Light)) g.DrawLine(p, r.Right, r.Top + 3, r.Right, r.Bottom - 4);
                        break;
                    case SkinStyle.Aero:
                        using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), C(58, 70, 90), C(34, 42, 56), 90f)) g.FillRectangle(b, r);
                        using (var p = new Pen(C(70, 84, 106))) g.DrawLine(p, r.Right - 1, r.Top + 4, r.Right - 1, r.Bottom - 5);
                        tc = C(200, 212, 228); break;
                    case SkinStyle.Flat:
                        using (var b = new SolidBrush(Panel2)) g.FillRectangle(b, r);
                        using (var p = new Pen(Line)) g.DrawLine(p, r.Right - 1, r.Top + 4, r.Right - 1, r.Bottom - 4);
                        tc = Muted; break;
                    case SkinStyle.Metro:
                        using (var b = new SolidBrush(Bg)) g.FillRectangle(b, r);
                        using (var p = new Pen(Line)) g.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
                        tc = Muted; break;
                }
                var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
                TextRenderer.DrawText(g, Caps(e.Header.Text), Style == SkinStyle.Classic ? UiFont : UiBold, Rectangle.Inflate(r, -6, 0), tc, flags);
            };

            Action<Graphics, ListViewItem, int, Rectangle> cell = (g, item, col, r) =>
            {
                bool sel = item.Selected, foc = lv.Focused, isHot = item.Index == hot && !sel;
                Color bg = item.BackColor;
                if (bg == Panel || bg.IsEmpty || bg == lv.BackColor) bg = item.Index % 2 == 1 ? RowAlt : Panel;
                if (isHot) bg = Blend(bg, Sel, 0.22f);
                using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
                if (sel) CellSelection(g, r, foc, col == 0, col == lv.Columns.Count - 1);
                if (custom != null && custom(g, item, col, r, sel && foc)) return;
                int x = r.X + 6;
                if (col == 0 && lv.CheckBoxes)
                {
                    var cb = new Rectangle(r.X + 5, r.Y + (r.Height - 13) / 2, 13, 13);
                    if (Style == SkinStyle.Classic) { using (var b = new SolidBrush(Panel2)) g.FillRectangle(b, cb); Sunken(g, cb); }
                    else if (Style == SkinStyle.Aero) Gloss(g, cb, C(70, 82, 102), C(40, 48, 62), 2, C(110, 130, 160), 40);
                    else { using (var b = new SolidBrush(item.Checked && Metro ? Accent : Panel2)) g.FillRectangle(b, cb); Frame(g, cb, Metro && item.Checked ? Accent : Muted); }
                    if (item.Checked)
                        using (var p = new Pen(Metro ? Color.White : (Style == SkinStyle.Aero ? Accent : Text), 2f)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.DrawLines(p, new[] { new Point(cb.X + 3, cb.Y + 6), new Point(cb.X + 5, cb.Y + 9), new Point(cb.X + 10, cb.Y + 3) }); g.SmoothingMode = SmoothingMode.Default; }
                    x = cb.Right + 6;
                }
                if (col >= item.SubItems.Count) return;
                var si = item.SubItems[col];
                var color = item.UseItemStyleForSubItems ? item.ForeColor : si.ForeColor;
                if (sel && foc) color = (color == Text || color == lv.ForeColor || item.UseItemStyleForSubItems) ? Color.White : Blend(color, Color.White, 0.55f);
                var font = item.UseItemStyleForSubItems ? (item.Font ?? UiFont) : (si.Font ?? UiFont);
                var align = lv.Columns[col].TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
                TextRenderer.DrawText(g, si.Text, font, new Rectangle(x, r.Y, Math.Max(0, r.Right - x - 5), r.Height), color, align | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            };
            Func<ListViewItem, int, Rectangle> cellRect = (item, col) =>
            {
                var rb = item.Bounds;   // full row
                int x = rb.X; for (int i = 0; i < col; i++) x += lv.Columns[i].Width;
                return new Rectangle(x, rb.Y, lv.Columns[col].Width, rb.Height);
            };

            // Paint the whole row from DrawItem (Windows sometimes raises only this event, e.g. on hover) …
            lv.DrawItem += (s, e) =>
            {
                if (lv.View != View.Details) { e.DrawDefault = true; return; }
                e.DrawDefault = false;
                for (int c = 0; c < lv.Columns.Count; c++) cell(e.Graphics, e.Item, c, cellRect(e.Item, c));
                var rb = e.Item.Bounds; int right = rb.X; foreach (ColumnHeader ch in lv.Columns) right += ch.Width;
                if (right < lv.ClientSize.Width) using (var b = new SolidBrush(lv.BackColor)) e.Graphics.FillRectangle(b, right, rb.Y, lv.ClientSize.Width - right, rb.Height);
                if (e.Item.Focused && lv.Focused && Style == SkinStyle.Classic) FocusDots(e.Graphics, new Rectangle(rb.X, rb.Y, Math.Min(right, lv.ClientSize.Width) - rb.X, rb.Height));
            };
            // … and complete cells from DrawSubItem (sometimes raised alone for a single cell).
            lv.DrawSubItem += (s, e) => { e.DrawDefault = false; cell(e.Graphics, e.Item, e.ColumnIndex, e.Bounds.Width > 0 && e.ColumnIndex > 0 ? e.Bounds : cellRect(e.Item, e.ColumnIndex)); };

            lv.MouseMove += (s, e) =>
            {
                var it = lv.GetItemAt(e.X, e.Y); int idx = it != null ? it.Index : -1;
                if (idx == hot) return;
                int old = hot; hot = idx;
                if (old >= 0 && old < lv.Items.Count) lv.Invalidate(lv.Items[old].Bounds);
                if (it != null) lv.Invalidate(it.Bounds);
            };
            lv.MouseLeave += (s, e) => { int old = hot; hot = -1; if (old >= 0 && old < lv.Items.Count) lv.Invalidate(lv.Items[old].Bounds); };
            lv.MouseClick += (s, e) =>
            {
                if (!lv.CheckBoxes) return;
                var hit = lv.HitTest(e.Location);
                if (hit.Item != null && e.X < hit.Item.Bounds.X + 24) hit.Item.Checked = !hit.Item.Checked;
            };
            lv.ItemChecked += (s, e) => lv.Invalidate(e.Item.Bounds);
            lv.GotFocus += (s, e) => lv.Invalidate(); lv.LostFocus += (s, e) => lv.Invalidate();
        }

        /// Selection painted per cell (so partial repaints match), rounded ends only on the first/last cell.
        static void CellSelection(Graphics g, Rectangle r, bool focused, bool first, bool last)
        {
            switch (Style)
            {
                case SkinStyle.Aero:
                    var top = focused ? C(70, 126, 182) : C(58, 80, 108); var bot = focused ? C(40, 86, 136) : C(44, 60, 82);
                    using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), top, bot, 90f)) g.FillRectangle(b, r);
                    using (var b = new SolidBrush(Color.FromArgb(28, 255, 255, 255))) g.FillRectangle(b, r.X, r.Y, r.Width, r.Height / 2);
                    using (var p = new Pen(focused ? C(118, 176, 228) : C(86, 110, 140))) { g.DrawLine(p, r.Left, r.Top, r.Right, r.Top); g.DrawLine(p, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1); if (first) g.DrawLine(p, r.Left, r.Top, r.Left, r.Bottom - 1); if (last) g.DrawLine(p, r.Right - 1, r.Top, r.Right - 1, r.Bottom - 1); }
                    break;
                case SkinStyle.Flat:
                    using (var b = new SolidBrush(focused ? Sel : C(44, 50, 62))) g.FillRectangle(b, r);
                    if (first && focused) using (var b = new SolidBrush(Accent)) g.FillRectangle(b, r.X, r.Y, 3, r.Height);
                    break;
                case SkinStyle.Metro:
                    using (var b = new SolidBrush(focused ? Sel : C(70, 70, 70))) g.FillRectangle(b, r); break;
                default:
                    using (var b = new SolidBrush(focused ? Sel : C(62, 62, 68))) g.FillRectangle(b, r); break;
            }
        }

        /// Small rounded badge (severity, status).
        public static void Badge(Graphics g, Rectangle cell, string text, Color color, bool onSelection)
        {
            var sz = TextRenderer.MeasureText(text, UiBold);
            var r = new Rectangle(cell.X + 6, cell.Y + (cell.Height - 16) / 2, Math.Min(cell.Width - 10, sz.Width + 6), 16);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(r, Style == SkinStyle.Classic || Metro ? 2 : 7))
            using (var b = new SolidBrush(Color.FromArgb(onSelection ? 255 : 230, color))) g.FillPath(b, path);
            g.SmoothingMode = SmoothingMode.Default;
            TextRenderer.DrawText(g, text, UiBold, r, Color.FromArgb(20, 20, 22), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        static Image owl;
        /// The owl mark (embedded resource), light ink for dark backgrounds.
        public static Image Owl
        {
            get
            {
                if (owl == null) try { using (var st = typeof(Theme).Assembly.GetManifestResourceStream("owl_mark.png")) if (st != null) owl = new Bitmap(Image.FromStream(st)); } catch { }
                return owl;
            }
        }

        static readonly Dictionary<string, Image> owlArt = new Dictionary<string, Image>();
        /// Themed owl variants (doctor, details, conflicts, graphics, advisor, activity, troubleshoot, backups, settings).
        public static Image OwlArt(string theme)
        {
            Image im;
            if (owlArt.TryGetValue(theme, out im)) return im;
            try { using (var st = typeof(Theme).Assembly.GetManifestResourceStream("owl_" + theme + ".png")) if (st != null) im = new Bitmap(Image.FromStream(st)); } catch { }
            owlArt[theme] = im; return im;
        }

        public static Color Blend(Color a, Color b, float t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }

        public static ToolStripRenderer Renderer() { return new SkinRenderer(); }

        class SkinRenderer : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                var r = e.AffectedBounds; var g = e.Graphics;
                bool dd = e.ToolStrip is ToolStripDropDown, status = e.ToolStrip is StatusStrip;
                if (Style == SkinStyle.Aero && !dd)
                {
                    var top = status ? C(44, 54, 72) : C(62, 78, 104); var bot = status ? C(24, 30, 41) : C(22, 29, 40);
                    using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), top, bot, 90f)) g.FillRectangle(b, r);
                    if (!status) using (var b = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height / 2 + 2), Color.FromArgb(34, 255, 255, 255), Color.FromArgb(6, 255, 255, 255), 90f)) g.FillRectangle(b, r.X, r.Y, r.Width, r.Height / 2);
                    return;
                }
                Color c = Style == SkinStyle.Classic ? Face : Style == SkinStyle.Metro ? (status ? Accent : Bg) : (dd ? Panel : (status ? Panel2 : Panel));
                if (dd && Style == SkinStyle.Metro) c = C(37, 37, 37);
                using (var b = new SolidBrush(c)) g.FillRectangle(b, r);
            }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                var r = new Rectangle(0, 0, e.ToolStrip.Width, e.ToolStrip.Height); var g = e.Graphics;
                if (e.ToolStrip is ToolStripDropDown) { if (Style == SkinStyle.Classic) Raised(g, r); else Frame(g, r, Style == SkinStyle.Metro ? Line : C(80, 96, 122)); return; }
                if (Style == SkinStyle.Classic) { if (e.ToolStrip is StatusStrip) Etch(g, 0, 0, r.Width); else Etch(g, 0, r.Height - 2, r.Width); }
                else if (Style != SkinStyle.Metro && !(e.ToolStrip is StatusStrip)) using (var p = new Pen(Shadow)) g.DrawLine(p, 0, r.Height - 1, r.Width, r.Height - 1);
            }
            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e) { Hot(e.Graphics, e.Item); }
            protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e) { Hot(e.Graphics, e.Item); }
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                var r = new Rectangle(2, 0, e.Item.Width - 4, e.Item.Height);
                if (Style == SkinStyle.Metro) using (var b = new SolidBrush(C(64, 64, 64))) e.Graphics.FillRectangle(b, r);
                else Selection(e.Graphics, r, true);
            }
            protected override void OnRenderLabelBackground(ToolStripItemRenderEventArgs e)
            {
                if ("caption".Equals(e.Item.Tag) && CaptionBox) Caption(e.Graphics, new Rectangle(0, 2, e.Item.Width, e.Item.Height - 4));
            }
            static void Hot(Graphics g, ToolStripItem it)
            {
                var btn = it as ToolStripButton;
                bool pressed = it.Pressed || (btn != null && btn.Checked);
                var ft = it.Tag as string;
                if (ft != null && ft.StartsWith("feature")) { FeaturePill(g, it, ft == "feature-on" ? Good : Accent, pressed); return; }
                if (!pressed && !it.Selected) return;
                var r = new Rectangle(0, 0, it.Width, it.Height);
                switch (Style)
                {
                    case SkinStyle.Classic: if (pressed) Edge(g, r, Shadow, Hilite); else Edge(g, r, Hilite, Shadow); break;
                    case SkinStyle.Aero:
                        if (pressed) Gloss(g, new Rectangle(0, 0, it.Width - 1, it.Height - 1), C(30, 66, 104), C(46, 98, 150), 3, C(14, 24, 38), 18);
                        else Gloss(g, new Rectangle(0, 0, it.Width - 1, it.Height - 1), C(78, 140, 200), C(36, 82, 130), 3, C(120, 182, 236), 50);
                        break;
                    case SkinStyle.Metro: using (var b = new SolidBrush(pressed ? Accent : C(64, 64, 64))) g.FillRectangle(b, r); break;
                    default: using (var b = new SolidBrush(pressed ? Panel2 : Sel)) g.FillRectangle(b, r); break;
                }
            }
            /// Wise fix, Find the culprit and Watcher: always framed and tinted in the skin's accent, so they stand out.
            static void FeaturePill(Graphics g, ToolStripItem it, Color c, bool pressed)
            {
                var r = new Rectangle(1, 1, it.Width - 3, it.Height - 3);
                int a = pressed ? 150 : it.Selected ? 105 : 60;
                var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Rounded(r, 4))
                {
                    using (var b = new SolidBrush(Color.FromArgb(a, c))) g.FillPath(b, path);
                    using (var p = new Pen(c, it.Selected ? 2f : 1.5f)) g.DrawPath(p, path);
                }
                g.SmoothingMode = old;
            }
            static GraphicsPath Rounded(Rectangle r, int rad)
            {
                var p = new GraphicsPath(); int d = rad * 2;
                p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure(); return p;
            }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                bool inMenu = e.Item.Owner is ToolStripDropDown;
                var ftag = e.Item.Tag as string;
                if (ftag != null && ftag.StartsWith("feature") && !inMenu) { e.TextColor = Text; base.OnRenderItemText(e); return; }
                if (e.Item.Selected && inMenu && Style != SkinStyle.Metro) e.TextColor = Color.White;
                else if (e.TextColor == SystemColors.ControlText || e.TextColor == SystemColors.MenuText || e.TextColor.IsEmpty) e.TextColor = Text;
                if (e.Item.Owner is StatusStrip && Metro) e.TextColor = Color.White;
                if (!e.Item.Enabled) e.TextColor = Muted;
                if (Style == SkinStyle.Classic && e.Item.Pressed && !inMenu) e.TextRectangle = new Rectangle(e.TextRectangle.X + 1, e.TextRectangle.Y + 1, e.TextRectangle.Width, e.TextRectangle.Height);
                base.OnRenderItemText(e);
            }
            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Text; base.OnRenderArrow(e); }
            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                if (e.Vertical)
                {
                    int x = e.Item.Width / 2;
                    if (Style == SkinStyle.Classic || Style == SkinStyle.Aero) { using (var p = new Pen(Shadow)) e.Graphics.DrawLine(p, x, 3, x, e.Item.Height - 3); using (var p = new Pen(Light)) e.Graphics.DrawLine(p, x + 1, 3, x + 1, e.Item.Height - 3); }
                    else using (var p = new Pen(Line)) e.Graphics.DrawLine(p, x, 5, x, e.Item.Height - 5);
                }
                else if (Style == SkinStyle.Classic) Etch(e.Graphics, 2, e.Item.Height / 2 - 1, e.Item.Width - 3);
                else using (var p = new Pen(Line)) e.Graphics.DrawLine(p, 4, e.Item.Height / 2, e.Item.Width - 4, e.Item.Height / 2);
            }
        }
    }

    /// Skinned push button: Classic bevel · Aero gloss · Flat · Metro (MahApps square, uppercase).
    public class RetroButton : Button
    {
        bool down, hot;
        public bool Primary;
        public RetroButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = Theme.Metro ? Theme.UiBold : Theme.UiFont; ForeColor = Theme.Text; Height = 26; BackColor = Theme.Face;
        }
        public override Size GetPreferredSize(Size proposed) { var s = TextRenderer.MeasureText(Theme.Caps(Text), Font); return new Size(Math.Max(75, s.Width + 24), Theme.Metro ? 28 : 26); }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var r = new Rectangle(0, 0, Width, Height);
            using (var b = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Face)) g.FillRectangle(b, r);
            bool isDefault = Primary || (FindForm() != null && FindForm().AcceptButton == this);
            Color tc = ForeColor == Theme.Muted ? Theme.Muted : Theme.Text;
            switch (Theme.Style)
            {
                case SkinStyle.Classic:
                    using (var b = new SolidBrush(Theme.Face)) g.FillRectangle(b, r);
                    if (isDefault) { Theme.Frame(g, r, Theme.DkShadow); r.Inflate(-1, -1); }
                    if (down) Theme.Frame(g, r, Theme.Shadow); else Theme.Raised(g, r);
                    break;
                case SkinStyle.Aero:
                    var gr = new Rectangle(0, 0, Width - 1, Height - 1);
                    if (down) Theme.Gloss(g, gr, Color.FromArgb(26, 58, 94), Color.FromArgb(44, 94, 146), 3, Color.FromArgb(12, 20, 32), 14);
                    else if (hot) Theme.Gloss(g, gr, Color.FromArgb(84, 148, 210), Color.FromArgb(38, 86, 136), 3, Color.FromArgb(132, 192, 244), 55);
                    else if (isDefault) Theme.Gloss(g, gr, Color.FromArgb(62, 112, 166), Color.FromArgb(30, 66, 108), 3, Color.FromArgb(14, 22, 34), 45);
                    else Theme.Gloss(g, gr, Color.FromArgb(70, 84, 106), Color.FromArgb(38, 47, 62), 3, Color.FromArgb(12, 16, 24), 40);
                    break;
                case SkinStyle.Metro:
                    using (var b = new SolidBrush(down ? Theme.Accent : hot ? Color.FromArgb(64, 64, 64) : Color.FromArgb(51, 51, 51))) g.FillRectangle(b, r);
                    Theme.Frame(g, r, isDefault || hot ? Theme.Accent : Theme.Line);
                    if (isDefault) Theme.Frame(g, Rectangle.Inflate(r, -1, -1), Theme.Accent);
                    tc = Color.White;
                    break;
                default:
                    using (var b = new SolidBrush(down ? Theme.Panel : hot ? Theme.Sel : Theme.Panel2)) g.FillRectangle(b, r);
                    Theme.Frame(g, r, isDefault ? Theme.Accent : Theme.Line);
                    break;
            }
            int off = down && Theme.Style == SkinStyle.Classic ? 1 : 0;
            var tr = new Rectangle(r.X + off, r.Y + off, r.Width, r.Height);
            string txt = Theme.Caps(Text);
            var hfl = TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter;
            if (TextAlign == ContentAlignment.MiddleLeft) tr = new Rectangle(tr.X + 10, tr.Y, tr.Width - 34, tr.Height);
            if (Enabled) TextRenderer.DrawText(g, txt, Font, tr, tc, hfl | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            else if (Theme.Style == SkinStyle.Classic)
            {
                TextRenderer.DrawText(g, txt, Font, new Rectangle(tr.X + 1, tr.Y + 1, tr.Width, tr.Height), Theme.Light, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, txt, Font, tr, Theme.DkShadow, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else TextRenderer.DrawText(g, txt, Font, tr, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues) Theme.FocusDots(g, Rectangle.Inflate(r, -4, -4));
        }
    }

    /// Themed drop-down selector (a button + menu) — avoids the native ComboBox, which ignores dark colours in parts.
    public class DropButton : RetroButton
    {
        public System.Collections.ArrayList Items = new System.Collections.ArrayList();
        int sel = -1;
        public string Caption = "";
        public event EventHandler SelectedIndexChanged;
        public DropButton() { TextAlign = ContentAlignment.MiddleLeft; Height = 26; }
        public int SelectedIndex
        {
            get { return sel; }
            set { if (value == sel) return; sel = value; Text = (Caption.Length > 0 ? Caption + ": " : "") + (sel >= 0 && sel < Items.Count ? Convert.ToString(Items[sel]) : ""); Invalidate(); if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty); }
        }
        public object SelectedItem { get { return sel >= 0 && sel < Items.Count ? Items[sel] : null; } }
        public override Size GetPreferredSize(Size proposed) { var s = TextRenderer.MeasureText(Text, Font); return new Size(Math.Max(160, s.Width + 40), 26); }
        protected override void OnClick(EventArgs e)
        {
            var m = new ContextMenuStrip { Renderer = Theme.Renderer(), ShowImageMargin = false, Font = Theme.UiFont };
            for (int i = 0; i < Items.Count; i++)
            {
                int k = i;
                var it = new ToolStripMenuItem(Convert.ToString(Items[i])) { Checked = i == sel, ForeColor = Theme.Text };
                it.Click += (s, a) => SelectedIndex = k;
                m.Items.Add(it);
            }
            m.Show(this, new Point(0, Height));
            base.OnClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics; int cx = Width - 14, cy = Height / 2;
            using (var b = new SolidBrush(Theme.Metro ? Color.White : Theme.Text)) g.FillPolygon(b, new[] { new Point(cx - 4, cy - 2), new Point(cx + 4, cy - 2), new Point(cx, cy + 3) });
        }
    }

    /// Well around lists/text: sunken bevel (Classic) or a thin frame.
    public class Well : Panel
    {
        public Well() { Padding = new Padding(1); BackColor = Theme.Panel; DoubleBuffered = true; ResizeRedraw = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Theme.Style == SkinStyle.Classic) Theme.Thin(e.Graphics, ClientRectangle, true);
            else Theme.Frame(e.Graphics, ClientRectangle, Theme.Metro ? Color.FromArgb(68, 68, 68) : Theme.Line);
        }
    }

    public class DarkTabs : TabControl
    {
        public DarkTabs()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SizeMode = TabSizeMode.Fixed; Restyle();
        }
        public void Restyle()
        {
            Font = Theme.TabFont;
            ItemSize = Theme.Metro ? new Size(142, 36) : Theme.Style == SkinStyle.Classic ? new Size(116, 26) : new Size(Theme.Flavor == "hack" || Theme.Flavor == "contrast" ? 128 : 120, 30);
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            switch (Theme.Style)
            {
                case SkinStyle.Classic: PaintClassic(g); break;
                case SkinStyle.Aero: PaintAero(g); break;
                case SkinStyle.Metro: PaintMetro(g); break;
                default: PaintFlat(g); break;
            }
        }
        void PaintClassic(Graphics g)
        {
            using (var b = new SolidBrush(Theme.Face)) g.FillRectangle(b, ClientRectangle);
            Theme.Raised(g, new Rectangle(0, ItemSize.Height + 2, Width, Height - ItemSize.Height - 2));
            for (int i = TabCount - 1; i >= -1; i--)
            {
                int idx = i == -1 ? SelectedIndex : i;
                if (idx < 0 || (i >= 0 && i == SelectedIndex)) continue;
                var r = GetTabRect(idx); bool sel = idx == SelectedIndex;
                r = sel ? new Rectangle(r.X - 2, r.Y - 2, r.Width + 4, r.Height + 4) : new Rectangle(r.X, r.Y + 1, r.Width, r.Height);
                using (var b = new SolidBrush(Theme.Face)) g.FillRectangle(b, r);
                using (var p = new Pen(Theme.Hilite)) { g.DrawLine(p, r.Left, r.Bottom - 1, r.Left, r.Top + 2); g.DrawLine(p, r.Left, r.Top + 2, r.Left + 2, r.Top); g.DrawLine(p, r.Left + 2, r.Top, r.Right - 3, r.Top); }
                using (var p = new Pen(Theme.Light)) { g.DrawLine(p, r.Left + 1, r.Bottom - 1, r.Left + 1, r.Top + 2); g.DrawLine(p, r.Left + 2, r.Top + 1, r.Right - 3, r.Top + 1); }
                using (var p = new Pen(Theme.DkShadow)) { g.DrawLine(p, r.Right - 2, r.Top + 1, r.Right - 1, r.Top + 2); g.DrawLine(p, r.Right - 1, r.Top + 2, r.Right - 1, r.Bottom - 1); }
                using (var p = new Pen(Theme.Shadow)) g.DrawLine(p, r.Right - 2, r.Top + 2, r.Right - 2, r.Bottom - 1);
                if (sel) using (var b = new SolidBrush(Theme.Face)) g.FillRectangle(b, r.Left + 1, r.Bottom - 1, r.Width - 3, 3);
                TextRenderer.DrawText(g, TabPages[idx].Text, sel ? Theme.UiBold : Theme.UiFont, r, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                if (sel && Focused) Theme.FocusDots(g, Rectangle.Inflate(r, -5, -5));
            }
        }
        void PaintAero(Graphics g)
        {
            using (var b = new LinearGradientBrush(new Rectangle(0, 0, Width, ItemSize.Height + 4), Color.FromArgb(30, 38, 52), Theme.Bg, 90f)) g.FillRectangle(b, 0, 0, Width, ItemSize.Height + 4);
            for (int i = 0; i < TabCount; i++)
            {
                var r = GetTabRect(i); r.Inflate(-1, 0); r.Height += 2; bool sel = i == SelectedIndex;
                if (sel) Theme.Gloss(g, r, Color.FromArgb(76, 128, 182), Color.FromArgb(32, 66, 104), 4, Color.FromArgb(118, 176, 228), 55);
                else Theme.Gloss(g, new Rectangle(r.X, r.Y + 3, r.Width, r.Height - 3), Color.FromArgb(56, 68, 88), Color.FromArgb(32, 40, 54), 4, Color.FromArgb(14, 18, 26), 30);
                TextRenderer.DrawText(g, TabPages[i].Text, sel ? Theme.UiBold : Theme.UiFont, new Rectangle(r.X, r.Y + (sel ? 0 : 2), r.Width, r.Height), sel ? Color.White : Color.FromArgb(196, 206, 222), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            var pr = new Rectangle(0, ItemSize.Height + 2, Width, Height - ItemSize.Height - 2);
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, pr);
            using (var p = new Pen(Color.FromArgb(118, 176, 228))) g.DrawLine(p, 0, pr.Top, Width, pr.Top);
        }
        void PaintFlat(Graphics g)
        {
            g.Clear(Theme.Bg);
            for (int i = 0; i < TabCount; i++)
            {
                var r = GetTabRect(i); bool sel = i == SelectedIndex;
                using (var b = new SolidBrush(sel ? Theme.Panel : Theme.Bg)) g.FillRectangle(b, r);
                if (sel) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.X, r.Bottom - 3, r.Width, 3);
                TextRenderer.DrawText(g, TabPages[i].Text, sel ? Theme.UiBold : Theme.UiFont, r, sel ? Theme.Text : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, 0, ItemSize.Height + 2, Width, Height - ItemSize.Height - 2);
        }
        void PaintMetro(Graphics g)
        {
            g.Clear(Theme.Bg);
            for (int i = 0; i < TabCount; i++)
            {
                var r = GetTabRect(i); bool sel = i == SelectedIndex;
                var sz = TextRenderer.MeasureText(TabPages[i].Text, Theme.TabFont);
                TextRenderer.DrawText(g, TabPages[i].Text, Theme.TabFont, new Rectangle(r.X + 6, r.Y, r.Width, r.Height), sel ? Color.White : Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                if (sel) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.X + 8, r.Bottom - 3, Math.Min(r.Width - 12, sz.Width - 6), 2);
            }
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, 0, ItemSize.Height + 2, Width, Height - ItemSize.Height - 2);
        }
    }

    /// Header strip at the top of a tab or dialog: themed owl, title, and a live one-line status.
    public class TabHeader : Panel
    {
        readonly Image art; string title, sub;
        public TabHeader(string theme, string title, string sub)
        {
            art = Theme.OwlArt(theme); this.title = title; this.sub = sub;
            Dock = DockStyle.Top; Height = 58; DoubleBuffered = true; BackColor = Theme.Face; Padding = new Padding(0, 0, 0, 6);
        }
        public string Sub { get { return sub; } set { if (sub == value) return; sub = value; Invalidate(); } }
        public string Title { get { return title; } set { title = value; Invalidate(); } }
        /// When set, a "? Help" link sits at the top right of the header (F1 does the same).
        public Action Help;
        Rectangle helpRect; bool helpHot;
        const string HelpText = "?  Help  (F1)";
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hot = Help != null && helpRect.Contains(e.Location);
            if (hot != helpHot) { helpHot = hot; Cursor = hot ? Cursors.Hand : Cursors.Default; Invalidate(helpRect); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { if (helpHot) { helpHot = false; Cursor = Cursors.Default; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { if (Help != null && helpRect.Contains(e.Location)) Help(); base.OnMouseClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.SmoothingMode = SmoothingMode.AntiAlias;
            int s = Height - 10;
            if (art != null) g.DrawImage(art, new Rectangle(0, 2, s, s));
            int x = art != null ? s + 12 : 0;
            int right = Width;
            if (Help != null)
            {
                var sz = TextRenderer.MeasureText(HelpText, Theme.UiFont);
                helpRect = new Rectangle(Width - sz.Width - 14, 6, sz.Width + 12, sz.Height + 6);
                using (var p = new Pen(helpHot ? Theme.Accent : Theme.Line)) g.DrawRectangle(p, helpRect.X, helpRect.Y, helpRect.Width - 1, helpRect.Height - 1);
                TextRenderer.DrawText(g, HelpText, Theme.UiFont, helpRect, helpHot ? Theme.Accent : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                right = helpRect.X - 8;
            }
            TextRenderer.DrawText(g, Theme.Caps(title), Theme.Title, new Rectangle(x, 4, right - x, 24), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, sub ?? "", Theme.UiFont, new Rectangle(x, 28, Width - x, 20), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            using (var p = new Pen(Theme.Line)) g.DrawLine(p, x, Height - 3, Width, Height - 3);
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    }

    public class InfoBar : Panel
    {
        public Label Msg = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(250, 240, 200), Font = Theme.UiFont, Padding = new Padding(30, 0, 0, 0), BackColor = Color.Transparent };
        public FlowLayoutPanel Buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, 6, 6, 0), BackColor = Color.Transparent, WrapContents = false };
        public InfoBar()
        {
            Dock = DockStyle.Top; Height = 40; Visible = false; DoubleBuffered = true;
            BackColor = Theme.Metro ? Color.FromArgb(240, 163, 10) : Color.FromArgb(74, 66, 36);
            if (Theme.Metro) Msg.ForeColor = Color.Black;
            Controls.Add(Msg); Controls.Add(Buttons);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Theme.Style == SkinStyle.Aero)
                using (var b = new LinearGradientBrush(new Rectangle(0, -1, Width, Height + 2), Color.FromArgb(104, 84, 34), Color.FromArgb(70, 54, 20), 90f)) g.FillRectangle(b, ClientRectangle);
            else using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            if (Theme.Style == SkinStyle.Classic) Theme.Raised(g, ClientRectangle);
            else if (!Theme.Metro) Theme.Frame(g, ClientRectangle, Color.FromArgb(160, 128, 56));
            int cy = Height / 2;
            var tri = new[] { new Point(16, cy - 8), new Point(25, cy + 7), new Point(7, cy + 7) };
            using (var b = new SolidBrush(Theme.Metro ? Color.Black : Color.FromArgb(250, 210, 60))) g.FillPolygon(b, tri);
            TextRenderer.DrawText(g, "!", Theme.UiBold, new Rectangle(7, cy - 5, 18, 14), Theme.Metro ? Color.FromArgb(240, 163, 10) : Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
