using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace LmlSage
{
    /// "Known good" checkpoints: what the setup looked like when the game behaved. Comparing against one answers
    /// "what changed since it last worked?" — order, enabled mods, and which mod's copy of each game file is used.
    public class KnownGood
    {
        public DateTime When; public string Note = "";
        public List<string[]> Mods = new List<string[]>();                 // folder, name, enabled(1/0), overwrite(1/0)
        public Dictionary<string, string[]> Winners = new Dictionary<string, string[]>();   // key -> winner folder, family, size, mtime ticks

        public static string PathFor(string root) { return Path.Combine(root, "knowngood.txt"); }

        public static KnownGood Capture(Analysis a, string note)
        {
            var k = new KnownGood { When = DateTime.Now, Note = note ?? "" };
            foreach (var m in a.Store.Mods) k.Mods.Add(new[] { m.Folder, m.DisplayName, m.Enabled ? "1" : "0", m.Overwrite ? "1" : "0" });
            foreach (var t in a.Targets)
            {
                var w = t.Winner; long sz = 0, mt = 0;
                try { if (w.Source != null && File.Exists(w.Source)) { var fi = new FileInfo(w.Source); sz = fi.Length; mt = fi.LastWriteTimeUtc.Ticks; } } catch { }
                k.Winners[t.Key] = new[] { w.Mod.Folder, t.Class.Family ?? "", sz.ToString(), mt.ToString(), t.Class.Graphics ? "1" : "0", t.Display ?? "" };
            }
            return k;
        }

        public void Save(string file)
        {
            var sb = new StringBuilder();
            sb.AppendLine("#LMLSAGE-KNOWNGOOD 1");
            sb.AppendLine("when\t" + When.ToString("o"));
            sb.AppendLine("note\t" + Note.Replace("\t", " ").Replace("\r", " ").Replace("\n", " "));
            foreach (var m in Mods) sb.AppendLine("M\t" + string.Join("\t", m.Select(x => x.Replace("\t", " "))));
            foreach (var kv in Winners) sb.AppendLine("W\t" + kv.Key.Replace("\t", " ") + "\t" + string.Join("\t", kv.Value.Select(x => x.Replace("\t", " "))));
            BackupManager.SafeWrite(file, Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public static KnownGood Load(string file)
        {
            if (!File.Exists(file)) return null;
            var k = new KnownGood();
            string[] all; try { all = File.ReadAllLines(file, Encoding.UTF8); } catch { return null; }
            foreach (var line in all)
            {
                var p = line.Split('\t');
                if (p[0] == "when" && p.Length > 1) DateTime.TryParse(p[1], null, System.Globalization.DateTimeStyles.RoundtripKind, out k.When);
                else if (p[0] == "note" && p.Length > 1) k.Note = p[1];
                else if (p[0] == "M" && p.Length >= 5) k.Mods.Add(new[] { p[1], p[2], p[3], p[4] });
                else if (p[0] == "W" && p.Length >= 6) k.Winners[p[1]] = new[] { p[2], p[3], p[4], p[5], p.Length > 6 ? p[6] : "0", p.Length > 7 ? p[7] : Analyzer.Display(p[1]) };
            }
            return k;
        }

        public class Diff
        {
            public List<string> Added = new List<string>(), Removed = new List<string>(), Enabled = new List<string>(), Disabled = new List<string>(), Moved = new List<string>(), Flags = new List<string>();
            public List<string[]> WinnerChanges = new List<string[]>();   // display, family, was, now, graphics(1/0)
            public List<string[]> FileEdits = new List<string[]>();       // display, family, mod, graphics
            public bool Empty { get { return Added.Count + Removed.Count + Enabled.Count + Disabled.Count + Moved.Count + Flags.Count + WinnerChanges.Count + FileEdits.Count == 0; } }
            public int GraphicsChanges { get { return WinnerChanges.Count(w => w[4] == "1") + FileEdits.Count(f => f[3] == "1"); } }
        }

        public Diff Compare(Analysis a)
        {
            var d = new Diff();
            var then = Mods.ToDictionary(m => m[0], m => m, StringComparer.OrdinalIgnoreCase);
            var now = a.Store.Mods.ToDictionary(m => m.Folder, m => m, StringComparer.OrdinalIgnoreCase);
            Func<string, string> nm = f => { ModEntry m; if (now.TryGetValue(f, out m)) return m.DisplayName; string[] t; return then.TryGetValue(f, out t) ? t[1] : f; };
            foreach (var m in a.Store.Mods) if (!then.ContainsKey(m.Folder)) d.Added.Add(m.DisplayName + (m.Enabled ? "" : " (disabled)"));
            foreach (var t in Mods) if (!now.ContainsKey(t[0])) d.Removed.Add(t[1]);
            foreach (var t in Mods)
            {
                ModEntry m; if (!now.TryGetValue(t[0], out m)) continue;
                if (t[2] == "1" && !m.Enabled) d.Disabled.Add(m.DisplayName);
                if (t[2] == "0" && m.Enabled) d.Enabled.Add(m.DisplayName);
                if ((t[3] == "1") != m.Overwrite) d.Flags.Add(m.DisplayName + ": Overwrite " + (m.Overwrite ? "on" : "off"));
            }
            // order: mods kept in both lists that are not on the longest common subsequence moved
            var common = Mods.Select(t => t[0]).Where(now.ContainsKey).ToList();
            var nowOrder = a.Store.Mods.Select(m => m.Folder).Where(then.ContainsKey).ToList();
            var keep = Lcs(common, nowOrder);
            foreach (var f in nowOrder) if (!keep.Contains(f)) d.Moved.Add(nm(f) + "  #" + (common.IndexOf(f) + 1) + " → #" + (nowOrder.IndexOf(f) + 1));
            var cur = a.Targets.ToDictionary(t => t.Key, t => t);
            foreach (var kv in Winners)
            {
                Target t; cur.TryGetValue(kv.Key, out t);
                bool gfx = t != null ? t.Class.Graphics : kv.Value[4] == "1";
                string disp = t != null ? t.Display : kv.Value[5];
                if (t == null) { d.WinnerChanges.Add(new[] { disp, kv.Value[1], nm(kv.Value[0]), "(vanilla — nothing replaces it now)", gfx ? "1" : "0" }); continue; }
                var w = t.Winner;
                if (!w.Mod.Folder.Equals(kv.Value[0], StringComparison.OrdinalIgnoreCase)) { d.WinnerChanges.Add(new[] { disp, t.Class.Family, nm(kv.Value[0]), w.Mod.DisplayName, gfx ? "1" : "0" }); continue; }
                try
                {
                    if (w.Source != null && File.Exists(w.Source) && kv.Value[2] != "0")
                    {
                        var fi = new FileInfo(w.Source);
                        if (fi.Length.ToString() != kv.Value[2] || fi.LastWriteTimeUtc.Ticks.ToString() != kv.Value[3]) d.FileEdits.Add(new[] { disp, t.Class.Family, w.Mod.DisplayName, gfx ? "1" : "0" });
                    }
                }
                catch { }
            }
            foreach (var t in a.Targets) if (!Winners.ContainsKey(t.Key)) d.WinnerChanges.Add(new[] { t.Display, t.Class.Family, "(vanilla)", t.Winner.Mod.DisplayName, t.Class.Graphics ? "1" : "0" });
            return d;
        }

        static HashSet<string> Lcs(List<string> a, List<string> b)
        {
            int n = a.Count, m = b.Count; var dp = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--) for (int j = m - 1; j >= 0; j--) dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            var res = new HashSet<string>(); int x = 0, y = 0;
            while (x < n && y < m) { if (a[x] == b[y]) { res.Add(a[x]); x++; y++; } else if (dp[x + 1, y] >= dp[x, y + 1]) x++; else y++; }
            return res;
        }
    }

    /// State of a "find the culprit" session (binary search by disabling half the suspects at a time).
    public class Bisect
    {
        public List<string> Suspects = new List<string>();     // folders still under suspicion
        public List<string> Testing = new List<string>();      // folders disabled in the current round
        public List<string> OriginallyEnabled = new List<string>();
        public List<string> PluginsOn = new List<string>();     // ASI plugins (relative paths) that were on when the session started
        public int Round; public string Scope = ""; public DateTime Started = DateTime.Now;
        public List<string> History = new List<string>();

        public static string PathFor(string root) { return Path.Combine(root, "bisect.txt"); }

        public void Save(string file)
        {
            var sb = new StringBuilder("#LMLSAGE-BISECT 1\n");
            sb.Append("round\t" + Round + "\nscope\t" + Scope + "\nstarted\t" + Started.ToString("o") + "\n");
            foreach (var s in Suspects) sb.Append("S\t" + s + "\n");
            foreach (var s in Testing) sb.Append("T\t" + s + "\n");
            foreach (var s in OriginallyEnabled) sb.Append("E\t" + s + "\n");
            foreach (var s in PluginsOn) sb.Append("P\t" + s + "\n");
            foreach (var s in History) sb.Append("H\t" + s.Replace("\n", " ") + "\n");
            BackupManager.SafeWrite(file, Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public static Bisect Load(string file)
        {
            if (!File.Exists(file)) return null;
            var b = new Bisect();
            string[] all; try { all = File.ReadAllLines(file, Encoding.UTF8); } catch { return null; }
            foreach (var line in all)
            {
                int t = line.IndexOf('\t'); if (t < 0) continue;
                string k = line.Substring(0, t), v = line.Substring(t + 1);
                if (k == "round") int.TryParse(v, out b.Round); else if (k == "scope") b.Scope = v;
                else if (k == "started") DateTime.TryParse(v, null, System.Globalization.DateTimeStyles.RoundtripKind, out b.Started);
                else if (k == "S") b.Suspects.Add(v); else if (k == "T") b.Testing.Add(v); else if (k == "E") b.OriginallyEnabled.Add(v); else if (k == "P") b.PluginsOn.Add(v); else if (k == "H") b.History.Add(v);
            }
            return b;
        }

        /// Splits the suspects into two halves, keeping each patch/addon together with the mod it patches so
        /// disabling one half never leaves a patch running without its base mod.
        public static List<string> PickHalf(List<string> suspects, Func<string, string, bool> belongsTogether)
        {
            var groups = new List<List<string>>();
            foreach (var s in suspects)
            {
                var g = groups.FirstOrDefault(x => x.Any(y => belongsTogether(s, y) || belongsTogether(y, s)));
                if (g != null) g.Add(s); else groups.Add(new List<string> { s });
            }
            groups = groups.OrderByDescending(g => g.Count).ToList();
            var half = new List<string>(); int target = suspects.Count / 2, left = 0;
            var other = new List<string>();
            foreach (var g in groups) { if (left + g.Count <= Math.Max(1, target) || half.Count == 0) { half.AddRange(g); left += g.Count; } else other.AddRange(g); }
            if (other.Count == 0 && half.Count > 1) { other.Add(half[half.Count - 1]); half.RemoveAt(half.Count - 1); }   // never test "everything at once"
            return half;
        }
    }
}
