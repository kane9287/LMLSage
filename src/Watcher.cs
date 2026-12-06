using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace LmlSage
{
    /// Sage Watcher: a small ScriptHookRDR2 plugin (watcher/SageWatcher.c) that Sage installs only when asked. While the game
    /// runs it shows "Sage … Watcher collecting debug data" and logs frame times, memory, position, hitches, hangs,
    /// serious exceptions with the module they came from, crashes and clean exits to SageWatcher.log. Sage reads that log.
    public static class Watcher
    {
        public const string FileName = "SageWatcher.asi", LogName = "SageWatcher.log";

        public static string AsiPath(string gameDir) { return Path.Combine(gameDir, FileName); }
        public static string LogPath(string gameDir) { return Path.Combine(gameDir, LogName); }
        public static bool Installed(string gameDir) { return !string.IsNullOrEmpty(gameDir) && File.Exists(AsiPath(gameDir)); }

        /// Copies the embedded plugin next to RDR2.exe. Returns an error or null.
        public static string Install(string gameDir)
        {
            if (!File.Exists(Path.Combine(gameDir, "ScriptHookRDR2.dll"))) return "ScriptHookRDR2.dll isn't installed, and the Watcher runs on it. Install ScriptHookRDR2 V2 first.";
            if (Plugins.GameRunning()) return "close the game first";
            try
            {
                using (var st = typeof(Watcher).Assembly.GetManifestResourceStream(FileName))
                {
                    if (st == null) return "this build of Sage doesn't contain the Watcher";
                    using (var f = File.Create(AsiPath(gameDir))) st.CopyTo(f);
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static string Remove(string gameDir)
        {
            if (Plugins.GameRunning()) return "close the game first";
            try { if (File.Exists(AsiPath(gameDir))) File.Delete(AsiPath(gameDir)); if (File.Exists(IniPath(gameDir))) File.Delete(IniPath(gameDir)); return null; } catch (Exception ex) { return ex.Message; }
        }

        public static string IniPath(string gameDir) { return Path.Combine(gameDir, "SageWatcher.ini"); }
        public static readonly string[] Modes = { "full", "minimal", "fade", "off" };
        public static readonly string[] ModeNames = { "Text and a little owl (idling) — default", "Minimal: just the owl and \"SAGE\" in the corner", "Text and owl, fading away after a few seconds", "Nothing on screen (still logging)" };

        /// The overlay settings the plugin re-reads every 5 s (so they change while you play).
        public static void WriteIni(string gameDir, string mode, int fadeSeconds, bool right)
        {
            try
            {
                File.WriteAllText(IniPath(gameDir), "; Sage Watcher overlay - written by Sage (Troubleshoot > Sage Watcher)\r\n[Overlay]\r\nMode=" + mode + "\r\nFadeSeconds=" + Math.Max(1, fadeSeconds) + "\r\nCorner=" + (right ? "top-right" : "top-left") + "\r\n");
            }
            catch { }
        }

        public class Session
        {
            public DateTime Start; public bool Exited, Crashed;
            public List<string> Crashes = new List<string>(), Exceptions = new List<string>(), Stalls = new List<string>(), Hitches = new List<string>(), NewModules = new List<string>();
            public List<double> Fps = new List<double>(); public int WorstMs, MaxCommitMb, MinSysFreeMb = int.MaxValue, MaxLoad; public string LastState, GameId;
            public TimeSpan Length;
        }

        static readonly Regex Stamp = new Regex(@"^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)\] (\S+) ?(.*)$");

        public static List<Session> Read(string gameDir)
        {
            var res = new List<Session>();
            string p = LogPath(gameDir); if (!File.Exists(p)) return res;
            Session cur = null; DateTime last = DateTime.MinValue;
            foreach (var line in LogReader.SafeLines(p))
            {
                var m = Stamp.Match(line); if (!m.Success) continue;
                DateTime t; DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
                string kind = m.Groups[2].Value, rest = m.Groups[3].Value;
                if (kind == "SESSION") { if (cur != null) cur.Length = last - cur.Start; cur = new Session { Start = t }; res.Add(cur); }
                if (cur == null) continue;
                last = t;
                switch (kind)
                {
                    case "GAME": cur.GameId = rest; break;
                    case "EXIT": cur.Exited = true; break;
                    case "CRASH": cur.Crashed = true; cur.Crashes.Add(rest); break;
                    case "LASTSTATE": cur.LastState = rest; break;
                    case "EXC": cur.Exceptions.Add(rest); break;
                    case "STALL": cur.Stalls.Add(rest); break;
                    case "HITCH": cur.Hitches.Add(rest); break;
                    case "MODULE+": cur.NewModules.Add(rest); break;
                    case "STATE":
                        cur.LastState = rest;
                        var f = Regex.Match(rest, @"fps=([\d.]+)"); double fps; if (f.Success && double.TryParse(f.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out fps) && fps > 0) cur.Fps.Add(fps);
                        var w = Regex.Match(rest, @"worst=(\d+)ms"); int wi; if (w.Success && int.TryParse(w.Groups[1].Value, out wi)) cur.WorstMs = Math.Max(cur.WorstMs, wi);
                        var c = Regex.Match(rest, @"commit=(\d+)MB"); int ci; if (c.Success && int.TryParse(c.Groups[1].Value, out ci)) cur.MaxCommitMb = Math.Max(cur.MaxCommitMb, ci);
                        var s = Regex.Match(rest, @"sysfree=(\d+)MB"); int si; if (s.Success && int.TryParse(s.Groups[1].Value, out si)) cur.MinSysFreeMb = Math.Min(cur.MinSysFreeMb, si);
                        var l = Regex.Match(rest, @"load=(\d+)%"); int li; if (l.Success && int.TryParse(l.Groups[1].Value, out li)) cur.MaxLoad = Math.Max(cur.MaxLoad, li);
                        break;
                }
            }
            if (cur != null) cur.Length = last - cur.Start;
            return res;
        }

        /// "BadMod.asi+0x01A2B3" → "BadMod.asi"
        public static string ModuleOf(string line)
        {
            var m = Regex.Match(line ?? "", @" at ([^\s+@]+)[+@]");
            return m.Success ? m.Groups[1].Value : null;
        }

        static readonly HashSet<string> System = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "RDR2.exe", "ntdll.dll", "KERNELBASE.dll", "kernel32.dll", "ucrtbase.dll", "msvcrt.dll", "vulkan-1.dll", "d3d12.dll", "dxgi.dll", "nvwgf2umx.dll", "amdxc64.dll", "nvoglv64.dll", "amdvlk64.dll", "nvgpucomp64.dll" };
        public static bool IsGameOrSystem(string module) { return module == null || module == "?" || System.Contains(module) || module.StartsWith("api-ms-", StringComparison.OrdinalIgnoreCase); }
    }

    public static partial class DoctorWatcher
    {
        /// Findings from SageWatcher.log (newest session first; only the last 3 sessions and the last 14 days).
        public static void Check(Analysis a)
        {
            string g = a.Store.GameDir;
            if (string.IsNullOrEmpty(g)) return;
            bool on = Watcher.Installed(g);
            var sessions = Watcher.Read(g).Where(s => DateTime.Now - s.Start < TimeSpan.FromDays(14)).Reverse().Take(3).ToList();
            if (on) Doctor.Add(a, Severity.Info, "Environment", "Sage Watcher is on", "SageWatcher.asi is in the game folder: while you play it shows \"Sage " + AppInfo.Version + " … collecting debug data\" at the top of the screen and writes SageWatcher.log. " + (sessions.Count == 0 ? "No game session logged yet." : sessions.Count + " session(s) logged recently."), "Turn it off in Troubleshoot → Sage Watcher when you've found the problem.");
            if (sessions.Count == 0) return;
            var last = sessions[0];
            a.Facts.Add("Sage Watcher: last session " + last.Start.ToString("yyyy-MM-dd HH:mm") + ", " + (int)last.Length.TotalMinutes + " min" + (last.Fps.Count > 0 ? ", " + last.Fps.Average().ToString("0", CultureInfo.InvariantCulture) + " fps average" : "") + (last.Exited ? ", closed normally" : last.Crashed ? ", crashed" : ", no clean exit"));
            bool running = Plugins.GameRunning();
            foreach (var s in sessions)
            {
                string when = s.Start.ToString("yyyy-MM-dd HH:mm");
                if (s.Crashed)
                {
                    string mod = Watcher.ModuleOf(s.Crashes[0]);
                    bool modFault = !Watcher.IsGameOrSystem(mod);
                    var fd = Doctor.Add(a, modFault ? Severity.Critical : Severity.High, "Logs", "The game crashed" + (modFault ? " inside " + mod : "") + " (Sage Watcher, " + when + ")",
                        "SageWatcher.log caught the crash:\n  " + s.Crashes[0] + (s.LastState != null ? "\n\nLast state before it: " + s.LastState : "") +
                        (modFault ? "\n\nThe crash happened in code that belongs to " + mod + ", not the game itself." : "\n\nThe crash happened in the game's own code (" + (mod ?? "unknown") + "): usually bad data from a mod (a file it replaces), a pool limit, or the graphics driver."),
                        modFault ? "Update " + mod + " (or turn it off and see if the crash stops). Its log or readme may say which game build it needs." : "Look at the Doctor's other findings from around that time (pool overflows, mods that replace the same files), and at what you were doing (position and time are above).");
                    if (modFault && mod.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)) fd.Actions.Add(new FixAction { Kind = "pluginOff", Other = mod, Label = "Turn off " + mod });
                }
                else if (!s.Exited && !(running && s == last))
                    Doctor.Add(a, Severity.Medium, "Logs", "A game session ended without closing normally (Sage Watcher, " + when + ")",
                        "SageWatcher.log has no clean exit for that session and no crash report: the game was killed, froze and was closed, or crashed before anything could log it." + (s.Stalls.Count > 0 ? "\nIt had stopped running scripts: " + s.Stalls.Last() : "") + (s.LastState != null ? "\nLast state: " + s.LastState : ""),
                        "If it froze, the last state (position, time, memory) shows where. Repeated freezes at the same place point at a mod that adds things there.");
                if (s == last)
                {
                    var byMod = s.Exceptions.Select(Watcher.ModuleOf).Where(m => !Watcher.IsGameOrSystem(m)).GroupBy(m => m, StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Count()).ToList();
                    foreach (var grp in byMod.Take(4))
                    {
                        var fd = Doctor.Add(a, grp.Count() >= 5 ? Severity.Medium : Severity.Low, "Plugins", grp.Key + " hit " + grp.Count() + " serious error(s) while you played (Sage Watcher)",
                            "Access violations or similar inside " + grp.Key + ", caught before anything handled them:\n  " + string.Join("\n  ", s.Exceptions.Where(e => string.Equals(Watcher.ModuleOf(e), grp.Key, StringComparison.OrdinalIgnoreCase)).Take(4)) +
                            "\n\nSome plugins recover from these on purpose; a plugin that keeps causing them is fragile and the usual suspect for random crashes.",
                            "Update " + grp.Key + "; if crashes continue, turn it off for a session and compare.");
                        if (grp.Key.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)) fd.Actions.Add(new FixAction { Kind = "pluginOff", Other = grp.Key, Label = "Turn off " + grp.Key });
                    }
                    if (s.Stalls.Count > 0 && s.Exited)
                        Doctor.Add(a, Severity.Low, "Logs", "The game hung " + s.Stalls.Count + " time(s) and recovered (Sage Watcher)", string.Join("\n", s.Stalls.Take(5)), "Short hangs while streaming a new area are normal on slow drives; long ones in the same place point at a mod that adds things there.");
                    if (s.MinSysFreeMb != int.MaxValue && s.MinSysFreeMb < 1024)
                        Doctor.Add(a, Severity.Medium, "Environment", "Windows ran low on memory while you played (" + s.MinSysFreeMb + " MB free at the lowest)", "Sage Watcher logged free RAM dropping to " + s.MinSysFreeMb + " MB (memory load up to " + s.MaxLoad + "%); the game used up to " + s.MaxCommitMb + " MB.", "Close other programs while playing, lower texture quality, or use fewer high-resolution texture mods.");
                    if (s.Hitches.Count >= 10)
                        Doctor.Add(a, Severity.Low, "Graphics", s.Hitches.Count + " long frame hitches in the last session (Sage Watcher)", "Frames over 250 ms outside loading screens, e.g.:\n  " + string.Join("\n  ", s.Hitches.Take(6)), "Stutter in the same places points at heavy streamed mods there (map edits, big textures); stutter everywhere at memory or the shader cache.");
                    if (s.NewModules.Count > 0) a.Facts.Add("Sage Watcher: DLLs loaded during play: " + string.Join(", ", s.NewModules.Select(x => x.Split(' ')[0]).Distinct().Take(8)));
                }
            }
        }
    }
}
