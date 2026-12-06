using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml;
using System.Xml.Linq;

namespace LmlSage
{
    public class MergeSource { public ModEntry Mod; public string File; public string Name { get { return Mod != null ? Mod.DisplayName : Path.GetFileName(File); } } }
    public class MergeDecision { public string Where, Chosen, From, Over, Why; }

    /// How values are chosen when the copies disagree.
    public enum MergeStrategy { Winner, Larger, Smaller, Priority }

    /// One candidate for a decision: what a mod's copy says, and where (line in its file).
    public class MergeOption { public string Mod, Value, Line, File; public int LineNo; }

    /// A decision point: a value the copies disagree on, or an entry only some copies have.
    public class MergeChoice
    {
        public string Id, Where;
        public bool IsAddition;                                 // an entry only some mods have (include or leave out)
        public List<MergeOption> Options = new List<MergeOption>();
        public int Pick;                                        // option index; -1 = leave the entry out; -2 = custom value
        public string Custom;
        public string Why;                                      // why the strategy picked it
        public bool Overridden;                                 // the user chose it
        public string Result { get { return IsAddition ? (Pick == -1 ? "(left out)" : "(included)") : Pick == -2 ? Custom : Pick >= 0 && Pick < Options.Count ? Options[Pick].Value : ""; } }
        public string ResultMod { get { return Pick == -2 ? "custom" : Pick >= 0 && Pick < Options.Count ? Options[Pick].Mod : ""; } }
    }

    /// What the user decided for one decision point (kept in merge.json so a merge can be redone).
    public class MergeOverride { public string Id; public string Mod; public string Custom; public bool Exclude; }

    public class MergeResult
    {
        public XDocument Doc; public string Error;
        public List<MergeDecision> Decisions = new List<MergeDecision>();
        public List<MergeChoice> Choices = new List<MergeChoice>();
        public int Added, Kept, Raised, Excluded, Custom;
    }

    /// Options of one merge: strategy, priority order, whether entries only some mods have are added, and the user's picks.
    public class MergePlan
    {
        public string GamePath;
        public MergeStrategy Strategy = MergeStrategy.Winner;
        public bool AddMissing = true;
        public List<string> Priority = new List<string>();      // mod names, most important first (Strategy.Priority)
        public List<MergeOverride> Overrides = new List<MergeOverride>();
        public List<string> Sources = new List<string>();      // mod names merged (for the record)
    }

    /// Structure-aware merge of RAGE XML/meta files that several mods replace (gameconfig.xml, *.meta, text .ymt…).
    /// Starts from the copy the game uses now and folds the others in. Every place where the copies differ is a
    /// MergeChoice: the strategy picks a default (load-order winner, larger or smaller number, or a mod priority list),
    /// and the user can pick another copy's value, type a custom one, or leave an added entry out.
    public static class XmlMerge
    {
        public static bool IsTextXml(string file)
        {
            try
            {
                using (var fs = File.OpenRead(file))
                {
                    var buf = new byte[Math.Min(512, (int)Math.Max(1, fs.Length))]; int n = fs.Read(buf, 0, buf.Length);
                    string head = Encoding.UTF8.GetString(buf, 0, n).TrimStart('﻿', ' ', '\t', '\r', '\n');
                    return head.StartsWith("<");
                }
            }
            catch { return false; }
        }

        public static bool PrefersMax(string gamePath)
        {
            return Path.GetFileName(gamePath ?? "").Equals("gameconfig.xml", StringComparison.OrdinalIgnoreCase);
        }

        public static MergePlan DefaultPlan(string gamePath, IList<MergeSource> sources)
        {
            return new MergePlan { GamePath = gamePath, Strategy = PrefersMax(gamePath) ? MergeStrategy.Larger : MergeStrategy.Winner, Priority = sources.Select(s => s.Name).ToList(), Sources = sources.Select(s => s.Name).ToList() };
        }

        /// Older call: winner or larger numbers, everything added.
        public static MergeResult Merge(IList<MergeSource> sources, bool preferMax)
        {
            return Merge(sources, new MergePlan { Strategy = preferMax ? MergeStrategy.Larger : MergeStrategy.Winner, Priority = sources.Select(s => s.Name).ToList() });
        }

