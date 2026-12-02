using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace LmlSage
{
    /// A portable description of a setup (no file paths), for asking for help or comparing with someone else's.
    public class SharedSetup
    {
        public string Sage = AppInfo.Version, When = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Game = "", Lml = "";
        public List<SharedMod> Mods = new List<SharedMod>();
        public List<SharedPlugin> Plugins = new List<SharedPlugin>();
    }
    public class SharedMod { public string Folder = "", Name = "", Version = "", Author = "", Link = "", Category = ""; public bool Enabled, Overwrite; }
    public class SharedPlugin { public string Name = "", Version = ""; public bool Enabled; }

    public class SetupComparison
    {
        public List<SharedMod> OnlyTheirs = new List<SharedMod>();
        public List<ModEntry> OnlyMine = new List<ModEntry>();
        public List<string> VersionDiffs = new List<string>(), EnabledDiffs = new List<string>(), OrderDiffs = new List<string>(), PluginDiffs = new List<string>();
        public int Common;
        public string Game = "";
    }

    public static class SetupShare
    {
        public const string Extension = ".lmlsage";

        public static SharedSetup Build(Analysis a, Func<ModEntry, string> link, Func<ModEntry, string> category, List<PluginInfo> plugins, string gameBuild)
        {
            var s = new SharedSetup { Game = gameBuild ?? "", Lml = a.Lml != null ? a.Lml.Short : "" };
            foreach (var m in a.Store.Mods)
                s.Mods.Add(new SharedMod
                {
                    Folder = m.Folder, Name = m.DisplayName, Version = m.Info != null ? m.Info.Version : "", Author = m.Info != null ? m.Info.Author : "",
                    Link = link(m) ?? "", Category = category(m) ?? "", Enabled = m.Enabled, Overwrite = m.Overwrite
                });
            if (plugins != null) foreach (var p in plugins) s.Plugins.Add(new SharedPlugin { Name = p.Name, Version = p.Version, Enabled = p.Enabled });
            return s;
        }

        /// Writes a .lmlsage file: a zip with setup.json, the Doctor report (paths removed) and a short readme.
        public static void Export(string file, SharedSetup s, string reportHtml, string gameDir)
        {
            string json = new JavaScriptSerializer().Serialize(s);
            if (!string.IsNullOrEmpty(gameDir) && reportHtml != null)
            {
                reportHtml = reportHtml.Replace(gameDir, "&lt;game folder&gt;").Replace(gameDir.Replace('\\', '/'), "&lt;game folder&gt;");
                reportHtml = System.Text.RegularExpressions.Regex.Replace(reportHtml, @"[A-Za-z]:\\Users\\[^\\<""\s]+", "&lt;user folder&gt;");
            }
            string tmp = file + ".tmp";
            if (File.Exists(tmp)) File.Delete(tmp);
            using (var z = ZipFile.Open(tmp, ZipArchiveMode.Create))
            {
                Put(z, "setup.json", json);
                if (reportHtml != null) Put(z, "report.html", reportHtml);
                Put(z, "README.txt", "LML Sage setup export (" + s.When + ")\r\nOpen it in LML Sage: Troubleshoot → Compare with a shared setup…\r\nreport.html opens in any browser. No file paths or account data are included.\r\n");
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
        }

        static void Put(ZipArchive z, string name, string text)
        {
            var e = z.CreateEntry(name, CompressionLevel.Optimal);
            using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(text);
        }

        public static SharedSetup Load(string file)
        {
            string json;
            if (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) json = File.ReadAllText(file, Encoding.UTF8);
            else
                using (var z = ZipFile.OpenRead(file))
                {
                    var e = z.GetEntry("setup.json");
                    if (e == null) throw new InvalidDataException("This file has no setup.json inside; it isn't an LML Sage setup export.");
                    using (var r = new StreamReader(e.Open(), Encoding.UTF8)) json = r.ReadToEnd();
                }
            var s = new JavaScriptSerializer().Deserialize<SharedSetup>(json);
            if (s == null || s.Mods == null) throw new InvalidDataException("The setup file is empty or damaged.");
            return s;
        }

        static string Key(string s) { return SharedRules.Norm(s); }

        /// Finds my mod for one of theirs: same folder, same Nexus link, or same name.
        public static Dictionary<SharedMod, ModEntry> Pair(SharedSetup theirs, IList<ModEntry> mine, Func<ModEntry, string> link)
        {
            var res = new Dictionary<SharedMod, ModEntry>();
            var used = new HashSet<ModEntry>();
            foreach (var t in theirs.Mods)
            {
                var m = mine.FirstOrDefault(x => !used.Contains(x) && x.Folder.Equals(t.Folder, StringComparison.OrdinalIgnoreCase))
                     ?? mine.FirstOrDefault(x => !used.Contains(x) && t.Link.Length > 0 && Util.NexusModId(t.Link).HasValue && Util.NexusModId(t.Link) == Util.NexusModId(link(x)))
                     ?? mine.FirstOrDefault(x => !used.Contains(x) && Key(x.DisplayName) == Key(t.Name));
                if (m != null) { res[t] = m; used.Add(m); }
            }
            return res;
        }

        public static SetupComparison Compare(SharedSetup theirs, IList<ModEntry> mine, Func<ModEntry, string> link, List<PluginInfo> myPlugins, string myGame)
        {
            var c = new SetupComparison();
            var pair = Pair(theirs, mine, link);
            c.Common = pair.Count;
            c.OnlyTheirs = theirs.Mods.Where(t => !pair.ContainsKey(t)).ToList();
            c.OnlyMine = mine.Where(m => !pair.ContainsValue(m) && !m.FolderMissing).ToList();
            foreach (var kv in pair)
            {
                string mv = kv.Value.Info != null ? kv.Value.Info.Version : "";
                if (kv.Key.Version.Length > 0 && mv.Length > 0 && !string.Equals(kv.Key.Version, mv, StringComparison.OrdinalIgnoreCase)) c.VersionDiffs.Add(kv.Value.DisplayName + ": yours " + mv + ", theirs " + kv.Key.Version);
                if (kv.Key.Enabled != kv.Value.Enabled) c.EnabledDiffs.Add(kv.Value.DisplayName + ": " + (kv.Value.Enabled ? "enabled" : "disabled") + " for you, " + (kv.Key.Enabled ? "enabled" : "disabled") + " for them");
            }
            // order: common mods in their order vs mine; report mods off the longest common subsequence
            var theirsOrder = theirs.Mods.Where(pair.ContainsKey).Select(t => pair[t]).ToList();
            var mineOrder = mine.Where(pair.ContainsValue).ToList();
            var keep = Lcs(theirsOrder, mineOrder);
            foreach (var m in mineOrder.Where(x => !keep.Contains(x)))
                c.OrderDiffs.Add(m.DisplayName + ": #" + (mineOrder.IndexOf(m) + 1) + " for you, #" + (theirsOrder.IndexOf(m) + 1) + " for them (counting shared mods only)");
            if (myPlugins != null && theirs.Plugins != null)
            {
                foreach (var p in theirs.Plugins.Where(p => p.Enabled && !myPlugins.Any(q => q.Enabled && q.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)))) c.PluginDiffs.Add("They have " + p.Name + (p.Version.Length > 0 ? " " + p.Version : "") + ", you don't");
                foreach (var p in myPlugins.Where(p => p.Enabled && !theirs.Plugins.Any(q => q.Enabled && q.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)))) c.PluginDiffs.Add("You have " + p.Name + ", they don't");
            }
            if (theirs.Game.Length > 0 && !string.IsNullOrEmpty(myGame) && theirs.Game != myGame) c.Game = "Game build: yours " + myGame + ", theirs " + theirs.Game;
            return c;
        }

        /// My list with the mods we share put in their relative order; mods only I have keep their places.
        public static List<ModEntry> AdoptOrder(SharedSetup theirs, IList<ModEntry> mine, Func<ModEntry, string> link)
        {
            var pair = Pair(theirs, mine, link);
            var theirsOrder = new Queue<ModEntry>(theirs.Mods.Where(pair.ContainsKey).Select(t => pair[t]));
            var common = new HashSet<ModEntry>(pair.Values);
            return mine.Select(m => common.Contains(m) ? theirsOrder.Dequeue() : m).ToList();
        }

        /// Plain-text summary for forum posts and Discord.
        public static string Markdown(SharedSetup s)
        {
            var sb = new StringBuilder();
            sb.AppendLine("**My LML setup** (LML Sage " + s.Sage + (s.Game.Length > 0 ? ", game " + s.Game : "") + (s.Lml.Length > 0 ? ", " + s.Lml : "") + ")");
            sb.AppendLine("Load order, top to bottom (bottom wins):");
            int i = 0;
            foreach (var m in s.Mods)
            {
                i++;
                sb.AppendLine(i + ". " + (m.Enabled ? "" : "~~") + m.Name + (m.Version.Length > 0 ? " " + m.Version : "") + (m.Enabled ? "" : "~~ (off)") + (m.Overwrite ? " [overwrite]" : "") + (m.Link.Length > 0 ? " <" + m.Link + ">" : ""));
            }
            if (s.Plugins.Count > 0) sb.AppendLine("ASI plugins: " + string.Join(", ", s.Plugins.Select(p => p.Name + (p.Enabled ? "" : " (off)"))));
            return sb.ToString();
        }

        static HashSet<ModEntry> Lcs(List<ModEntry> a, List<ModEntry> b)
        {
            int n = a.Count, m = b.Count; var dp = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--) for (int j = m - 1; j >= 0; j--) dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            var res = new HashSet<ModEntry>(); int x = 0, y = 0;
            while (x < n && y < m) { if (a[x] == b[y]) { res.Add(a[x]); x++; y++; } else if (dp[x + 1, y] >= dp[x, y + 1]) x++; else y++; }
            return res;
        }
    }
}
