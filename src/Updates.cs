using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LmlSage
{
    public class ModUpdate
    {
        public string Folder, Name, Installed, Latest, Url, Updated;
    }

    /// Mod update checks (Nexus API), Sage's own update check (GitHub releases) and game-build tracking.
    public static class Updates
    {
        // ---------------------------------------------------------------- versions
        static List<int> Nums(string v) { return Regex.Matches(v ?? "", @"\d+").Cast<Match>().Select(m => { int x; int.TryParse(m.Value.Length > 9 ? m.Value.Substring(0, 9) : m.Value, out x); return x; }).ToList(); }

        /// True when `latest` is clearly newer than `installed`. Unparseable or equal versions count as not newer.
        public static bool IsNewer(string latest, string installed)
        {
            string a = (latest ?? "").Trim().TrimStart('v', 'V'), b = (installed ?? "").Trim().TrimStart('v', 'V');
            if (a.Length == 0 || b.Length == 0 || string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return false;
            var x = Nums(a); var y = Nums(b);
            if (x.Count == 0 || y.Count == 0) return false;
            for (int i = 0; i < Math.Max(x.Count, y.Count); i++)
            {
                int p = i < x.Count ? x[i] : 0, q = i < y.Count ? y[i] : 0;
                if (p != q) return p > q;
            }
            return false;
        }

        // ---------------------------------------------------------------- mod updates (needs a Nexus API key)
        public static List<ModUpdate> CheckMods(IList<ModEntry> mods, Func<ModEntry, int?> nexusId, WebFetcher web, Action<int, int, string> progress, out int checkedCount, out string error)
        {
            var res = new List<ModUpdate>(); checkedCount = 0; error = null;
            var todo = mods.Where(m => !m.FolderMissing && nexusId(m).HasValue).GroupBy(m => nexusId(m).Value).ToList();
            int i = 0;
            foreach (var g in todo)
            {
                i++; var m = g.First();
                if (progress != null) progress(i, todo.Count, m.DisplayName);
                var fr = web.FetchNexus(g.Key, true);
                if (fr.Error != null) { error = fr.Error; if (fr.Error.Contains("401") || fr.Error.Contains("403")) break; continue; }
                checkedCount++;
                foreach (var mm in g)
                {
                    string inst = mm.Info != null ? mm.Info.Version : "";
                    if (IsNewer(fr.Version, inst))
                        res.Add(new ModUpdate { Folder = mm.Folder, Name = mm.DisplayName, Installed = inst, Latest = fr.Version, Url = fr.Url, Updated = fr.Updated });
                }
            }
            return res;
        }

        public static void Save(string file, List<ModUpdate> list, int checkedCount)
        {
            var sb = new StringBuilder("#LMLSAGE-UPDATES 1\nchecked\t" + DateTime.Now.ToString("o") + "\t" + checkedCount + "\n");
            foreach (var u in list) sb.Append("U\t" + string.Join("\t", new[] { u.Folder, u.Name, u.Installed, u.Latest, u.Url, u.Updated ?? "" }.Select(x => (x ?? "").Replace("\t", " "))) + "\n");
            BackupManager.SafeWrite(file, Encoding.UTF8.GetBytes(sb.ToString()));
        }

        public static List<ModUpdate> Load(string file, out DateTime? when, out int checkedCount)
        {
            var res = new List<ModUpdate>(); when = null; checkedCount = 0;
            if (!File.Exists(file)) return res;
            string[] all; try { all = File.ReadAllLines(file, Encoding.UTF8); } catch { return res; }
            foreach (var line in all)
            {
                var p = line.Split('\t');
                if (p[0] == "checked" && p.Length >= 3) { DateTime t; if (DateTime.TryParse(p[1], null, System.Globalization.DateTimeStyles.RoundtripKind, out t)) when = t; int.TryParse(p[2], out checkedCount); }
                else if (p[0] == "U" && p.Length >= 6) res.Add(new ModUpdate { Folder = p[1], Name = p[2], Installed = p[3], Latest = p[4], Url = p[5], Updated = p.Length > 6 ? p[6] : "" });
            }
            return res;
        }

        // ---------------------------------------------------------------- Sage itself (GitHub releases, no key needed)
        public static bool CheckSage(WebFetcher web, out string latestTag, out string url)
        {
            latestTag = null; url = SharedRules.RepoUrl + "/releases";
            try
            {
                bool c;
                var json = web.Get("https://api.github.com/repos/rams95blue/LMLSage/releases/latest", new Dictionary<string, string> { { "Accept", "application/vnd.github+json" } }, true, out c);
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                object t, u; d.TryGetValue("tag_name", out t); d.TryGetValue("html_url", out u);
                latestTag = Convert.ToString(t); if (u != null) url = Convert.ToString(u);
                return IsNewer(latestTag, AppInfo.Version);
            }
            catch { return false; }
        }

        // ---------------------------------------------------------------- game build
        public static string GameBuild(string gameDir, VfsLogFacts vfs)
        {
            try
            {
                string exe = Path.Combine(gameDir ?? "", "RDR2.exe");
                if (File.Exists(exe))
                {
                    var fv = FileVersionInfo.GetVersionInfo(exe);
                    string v = (fv.FileVersion ?? "").Trim();
                    if (Regex.IsMatch(v, @"^\d+(\.\d+){1,3}$")) return v;
                }
            }
            catch { }
            return vfs != null && !string.IsNullOrEmpty(vfs.GameVersion) ? vfs.GameVersion : null;
        }

        /// Remembers the game build per install; returns the previous one when it changed since the last run.
        public static string TrackGameBuild(string root, string build, out DateTime? previousSeen)
        {
            previousSeen = null;
            if (string.IsNullOrEmpty(build) || root == null) return null;
            string f = Path.Combine(root, "gamebuild.txt");
            string prev = null; DateTime when = DateTime.MinValue; string changedFrom = null; DateTime changedAt = DateTime.MinValue;
            try
            {
                if (File.Exists(f))
                    foreach (var line in File.ReadAllLines(f))
                    {
                        var p = line.Split('\t');
                        if (p[0] == "build" && p.Length >= 3) { prev = p[1]; DateTime.TryParse(p[2], null, System.Globalization.DateTimeStyles.RoundtripKind, out when); }
                        if (p[0] == "changed" && p.Length >= 3) { changedFrom = p[1]; DateTime.TryParse(p[2], null, System.Globalization.DateTimeStyles.RoundtripKind, out changedAt); }
                    }
            }
            catch { }
            if (prev != null && prev != build) { changedFrom = prev; changedAt = DateTime.Now; }
            try { BackupManager.SafeWrite(f, Encoding.UTF8.GetBytes("build\t" + build + "\t" + DateTime.Now.ToString("o") + "\n" + (changedFrom != null ? "changed\t" + changedFrom + "\t" + changedAt.ToString("o") + "\n" : ""))); } catch { }
            // report a change for two weeks after it was first seen
            if (changedFrom != null && changedFrom != build && (DateTime.Now - changedAt).TotalDays < 14) { previousSeen = changedAt; return changedFrom; }
            return null;
        }
    }
}
