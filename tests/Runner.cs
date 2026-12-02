using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LmlSage.Tests
{
    /// Self-contained checks against tests/fixtures/basic (a tiny fake RDR2 + LML install made by make_fixture.py).
    /// Usage: LMLSage.Tests.exe [path to tests/fixtures/basic]. Exit code 0 = all passed.
    public static class Runner
    {
        static int pass, fail;
        static void Check(string name, bool ok, string detail = null)
        {
            if (ok) pass++; else fail++;
            Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + name + (!ok && detail != null ? "  — " + detail : ""));
        }

        static string Copy(string from)
        {
            string to = Path.Combine(Path.GetTempPath(), "lmlsage-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(d.Replace(from, to));
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) File.Copy(f, f.Replace(from, to));
            return to;
        }

        public static int Main(string[] args)
        {
            try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
            string fixture = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixtures", "basic"));
            if (!Directory.Exists(fixture)) { Console.WriteLine("Fixture not found: " + fixture); return 2; }
            string game = Copy(fixture);
            try { Run(game); }
            catch (Exception ex) { fail++; Console.WriteLine("  CRASH " + ex); }
            finally { try { Directory.Delete(game, true); } catch { } }
            Console.WriteLine();
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        static void Run(string game)
        {
            Console.WriteLine("Doctor");
            var st = new LmlStore(game); st.Load();
            Check("loads 9 mods", st.Mods.Count == 9, st.Mods.Count.ToString());
            var a = Analyzer.Run(st);
            Func<string, Finding> find = s => a.Findings.FirstOrDefault(f => f.Title.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0);
            var gc = find("Two or more gameconfig.xml files are active");
            Check("two or more gameconfig.xml → critical FFFFFFFF warning", gc != null && gc.Sev == Severity.Critical);
            Check("…offers a merge", gc != null && gc.Actions.Any(x => x.Kind == "mergeXml"));
            Check("lighting/weather mix found", find("Lighting/weather config is a mix") != null);
            Check("same plugin in two folders found", find("installed twice, in different versions") != null);
            Check("weapons.meta offered for merging", find("\"weapons.meta\" is replaced by") != null);
            Check("timecycles not offered for merging", find("\"w_rain.xml\" is replaced by") == null);
            Check("missing manifest flagged as important", find("\"Outfit Pack\": 1 important file") != null);
            var outfit = st.Mods.First(m => m.Folder == "OutfitPack");
            string why; var opt = a.StatsOf(outfit).MissingEntries.FirstOrDefault(e => Util.NormRel(e.FilePath).Contains("Options"));
            Check("removed option folder counts as harmless", opt != null && Doctor.MissingRisk(st.LmlDir, outfit, a.StatsOf(outfit), opt, out why) == 0);
            Check("texture bytes counted", a.StatsOf(outfit).TextureBytes == 300000, a.StatsOf(outfit).TextureBytes.ToString());

            Console.WriteLine("Merge");
            var pb = st.Mods.First(m => m.Folder == "PerfBooster"); var bc = st.Mods.First(m => m.Folder == "BigContent");
            var r = XmlMerge.Merge(new List<MergeSource> { new MergeSource { Mod = bc, File = Path.Combine(st.LmlDir, "BigContent", "gameconfig.xml") }, new MergeSource { Mod = pb, File = Path.Combine(st.LmlDir, "PerfBooster", "gameconfig.xml") } }, true);
            Func<string, string> pool = n => r.Doc.Descendants("Item").Where(i => (string)i.Element("PoolName") == n).Select(i => (string)i.Element("PoolSize").Attribute("value")).FirstOrDefault();
            Check("gameconfig: larger pool kept (AnimatedBuilding 50)", pool("AnimatedBuilding") == "50", pool("AnimatedBuilding"));
            Check("gameconfig: winner's larger pool kept (Building 6000)", pool("Building") == "6000", pool("Building"));
            Check("gameconfig: pools from both kept", pool("ScenarioPoint") == "9000" && pool("CWeaponComponentInfo") == "2000");
            var wt = st.Mods.First(m => m.Folder == "WeaponTweaks");
            var r2 = XmlMerge.Merge(new List<MergeSource> { new MergeSource { Mod = wt, File = Path.Combine(st.LmlDir, "WeaponTweaks", "weapons.meta") }, new MergeSource { Mod = bc, File = Path.Combine(st.LmlDir, "BigContent", "weapons.meta") } }, false);
            var names = r2.Doc.Descendants("Name").Select(x => x.Value).ToList();
            Check("weapons.meta: items from both", names.Contains("WEAPON_BOW") && names.Contains("WEAPON_RIFLE_SPRINGFIELD") && names.Count == 3, string.Join(",", names));
            var dmg = r2.Doc.Descendants("Item").First(i => (string)i.Element("Name") == "WEAPON_REVOLVER_CATTLEMAN").Element("Damage").Attribute("value").Value;
            Check("weapons.meta: load-order winner's value kept", dmg == "45", dmg);
            string folder = XmlMerge.WriteMod(st.LmlDir, "update:/common/data/gameconfig.xml", r.Doc, new[] { "a", "b" });
            var st2 = new LmlStore(game); st2.Load();
            Check("merged mod is picked up as a new mod at the bottom", st2.Mods.Last().Folder == folder && st2.Mods.Last().Info != null && st2.Mods.Last().Info.Entries.Count == 1);
            Directory.Delete(Path.Combine(st.LmlDir, folder), true);

            Console.WriteLine("Shared rules and sorting");
            var sh = SharedRules.Load(Path.GetTempPath(), null, false);
            Check("built-in shared rules load", sh.Doc != null && sh.RuleCount > 0, sh.Origin);
            var rules = SharedRules.Rules(sh.Doc, st.Mods, m => { var i = Util.NexusModId(m.Info != null ? m.Info.Link : null); return i.HasValue ? new[] { i.Value } : new int[0]; });
            var gsAfterCi = rules.FirstOrDefault(x => x.Kind == RuleKind.After && x.Mod == "GunslingerImprovements" && x.Other == "CatalogueImprovements");
            Check("shared rule matched to installed mods", gsAfterCi != null);
            Check("…and is broken by the fixture's order", gsAfterCi != null && Advisor.Satisfied(gsAfterCi, st.Mods) == false);
            var all = rules.Concat(Advisor.BuiltinRules(a)).ToList();
            var res = Advisor.Reorder(st.Mods, all);
            Check("sorting satisfies every order rule", all.Where(x => x.Kind == RuleKind.After).All(x => Advisor.Satisfied(x, res.Order) != false));
            Check("patch moved below its base", res.Order.FindIndex(m => m.Folder == "WeatherBPatch") > res.Order.FindIndex(m => m.Folder == "LightingA"));

            Console.WriteLine("Categories and culprit finder");
            var cats = Categories.Compute(a);
            Check("weather pack is Visuals", cats[st.Mods.First(m => m.Folder == "WeatherB")].Primary == "Visuals");
            Check("weapon mod is Weapons", cats[wt].Member.Contains("Weapons"));
            var half = Bisect.PickHalf(st.Mods.Select(m => m.Folder).ToList(), (x, y) => Doctor.IsPatchFor(st.Mods.First(m => m.Folder == x), st.Mods.First(m => m.Folder == y)));
            Check("half split keeps a patch with its base", half.Contains("WeatherBPatch") == half.Contains("LightingA"));
            Check("half split is a real split", half.Count > 0 && half.Count < st.Mods.Count);

            Console.WriteLine("Plugins");
            var pl = Plugins.Scan(game);
            Check("finds 4 plugins (vfs.asi locked)", pl.Count == 4 && pl.Count(p => p.Core) == 1, pl.Count.ToString());
            var pt = pl.First(p => p.RelPath == "PlayerTweaks.asi");
            Check("turn off moves to holding folder", Plugins.SetEnabled(game, pt, false) == null && File.Exists(Path.Combine(game, Plugins.HoldDir, "PlayerTweaks.asi")) && !File.Exists(Path.Combine(game, "PlayerTweaks.asi")));
            Check("scan shows it off", Plugins.Scan(game).Any(p => p.RelPath == "PlayerTweaks.asi" && !p.Enabled));
            var back = Plugins.Scan(game).First(p => p.RelPath == "PlayerTweaks.asi" && !p.Enabled);
            Check("turn on puts it back", Plugins.SetEnabled(game, back, true) == null && File.Exists(Path.Combine(game, "PlayerTweaks.asi")));
            Check("vfs.asi can't be turned off", Plugins.SetEnabled(game, pl.First(p => p.Core), false) != null);

            Console.WriteLine("Sharing, updates, known good");
            var setup = SetupShare.Build(a, m => m.Info != null ? m.Info.Link : "", m => cats[m].Primary, pl, "1.0.1491.50");
            string file = Path.Combine(game, "test" + SetupShare.Extension);
            SetupShare.Export(file, setup, "<html>" + game + "</html>", game);
            var loaded = SetupShare.Load(file);
            Check("setup export round-trips", loaded.Mods.Count == 9 && loaded.Game == "1.0.1491.50");
            var mine = st.Mods.Where(m => m.Folder != "WeaponTweaks").ToList(); mine.Reverse();
            var cmp = SetupShare.Compare(loaded, mine, m => "", pl, "1.0.1491.50");
            Check("compare: missing mod and order differences", cmp.OnlyTheirs.Count == 1 && cmp.OrderDiffs.Count > 0);
            var adopted = SetupShare.AdoptOrder(loaded, mine, m => "");
            Check("adopt order follows theirs", adopted.Select(m => m.Folder).SequenceEqual(st.Mods.Where(m => m.Folder != "WeaponTweaks").Select(m => m.Folder)));
            using (var z = System.IO.Compression.ZipFile.OpenRead(file))
            using (var rd = new StreamReader(z.GetEntry("report.html").Open()))
                Check("export hides the game path", !rd.ReadToEnd().Contains(game));
            Check("version compare", Updates.IsNewer("1.10", "1.9") && !Updates.IsNewer("1.0", "1.0.0") && Updates.IsNewer("v2.0.1", "2.0") && !Updates.IsNewer("beta", "1.0"));
            var kg = KnownGood.Capture(a, "t");
            wt.Enabled = false; var a2 = Analyzer.Run(st);
            var diff = kg.Compare(a2); wt.Enabled = true;
            Check("known good: disabled mod and winner change seen", diff.Disabled.Count == 1 && diff.WinnerChanges.Count > 0);

            Console.WriteLine("mods.xml and backups");
            var bm = new BackupManager(Path.Combine(game, "SageData"), st);
            bm.BackupModsXml("manual", "test", false);
            var first = st.Mods[0]; st.Mods.RemoveAt(0); st.Mods.Add(first); st.Save(null, null);
            var st3 = new LmlStore(game); st3.Load();
            Check("save keeps the new order", st3.Mods.Last().Folder == first.Folder);
            Check("backups listed and verified", bm.List(null).Any(b => b.Kind == "original") && bm.List(null).All(b => BackupManager.IsValidModsXml(File.ReadAllBytes(b.Path)) || b.Path.EndsWith(".zip")));
        }
    }
}