        /// sources: ordered from highest priority (the copy the game uses now) to lowest.
        public static MergeResult Merge(IList<MergeSource> sources, MergePlan plan)
        {
            var res = new MergeResult();
            if (sources.Count < 2) { res.Error = "Need at least two copies to merge."; return res; }
            var docs = new List<Tuple<MergeSource, XDocument>>();
            foreach (var s in sources)
            {
                try { docs.Add(Tuple.Create(s, XDocument.Load(s.File, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo))); }
                catch (Exception ex) { res.Error = s.Name + ": not readable XML (" + ex.Message + ")"; return res; }
            }
            var baseDoc = docs[0].Item2;   // the winner's copy, with its line numbers
            if (docs.Any(d => d.Item2.Root == null || d.Item2.Root.Name != baseDoc.Root.Name)) { res.Error = "The copies don't share the same root element, so they aren't the same kind of file."; return res; }
            var ctx = new Ctx { Plan = plan ?? new MergePlan(), Res = res, Choices = new Dictionary<string, MergeChoice>() };
            ctx.Over = ctx.Plan.Overrides.GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.Last());
            foreach (var e in baseDoc.Root.DescendantsAndSelf()) { ctx.Owner[e] = docs[0].Item1.Name; ctx.Files[e] = docs[0].Item1.File; }
            for (int i = 1; i < docs.Count; i++)
                MergeElem(baseDoc.Root, docs[i].Item2.Root, docs[i].Item1, "/" + baseDoc.Root.Name.LocalName, ctx);
            baseDoc.Root.AddFirst(new XComment(" Merged by Sage " + AppInfo.Version + " from: " + string.Join(", ", sources.Select(s => s.Name)) + " "));
            res.Doc = baseDoc;
            res.Choices = ctx.Order;
            foreach (var ch in res.Choices.Where(x => !x.IsAddition))
            {
                if (ch.Pick == -2) res.Custom++;
                else if (ch.Pick == 0) res.Kept++;
                else res.Raised++;
            }
            foreach (var c in res.Choices)
                res.Decisions.Add(new MergeDecision
                {
                    Where = c.Where, Chosen = c.IsAddition ? (c.Pick == -1 ? "(left out)" : "(added)") : c.Result, From = c.IsAddition ? c.Options[0].Mod : c.ResultMod,
                    Over = c.IsAddition ? "" : string.Join(", ", c.Options.Where((o, i) => i != c.Pick).Select(o => o.Value + " (" + o.Mod + ")")), Why = c.Why
                });
            return res;
        }

        class Ctx
        {
            public MergePlan Plan; public MergeResult Res;
            public Dictionary<string, MergeChoice> Choices; public List<MergeChoice> Order = new List<MergeChoice>();
            public Dictionary<string, MergeOverride> Over;
            public Dictionary<XElement, string> Owner = new Dictionary<XElement, string>(), Files = new Dictionary<XElement, string>();
        }

        static readonly string[] KeyNames = { "PoolName", "Name", "name", "Key", "key", "Hash", "hash", "Id", "id", "ID", "modelName", "Model", "nameHash", "weaponName", "Type", "type" };

        static string Value(XElement e)
        {
            var v = e.Attribute("value"); if (v != null) return v.Value;
            return e.HasElements ? null : e.Value.Trim();
        }

        static string Identity(XElement e)
        {
            foreach (var k in KeyNames)
            {
                var a = e.Attribute(k); if (a != null) return "@" + k + "=" + a.Value;
                var c = e.Element(k); if (c != null && !c.HasElements) return k + "=" + (Value(c) ?? "");
            }
            double d;
            var leaves = e.Elements().Where(c => !c.HasElements).Select(c => new { n = c.Name.LocalName, v = Value(c) ?? "" })
                          .Where(x => x.v.Length > 0 && x.v.Length <= 40 && !Num(x.v, out d)).Take(3).ToList();
            return leaves.Count > 0 ? string.Join(";", leaves.Select(x => x.n + "=" + x.v)) : null;
        }

        static string Canon(XElement e) { return e.ToString(SaveOptions.DisableFormatting); }

        static string KeyOf(XElement e, XElement parent)
        {
            string id = Identity(e);
            if (id != null) return e.Name + "|" + id;
            bool repeated = parent.Elements(e.Name).Skip(1).Any();
            return repeated ? e.Name + "#" + Canon(e) : e.Name.ToString();
        }

