// Advisor: mines author instructions (Nexus pages, forum pages, bundled readmes) for load-order rules,
// checks them against the current order and computes a minimal reorder that satisfies the accepted ones.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LmlSage
{
    public enum RuleKind { After, Bottom, Top, Incompatible, Requires, OverwriteOn, RequiresTool, RequiresMissing, Tip }

    public class OrderRule
    {
        public RuleKind Kind;
        public string Mod;       // subject folder
        public string Other;     // object folder (After: Mod must be BELOW Other)
        public string Evidence;  // the sentence
        public string Source;    // "Nexus: Gunslinger Improvements", "readme.txt", URL…
        public string SourceUrl;
        public double Confidence;
        public bool? Decision;   // null = undecided, true = accepted, false = rejected
        public bool Builtin;
        public bool Community;                      // from user comments rather than the mod's author
        public bool Shared;                         // from the shared rule list on GitHub
        public int Votes = 1, AgainstVotes;         // independent sources agreeing / contradicting
        public List<string> AllSources = new List<string>();
        public string Id { get { return Kind + "|" + Mod + "|" + (Other ?? ""); } }
        public string Describe(Func<string, string> name)
        {
            string d = DescribeCore(name);
            if (AgainstVotes > 0) d += "   ⚠ disputed (" + Votes + " for / " + AgainstVotes + " against)";
            else if (Votes > 1) d += "   (" + Votes + " sources)";
            return d;
        }
        string DescribeCore(Func<string, string> name)
        {
            switch (Kind)
            {
                case RuleKind.After: return name(Mod) + "  must be BELOW  " + name(Other);
                case RuleKind.Bottom: return name(Mod) + "  near the BOTTOM (high priority)";
                case RuleKind.Top: return name(Mod) + "  near the TOP (low priority)";
                case RuleKind.Incompatible: return name(Mod) + "  is INCOMPATIBLE with  " + name(Other);
                case RuleKind.Requires: return name(Mod) + "  REQUIRES  " + name(Other);
                case RuleKind.OverwriteOn: return name(Mod) + "  wants LML's Overwrite box ticked";
                case RuleKind.RequiresTool: return name(Mod) + "  needs  " + Other;
                case RuleKind.RequiresMissing: return name(Mod) + "  may need  \"" + Other + "\" (not installed)";
                case RuleKind.Tip:
                    if (Mod != null && Mod.StartsWith("~")) { var ev = (Evidence ?? "").Split('\n')[0]; return "Tip: " + (ev.Length > 90 ? ev.Substring(0, 87) + "…" : ev); }
                    return "Tip for " + name(Mod) + (Other != null && !Other.StartsWith("~") ? " + " + name(Other) : "");
            }
            return Kind.ToString();
        }
    }

    public class Mention { public ModEntry Mod; public int Pos; public int Len; public bool Strong; }

    public class Miner
    {
        readonly List<ModEntry> mods;
        readonly Dictionary<ModEntry, List<string>> aliases = new Dictionary<ModEntry, List<string>>();
        readonly Dictionary<ModEntry, string> acronyms = new Dictionary<ModEntry, string>();
        readonly Dictionary<int, List<ModEntry>> byNexus = new Dictionary<int, List<ModEntry>>();
        static readonly HashSet<string> CommonAcr = new HashSet<string> { "UI", "HD", "SP", "MP", "PC", "DX", "OK", "AI", "FX", "LOD", "TAA", "FOV", "NPC", "LML", "ASI", "RDR", "RDO", "PS", "EP", "IT", "ID", "IS", "BE", "ON", "OR", "AS", "AT", "IF", "NO", "SO", "TO", "UP", "US", "WE", "MY", "DO", "GO", "AN", "IN", "OF", "BY", "VR", "ENB", "SFX", "VFX", "GPU", "CPU", "FPS", "DLC" };

        readonly Func<ModEntry, ModEntry, int> related;
        readonly Dictionary<string, List<ModEntry>> ambiguous = new Dictionary<string, List<ModEntry>>(); // short alias/acronym -> candidates

        public Miner(IEnumerable<ModEntry> installed, Dictionary<string, List<string>> userAliases = null, Func<ModEntry, ModEntry, int> related = null)
        {
            this.related = related ?? ((x, y) => 0);
            mods = installed.Where(m => !m.FolderMissing).ToList();
            foreach (var m in mods)
            {
                var al = new List<string>();
                foreach (var s in new[] { m.Name, m.Info != null ? m.Info.Name : null, Path.GetFileName(m.Folder) })
                {
                    if (string.IsNullOrWhiteSpace(s)) continue;
                    string c = Clean(s);
                    if (c.Length >= 4 && !al.Contains(c)) al.Add(c);
                    // strip trailing version/edition noise: "Crime Tweaks 4.1" -> "crime tweaks"
                    string c2 = Clean(Regex.Replace(s, @"\b(v\.?\s?\d[\d.]*|\d+(\.\d+)+|final|beta|lite)\b", "", RegexOptions.IgnoreCase));
                    if (c2.Length >= 5 && !al.Contains(c2)) al.Add(c2);
                }
                List<string> ua; if (userAliases != null && userAliases.TryGetValue(m.Folder, out ua)) foreach (var x in ua) { var c = Clean(x); if (c.Length >= 2 && !al.Contains(c)) al.Add(c); }
                aliases[m] = al.OrderByDescending(x => x.Length).ToList();
                var words = Regex.Split(m.DisplayName, @"[^A-Za-z0-9]+").Where(w => w.Length > 0 && !Regex.IsMatch(w, "^(the|of|and|a|for|v?\\d+)$", RegexOptions.IgnoreCase)).ToList();
                if (words.Count >= 2 && words.Count <= 5) { string acr = string.Concat(words.Select(w => char.ToUpperInvariant(w[0]))); if (!CommonAcr.Contains(acr)) acronyms[m] = acr; }
                foreach (var w in Regex.Matches((m.Name ?? "") + " " + (m.Info != null ? m.Info.Name : "") + " " + Path.GetFileName(m.Folder), @"\b[A-Z][A-Z0-9]{2,7}\b").Cast<Match>().Select(x => x.Value).Distinct())
                    if (!CommonAcr.Contains(w)) { List<ModEntry> l; string k = w.ToLowerInvariant(); if (!ambiguous.TryGetValue(k, out l)) ambiguous[k] = l = new List<ModEntry>(); if (!l.Contains(m)) l.Add(m); }
                foreach (var tok in Knowledge.Tokens(m.DisplayName).Where(t => t.Length >= 5).Distinct())
                {
                    List<ModEntry> l; if (!ambiguous.TryGetValue(tok, out l)) ambiguous[tok] = l = new List<ModEntry>(); if (!l.Contains(m)) l.Add(m);
                }
                int? id = m.Info != null ? Util.NexusModId(m.Info.Link) : null;
                if (id.HasValue) { List<ModEntry> l; if (!byNexus.TryGetValue(id.Value, out l)) byNexus[id.Value] = l = new List<ModEntry>(); l.Add(m); }
            }
        }

        void FinishAliases()
        {
            if (finished) return; finished = true;
            // unique distinctive token -> weak alias of that mod; shared ones stay ambiguous (resolved by relatedness)
            foreach (var g in acronyms.GroupBy(x => x.Value).Where(g => g.Count() > 1).ToList())
            {
                ambiguous["acr:" + g.Key] = g.Select(x => x.Key).ToList();
                foreach (var x in g) acronyms.Remove(x.Key);
            }
            foreach (var m in mods) aliases[m] = aliases[m].OrderByDescending(x => x.Length).ToList();
        }
        bool finished;

        static string Clean(string s) { return Regex.Replace(Regex.Replace((s ?? "").ToLowerInvariant().Replace('_', ' ').Replace('-', ' '), @"[^a-z0-9' ]+", " "), @"\s+", " ").Trim(); }

        public List<Mention> FindMentions(string sentence, ModEntry self)
        {
            FinishAliases();
            var res = new List<Mention>();
            string low = " " + Clean(sentence) + " ";
            var taken = new bool[low.Length + 1];
            foreach (var m in mods)
            {
                foreach (var al in aliases[m])
                {
                    int i = low.IndexOf(" " + al + " ", StringComparison.Ordinal);
                    if (i < 0) continue;
                    bool overlap = false; for (int k = i; k < i + al.Length + 2 && k < taken.Length; k++) if (taken[k]) { overlap = true; break; }
                    if (overlap) continue;
                    for (int k = i; k < i + al.Length + 2 && k < taken.Length; k++) taken[k] = true;
                    res.Add(new Mention { Mod = m, Pos = i, Len = al.Length, Strong = al.Length >= 8 }); break;
                }
                string acr;
                if (!res.Any(x => x.Mod == m) && acronyms.TryGetValue(m, out acr))
                {
                    var mm = Regex.Match(sentence, @"(?<![A-Za-z])" + acr + @"(?![A-Za-z])");
                    if (mm.Success) res.Add(new Mention { Mod = m, Pos = (int)(mm.Index * (low.Length / (double)Math.Max(1, sentence.Length))), Len = acr.Length, Strong = false });
                }
            }
            // ambiguous short names / acronyms: accept only the candidate that actually shares files with (or patches) this page's mod
            foreach (var kv in ambiguous)
            {
                int pos;
                if (kv.Key.StartsWith("acr:")) { var mm = Regex.Match(sentence, @"(?<![A-Za-z])" + kv.Key.Substring(4) + @"(?![A-Za-z])"); if (!mm.Success) continue; pos = (int)(mm.Index * (low.Length / (double)Math.Max(1, sentence.Length))); }
                else { pos = low.IndexOf(" " + kv.Key + " ", StringComparison.Ordinal); if (pos < 0) continue; }
                if (self == null || res.Any(r => pos >= r.Pos - 1 && pos <= r.Pos + r.Len + 1)) continue;
                if (kv.Value.Contains(self) && !kv.Key.StartsWith("acr:")) continue;   // the word is part of this page's own name
                var scored = kv.Value.Where(c => c != self && !res.Any(r => r.Mod == c)).Select(c => new { c, r = related(self, c) }).Where(x => x.r > 0).ToList();
                if (scored.Count == 0) continue;
                int best = scored.Max(x => x.r);
                var top = scored.Where(x => x.r == best).ToList();
                if (top.Count == 1) res.Add(new Mention { Mod = top[0].c, Pos = pos, Len = kv.Key.Length, Strong = false });
            }
            foreach (Match lm in Regex.Matches(sentence, @"nexusmods\.com/(?:reddeadredemption2|rdr2)/mods/(\d+)", RegexOptions.IgnoreCase))
            {
                List<ModEntry> l; if (byNexus.TryGetValue(int.Parse(lm.Groups[1].Value), out l) && l.Count == 1 && !res.Any(x => x.Mod == l[0]))
                    res.Add(new Mention { Mod = l[0], Pos = (int)(lm.Index * (low.Length / (double)Math.Max(1, sentence.Length))), Len = 6, Strong = true });
            }
            return res.OrderBy(x => x.Pos).ToList();
        }

        // Directional cues. BELOW = subject goes below (after) object. ABOVE = subject goes above (before) object.
        static readonly Regex Below = new Regex(@"\b(?:(?:load(?:ed|s)?|place[ds]?|put|install(?:ed)?|position(?:ed)?|go(?:es)?|be|keep|move[ds]?|sit|drag)\b[^.;:]{0,30}?\b(?:after|below|beneath|under(?:neath)?|lower(?: down)? than|lower in)\b|\b(?:after|below|under)\b(?= [^.;]{0,40}\b(?:load ?order|list|lml|mod manager)\b)|\b(?:overwrites?|overrides?|overwriting|(?:take|takes|have|has|give[^.]{0,40}?) (?:the )?priority over|higher priority than|wins? over)\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex Above = new Regex(@"\b(?:(?:load(?:ed|s)?|place[ds]?|put|install(?:ed)?|position(?:ed)?|go(?:es)?|be|keep|move[ds]?|sit|drag)\b[^.;:]{0,30}?\b(?:before|above|higher(?: up)? than|higher in|on top of)\b|\b(?:before|above)\b(?= [^.;]{0,40}\b(?:load ?order|list|lml|mod manager)\b)|\b(?:overwritten by|overridden by|lower priority than)\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex Ctx = new Regex(@"load ?order|\blml\b|lenny|mod manager|\blist\b|priority|overwrit|override|above|below|place|put|install|compatib|conflict|require|patch", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex SelfRef = new Regex(@"\b(this mod|this file|this patch|this one|my mod|this|it|mine)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex BottomRx = new Regex(@"\b(?:at|to|on) the (?:very )?bottom\b|\b(?:last|lowest) (?:in|on) (?:the |your )?(?:load ?order|list)\b|\b(?:highest|top|maximum) priority\b|\bload(?:ed)? last\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex TopRx = new Regex(@"\b(?:at|to|on) the (?:very )?top of (?:the |your )?(?:load ?order|list|lml)\b|\bfirst in (?:the |your )?(?:load ?order|list)\b|\blowest priority\b|\bload(?:ed)? first\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex IncompRx = new Regex(@"\b(?:not compatible|incompatible|isn't compatible|is not compatible|won't work|will not work|does not work|doesn't work|conflicts? with|do not use (?:this |it )?with|don't use (?:this |it )?with|cannot be used with|can't be used with)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex ReqRx = new Regex(@"\b(?:requires?|required|requirements?|dependenc(?:y|ies)|you(?:'ll| will)? need|needs)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex OverwriteBoxRx = new Regex(@"\b(?:tick|check|enable|select)(?:ing)? (?:the )?[""']?overwrite[""']? (?:box|option|checkbox|flag)\b|\boverwrite (?:box|checkbox|option) (?:ticked|checked|enabled)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static IEnumerable<string> Sentences(string text)
        {
            foreach (var x in SectionedSentences(text)) yield return x.Key;
        }

        static readonly Regex StopHeading = new Regex(@"^(mods (using|requiring) this (mod|file)|permissions|permissions and credits|credits|donations?|translations|changelogs?|file information|endorsements|comments|thanks|special thanks)\b", RegexOptions.IgnoreCase);
        static readonly Regex KnownHeading = new Regex(@"^(about this mod|description|features?|installation|install|how to install|load ?order|requirements?|nexus requirements|off-site requirements|dependencies|compatibility|compatible with|incompatib\w*|not compatible|known issues|notes?|optional files?|patches|faq|recommended|uninstall\w*|update\w*)\b", RegexOptions.IgnoreCase);

        /// Sentences paired with the heading they sit under. Stops at sections that list *other* mods' relationships to this one
        /// ("Mods using this mod", "Mods requiring this file") or that carry no instructions (permissions, credits…).
        public static IEnumerable<KeyValuePair<string, string>> SectionedSentences(string text)
        {
            string heading = "";
            foreach (var raw in Regex.Split(text ?? "", @"\r?\n"))
            {
                var line = raw.Trim(' ', '\t', '•', '-', '*', '=', '#', '_');
                if (line.Length == 0) continue;
                bool looksHeading = line.Length <= 60 && !Regex.IsMatch(line, @"[.!?]$") && (KnownHeading.IsMatch(line.TrimEnd(':')) || StopHeading.IsMatch(line.TrimEnd(':')) || (line.EndsWith(":") && line.Split(' ').Length <= 6));
                if (looksHeading)
                {
                    heading = line.TrimEnd(':').Trim();
                    if (StopHeading.IsMatch(heading)) heading = "__stop__";
                    continue;
                }
                if (heading == "__stop__") continue;
                foreach (var s in Regex.Split(line, @"(?<=[.!?])\s+(?=[A-Z""(\[•-])"))
                {
                    var t = s.Trim(' ', '\t', '•', '-', '*');
                    if (t.Length >= 4 && t.Length <= 600) yield return new KeyValuePair<string, string>(t, heading);
                }
            }
        }

        // tools many RDR2 mods depend on: name pattern -> files that prove it is installed (relative to the game folder)
        public static readonly string[][] Tools =
        {
            new[] { "ScriptHookRDR2", @"script ?hook ?rdr ?2|scripthookrdr2|shrdr2", "ScriptHookRDR2.dll" },
            new[] { "Lenny's Mod Loader", @"lenny'?s mod loader|\blml\b", "vfs.asi" },
            new[] { "an ASI loader", @"\basi ?loader\b|ultimate asi loader|dinput8", "dinput8.dll|version.dll|winmm.dll|dsound.dll" },
            new[] { "RedLua", @"\bred ?lua\b", "RedLua.asi" },
            new[] { "ScriptHookRDR2 V2 / Lua", @"\blua51\b", "lua51.dll" },
        };

        static readonly Regex AddonRx = new Regex(@"\b(?:add-?on|extension|expansion|compatibility patch|compat(?:ibility)? patch|patch|plugin|module)\s+(?:to|for)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex IfUseRx = new Regex(@"\bif (?:you(?:'re| are)? (?:also )?(?:use|using|have|running|play(?:ing)? with)|used with|combined with)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex NeedRx = new Regex(@"\b(?:requires?|required|needs?|you(?:'ll| will)? need|make sure (?:you )?have|depends on|dependency:?)\s+(?:the\s+)?(.{3,70}?)(?:[.,;)]|\band\b|\bto\b|\binstalled\b|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public List<OrderRule> Mine(string text, ModEntry self, string source, string url, bool authoritative)
        {
            var rules = new List<OrderRule>();
            foreach (var kv in SectionedSentences(text))
            {
                string s = kv.Key, sect = kv.Value.ToLowerInvariant();
                bool inReq = Regex.IsMatch(sect, @"requirement|dependenc|you will need");
                bool inIncompat = Regex.IsMatch(sect, @"incompatib|not compatible|conflicts?");
                bool inOrder = Regex.IsMatch(sect, @"load ?order|install|compatib|patch|known issues|notes?");
                var ms0 = FindMentions(s, self);
                // tools (ScriptHookRDR2, LML, ASI loader…): only from requirement-like wording or a requirements section
                if (self != null && (inReq || NeedRx.IsMatch(s) || Regex.IsMatch(s, @"\binstall(?:ed)?\b", RegexOptions.IgnoreCase)))
                    foreach (var t in Tools)
                        if (Regex.IsMatch(s, t[1], RegexOptions.IgnoreCase) && (inReq || NeedRx.IsMatch(s) || Regex.IsMatch(s, @"make sure|have .* installed|need", RegexOptions.IgnoreCase)))
                            rules.Add(new OrderRule { Kind = RuleKind.RequiresTool, Mod = self.Folder, Other = t[0], Evidence = s, Source = source, SourceUrl = url, Confidence = 0.8 });
                // short requirement list items under a "Requirements" heading
                if (inReq && self != null)
                {
                    foreach (var o in ms0.Where(x => x.Mod != self)) rules.Add(R(RuleKind.Requires, self, o.Mod, s, source, url, 0.8));
                    if (ms0.All(x => x.Mod == self) && !Tools.Any(t => Regex.IsMatch(s, t[1], RegexOptions.IgnoreCase)) && s.Length <= 70 && !Regex.IsMatch(s, @"^(none|no requirements|nothing|this mod|the game)", RegexOptions.IgnoreCase))
                        rules.Add(new OrderRule { Kind = RuleKind.RequiresMissing, Mod = self.Folder, Other = s.Trim().TrimEnd('.'), Evidence = s, Source = source, SourceUrl = url, Confidence = 0.55 });
                    continue;
                }
                if (inIncompat && self != null)
                {
                    foreach (var o in ms0.Where(x => x.Mod != self)) rules.Add(R(RuleKind.Incompatible, self, o.Mod, s, source, url, 0.75));
                    continue;
                }
                // "addon / compatibility patch for X"
                var ad = AddonRx.Match(s);
                if (ad.Success && self != null)
                {
                    var tgt = ms0.FirstOrDefault(x => x.Mod != self && x.Pos > (int)(ad.Index * ((" " + Clean(s) + " ").Length / (double)Math.Max(1, s.Length))) - 2);
                    if (tgt != null)
                    {
                        rules.Add(R(RuleKind.After, self, tgt.Mod, s, source, url, authoritative ? 0.8 : 0.6));
                        rules.Add(R(RuleKind.Requires, self, tgt.Mod, s, source, url, authoritative ? 0.75 : 0.55));
                    }
                }
                // conditional tips: "if you use X, …" where X is installed
                var ifm = IfUseRx.Match(s);
                int ifPos = ifm.Success ? (int)(ifm.Index * ((" " + Clean(s) + " ").Length / (double)Math.Max(1, s.Length))) : int.MaxValue;
                if (ifm.Success && self != null)
                    foreach (var o in ms0.Where(x => x.Mod != self && x.Pos >= ifPos - 2))
                        rules.Add(new OrderRule { Kind = RuleKind.Tip, Mod = self.Folder, Other = o.Mod.Folder, Evidence = s, Source = source, SourceUrl = url, Confidence = 0.7 });
                // requirement that is not an installed mod or a known tool
                var nm = NeedRx.Match(s);
                if (nm.Success && self != null && !ms0.Any(x => x.Mod != self) && !Tools.Any(t => Regex.IsMatch(s, t[1], RegexOptions.IgnoreCase)) && Ctx.IsMatch(s))
                {
                    string what = nm.Groups[1].Value.Trim();
                    if (what.Length >= 4 && !Regex.IsMatch(what, @"^(it|this|that|them|you|a |an |to |more|some|any|nothing|no |the game|game|restart|new game|save)", RegexOptions.IgnoreCase))
                        rules.Add(new OrderRule { Kind = RuleKind.RequiresMissing, Mod = self.Folder, Other = what, Evidence = s, Source = source, SourceUrl = url, Confidence = 0.45 });
                }
                if (!Ctx.IsMatch(s)) continue;
                var ms = ms0;
                var others = ms.Where(x => x.Mod != self).ToList();
                double baseC = authoritative ? 0.6 : 0.45;
                if (inOrder) baseC += 0.05;
                if (Regex.IsMatch(s, @"load ?order|\blml\b|lenny|mod manager|priority", RegexOptions.IgnoreCase)) baseC += 0.15;
                string low = " " + Clean(s) + " ";

                if (OverwriteBoxRx.IsMatch(s) && self != null && (others.Count == 0 || SelfRef.IsMatch(s)))
                    rules.Add(R(RuleKind.OverwriteOn, self, null, s, source, url, baseC));

                if (others.Count == 0)
                {
                    if (self != null && BottomRx.IsMatch(s) && !TopRx.IsMatch(s)) rules.Add(R(RuleKind.Bottom, self, null, s, source, url, baseC));
                    else if (self != null && TopRx.IsMatch(s)) rules.Add(R(RuleKind.Top, self, null, s, source, url, baseC));
                    continue;
                }
                bool negIncomp = IncompRx.IsMatch(s);
                bool req = ReqRx.IsMatch(s) && !negIncomp;
                var bm = Below.Match(s); var am = Above.Match(s);
                foreach (var o in others)
                {
                    double c = baseC + (o.Strong ? 0.1 : -0.1) - (others.Count > 2 ? 0.15 : 0);
                    if (negIncomp && self != null) { rules.Add(R(RuleKind.Incompatible, self, o.Mod, s, source, url, c)); continue; }
                    Match cue = null; bool below = false;
                    if (bm.Success && am.Success) { cue = Math.Abs(CluePos(bm, s, low) - o.Pos) <= Math.Abs(CluePos(am, s, low) - o.Pos) ? bm : am; below = cue == bm; }
                    else if (bm.Success) { cue = bm; below = true; }
                    else if (am.Success) { cue = am; below = false; }
                    if (cue != null)
                    {
                        int cp = CluePos(cue, s, low);
                        ModEntry subj, obj;
                        if (o.Pos > cp)
                        {
                            // "... (this) load after <O>"  /  "<X> should load after <O>"
                            var left = ms.LastOrDefault(x => x.Pos < cp && x.Mod != o.Mod);
                            subj = left != null ? left.Mod : self; obj = o.Mod;
                        }
                        else
                        {
                            // "<O> must be loaded after this mod" / "<O> after <Y>"
                            var right = ms.FirstOrDefault(x => x.Pos > cp && x.Mod != o.Mod);
                            if (right != null) { subj = o.Mod; obj = right.Mod; }
                            else if (SelfRef.IsMatch(s.Substring(Math.Min(s.Length, cue.Index + cue.Length)))) { subj = o.Mod; obj = self; }
                            else { subj = self; obj = o.Mod; c -= 0.15; }   // "<O> … overwrites" ambiguous
                        }
                        if (subj == null || obj == null || subj == obj) continue;
                        if (below) rules.Add(R(RuleKind.After, subj, obj, s, source, url, c));
                        else rules.Add(R(RuleKind.After, obj, subj, s, source, url, c));
                    }
                    else if (req && self != null && o.Mod != self) rules.Add(R(RuleKind.Requires, self, o.Mod, s, source, url, c - 0.05));
                }
            }
            // de-duplicate (keep highest confidence per kind/mod/other)
            return rules.GroupBy(r => r.Kind + "|" + r.Mod + "|" + r.Other).Select(g => g.OrderByDescending(r => r.Confidence).First()).ToList();
        }

        static int CluePos(Match m, string s, string low) { return (int)((m.Index + m.Length - 1) * (low.Length / (double)Math.Max(1, s.Length))); }   // the direction word ends the match

        static OrderRule R(RuleKind k, ModEntry a, ModEntry b, string ev, string src, string url, double c)
        {
            return new OrderRule { Kind = k, Mod = a != null ? a.Folder : null, Other = b != null ? b.Folder : null, Evidence = ev, Source = src, SourceUrl = url, Confidence = Math.Max(0.05, Math.Min(0.99, c)) };
        }
    }

    public class ReorderResult
    {
        public List<ModEntry> Order;
        public List<string> Moves = new List<string>();
        public List<string> Problems = new List<string>();
        public List<OrderRule> Dropped = new List<OrderRule>();
    }

    public static class Advisor
    {
        /// Game folder for checks that look at files (tool requirements).
        public static string GameDir;
        public static Func<ModEntry, ModEntry, int> Relatedness(Analysis a)
        {
            if (a == null) return null;
            var shared = new Dictionary<string, int>();
            foreach (var t in a.Conflicts)
            {
                var ms = t.DistinctMods();
                for (int i = 0; i < ms.Count; i++) for (int j = 0; j < ms.Count; j++) if (i != j) { string k = ms[i].Folder + "|" + ms[j].Folder; int c; shared.TryGetValue(k, out c); shared[k] = c + 1; }
            }
            return (x, y) =>
            {
                int n; if (shared.TryGetValue(x.Folder + "|" + y.Folder, out n) && n > 0) return 3000 + Math.Min(n, 999);
                if (Doctor.IsPatchFor(x, y) || Doctor.IsPatchFor(y, x)) return 2000;
                if (x.Info != null && y.Info != null && x.Info.Author.Length > 2 && string.Equals(x.Info.Author, y.Info.Author, StringComparison.OrdinalIgnoreCase)) return 1000;
                return 0;
            };
        }

        public static bool? Satisfied(OrderRule r, List<ModEntry> order)
        {
            int ia = order.FindIndex(m => m.Folder.Equals(r.Mod, StringComparison.OrdinalIgnoreCase));
            int ib = r.Other == null ? -1 : order.FindIndex(m => m.Folder.Equals(r.Other, StringComparison.OrdinalIgnoreCase));
            if (ia < 0) return null;
            var a = order[ia];
            switch (r.Kind)
            {
                case RuleKind.After: if (ib < 0) return null; if (!a.Enabled || !order[ib].Enabled) return null; return ia > ib;
                case RuleKind.Bottom: return ia >= order.Count - Math.Max(3, order.Count / 10);
                case RuleKind.Top: return ia < Math.Max(3, order.Count / 10);
                case RuleKind.Incompatible: if (ib < 0) return true; return !(a.Enabled && order[ib].Enabled);
                case RuleKind.Requires: return ib >= 0 && order[ib].Enabled;
                case RuleKind.OverwriteOn: return a.Overwrite;
                case RuleKind.RequiresTool:
                    if (GameDir == null) return null;
                    var tool = Miner.Tools.FirstOrDefault(t => t[0] == r.Other); if (tool == null) return null;
                    return tool[2].Split('|').Any(f => System.IO.File.Exists(System.IO.Path.Combine(GameDir, f)));
                case RuleKind.RequiresMissing: return null;
                case RuleKind.Tip: return null;
            }
            return null;
        }

        /// Stable topological reorder: satisfies accepted After/Top/Bottom rules while moving as few mods as possible.
        public static ReorderResult Reorder(List<ModEntry> current, IEnumerable<OrderRule> accepted)
        {
            var res = new ReorderResult();
            var rules = accepted.Where(r => r.Kind == RuleKind.After || r.Kind == RuleKind.Top || r.Kind == RuleKind.Bottom).OrderByDescending(r => r.Confidence).ToList();
            var idx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < current.Count; i++) idx[current[i].Folder] = i;
            while (true)
            {
                var order = TryOrder(current, idx, rules);
                if (order != null)
                {
                    res.Order = order;
                    // report the mods that rules actually move (others only shift by one as a consequence)
                    foreach (var m in order.Where(x => rules.Any(r => r.Mod == x.Folder || r.Other == x.Folder)))
                        if (idx[m.Folder] != order.IndexOf(m)) res.Moves.Add(m.DisplayName + ": #" + (idx[m.Folder] + 1) + " → #" + (order.IndexOf(m) + 1));
                    return res;
                }
                // cycle: drop the weakest rule involved and retry
                var weakest = rules.Where(r => r.Kind == RuleKind.After).OrderBy(r => r.Confidence).FirstOrDefault();
                if (weakest == null) { res.Order = current.ToList(); res.Problems.Add("Could not satisfy the rules."); return res; }
                rules.Remove(weakest); res.Dropped.Add(weakest);
                res.Problems.Add("Rules contradict each other; ignored the weakest: " + weakest.Mod + " below " + weakest.Other + " (" + (int)(weakest.Confidence * 100) + "%).");
            }
        }

        static List<ModEntry> TryOrder(List<ModEntry> cur, Dictionary<string, int> idx, List<OrderRule> rules)
        {
            var map = cur.ToDictionary(m => m.Folder, StringComparer.OrdinalIgnoreCase);
            var preds = cur.ToDictionary(m => m, m => new HashSet<ModEntry>());
            var group = cur.ToDictionary(m => m, m => 1);
            foreach (var r in rules)
            {
                ModEntry a, b;
                if (!map.TryGetValue(r.Mod ?? "", out a)) continue;
                if (r.Kind == RuleKind.Bottom) group[a] = 2;
                else if (r.Kind == RuleKind.Top) group[a] = 0;
                else if (r.Other != null && map.TryGetValue(r.Other, out b) && a != b) preds[a].Add(b);
            }
            var outList = new List<ModEntry>();
            var remaining = new HashSet<ModEntry>(cur);
            while (remaining.Count > 0)
            {
                var ready = remaining.Where(m => preds[m].All(p => !remaining.Contains(p))).ToList();
                if (ready.Count == 0) return null;
                // prefer lowest group, then original position: keeps the list as close to the user's order as possible
                var pick = ready.OrderBy(m => group[m]).ThenBy(m => idx[m.Folder]).First();
                outList.Add(pick); remaining.Remove(pick);
            }
            return outList;
        }


        /// Merges rules from many sources into one per (kind, mod, other). Authors count strongly, single user
        /// comments weakly; several independent users raise confidence. Opposite orders mark both rules as disputed.
        public static List<OrderRule> Consolidate(IEnumerable<OrderRule> input)
        {
            var res = new List<OrderRule>();
            foreach (var g in input.GroupBy(r => r.Kind + "|" + r.Mod + "|" + (r.Other ?? "")))
            {
                var list = g.OrderByDescending(r => r.Community ? 0 : 1).ThenByDescending(r => r.Confidence).ToList();
                var best = list[0];
                var bySource = list.GroupBy(r => r.Source).Select(x => x.OrderByDescending(r => r.Confidence).First()).ToList();
                double miss = 1.0;
                foreach (var r in bySource) miss *= 1.0 - (r.Community ? Math.Min(0.35, r.Confidence * 0.6) : r.Confidence);
                var m = new OrderRule
                {
                    Kind = best.Kind, Mod = best.Mod, Other = best.Other, Evidence = best.Evidence, SourceUrl = best.SourceUrl, Builtin = best.Builtin, Shared = list.Any(r => r.Shared),
                    Community = bySource.All(r => r.Community), Votes = bySource.Count, Decision = best.Decision,
                    Confidence = Math.Min(best.Builtin ? 0.9 : 0.95, 1.0 - miss)
                };
                m.AllSources = bySource.Select(r => r.Source).ToList();
                int authors = bySource.Count(r => !r.Community), users = bySource.Count(r => r.Community);
                m.Source = bySource.Count == 1 ? best.Source : (authors > 0 ? (authors == 1 ? "author" : authors + " author sources") : "") + (authors > 0 && users > 0 ? " + " : "") + (users > 0 ? users + " user" + (users > 1 ? "s" : "") : "");
                if (bySource.Count > 1) m.Evidence = best.Evidence + "  (+" + (bySource.Count - 1) + " more: " + string.Join("; ", bySource.Where(r => r != best).Take(3).Select(r => "“" + Util.Clip(r.Evidence, 70) + "” — " + r.Source)) + ")";
                res.Add(m);
            }
            // contradictions: A below B vs B below A
            var orig = res.ToDictionary(x => x, x => x.Confidence);
            foreach (var r in res.Where(x => x.Kind == RuleKind.After))
            {
                var opp = res.FirstOrDefault(x => x.Kind == RuleKind.After && x.Mod == r.Other && x.Other == r.Mod);
                if (opp == null) continue;
                r.AgainstVotes = opp.Votes;
                r.Confidence = Math.Max(0.05, orig[r] - orig[opp] * 0.5);
            }
            return res;
        }

        /// Rules Sage derives itself (no internet needed).
        public static List<OrderRule> BuiltinRules(Analysis a)
        {
            var list = new List<OrderRule>();
            var en = a.Store.Mods.Where(m => !m.FolderMissing).ToList();
            foreach (var p in en) foreach (var t in en)
                    if (p != t && Doctor.IsPatchFor(p, t))
                        list.Add(new OrderRule { Kind = RuleKind.After, Mod = p.Folder, Other = t.Folder, Evidence = "\"" + p.DisplayName + "\" is named as a patch/compatibility file for \"" + t.DisplayName + "\".", Source = "Sage (name analysis)", Confidence = 0.8, Builtin = true });
            return list;
        }

        // ---- local readmes ----
        public static List<KeyValuePair<string, string>> LocalDocs(ModEntry m, string lmlDir)
        {
            var res = new List<KeyValuePair<string, string>>();
            string dir = m.FullPath(lmlDir);
            if (!Directory.Exists(dir)) return res;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories).Where(f => Regex.IsMatch(Path.GetFileName(f), @"(readme|read me|install|instructions|load ?order|compat|notes?|info|changelog).*\.(txt|md|nfo|rtf)$|\.(txt|md|nfo)$", RegexOptions.IgnoreCase)).Take(12).ToList(); }
            catch { return res; }
            foreach (var f in files)
            {
                try { if (new FileInfo(f).Length > 300000) continue; res.Add(new KeyValuePair<string, string>(f, File.ReadAllText(f))); } catch { }
            }
            return res;
        }
    }

    /// Persistent per-user data: extra URLs per mod, aliases, rule decisions.
    public class SageMemory
    {
        public string File;
        public Dictionary<string, List<string>> Urls = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<string>> Aliases = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, bool> Decisions = new Dictionary<string, bool>();
        public Dictionary<string, string> Notes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Muted = new HashSet<string>();

        public static SageMemory Load(string file)
        {
            var m = new SageMemory { File = file };
            if (!System.IO.File.Exists(file)) return m;
            try
            {
                var x = XElement.Load(file);
                foreach (var e in x.Elements("Mod"))
                {
                    string f = (string)e.Attribute("folder"); if (f == null) continue;
                    var u = e.Elements("Url").Select(z => z.Value).ToList(); if (u.Count > 0) m.Urls[f] = u;
                    var al = e.Elements("Alias").Select(z => z.Value).ToList(); if (al.Count > 0) m.Aliases[f] = al;
                    var n = e.Element("Note"); if (n != null) m.Notes[f] = n.Value;
                }
                foreach (var d in x.Elements("Decision")) m.Decisions[(string)d.Attribute("id")] = (bool)d.Attribute("accept");
                foreach (var d in x.Elements("Muted")) m.Muted.Add((string)d.Attribute("key"));
            }
            catch { }
            return m;
        }
        public void Save()
        {
            var x = new XElement("SageMemory");
            foreach (var f in Urls.Keys.Union(Aliases.Keys).Union(Notes.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var e = new XElement("Mod", new XAttribute("folder", f));
                List<string> l;
                if (Urls.TryGetValue(f, out l)) foreach (var u in l) e.Add(new XElement("Url", u));
                if (Aliases.TryGetValue(f, out l)) foreach (var u in l) e.Add(new XElement("Alias", u));
                string n; if (Notes.TryGetValue(f, out n)) e.Add(new XElement("Note", n));
                x.Add(e);
            }
            foreach (var d in Decisions) x.Add(new XElement("Decision", new XAttribute("id", d.Key), new XAttribute("accept", d.Value)));
            foreach (var k in Muted) x.Add(new XElement("Muted", new XAttribute("key", k)));
            x.Save(File);
        }
    }
}
