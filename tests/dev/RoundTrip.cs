using System; using System.IO; using System.Linq; using System.Collections.Generic;
namespace LmlSage {
public static class RoundTrip {
  public static void Main(string[] a) {
    string game = a[0];
    // 1) mods.xml round trip must be byte-identical when nothing changed
    var st = new LmlStore(game); st.Load();
    string before = File.ReadAllText(st.ModsXmlPath);
    string bdir = Path.Combine(Path.GetTempPath(), "sage_bk"); 
    st.Save(bdir, "test");
    string after = File.ReadAllText(st.ModsXmlPath);
    Console.WriteLine("roundtrip identical: " + (before == after) + "  (bytes " + before.Length + " -> " + after.Length + ")");
    if (before != after) { for (int i=0;i<Math.Min(before.Length,after.Length);i++) if (before[i]!=after[i]) { Console.WriteLine("diff at " + i + ": [" + before.Substring(Math.Max(0,i-60),120) + "] vs [" + after.Substring(Math.Max(0,i-60),120) + "]"); break; } }
    // 2) web fetch + mine from a local page
    var an = Analyzer.Run(st);
    var web = new WebFetcher(Path.Combine(Path.GetTempPath(), "sage_cache"));
    var fr = web.FetchPage("http://127.0.0.1:8765/page.html", false);
    Console.WriteLine("fetch error: " + (fr.Error ?? "none") + " | title: " + fr.Title);
    Console.WriteLine("text: " + Util.Clip(fr.Text, 300));
    var self = st.Mods.First(m => m.Folder == "Graphical issue fixes");
    var miner = new Miner(st.Mods, null, Advisor.Relatedness(an));
    Func<string,string> nm = f => { var m = st.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
    var rules = miner.Mine(fr.Text + "\n" + string.Join("\n", fr.Links), self, "Web: test", fr.Url, true);
    foreach (var r in rules) Console.WriteLine("  RULE " + (int)(r.Confidence*100) + "% " + r.Describe(nm) + "  now=" + Advisor.Satisfied(r, st.Mods));
    // 3) reorder: put PBW (#13) below Graphical issue fixes would violate; rule says PBW above -> already OK. Force a violating rule:
    var forced = new OrderRule { Kind = RuleKind.After, Mod = "Renewal - Visual Overhaul", Other = "Graphical issue fixes", Confidence = 0.9 };
    var res = Advisor.Reorder(st.Mods, new [] { forced });
    Console.WriteLine("reorder moves: " + string.Join(" | ", res.Moves) + " ; satisfied after: " + Advisor.Satisfied(forced, res.Order));
    int changed = 0; for (int i=0;i<st.Mods.Count;i++) if (st.Mods[i]!=res.Order[i]) changed++;
    Console.WriteLine("positions changed: " + changed + " of " + st.Mods.Count);
    // cycle handling
    var c1 = new OrderRule { Kind = RuleKind.After, Mod = "Color Icons", Other = "Gang Fame", Confidence = 0.9 };
    var c2 = new OrderRule { Kind = RuleKind.After, Mod = "Gang Fame", Other = "Color Icons", Confidence = 0.5 };
    var rc = Advisor.Reorder(st.Mods, new [] { c1, c2 });
    Console.WriteLine("cycle problems: " + string.Join(" ", rc.Problems));
    // 4) one-click "only lighting source" action, then restore everything
    var lf0 = an.Findings.First(f => f.Title.StartsWith("Lighting/weather"));
    Console.WriteLine("lighting finding: " + lf0.Title);
    foreach (var ac in lf0.Actions) Console.WriteLine("  action: " + ac.Label);
    var act = lf0.Actions.First(x => x.Kind == "excludeMany");
    var dd = Path.Combine(Path.GetTempPath(), "sage_data");
    var groups = act.Other.Split('\n').Select(l => l.Split('\t')).GroupBy(p => p[0]).ToList();
    foreach (var g in groups) { var mm = st.Mods.First(x => x.Folder == g.Key); ModEditor.Exclude(mm, g.Select(p => p[1]), st.LmlDir, dd); mm.Info = InstallParser.ParseFile(Path.Combine(game, "lml", mm.Folder, "install.xml")); Console.WriteLine("  excluded " + g.Count() + " from " + mm.DisplayName); }
    var an2 = Analyzer.Run(st);
    var lf = an2.Findings.FirstOrDefault(f => f.Title.StartsWith("Lighting/weather"));
    Console.WriteLine("lighting finding after: " + (lf == null ? "(gone)" : lf.Title));
    Console.WriteLine("visualsettings winner after: " + an2.Targets.First(t => t.Key.EndsWith("visualsettings.dat")).Winner.Mod.DisplayName);
    foreach (var g in groups) { var mm = st.Mods.First(x => x.Folder == g.Key); ModEditor.RestoreAll(mm, st.LmlDir, dd); mm.Info = InstallParser.ParseFile(Path.Combine(game, "lml", mm.Folder, "install.xml")); }
    var an3 = Analyzer.Run(st);
    Console.WriteLine("after restore: " + an3.Findings.First(f => f.Title.StartsWith("Lighting/weather")).Title);
  }
}}
