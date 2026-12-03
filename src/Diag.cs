using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LmlSage
{
    /// Start-up trace and a freeze watchdog. Every launch rewrites SageData\startup.log with timed steps; if the
    /// window stops responding for 10 s, the watchdog records where the UI thread is stuck in SageData\freeze.log.
    public static class Diag
    {
        static string logPath, freezePath;
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static readonly object gate = new object();
        static long lastPong;
        static bool reported;

        public static string FreezeLog { get { return freezePath; } }

        public static void Start(string dataDir)
        {
            try
            {
                Directory.CreateDirectory(dataDir);
                logPath = Path.Combine(dataDir, "startup.log"); freezePath = Path.Combine(dataDir, "freeze.log");
                File.WriteAllText(logPath, "Sage " + AppInfo.Version + " started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " on " + Environment.OSVersion + ", .NET " + Environment.Version + (Environment.Is64BitProcess ? ", 64-bit" : ", 32-bit") + Environment.NewLine);
            }
            catch { logPath = null; }
        }

        public static void LogTaskErrors()
        {
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Step("unobserved task error: " + e.Exception.GetBaseException()); e.SetObserved(); };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Step("unhandled error: " + e.ExceptionObject);
        }

        public static void Step(string what)
        {
            if (logPath == null || clock.Elapsed.TotalMinutes > 10) return;
            try { lock (gate) File.AppendAllText(logPath, clock.ElapsedMilliseconds.ToString().PadLeft(7) + " ms  [" + Thread.CurrentThread.ManagedThreadId + "] " + what + Environment.NewLine); } catch { }
        }

        /// Pings the UI thread every 2 s; after 20 s without an answer, samples its stack once and writes freeze.log.
        public static void Watch(Control ui)
        {
            var uiThread = Thread.CurrentThread;
            lastPong = clock.ElapsedMilliseconds;
            var t = new Thread(() =>
            {
                while (true)
                {
                    Thread.Sleep(2000);
                    if (ui.IsDisposed) return;
                    try { if (ui.IsHandleCreated) ui.BeginInvoke(new Action(() => Interlocked.Exchange(ref lastPong, clock.ElapsedMilliseconds))); } catch { return; }
                    long silent = clock.ElapsedMilliseconds - Interlocked.Read(ref lastPong);
                    if (silent > 10000 && !reported) { reported = true; Record(uiThread, silent); }
                }
            }) { IsBackground = true, Name = "Sage watchdog" };
            t.Start();
        }

#pragma warning disable 618   // Thread.Suspend/Resume: the only way to see another thread's stack on .NET Framework
        static void Record(Thread ui, long silentMs)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Sage " + AppInfo.Version + " stopped responding at " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (" + silentMs / 1000 + " s without an answer).");
            try
            {
                ui.Suspend();
                try { sb.AppendLine("Window thread was here:"); sb.AppendLine(new StackTrace(ui, true).ToString()); }
                finally { ui.Resume(); }
            }
            catch (Exception ex) { sb.AppendLine("(couldn't read the window thread: " + ex.Message + ")"); }
            try { if (logPath != null && File.Exists(logPath)) { sb.AppendLine("Start-up steps:"); sb.AppendLine(File.ReadAllText(logPath)); } } catch { }
            try { if (freezePath != null) File.WriteAllText(freezePath, sb.ToString()); } catch { }
            Step("watchdog: window not responding for " + silentMs / 1000 + " s — details in freeze.log");
        }
#pragma warning restore 618
    }
}
