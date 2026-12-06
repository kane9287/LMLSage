using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LmlSage
{
    /// Community-maintained load-order rules (rules/lml-rules.json in the GitHub repo), like LOOT's masterlist.
    /// Sage downloads the newest copy, keeps it in SageData, and falls back to the copy built into the exe.
    public static class SharedRules
    {
        public const string RepoUrl = "https://github.com/rams95blue/LMLSage";
        public const string RepoSlug = "rams95blue/LMLSage";
        public const string RawUrl = "https://raw.githubusercontent.com/rams95blue/LMLSage/main/rules/lml-rules.json";

        public class Loaded
        {
            public string Origin = "";          // "online", "saved copy (date)", "built-in"
            public string Updated = "";
            public int RuleCount, ModCount;
            public Dictionary<string, object> Doc;
            public string Error;
        }

        public static Loaded Load(string dataDir, WebFetcher web, bool online)
        {
            var res = new Loaded();
            string cache = Path.Combine(dataDir, "shared-rules.json");
            string json = null;
            if (online && web != null)
            {
                try
                {
                    bool c; json = web.Get(RawUrl, null, true, out c);
                    if (Parse(json) != null) { BackupManager.SafeWrite(cache, Encoding.UTF8.GetBytes(json)); res.Origin = c ? "online (cached)" : "online"; }
                    else json = null;
                }
                catch (Exception ex) { res.Error = ex.Message; json = null; }
            }
            if (json == null && File.Exists(cache))
            {
                try { json = File.ReadAllText(cache, Encoding.UTF8); res.Origin = "saved copy from " + File.GetLastWriteTime(cache).ToString("yyyy-MM-dd"); if (Parse(json) == null) json = null; } catch { json = null; }
            }
            if (json == null)
            {
                try
                {
                    using (var st = typeof(SharedRules).Assembly.GetManifestResourceStream("lml-rules.json"))
                    using (var r = new StreamReader(st, Encoding.UTF8)) json = r.ReadToEnd();
                    res.Origin = "built-in copy";
                }
                catch { json = null; }
            }
            res.Doc = json != null ? Parse(json) : null;
            if (res.Doc != null)
            {
                res.Updated = Str(res.Doc, "updated");
                res.RuleCount = List(res.Doc, "rules").Count;
                object mods; res.ModCount = res.Doc.TryGetValue("mods", out mods) && mods is Dictionary<string, object> ? ((Dictionary<string, object>)mods).Count : 0;
            }
            return res;
        }

        static Dictionary<string, object> Parse(string json)
        {
            try
            {
                var d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
                return d != null && d.ContainsKey("rules") ? d : null;
            }
            catch { return null; }
        }

        static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
        static List<object> List(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v is ArrayList ? ((ArrayList)v).Cast<object>().ToList() : new List<object>(); }

        public static string Norm(string s) { return Regex.Replace((s ?? "").ToLowerInvariant().Replace("&", " and ").Replace("'", ""), @"[^a-z0-9]+", " ").Trim(); }

        /// Maps every shared mod id to the installed mod it describes (by Nexus id, then exact name or folder).
        public static Dictionary<string, ModEntry> Match(Dictionary<string, object> doc, IList<ModEntry> mods, Func<ModEntry, IEnumerable<int>> nexusIds)
        {
            var res = new Dictionary<string, ModEntry>(StringComparer.OrdinalIgnoreCase);
            object o; if (doc == null || !doc.TryGetValue("mods", out o) || !(o is Dictionary<string, object>)) return res;
            var byNexus = new Dictionary<int, ModEntry>();
            var byName = new Dictionary<string, ModEntry>();
            foreach (var m in mods.Where(x => !x.FolderMissing))
            {
                foreach (var id in nexusIds(m)) if (!byNexus.ContainsKey(id)) byNexus[id] = m;
                foreach (var n in new[] { m.DisplayName, m.Folder, m.Info != null ? m.Info.Name : null }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(Norm).Distinct())
                    if (!byName.ContainsKey(n)) byName[n] = m;
            }
            foreach (var kv in (Dictionary<string, object>)o)
            {
                var def = kv.Value as Dictionary<string, object>; if (def == null) continue;
                ModEntry hit = null;
                foreach (var id in List(def, "nexus")) { int i; if (int.TryParse(Convert.ToString(id), out i) && byNexus.TryGetValue(i, out hit)) break; }
                if (hit == null)
                    foreach (var n in List(def, "names").Concat(List(def, "folders"))) { if (byName.TryGetValue(Norm(Convert.ToString(n)), out hit)) break; }
                if (hit != null) res[kv.Key] = hit;
            }
            return res;
        }

        /// Turns the shared rules that concern installed mods into Advisor rules.
        public static List<OrderRule> Rules(Dictionary<string, object> doc, IList<ModEntry> mods, Func<ModEntry, IEnumerable<int>> nexusIds)
        {
            var res = new List<OrderRule>();
            if (doc == null) return res;
            var map = Match(doc, mods, nexusIds);
            foreach (var ro in List(doc, "rules"))
            {
                var r = ro as Dictionary<string, object>; if (r == null) continue;
                string kind = Str(r, "kind").ToLowerInvariant(), mod = Str(r, "mod"), other = Str(r, "other");
                ModEntry a; if (!map.TryGetValue(mod, out a)) continue;
                ModEntry b = null; bool needOther = kind == "after" || kind == "before" || kind == "incompatible";
                if (needOther && !map.TryGetValue(other, out b)) continue;
                var rule = new OrderRule { Mod = a.Folder, Evidence = Str(r, "evidence"), SourceUrl = Str(r, "source"), Shared = true, Builtin = false, Confidence = 0.85 };
                double conf; if (double.TryParse(Str(r, "confidence"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out conf)) rule.Confidence = Math.Max(0.1, Math.Min(0.95, conf));
                string note = Str(r, "note"); if (note.Length > 0) rule.Evidence += "  (" + note + ")";
                switch (kind)
                {
                    case "after": rule.Kind = RuleKind.After; rule.Other = b.Folder; break;
                    case "before": rule.Kind = RuleKind.After; rule.Mod = b.Folder; rule.Other = a.Folder; break;
                    case "top": rule.Kind = RuleKind.Top; break;
                    case "bottom": rule.Kind = RuleKind.Bottom; break;
                    case "incompatible": rule.Kind = RuleKind.Incompatible; rule.Other = b.Folder; break;
                    case "requires":
                        if (map.TryGetValue(other, out b)) { rule.Kind = RuleKind.Requires; rule.Other = b.Folder; }
                        else { rule.Kind = RuleKind.RequiresMissing; rule.Other = other; }
                        break;
                    case "requires-tool": rule.Kind = RuleKind.RequiresTool; rule.Other = other; break;
                    case "overwrite": rule.Kind = RuleKind.OverwriteOn; break;
                    case "tip": rule.Kind = RuleKind.Tip; rule.Other = map.TryGetValue(other, out b) ? b.Folder : null; break;
                    default: continue;
                }
                rule.Source = "Shared rules" + (rule.SourceUrl.Length > 0 ? " (quoting " + ShortUrl(rule.SourceUrl) + ")" : "");
                res.Add(rule);
            }
            return res;
        }

        static string ShortUrl(string u) { var m = Regex.Match(u ?? "", @"nexusmods\.com/[^/]+/mods/(\d+)"); return m.Success ? "Nexus #" + m.Groups[1].Value : Util.Clip(u, 50); }

        /// Prefilled GitHub issue for proposing a rule to the shared list.
        public static string IssueUrl(OrderRule r, Func<string, string> name)
        {
            string kind;
            switch (r.Kind)
            {
                case RuleKind.After: kind = "after"; break;
                case RuleKind.Top: kind = "top"; break;
                case RuleKind.Bottom: kind = "bottom"; break;
                case RuleKind.Incompatible: kind = "incompatible"; break;
                case RuleKind.Requires: case RuleKind.RequiresMissing: kind = "requires"; break;
                case RuleKind.RequiresTool: kind = "requires-tool"; break;
                case RuleKind.OverwriteOn: kind = "overwrite"; break;
                default: kind = "tip"; break;
            }
            Func<string, string> id = f => Regex.Replace(Norm(f == null ? "" : name(f)), " ", "-");
            string other = r.Other == null ? "" : (r.Kind == RuleKind.RequiresTool || r.Kind == RuleKind.RequiresMissing ? r.Other : id(r.Other));
            var json = "{\n  \"kind\": \"" + kind + "\", \"mod\": \"" + id(r.Mod) + "\"" + (other.Length > 0 ? ", \"other\": \"" + other.Replace("\"", "'") + "\"" : "") +
                       ",\n  \"evidence\": \"" + (r.Evidence ?? "").Replace("\"", "'").Replace("\n", " ") + "\",\n  \"source\": \"" + (r.SourceUrl ?? "") + "\"\n}";
            string body = "**Rule**\n" + r.Describe(name) + "\n\n**Mod names as installed**\n- " + name(r.Mod) + (r.Other != null && r.Kind != RuleKind.RequiresTool && r.Kind != RuleKind.RequiresMissing ? "\n- " + name(r.Other) : "") +
                          "\n\n**Source** (author's page/readme/post)\n" + (string.IsNullOrEmpty(r.SourceUrl) ? "(please add a link)" : r.SourceUrl) + "\n\n**Quote**\n> " + (r.Evidence ?? "") +
                          "\n\n**JSON for rules/lml-rules.json**\n```json\n" + json + "\n```\n\n_Sent from Sage " + AppInfo.Version + "_";
            string title = "Rule: " + r.Describe(name);
            return RepoUrl + "/issues/new?labels=rule&title=" + Uri.EscapeDataString(Util.Clip(title, 120)) + "&body=" + Uri.EscapeDataString(body);
        }
    }
}