        static bool Num(string s, out double d) { return double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d); }

        static int LineOf(XElement e) { var li = (IXmlLineInfo)e; return li.HasLineInfo() ? li.LineNumber : 0; }

        static string Snip(XElement e)
        {
            string s = e.HasElements ? "<" + e.Name.LocalName + (e.HasAttributes ? " " + string.Join(" ", e.Attributes().Select(a => a.ToString())) : "") + ">…</" + e.Name.LocalName + ">" : Canon(e);
            return s.Length > 160 ? s.Substring(0, 157) + "…" : s;
        }

        static MergeOption Opt(XElement e, string mod, string file) { return new MergeOption { Mod = mod, Value = Value(e) ?? "", Line = Snip(e), LineNo = LineOf(e), File = file }; }

        /// The strategy's pick among options (index), with the reason.
        static int Decide(MergeChoice c, MergePlan plan, out string why)
        {
            var nums = new List<double>(); double d;
            bool allNum = c.Options.All(o => Num(o.Value, out d));
            if (allNum) nums = c.Options.Select(o => { double x; Num(o.Value, out x); return x; }).ToList();
            switch (plan.Strategy)
            {
                case MergeStrategy.Larger:
                    if (allNum) { int i = nums.IndexOf(nums.Max()); why = i == 0 ? "already the larger value" : "larger value — bigger pools and limits avoid crashes"; return i; }
                    break;
                case MergeStrategy.Smaller:
                    if (allNum) { int i = nums.IndexOf(nums.Min()); why = "smaller value"; return i; }
                    break;
                case MergeStrategy.Priority:
                    {
                        int best = 0, rank = int.MaxValue;
                        for (int i = 0; i < c.Options.Count; i++) { int r = plan.Priority.IndexOf(c.Options[i].Mod); if (r >= 0 && r < rank) { rank = r; best = i; } }
                        why = "from the mod highest in your priority list"; return best;
                    }
            }
            why = "load-order winner kept"; return 0;
        }

        static void Apply(XElement dst, string v) { if (dst.Attribute("value") != null) dst.SetAttributeValue("value", v); else dst.Value = v; }

        static void MergeElem(XElement dst, XElement src, MergeSource from, string path, Ctx ctx)
        {
            foreach (var a in src.Attributes()) if (dst.Attribute(a.Name) == null) dst.SetAttributeValue(a.Name, a.Value);
            if (!src.HasElements)
            {
                string dv = Value(dst), sv = Value(src);
                if (dv == null || sv == null) return;
                string where = path + (dst.Parent != null && Identity(dst.Parent) != null ? " [" + Identity(dst.Parent) + "]" : "");
                MergeChoice c;
                if (!ctx.Choices.TryGetValue(where, out c))
                {
                    if (dv == sv) return;
                    string cur; ctx.Owner.TryGetValue(dst, out cur); string cf; ctx.Files.TryGetValue(dst, out cf);
                    c = new MergeChoice { Id = where, Where = where };
                    c.Options.Add(Opt(dst, cur, cf));
                    ctx.Choices[where] = c; ctx.Order.Add(c);
                }
                if (!c.Options.Any(o => o.Mod == from.Name)) c.Options.Add(Opt(src, from.Name, from.File));
                if (c.Options.Select(o => o.Value).Distinct().Count() < 2) return;
                string why; c.Pick = Decide(c, ctx.Plan, out why); c.Why = why; c.Overridden = false;
                MergeOverride ov;
                if (ctx.Over.TryGetValue(c.Id, out ov))
                {
                    if (ov.Custom != null) { c.Pick = -2; c.Custom = ov.Custom; c.Why = "your custom value"; c.Overridden = true; }
                    else { int i = c.Options.FindIndex(o => o.Mod == ov.Mod); if (i >= 0) { c.Pick = i; c.Why = "your pick"; c.Overridden = true; } }
                }
                Apply(dst, c.Result);
                ctx.Owner[dst] = c.ResultMod;
                return;
            }
            var index = new Dictionary<string, XElement>();
            var seenD = new Dictionary<string, int>();
            foreach (var c in dst.Elements()) { string k0 = KeyOf(c, dst); int n; seenD.TryGetValue(k0, out n); seenD[k0] = n + 1; index[k0 + "#" + n] = c; }
            var seenS = new Dictionary<string, int>();
            foreach (var c in src.Elements().ToList())
            {
                string k0 = KeyOf(c, src); int n; seenS.TryGetValue(k0, out n); seenS[k0] = n + 1;
                string k = k0 + "#" + n;
                XElement match;
                if (index.TryGetValue(k, out match)) { MergeElem(match, c, from, path + "/" + c.Name.LocalName, ctx); continue; }
                string id = Identity(c);
                string where = path + "/" + c.Name.LocalName + (id != null ? " [" + id + "]" : "");
                var ch = new MergeChoice { Id = "+" + where + "#" + n, Where = where, IsAddition = true, Pick = 0, Why = "only " + from.Name + " has it" };
                ch.Options.Add(Opt(c, from.Name, from.File));
                MergeOverride ov;
                if (!ctx.Plan.AddMissing) { ch.Pick = -1; ch.Why = "entries only some mods have are left out (merge option)"; }
                if (ctx.Over.TryGetValue(ch.Id, out ov)) { ch.Pick = ov.Exclude ? -1 : 0; ch.Overridden = true; ch.Why = ov.Exclude ? "you left it out" : "you kept it"; }
                ctx.Order.Add(ch);
                if (ch.Pick == -1) { ctx.Res.Excluded++; continue; }
                var copy = new XElement(c);
                var last = dst.Elements(c.Name).LastOrDefault();
                if (last != null) last.AddAfterSelf(copy); else dst.Add(copy);
                foreach (var e in copy.DescendantsAndSelf()) { ctx.Owner[e] = from.Name; ctx.Files[e] = from.File; }
                index[k] = copy; ctx.Res.Added++;
            }
        }

        // ------------------------------------------------------------------ the merged mod's folder
        public class MergedFile { public string GamePath; public XDocument Doc; public IList<MergeSource> Sources; public MergePlan Plan; public MergeResult Result; }

        /// Older call: one file, its own folder.
        public static string WriteMod(string lmlDir, string gamePath, XDocument doc, IEnumerable<string> fromMods)
        {
            var srcs = fromMods.Select(m => new MergeSource { File = null, Mod = new ModEntry { Folder = m, Name = m } }).ToList();
            return WriteMod(lmlDir, null, new List<MergedFile> { new MergedFile { GamePath = gamePath, Doc = doc, Sources = srcs, Plan = new MergePlan { GamePath = gamePath }, Result = new MergeResult() } });
        }

        public static string FolderFor(string gamePath) { return "Sage Merged - " + Path.GetFileNameWithoutExtension(gamePath.Replace('\\', '/').Split('/').Last()); }

        /// Writes a self-contained LML mod:
        ///   install.xml                         one FileReplacement per merged file
        ///   files\&lt;game path&gt;               the merged files, in folders that mirror where they go in the game
        ///   sources\&lt;mod&gt;\&lt;file&gt;        each mod's original copy, untouched (for comparing and redoing)
        ///   merge.json                          the plan: strategy, priority, every pick you made (Sage reloads it)
        ///   merge_report.txt                    every decision, with the line from each mod's file
        ///   readme_sage.txt                     what this folder is and how to undo it
        public static string WriteMod(string lmlDir, string folder, IList<MergedFile> files)
        {
            if (folder == null) folder = files.Count == 1 ? FolderFor(files[0].GamePath) : "Sage Merged - XML";
            string dir = Path.Combine(lmlDir, folder);
            Directory.CreateDirectory(dir);
            var resources = new XElement("Resources");
            var report = new StringBuilder();
            report.AppendLine("Sage " + AppInfo.Version + " merge report — " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            var plans = new List<MergePlan>();
            foreach (var f in files)
            {
                string rel = "files\\" + GameRel(f.GamePath);                                 // as install.xml writes it
                string full = Path.Combine(dir, rel.Replace('\\', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                var ws = new XmlWriterSettings { Indent = false, Encoding = new UTF8Encoding(false) };
                using (var w = XmlWriter.Create(full, ws)) f.Doc.Save(w);
                resources.Add(new XElement("Resource", new XElement("FileReplacement", new XElement("GamePath", f.GamePath), new XElement("FilePath", rel))));
                string name = Path.GetFileName(full);
                foreach (var s in f.Sources.Where(s => s.File != null && File.Exists(s.File)))
                {
                    string sd = Path.Combine(dir, "sources", Util.SafeFileName(s.Name));
                    Directory.CreateDirectory(sd);
                    try { File.Copy(s.File, Path.Combine(sd, name), true); } catch { }
                }
                plans.Add(f.Plan);
                report.AppendLine();
                report.AppendLine("== " + f.GamePath);
                report.AppendLine("From (highest priority first): " + string.Join(", ", f.Sources.Select(s => s.Name)));
                report.AppendLine("Strategy: " + StrategyText(f.Plan.Strategy) + (f.Plan.AddMissing ? "; entries only some mods have are added" : "; entries only some mods have are left out"));
                var r = f.Result;
                report.AppendLine(r.Added + " added, " + r.Excluded + " left out, " + r.Kept + " kept from the winner, " + r.Raised + " taken from another mod, " + r.Custom + " custom");
                foreach (var c in r.Choices)
                {
                    report.AppendLine();
                    report.AppendLine((c.IsAddition ? "[entry] " : "[value] ") + c.Where);
                    foreach (var o in c.Options) report.AppendLine("    " + (c.Options.IndexOf(o) == c.Pick ? "→ " : "  ") + o.Mod + "  (line " + o.LineNo + "):  " + o.Line);
                    if (c.Pick == -2) report.AppendLine("    → custom:  " + c.Custom);
                    report.AppendLine("    " + (c.IsAddition ? (c.Pick == -1 ? "left out" : "included") : "result: " + c.Result) + " — " + c.Why);
                }
            }
            var ix = new XDocument(new XDeclaration("1.0", "utf-8", null),
                new XElement("EasyInstall",
                    new XElement("Name", "Sage merged: " + string.Join(", ", files.Select(f => GameRel(f.GamePath).Split('\\').Last()))),
                    new XElement("Author", "Sage (merged from " + string.Join(", ", files.SelectMany(f => f.Sources).Select(s => s.Name).Distinct()) + ")"),
                    new XElement("Version", DateTime.Now.ToString("yyyy.MM.dd.HHmm")),
                    new XElement("Link", ""),
                    new XElement("Metadata", ""),
                    resources));
            ix.Save(Path.Combine(dir, "install.xml"));
            File.WriteAllText(Path.Combine(dir, "merge.json"), new JavaScriptSerializer().Serialize(plans), Encoding.UTF8);
            File.WriteAllText(Path.Combine(dir, "merge_report.txt"), report.ToString(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(dir, "readme_sage.txt"), "Made by Sage " + AppInfo.Version + " on " + DateTime.Now.ToString("g") + ".\r\n\r\n" +
                "files\\     the merged files, in folders that mirror where the game loads them\r\n" +
                "sources\\   each mod's original copy, untouched\r\n" +
                "merge.json         how it was merged (strategy, priority, your picks) — Sage reopens it when you merge again\r\n" +
                "merge_report.txt   every place the copies differed, the line from each mod and what was chosen\r\n\r\n" +
                "Keep this mod at the bottom of the load order. To undo: delete this folder and restore the original mods' entries (Sage → right-click a mod → Restore excluded files).\r\n", Encoding.UTF8);
            return folder;
        }

        /// "update:/common/data/gameconfig.xml" → "update\common\data\gameconfig.xml"
        public static string GameRel(string gamePath)
        {
            string p = (gamePath ?? "").Replace('/', '\\').Replace(":\\", "\\").Replace(":", "");
            return string.Join("\\", p.Split('\\').Where(x => x.Length > 0 && x != "." && x != "..").Select(Util.SafeFileName));
        }

        public static string StrategyText(MergeStrategy s)
        {
            switch (s)
            {
                case MergeStrategy.Larger: return "larger numbers win";
                case MergeStrategy.Smaller: return "smaller numbers win";
                case MergeStrategy.Priority: return "your mod priority list";
                default: return "the load-order winner's values";
            }
        }

        /// The plan saved with an earlier merge of this file, if there is one.
        public static MergePlan LoadPlan(string lmlDir, string gamePath)
        {
            try
            {
                foreach (var d in Directory.GetDirectories(lmlDir, "Sage Merged*"))
                {
                    string j = Path.Combine(d, "merge.json"); if (!File.Exists(j)) continue;
                    var list = new JavaScriptSerializer().Deserialize<List<MergePlan>>(File.ReadAllText(j));
                    var p = list != null ? list.FirstOrDefault(x => x != null && string.Equals(x.GamePath, gamePath, StringComparison.OrdinalIgnoreCase)) : null;
                    if (p != null) { p.Overrides = p.Overrides ?? new List<MergeOverride>(); p.Priority = p.Priority ?? new List<string>(); return p; }
                }
            }
            catch { }
            return null;
        }
    }
}
