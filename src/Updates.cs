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
        /// Mods whose Nexus page shows a newer version. A version mismatch alone isn't trusted when the files in the setup
        /// say otherwise: authors often forget to raise the version in install.xml or on the page, so a mod is treated as
        /// current when (1) it was installed after the newest upload on Nexus, (2) its folder name carries the latest
        /// version or that upload's archive name, (3) its version matches any current (non-archived) file on Nexus,
        /// or (4) you marked that version as up to date.
        public static List<ModUpdate> CheckMods(IList<ModEntry> mods, Func<ModEntry, int?> nexusId, WebFetcher web, Action<int, int, string> progress, out int checkedCount, out string error, bool useCache = true,
            Func<ModEntry, DateTime?> installedAt = null, Dictionary<string, string> ignored = null)
        {
            var res = new List<ModUpdate>(); checkedCount = 0; error = null; Trusted = 0;
            var todo = mods.Where(m => !m.FolderMissing && nexusId(m).HasValue).GroupBy(m => nexusId(m).Value).ToList();
            int i = 0;
            foreach (var g in todo)
            {
                i++; var m = g.First();
                if (progress != null) progress(i, todo.Count, m.DisplayName);
                var fr = web.FetchNexus(g.Key, useCache);
                if (fr.Error != null || string.IsNullOrEmpty(fr.Version)) { error = fr.Error ?? "no version on the Nexus page of " + m.DisplayName; if (error.Contains("401")) break; continue; }
                checkedCount++;
                foreach (var mm in g)
                {
                    string inst = mm.Info != null ? mm.Info.Version : "";
                    if (!IsNewer(fr.Version, inst)) continue;
                    string why = CurrentAnyway(mm, inst, fr, installedAt, ignored);
                    if (why != null) { Trusted++; continue; }
                    res.Add(new ModUpdate { Folder = mm.Folder, Name = mm.DisplayName, Installed = inst, Latest = fr.Version, Url = fr.Url, Updated = fr.Updated });
                }
            }
            return res;
        }

        /// Mods a version mismatch flagged but the setup shows to be current (last check).
        public static int Trusted;

        static string CurrentAnyway(ModEntry m, string inst, FetchResult fr, Func<ModEntry, DateTime?> installedAt, Dictionary<string, string> ignored)
        {
            string ig;
            if (ignored != null && ignored.TryGetValue(m.Folder, out ig) && !IsNewer(fr.Version, ig)) return "marked up to date";
            string esc = Regex.Escape((fr.Version ?? "").Trim().TrimStart('v', 'V'));
            if (esc.Length > 0 && Regex.IsMatch(m.Folder ?? "", @"(^|[^0-9.])v?" + esc.Replace("\\.", "[._-]") + @"($|[^0-9])", RegexOptions.IgnoreCase)) return "folder name has the latest version";
            if (fr.Files.Any(f => f.Category == "MAIN" && !string.IsNullOrEmpty(f.Version) && !IsNewer(f.Version, inst) && !IsNewer(inst, f.Version))) return "the installed version is a current main file on Nexus";
            long newest = Math.Max(fr.UpdatedTs, fr.Files.Count > 0 ? fr.Files.Max(f => f.Uploaded) : 0);
            if (newest > 0)
            {
                string stamp = newest.ToString();
                if ((m.Folder ?? "").Contains(stamp)) return "folder name carries the upload's timestamp";
                if (installedAt != null)
                {
                    var at = installedAt(m);
                    var up = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(newest).ToLocalTime();
                    if (at.HasValue && at.Value >= up.AddHours(-6)) return "installed after the newest upload";
                }
            }
            return null;
        }

        /// When the mod landed in the setup: the newest creation time of its folder and its install.xml/top files.
        public static DateTime? InstalledAt(string folder)
        {
            try
            {
                if (!Directory.Exists(folder)) return null;
                var t = Directory.GetCreationTime(folder);
                foreach (var f in Directory.GetFiles(folder).Take(40)) { var c = File.GetCreationTime(f); if (c > t) t = c; }
                return t;
            }
            catch { return null; }
        }

        // ---- "this version is up to date" (per mod folder)
        public static Dictionary<string, string> LoadIgnored(string file)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { if (File.Exists(file)) foreach (var l in File.ReadAllLines(file, Encoding.UTF8)) { var p = l.Split('\t'); if (p.Length >= 2 && p[0].Length > 0) d[p[0]] = p[1]; } } catch { }
            return d;
        }

        public static void SaveIgnored(string file, Dictionary<string, string> d)
        {
            try { File.WriteAllLines(file, d.Select(kv => kv.Key + "\t" + kv.Value), Encoding.UTF8); } catch { }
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
        public class SageCheck { public bool Newer; public string Latest, Url, Source, Error; }

        public const int NexusModId = 12032;
        public const string NexusPage = "https://www.nexusmods.com/reddeadredemption2/mods/12032";

        /// Sage's own newest version. Tries the GitHub release, then the VERSION file in the repo, then the Nexus page,
        /// and takes the highest one it could read. Manual checks bypass the cache.
        public static SageCheck CheckSageFull(WebFetcher web, bool useCache)
        {
            var res = new SageCheck { Url = NexusPage + "?tab=files" };
            var errs = new List<string>();
            Action<string, string, string> seen = (ver, url, src) =>
            {
                ver = (ver ?? "").Trim().TrimStart('v', 'V');
                if (!Regex.IsMatch(ver, @"^\d+(\.\d+)*")) return;
                if (res.Latest == null || IsNewer(ver, res.Latest)) { res.Latest = ver; res.Source = src; if (url != null) res.Url = url; }
            };
            bool c;
            try
            {
                var json = web.Get("https://api.github.com/repos/rams95blue/LMLSage/releases/latest", new Dictionary<string, string> { { "Accept", "application/vnd.github+json" } }, useCache, out c);
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                object t, u; d.TryGetValue("tag_name", out t); d.TryGetValue("html_url", out u);
                seen(Convert.ToString(t), u != null ? Convert.ToString(u) : null, "GitHub release");
            }
            catch (Exception ex) { errs.Add("GitHub release: " + WebFetcher.Describe(ex)); }
            try
            {
                var txt = web.Get("https://raw.githubusercontent.com/rams95blue/LMLSage/main/VERSION", null, useCache, out c);
                seen(txt.Split('\n')[0], SharedRules.RepoUrl + "/releases", "GitHub");
            }
            catch (Exception ex) { errs.Add("GitHub: " + WebFetcher.Describe(ex)); }
            try
            {
                var fr = web.FetchNexus(NexusModId, useCache);
                if (fr.Version != null) seen(fr.Version, NexusPage + "?tab=files", "Nexus");
                else if (fr.Error != null) errs.Add(fr.Error);
            }
            catch (Exception ex) { errs.Add("Nexus: " + WebFetcher.Describe(ex)); }
            if (res.Latest == null) res.Error = errs.Count > 0 ? string.Join("; ", errs) : "no version found";
            res.Newer = res.Latest != null && IsNewer(res.Latest, AppInfo.Version);
            return res;
        }

        public static bool CheckSage(WebFetcher web, out string latestTag, out string url)
        {
            var r = CheckSageFull(web, true);
            latestTag = r.Latest; url = r.Url;
            return r.Newer;
        }

        /// The Nexus API key's owner, or an error ("401 … check your key").
        public static string ValidateNexusKey(WebFetcher web, string key, out string error)
        {
            error = null;
            try
            {
                bool c;
                var json = web.Get("https://api.nexusmods.com/v1/users/validate.json", new Dictionary<string, string> { { "apikey", key.Trim() }, { "Application-Name", "Sage" }, { "Application-Version", AppInfo.Version } }, false, out c);
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                object n, p; d.TryGetValue("name", out n); d.TryGetValue("is_premium", out p);
                return Convert.ToString(n) + (p is bool && (bool)p ? " (premium)" : "");
            }
            catch (Exception ex) { error = WebFetcher.Describe(ex); return null; }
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
