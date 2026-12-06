// Analyzer: builds LML's virtual file system from install.xml files, predicts the winner of every
// overridden game file, and turns that into ranked, plain-language findings.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LmlSage
{
    public class FixAction
    {
        public string Kind;      // disable | enable | moveAfter | moveBefore | moveBottom | moveTop | removeMissing
        public string Mod;       // folder
        public string Other;     // folder
        public string Label;
    }

    public class Finding
    {
        public Severity Sev;
        public string Area;
        public string Title;
        public string Detail;
        public string Fix;
        public List<string> Mods = new List<string>();
        public List<FixAction> Actions = new List<FixAction>();
        public override string ToString() { return "[" + Sev + "] " + Area + ": " + Title; }
        /// Stable identity across re-analysis (numbers in titles change), used for muting.
        public string Key { get { return Area + "|" + Regex.Replace(Title ?? "", @"\d+", "#") + "|" + string.Join(",", Mods.OrderBy(x => x)); } }
    }

    public class Provider
    {
        public ModEntry Mod; public int Order; public InstallEntry Entry; public string Source;
    }

    public class Target
    {
        public string Key, Kind, Display;
        public List<Provider> Providers = new List<Provider>();
        public FileClass Class;
        public Provider Winner { get { return Providers[Providers.Count - 1]; } }
        public List<ModEntry> DistinctMods() { var l = new List<ModEntry>(); foreach (var p in Providers) if (!l.Contains(p.Mod)) l.Add(p.Mod); return l; }
        public bool IsConflict { get { return DistinctMods().Count > 1; } }
    }

    public class ModStats
    {
        public int Targets, Wins, Losses, Missing, StreamAssets, Replacements, DataFiles;
        public List<string> MissingFiles = new List<string>();
        public List<InstallEntry> MissingEntries = new List<InstallEntry>();
        public HashSet<ModEntry> LosesTo = new HashSet<ModEntry>();
        public HashSet<ModEntry> Beats = new HashSet<ModEntry>();
        public List<string> InternalDuplicates = new List<string>();
        public List<string> EmptyStreamDirs = new List<string>();
        public int Declared;
        public long Bytes;
        public long TextureBytes; public int TextureFiles;   // winning .ytd texture dictionaries this mod puts in the game
    }

    public class LogFacts
    {
        public DateTime? ModManagerLogTime;
        public Dictionary<string, string> LastOverwriteWinner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // target -> mod name
        public Dictionary<string, List<string>> MissingByMod = new Dictionary<string, List<string>>();
        public int Warnings, Errors;
        public List<string> ErrorLines = new List<string>();
        public List<string> PoolCrashPools = new List<string>();
        public Dictionary<string, int> ScriptErrorsByAsi = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int NativeErrors;
        public List<string> AsiLoaderFailures = new List<string>();
        public string ShaderReplace;
    }

    public class Analysis
    {
        public LmlStore Store;
        public List<Target> Targets = new List<Target>();
        public Dictionary<string, Target> ByKey = new Dictionary<string, Target>();
        public Dictionary<ModEntry, ModStats> Stats = new Dictionary<ModEntry, ModStats>();
        public List<Finding> Findings = new List<Finding>();
        public LogFacts Logs = new LogFacts();
        public List<string> AsiFiles = new List<string>();
        public List<ScriptFile> Scripts = new List<ScriptFile>();
        public List<ModBinding> Keys = new List<ModBinding>();
        public List<string> Facts = new List<string>();
        public LmlInfo Lml;
        public VfsLogFacts VfsLog;
        public List<KeyValuePair<string, Target>> LegacyCollisions = new List<KeyValuePair<string, Target>>();
        public DateTime When = DateTime.Now;
        public IEnumerable<Target> Conflicts { get { return Targets.Where(t => t.IsConflict); } }
        public ModStats StatsOf(ModEntry m) { ModStats s; return Stats.TryGetValue(m, out s) ? s : new ModStats(); }
        public int Count(Severity s) { return Findings.Count(f => f.Sev == s); }
    }

    /// Case-insensitive, cached directory access (thousands of lookups on big texture mods).
    public class DirCache
    {
        readonly Dictionary<string, Dictionary<string, string>> cache = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> Entries(string dir)
        {
            Dictionary<string, string> d;
            if (cache.TryGetValue(dir, out d)) return d;
            d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { foreach (var e in Directory.EnumerateFileSystemEntries(dir)) d[Path.GetFileName(e)] = e; } catch { }
            cache[dir] = d; return d;
        }
        public string Resolve(string baseDir, string rel)
        {
            rel = Util.NormRel(rel);
            string cur = baseDir;
            if (rel.Length == 0) return Directory.Exists(cur) ? cur : null;
            foreach (var part in rel.Split('/'))
            {
                if (part == "." || part.Length == 0) continue;
                if (part == "..") { cur = Path.GetDirectoryName(cur); if (cur == null) return null; continue; }
                string nx;
                if (!Entries(cur).TryGetValue(part, out nx)) return null;
                cur = nx;
            }
            return cur;
        }
        public List<string> Files(string dir)
        {
            var l = new List<string>();
            foreach (var kv in Entries(dir)) if (File.Exists(kv.Value)) l.Add(kv.Value);
            l.Sort(StringComparer.OrdinalIgnoreCase); return l;
        }
    }

    public static class Analyzer
    {
        public static Analysis Run(LmlStore store, Action<string> progress = null)
        {
            var a = new Analysis { Store = store };
            var dc = new DirCache();
            progress = progress ?? (s => { });
            int order = 0;
            foreach (var m in store.Mods)
            {
                order++;
                var st = new ModStats(); a.Stats[m] = st;
                if (!m.Enabled || m.Info == null || m.Info.ParseError != null) continue;
                progress("Indexing " + m.DisplayName);
                string modDir = m.FullPath(store.LmlDir);
                var disabledRes = DisabledResources(m);
                var seen = new Dictionary<string, string>();
                foreach (var e in m.Info.Entries)
                {
                    if (e.ResourceScriptName.Length > 0 && disabledRes.Contains(e.ResourceScriptName)) continue;
                    st.Declared++;
                    var keys = new List<KeyValuePair<string, string>>(); // key, source
                    string src = dc.Resolve(modDir, e.FilePath);
                    switch (e.Kind)
                    {
                        case EntryKind.Replace:
                            if (src == null) { Miss(st, e, src); break; }
                            if (Directory.Exists(src)) { st.Missing++; st.MissingFiles.Add(e.FilePath + "  [is a folder but declared as <FileReplacement>; LML needs <FileReplacements> for folders]"); break; }
                            keys.Add(new KeyValuePair<string, string>("R|" + Util.NormGame(e.GamePath), src)); st.Replacements++;
                            break;
                        case EntryKind.ReplaceDir:
                            if (src == null || !Directory.Exists(src)) { Miss(st, e, src); break; }
                            foreach (var f in dc.Files(src)) { keys.Add(new KeyValuePair<string, string>("R|" + Util.NormGame(e.GamePath) + "/" + Path.GetFileName(f).ToLowerInvariant(), f)); st.Replacements++; }
                            break;
                        case EntryKind.Stream:
                            if (src == null || !File.Exists(src)) { Miss(st, e, src); break; }
                            keys.Add(new KeyValuePair<string, string>(StreamKey(Path.GetFileName(src)), src)); st.StreamAssets++;
                            break;
                        case EntryKind.StreamDir:
                            if (src == null || !Directory.Exists(src)) { Miss(st, e, src); break; }
                            if (!dc.Files(src).Any(x => Knowledge.IsStreamAsset(Path.GetFileName(x)))) st.EmptyStreamDirs.Add(e.FilePath);
                            foreach (var f in dc.Files(src))
                            {
                                string fn = Path.GetFileName(f);
                                if (fn.Equals("install.xml", StringComparison.OrdinalIgnoreCase) || !Knowledge.IsStreamAsset(fn)) continue;
                                keys.Add(new KeyValuePair<string, string>(StreamKey(fn), f)); st.StreamAssets++;
                            }
                            break;
                        case EntryKind.Data:
                            if (src == null || !File.Exists(src)) { Miss(st, e, src); break; }
                            string fnd = Path.GetFileName(src).ToLowerInvariant();
                            if (!Knowledge.IsAdditiveDataFile(e.DataType, fnd) && !e.AllowDuplicate)
                                keys.Add(new KeyValuePair<string, string>("D|" + e.DataType.ToUpperInvariant() + "|" + fnd, src));
                            st.DataFiles++;
                            break;
                    }
                    foreach (var kv in keys)
                    {
                        if (seen.ContainsKey(kv.Key)) { st.InternalDuplicates.Add(Display(kv.Key)); }
                        seen[kv.Key] = kv.Value;
                        Target t;
                        if (!a.ByKey.TryGetValue(kv.Key, out t))
                        {
                            t = new Target { Key = kv.Key, Kind = kv.Key.Substring(0, 1), Display = kv.Key.StartsWith("S|") ? Path.GetFileName(kv.Value).ToLowerInvariant() : Display(kv.Key) };
                            t.Class = t.Kind == "S" ? StreamClass(t.Display) : Knowledge.Classify(t.Display);
                            a.ByKey[kv.Key] = t; a.Targets.Add(t);
                        }
                        t.Providers.Add(new Provider { Mod = m, Order = order, Entry = e, Source = kv.Value });
                        try { st.Bytes += new FileInfo(kv.Value).Length; } catch { }
                    }
                }
            }
            foreach (var t in a.Targets)
            {
                var mods = t.DistinctMods();
                foreach (var m in mods) a.Stats[m].Targets++;
                if (mods.Count < 2) { a.Stats[mods[0]].Wins++; continue; }
                var w = t.Winner.Mod; a.Stats[w].Wins++;
                foreach (var m in mods) if (m != w) { a.Stats[m].Losses++; a.Stats[m].LosesTo.Add(w); a.Stats[w].Beats.Add(m); }
            }
            progress("Scanning legacy folders");
            Legacy(a, store);
            progress("Reading logs");
            LogReader.Read(store.GameDir, a.Logs);
            progress("Checking environment");
            Doctor.Environment(a);
            progress("Ranking findings");
            Doctor.ModFiles(a);
            Doctor.Conflicts(a);
            Doctor.Graphics(a);
            Doctor.Textures(a);
            Doctor.Quirks(a);
            try { Doctor.Scripts(a); } catch (Exception ex) { a.Facts.Add("Script check failed: " + ex.Message); }
            try { Doctor.Keys(a); } catch (Exception ex) { a.Facts.Add("Hotkey check failed: " + ex.Message); }
            try { Doctor.Extra(a); } catch (Exception ex) { a.Facts.Add("Extra checks failed: " + ex.Message); }
            try { DoctorWatcher.Check(a); } catch (Exception ex) { a.Facts.Add("Sage Watcher log check failed: " + ex.Message); }
            Doctor.LogFindings(a);
            var areaRank = new List<string> { "Graphics", "Logs", "Load order", "Conflict", "Environment", "Mod files" };
            a.Findings = a.Findings.OrderByDescending(f => f.Sev).ThenBy(f => areaRank.IndexOf(f.Area) < 0 ? 99 : areaRank.IndexOf(f.Area)).ToList();
            return a;
        }

        /// RAGE identifies streamed assets by joaat(name); "foo.ytd" and "0x<joaat(foo)>.ytd" are the same asset.
        public static uint Joaat(string s)
        {
            uint h = 0;
            foreach (char ch in s.ToLowerInvariant()) { h += ch; h += h << 10; h ^= h >> 6; }
            h += h << 3; h ^= h >> 11; h += h << 15; return h;
        }
        public static string StreamKey(string fileName)
        {
            string ext = Path.GetExtension(fileName).ToLowerInvariant();
            string stem = Path.GetFileNameWithoutExtension(fileName);
            bool hi = stem.EndsWith("+hi", StringComparison.OrdinalIgnoreCase) || stem.EndsWith("+hidr", StringComparison.OrdinalIgnoreCase);
            string suffix = "";
            if (hi) { int i = stem.LastIndexOf('+'); suffix = stem.Substring(i).ToLowerInvariant(); stem = stem.Substring(0, i); }
            var m = Regex.Match(stem, "^0x([0-9a-fA-F]{8})$");
            uint h = m.Success ? Convert.ToUInt32(m.Groups[1].Value, 16) : Joaat(stem);
            return "S|" + h.ToString("x8") + suffix + ext;
        }

        static void Miss(ModStats st, InstallEntry e, string src)
        {
            st.Missing++; st.MissingEntries.Add(e);
            st.MissingFiles.Add((e.FilePath.Length == 0 ? "(empty path)" : e.FilePath) + "  [" + e.Kind + (e.Line > 0 ? ", install.xml line " + e.Line : "") + "]");
        }

        static FileClass StreamClass(string name)
        {
            if (Regex.IsMatch(name, @"\.ymt$|\.ymf$")) return new FileClass { Family = "Streamed metadata", Graphics = false, Monolithic = true, ConflictSeverity = Severity.Medium, Why = "Streamed metadata with the same name; only one mod's copy is used." };
            bool gfx = Regex.IsMatch(name, @"^(gtxd|terrain|.*_lod|.*slod|.*sky|.*cloud|.*water|.*light)", RegexOptions.IgnoreCase);
            return new FileClass { Family = "Textures & models", Graphics = gfx, Monolithic = false, ConflictSeverity = Severity.Low, Why = "Two mods stream an asset with the same name; only the lower mod's asset is used." };
        }

        static void Legacy(Analysis a, LmlStore store)
        {
            string sdir = Path.Combine(store.LmlDir, "stream");
            if (Directory.Exists(sdir))
                foreach (var f in SafeEnum(sdir))
                {
                    Target t; if (!a.ByKey.TryGetValue(StreamKey(Path.GetFileName(f)), out t)) continue;
                    a.LegacyCollisions.Add(new KeyValuePair<string, Target>("lml/stream/" + f.Substring(sdir.Length + 1).Replace('\\', '/'), t));
                }
            string rdir = Path.Combine(store.LmlDir, "replace");
            if (Directory.Exists(rdir))
            {
                foreach (var f in SafeEnum(rdir))
                {
                    string rel = f.Substring(rdir.Length + 1).Replace('\\', '/').ToLowerInvariant();
                    int sl = rel.IndexOf('/'); if (sl < 0) continue;
                    string suffix = rel.Substring(sl + 1);
                    foreach (var t in a.Targets.Where(t => t.Kind == "R" && (t.Display.EndsWith("/" + suffix) || t.Display.EndsWith(":/" + suffix))))
                        a.LegacyCollisions.Add(new KeyValuePair<string, Target>("lml/replace/" + rel, t));
                }
            }
        }
        static List<string> SafeEnum(string d) { try { return Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).ToList(); } catch { return new List<string>(); } }

        public static string Display(string key)
        {
            if (key.StartsWith("R|")) return key.Substring(2);
            if (key.StartsWith("S|")) return key.Substring(2);
            if (key.StartsWith("D|")) { var p = key.Split('|'); return (p[1].Length > 0 ? p[1] + ": " : "data: ") + p[2]; }
            return key;
        }

        public static HashSet<string> DisabledResources(ModEntry m)
        {
            var res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (m.Info == null || m.Info.Groups.Count == 0) return res;
            var dis = new HashSet<string>(m.DisabledGroupNames(), StringComparer.OrdinalIgnoreCase);
            foreach (var g in m.Info.Groups) if (dis.Contains(g.Name)) foreach (var r in g.Resources) res.Add(r);
            return res;
        }

        public static string Md5(string file)
        {
            using (var md5 = MD5.Create()) using (var s = File.OpenRead(file))
                return BitConverter.ToString(md5.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }
    }

    public static class LogReader
    {
        public static void Read(string game, LogFacts f)
        {
            string mm = Path.Combine(game, "ModManager.log");
            if (File.Exists(mm))
            {
                f.ModManagerLogTime = File.GetLastWriteTime(mm);
                // Only the last session matters: start from the last "Loading" marker.
                var lines = SafeLines(mm);
                int start = 0;
                for (int i = lines.Count - 1; i >= 0; i--) if (lines[i].Contains("|ModManager.Core.UnmanagedHost|Loading")) { start = i; break; }
                var rxOver = new Regex(@"\|Overwriting (.+?) from (.+?)\s*$");
                var rxMiss = new Regex(@"\|Failed to find (replacement|data) file (.+?)\s*$");
                var rxParse = new Regex(@"\|Parsing installation file (.+?)\s*$");
                string currentFile = null;
                for (int i = start; i < lines.Count; i++)
                {
                    string l = lines[i];
                    var p = l.Split('|');
                    if (p.Length >= 2) { if (p[1] == "WARN") f.Warnings++; else if (p[1] == "ERROR" || p[1] == "FATAL") { f.Errors++; if (f.ErrorLines.Count < 40) f.ErrorLines.Add(p.Length > 3 ? p[3].Trim() : l); } }
                    var m = rxParse.Match(l); if (m.Success) { currentFile = m.Groups[1].Value; continue; }
                    m = rxOver.Match(l); if (m.Success) { f.LastOverwriteWinner[m.Groups[1].Value.Trim().ToLowerInvariant()] = m.Groups[2].Value.Trim(); continue; }
                    m = rxMiss.Match(l);
                    if (m.Success && currentFile != null)
                    {
                        string mod = Path.GetFileName(Path.GetDirectoryName(currentFile));
                        try { string lml = Path.Combine(game, "lml") + Path.DirectorySeparatorChar; string full = Path.GetDirectoryName(currentFile); if (full.StartsWith(lml, StringComparison.OrdinalIgnoreCase)) mod = full.Substring(lml.Length).Replace('\\', '/'); } catch { }
                        List<string> lst; if (!f.MissingByMod.TryGetValue(mod, out lst)) f.MissingByMod[mod] = lst = new List<string>();
                        lst.Add(m.Groups[2].Value);
                    }
                }
            }
            string pc = Path.Combine(game, "PoolManager_Crash.log");
            if (File.Exists(pc))
                foreach (var l in SafeLines(pc)) { var m = Regex.Match(l, @"poolName:\s*(\S+)"); if (m.Success && !f.PoolCrashPools.Contains(m.Groups[1].Value)) f.PoolCrashPools.Add(m.Groups[1].Value); }
            string sh = Path.Combine(game, "ScriptHookRDR2.log");
            if (File.Exists(sh))
                foreach (var l in SafeLines(sh))
                {
                    var m = Regex.Match(l, @"\[Error\] \[SCRIPT\] (.+?) caused an error", RegexOptions.IgnoreCase);
                    if (m.Success) { string k = Regex.Split(m.Groups[1].Value, @"[\\/]").Last(); int c; f.ScriptErrorsByAsi.TryGetValue(k, out c); f.ScriptErrorsByAsi[k] = c + 1; }
                    else if (l.Contains("[Invoker] Error executing native")) f.NativeErrors++;
                }
            string al = Path.Combine(game, "asiloader.log");
            if (File.Exists(al))
            {
                var lines = SafeLines(al);
                for (int i = 0; i < lines.Count; i++)
                    if (lines[i].StartsWith("ASI: Loading"))
                    {
                        string next = i + 1 < lines.Count ? lines[i + 1] : "";
                        if (!next.TrimStart().StartsWith("\"") || next.Contains("failed") || next.Contains("=> 0000000000000000")) f.AsiLoaderFailures.Add(lines[i].Substring(12).Trim());
                    }
                    else if (lines[i].IndexOf("fail", StringComparison.OrdinalIgnoreCase) >= 0) f.AsiLoaderFailures.Add(lines[i].Trim());
            }
            string sr = Path.Combine(game, "ShaderReplace.log");
            if (File.Exists(sr)) { try { f.ShaderReplace = File.ReadAllText(sr); } catch { } }
        }
        public static List<string> SafeLines(string path)
        {
            var l = new List<string>();
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs, Encoding.UTF8, true))
                { string s; while ((s = r.ReadLine()) != null) l.Add(s); }
            }
            catch { }
            return l;
        }
    }
}
