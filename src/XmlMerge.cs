using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace LmlSage
{
    public class MergeSource { public ModEntry Mod; public string File; }
    public class MergeDecision { public string Where, Chosen, From, Over, Why; }
    public class MergeResult
    {
        public XDocument Doc; public string Error;
        public List<MergeDecision> Decisions = new List<MergeDecision>();
        public int Added, Kept, Raised;
    }

    /// Structure-aware merge of RAGE XML/meta files that several mods replace (gameconfig.xml, *.meta, text .ymt…).
    /// Starts from the copy of the mod lowest in the load order (the one the game uses now) and folds the others in:
    /// items only another mod has are added; when both set the same value, the load-order winner is kept —
    /// except in gameconfig.xml, where the larger pool/size number is taken (too-small pools crash the game).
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

        /// sources: ordered from highest priority (current winner) to lowest.
        public static MergeResult Merge(IList<MergeSource> sources, bool preferMax)
        {
            var res = new MergeResult();
            if (sources.Count < 2) { res.Error = "Need at least two copies to merge."; return res; }
            var docs = new List<Tuple<MergeSource, XDocument>>();
            foreach (var s in sources)
            {
                try { docs.Add(Tuple.Create(s, XDocument.Load(s.File, LoadOptions.PreserveWhitespace))); }
                catch (Exception ex) { res.Error = s.Mod.DisplayName + ": not readable XML (" + ex.Message + ")"; return res; }
            }
            var baseDoc = new XDocument(docs[0].Item2);
            if (docs.Any(d => d.Item2.Root == null || d.Item2.Root.Name != baseDoc.Root.Name)) { res.Error = "The copies don't share the same root element, so they aren't the same kind of file."; return res; }
            var owner = new Dictionary<XElement, string>();
            foreach (var e in baseDoc.Root.DescendantsAndSelf()) owner[e] = docs[0].Item1.Mod.DisplayName;
            for (int i = 1; i < docs.Count; i++)
                MergeElem(baseDoc.Root, docs[i].Item2.Root, docs[i].Item1.Mod.DisplayName, "/" + baseDoc.Root.Name.LocalName, preferMax, res, owner);
            baseDoc.Root.AddFirst(new XComment(" Merged by LML Sage " + AppInfo.Version + " from: " + string.Join(", ", sources.Select(s => s.Mod.DisplayName)) + " "));
            res.Doc = baseDoc;
            return res;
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
            // no obvious key: use its short, non-numeric leaf values (e.g. <Build>Any</Build><Platforms>Any</Platforms>)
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

        static void MergeElem(XElement dst, XElement src, string srcName, string path, bool preferMax, MergeResult res, Dictionary<XElement, string> owner)
        {
            // attributes only the other copy has
            foreach (var a in src.Attributes()) if (dst.Attribute(a.Name) == null) dst.SetAttributeValue(a.Name, a.Value);
            if (!src.HasElements)
            {
                string dv = Value(dst), sv = Value(src);
                if (dv == null || sv == null || dv == sv) return;
                double x, y;
                string where = path + (dst.Parent != null && Identity(dst.Parent) != null ? " [" + Identity(dst.Parent) + "]" : "");
                string cur; owner.TryGetValue(dst, out cur);
                if (preferMax && Num(dv, out x) && Num(sv, out y) && y > x)
                {
                    if (dst.Attribute("value") != null) dst.SetAttributeValue("value", sv); else dst.Value = sv;
                    owner[dst] = srcName; res.Raised++;
                    res.Decisions.Add(new MergeDecision { Where = where, Chosen = sv, From = srcName, Over = dv + " (" + cur + ")", Why = "larger value — bigger pools/limits avoid crashes" });
                }
                else
                {
                    res.Kept++;
                    res.Decisions.Add(new MergeDecision { Where = where, Chosen = dv, From = cur, Over = sv + " (" + srcName + ")", Why = preferMax && Num(dv, out x) && Num(sv, out y) ? "already the larger value" : "load-order winner kept" });
                }
                return;
            }
            // keys repeat (several <Item> with Build=nonfinal…): pair them by occurrence, first with first
            var index = new Dictionary<string, XElement>();
            var seenD = new Dictionary<string, int>();
            foreach (var c in dst.Elements()) { string k0 = KeyOf(c, dst); int n; seenD.TryGetValue(k0, out n); seenD[k0] = n + 1; index[k0 + "#" + n] = c; }
            var seenS = new Dictionary<string, int>();
            foreach (var c in src.Elements().ToList())
            {
                string k0 = KeyOf(c, src); int n; seenS.TryGetValue(k0, out n); seenS[k0] = n + 1;
                string k = k0 + "#" + n;
                XElement match;
                if (index.TryGetValue(k, out match)) { MergeElem(match, c, srcName, path + "/" + c.Name.LocalName, preferMax, res, owner); continue; }
                var copy = new XElement(c);
                var last = dst.Elements(c.Name).LastOrDefault();
                if (last != null) last.AddAfterSelf(copy); else dst.Add(copy);
                foreach (var e in copy.DescendantsAndSelf()) owner[e] = srcName;
                index[k] = copy; res.Added++;
                string id = Identity(c);
                res.Decisions.Add(new MergeDecision { Where = path + "/" + c.Name.LocalName + (id != null ? " [" + id + "]" : ""), Chosen = "(added)", From = srcName, Over = "", Why = "only this mod has it" });
            }
        }

        /// Writes the merged file as a small LML mod of its own (folder "Sage Merged - <file>") and returns its folder name.
        public static string WriteMod(string lmlDir, string gamePath, XDocument doc, IEnumerable<string> fromMods)
        {
            string file = Path.GetFileName(gamePath.Replace('\\', '/').Split('/').Last());
            string folder = "Sage Merged - " + Path.GetFileNameWithoutExtension(file);
            string dir = Path.Combine(lmlDir, folder);
            Directory.CreateDirectory(dir);
            var settings = new System.Xml.XmlWriterSettings { Indent = false, Encoding = new UTF8Encoding(false) };
            using (var w = System.Xml.XmlWriter.Create(Path.Combine(dir, file), settings)) doc.Save(w);
            var ix = new XDocument(new XDeclaration("1.0", "utf-8", null),
                new XElement("EasyInstall",
                    new XElement("Name", "Sage merged: " + file),
                    new XElement("Author", "LML Sage (merged from " + string.Join(", ", fromMods) + ")"),
                    new XElement("Version", "1.0"),
                    new XElement("Link", ""),
                    new XElement("Metadata", ""),
                    new XElement("Resources",
                        new XElement("Resource",
                            new XElement("FileReplacement", new XElement("GamePath", gamePath), new XElement("FilePath", file))))));
            ix.Save(Path.Combine(dir, "install.xml"));
            File.WriteAllText(Path.Combine(dir, "readme_sage.txt"), "Made by LML Sage on " + DateTime.Now.ToString("g") + " by merging " + file + " from:\r\n  " + string.Join("\r\n  ", fromMods) +
                "\r\n\r\nIt must stay at the bottom of the load order. To undo: delete this folder and restore the original mods' entries (LML Sage → Mod details → Restore excluded).\r\n", Encoding.UTF8);
            return folder;
        }
    }
}
