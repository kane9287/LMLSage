using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LmlSage
{
    /// The start-up flourish: the owl flies in from a random side, loops once over the window and lands on the Sage box.
    /// Catch her (click her while she flies) and she settles in the window's bottom-right corner instead, hovering in
    /// her idle loop; click her again and she flies up to the Sage box and vanishes as usual.
    /// A small per-pixel-alpha window (Windows only; elsewhere nothing happens).
    public class OwlFlight : Form
    {
        enum Phase { Intro, ToCorner, Perched, ToToolbar }

        /// True while the owl sits in the window's corner (the About page then leaves its own owl out).
        public static bool Perched { get; private set; }
        static OwlFlight current;
        static readonly Random rnd = new Random();

        readonly Image[] frames = new Image[3];
        readonly Timer timer = new Timer { Interval = 15 };
        readonly Form host; readonly Func<Point> landing; Action onCaught;
        readonly PointF center; readonly float radius; readonly int loopDir;
        PointF from, to, last; float lastScale = 1f;
        Phase phase = Phase.Intro;
        DateTime start = DateTime.Now, perchedAt;
        const double Duration = 2.1;   // the intro, in seconds
        const int Box = 112;
        const float PerchScale = 0.85f;

        public static void Fly(Form host, Func<Point> landing, Action onCaught = null)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try
            {
                if (current != null && !current.IsDisposed) current.Close();
                var f = new OwlFlight(host, landing); f.onCaught = onCaught;
                if (f.frames[0] == null) { f.Dispose(); return; }
                current = f;
                f.Show(host);
            }
            catch { }
        }

        OwlFlight(Form host, Func<Point> landing)
        {
            this.host = host; this.landing = landing;
            for (int i = 0; i < 3; i++)
                try { using (var st = typeof(OwlFlight).Assembly.GetManifestResourceStream("owl_fly" + i + ".png")) if (st != null) frames[i] = new Bitmap(Image.FromStream(st)); } catch { }
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = false;
            Size = new Size(Box, Box); Cursor = Cursors.Hand;
            var b = host.Bounds;
            from = RandomStart(b);
            center = new PointF(b.Left + b.Width * (0.35f + (float)rnd.NextDouble() * 0.3f), b.Top + b.Height * (0.42f + (float)rnd.NextDouble() * 0.12f));
            radius = Math.Min(b.Width, b.Height) * 0.2f;
            loopDir = from.X > center.X ? -1 : 1;   // coming from the right: loop the other way round
            to = landing();
            Location = Point.Round(from); last = from;
            timer.Tick += (s, e) => Step();
            Shown += (s, e) => { Step(); timer.Start(); };
            MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) Clicked(); };
            FormClosed += (s, e) => { if (current == this) { current = null; Perched = false; } };
        }

        /// Somewhere just outside one of the window's four sides.
        static PointF RandomStart(Rectangle b)
        {
            float u = 0.12f + (float)rnd.NextDouble() * 0.76f, o = Box * 0.3f;
            switch (rnd.Next(4))
            {
                case 0: return new PointF(b.Left - o, b.Top + b.Height * u);
                case 1: return new PointF(b.Right + o, b.Top + b.Height * u);
                case 2: return new PointF(b.Left + b.Width * u, b.Top - o);
                default: return new PointF(b.Left + b.Width * u, b.Bottom + o);
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 /*LAYERED*/ | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/;   // not TRANSPARENT: she can be clicked
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        static PointF Lerp(PointF a, PointF b, double t) { return new PointF((float)(a.X + (b.X - a.X) * t), (float)(a.Y + (b.Y - a.Y) * t)); }
        static double Ease(double t) { return t * t * (3 - 2 * t); }
        double Elapsed { get { return (DateTime.Now - start).TotalSeconds; } }

        PointF Corner()
        {
            var b = host.Bounds;
            return new PointF(b.Right - Box * 0.62f, b.Bottom - Box * 0.82f);
        }

        void Clicked()
        {
            if (phase == Phase.Intro && Elapsed / Duration < 0.97)
            {
                phase = Phase.ToCorner; from = last; start = DateTime.Now; Perched = true;
                if (onCaught != null) try { onCaught(); } catch { }
            }
            else if (phase == Phase.Perched)
            {
                phase = Phase.ToToolbar; from = last; start = DateTime.Now; Perched = false;
            }
        }

        /// The intro: glide in to the bottom of the loop (0–0.3), one full loop (0.3–0.75), glide up to the Sage box shrinking (0.75–1).
        void Intro(double t, out PointF p, out float scale, out float tilt)
        {
            var bottom = new PointF(center.X, center.Y + radius);
            if (t < 0.3) { double u = Ease(t / 0.3); p = Lerp(from, bottom, u); scale = 1f; tilt = bottom.X < from.X ? 8f : -8f; return; }
            if (t < 0.75)
            {
                double u = (t - 0.3) / 0.45, a = Math.PI / 2 - loopDir * u * 2 * Math.PI;
                p = new PointF((float)(center.X + radius * Math.Cos(a)), (float)(center.Y + radius * Math.Sin(a)));
                scale = 1f; tilt = (float)(-loopDir * u * 360); return;
            }
            double v = Ease((t - 0.75) / 0.25);
            p = Lerp(bottom, to, v); scale = (float)(1 - 0.72 * v); tilt = (float)(-10 * (1 - v));
        }

        /// The idle loop (the same as art/owl_hover.gif): wings up and down, a gentle bob and sway, about 1.3 s round.
        public static void IdlePose(double seconds, out int frame, out float bob, out float sway)
        {
            double t = (seconds % 1.32) / 1.32;
            frame = new[] { 0, 0, 1, 2, 2, 1 }[(int)(seconds / 0.055) % 6];
            bob = (float)(0.05 * Math.Sin(2 * Math.PI * t));   // fraction of the owl's size
            sway = (float)(3 * Math.Sin(2 * Math.PI * t));
        }

        void Step()
        {
            if (host.IsDisposed) { Close(); return; }
            PointF p; float scale, tilt; int fi; byte alpha = 255;
            double now = (DateTime.Now - start).TotalMilliseconds;
            switch (phase)
            {
                case Phase.Intro:
                {
                    double t = Elapsed / Duration;
                    if (t >= 1.15) { timer.Stop(); Close(); return; }
                    Intro(Math.Min(1, t), out p, out scale, out tilt);
                    fi = t >= 1 ? 1 : ((int)(now / 90)) % 4; if (fi == 3) fi = 1;
                    if (t > 1) alpha = (byte)Math.Max(0, 255 * (1 - (t - 1) / 0.15));
                    break;
                }
                case Phase.ToCorner:
                {
                    double t = Elapsed / 0.9;
                    var c = Corner();
                    if (t >= 1) { phase = Phase.Perched; perchedAt = DateTime.Now; timer.Interval = 30; goto case Phase.Perched; }
                    double v = Ease(t); p = Lerp(from, c, v); scale = (float)(lastScale + (PerchScale - lastScale) * v);
                    tilt = (float)((c.X < from.X ? 10 : -10) * (1 - v));
                    fi = ((int)(now / 90)) % 4; if (fi == 3) fi = 1;
                    break;
                }
                case Phase.Perched:
                {
                    float bob, sway; IdlePose((DateTime.Now - perchedAt).TotalSeconds, out fi, out bob, out sway);
                    var c = Corner(); p = new PointF(c.X, c.Y + bob * Box * PerchScale); scale = PerchScale; tilt = sway;
                    break;
                }
                default:   // up to the Sage box, shrinking, then gone
                {
                    double t = Elapsed / 0.8;
                    if (t >= 1.15) { timer.Stop(); Close(); return; }
                    if (timer.Interval != 15) timer.Interval = 15;
                    var target = landing();
                    double v = Ease(Math.Min(1, t)); p = Lerp(from, target, v); scale = (float)(PerchScale - (PerchScale - 0.28) * v); tilt = (float)(-10 * (1 - v));
                    fi = t >= 1 ? 1 : ((int)(now / 90)) % 4; if (fi == 3) fi = 1;
                    if (t > 1) alpha = (byte)Math.Max(0, 255 * (1 - (t - 1) / 0.15));
                    break;
                }
            }
            last = p; if (phase == Phase.Intro) lastScale = scale;
            using (var bmp = new Bitmap(Box, Box, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.SmoothingMode = SmoothingMode.AntiAlias;
                    // an invisible disc under her (alpha 1 of 255), so a click anywhere on her lands, even between the feathers
                    float hr = Box * 0.42f * Math.Max(scale, 0.5f);
                    using (var hb = new SolidBrush(Color.FromArgb(1, 0, 0, 0))) g.FillEllipse(hb, Box / 2f - hr, Box / 2f - hr, hr * 2, hr * 2);
                    g.TranslateTransform(Box / 2f, Box / 2f); g.RotateTransform(tilt); g.ScaleTransform(scale, scale);
                    var im = frames[fi] ?? frames[0];
                    g.DrawImage(im, -Box / 2f, -Box / 2f, Box, Box);
                }
                Blit(bmp, new Point((int)(p.X - Box / 2f), (int)(p.Y - Box / 2f)), alpha);
            }
        }

        // ---- per-pixel alpha
        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; public PT(int a, int b) { x = a; y = b; } }
        [StructLayout(LayoutKind.Sequential)] struct SZ { public int cx, cy; public SZ(int a, int b) { cx = a; cy = b; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref PT pptDst, ref SZ psize, IntPtr hdcSrc, ref PT pprSrc, int crKey, ref BLEND pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

        void Blit(Bitmap bmp, Point at, byte alpha)
        {
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0)); old = SelectObject(mem, hb);
                var size = new SZ(bmp.Width, bmp.Height); var src = new PT(0, 0); var dst = new PT(at.X, at.Y);
                var bl = new BLEND { Op = 0, Flags = 0, Alpha = alpha, Format = 1 /*AC_SRC_ALPHA*/ };
                UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref bl, 2 /*ULW_ALPHA*/);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screen);
                if (hb != IntPtr.Zero) { SelectObject(mem, old); DeleteObject(hb); }
                DeleteDC(mem);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); foreach (var f in frames) if (f != null) f.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// The owl's idle loop drawn inside a window (the About page's corner): the same hover as the perched owl.
    public class OwlIdle : Control
    {
        readonly Image[] frames = new Image[3];
        readonly Timer timer = new Timer { Interval = 40 };
        readonly DateTime start = DateTime.Now;

        public OwlIdle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            for (int i = 0; i < 3; i++)
                try { using (var st = typeof(OwlIdle).Assembly.GetManifestResourceStream("owl_fly" + i + ".png")) if (st != null) frames[i] = new Bitmap(Image.FromStream(st)); } catch { }
            Size = new Size(96, 104); Cursor = Cursors.Hand;
            timer.Tick += (s, e) => { bool show = !OwlFlight.Perched; if (Visible != show) Visible = show; if (show) Invalidate(); };
            timer.Start();
            Visible = !OwlFlight.Perched;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, ClientRectangle);
            int fi; float bob, sway; OwlFlight.IdlePose((DateTime.Now - start).TotalSeconds, out fi, out bob, out sway);
            var im = frames[fi] ?? frames[0]; if (im == null) return;
            var g = e.Graphics; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = Math.Min(Width, Height - 8);
            g.TranslateTransform(Width / 2f, Height / 2f + bob * s); g.RotateTransform(sway);
            g.DrawImage(im, -s / 2f, -s / 2f, s, s);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); foreach (var f in frames) if (f != null) f.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
