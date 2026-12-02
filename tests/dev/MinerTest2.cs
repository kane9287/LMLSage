using System; using System.Linq;
namespace LmlSage { public static class MinerTest2 { public static void Main(string[] a) {
  var st = new LmlStore(a[0]); st.Load(); var an = Analyzer.Run(st); Advisor.GameDir = a[0];
  var miner = new Miner(st.Mods, null, Advisor.Relatedness(an));
  Func<string,string> nm = f => { var m = st.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
  string page = @"About this mod
A highly customizable addon to the ""Catalogue Improvements"" mod, adding new outfits.
Compatibility patch for TOR - The Outlaw's Return. Don't use this with the following two optionals.
Installation
Make sure you have ScriptHookRDR2 and Lenny's Mod Loader installed, then extract the contents of my .zip into your main RDR2 directory.
Use Lenny's Mod Manager to give Gunslinger Improvements priority over CI (and TOR, if you are using that) by placing it below those mods on your load list, and ticking the ""overwrite"" box.
If you use Hat Hair Fixes, install the optional hair file instead of the main one.
Requirements:
Catalogue Improvements
RDR2 Texture Toolkit
Mods using this mod (15)
Head Bleed + Gunslinger Improvements compatibility
Some Mod That Requires This One
Permissions and credits
You may not upload this to other sites.";
  foreach (var r in miner.Mine(page, st.Mods.First(m => m.Folder == "Gunslinger Improvements"), "test", null, true).OrderBy(r => r.Kind))
    Console.WriteLine(r.Kind.ToString().PadRight(16) + (int)(r.Confidence*100) + "%  " + r.Describe(nm) + "  now=" + Advisor.Satisfied(r, st.Mods) + "   « " + Util.Clip(r.Evidence, 70));
}}}
