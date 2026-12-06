using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LmlSage
{
    /// The start-up flourish: the owl flies in, loops once over the window and lands on the Sage box in the toolbar.
    /// A small per-pixel-alpha window that moves along the path (Windows only; elsewhere nothing happens). Clicks pass through.
    public class OwlFlight : Form
    {
        readonly Image[] frames = new Image[3];
        readonly Timer timer = new Timer { Interval = 15 };
        readonly DateTime start = DateTime.Now;
        readonly PointF from, center, to; readonly float radius;
        const double Duration = 2.1;   // seconds
        const int Box = 112;

        public static void Fly(Form host, Point landing)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try
            {
                var f = new OwlFlight(host, landing);
                if (f.frames[0] == null) { f.Dispose(); return; }
                f.Show(host);
            }
            catch { }
        }

        OwlFlight(Form host, Point landing)
        {
            for (int i = 0; i < 3; i++)
                try { using (var st = typeof(OwlFlight).Assembly.GetManifestResourceStream("owl_fly" + i + ".png")) if (st != null) frames[i] = new Bitmap(Image.FromStream(st)); } catch { }
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = false;
            Size = new Size(Box, Box);
            var b = host.Bounds;
            from = new PointF(b.Left - Box * 0.3f, b.Top + b.Height * 0.62f);
            center = new PointF(b.Left + b.Width * 0.5f, b.Top + b.Height * 0.48f);
            radius = Math.Min(b.Width, b.Height) * 0.2f;
            to = new PointF(landing.X, landing.Y);
            Location = Point.Round(from);
            timer.Tick += (s, e) => Step();
            Shown += (s, e) => { Step(); timer.Start(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 /*LAYERED*/ | 0x20 /*TRANSPARENT*/ | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/;
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        static PointF Lerp(PointF a, PointF b, double t) { return new PointF((float)(a.X + (b.X - a.X) * t), (float)(a.Y + (b.Y - a.Y) * t)); }
        static double Ease(double t) { return t * t * (3 - 2 * t); }

        /// The path: glide in to the bottom of the loop (0–0.3), one full loop (0.3–0.75), glide up to the Sage box shrinking (0.75–1).
        void Where(double t, out PointF p, out float scale, out float tilt)
        {
            var bottom = new PointF(center.X, center.Y + radius);
            if (t < 0.3) { double u = Ease(t / 0.3); p = Lerp(from, bottom, u); scale = 1f; tilt = -8f; return; }
            if (t < 0.75)
            {
                double u = (t - 0.3) / 0.45, a = Math.PI / 2 - u * 2 * Math.PI;   // counter-clockwise from the bottom
                p = new PointF((float)(center.X + radius * Math.Cos(a)), (float)(center.Y + radius * Math.Sin(a)));
                scale = 1f; tilt = (float)(-u * 360); return;
            }
            double v = Ease((t - 0.75) / 0.25);
            p = Lerp(bottom, to, v); scale = (float)(1 - 0.72 * v); tilt = (float)(-10 * (1 - v));
        }

        void Step()
        {
            double t = (DateTime.Now - start).TotalSeconds / Duration;
            if (t >= 1.15) { timer.Stop(); Close(); return; }
            PointF p; float scale, tilt;
            Where(Math.Min(1, t), out p, out scale, out tilt);
            int fi = t >= 1 ? 1 : ((int)((DateTime.Now - start).TotalMilliseconds / 90)) % 4; if (fi == 3) fi = 1;
            byte alpha = (byte)(t <= 1 ? 255 : Math.Max(0, 255 * (1 - (t - 1) / 0.15)));
            using (var bmp = new Bitmap(Box, Box, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.SmoothingMode = SmoothingMode.AntiAlias;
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
}
