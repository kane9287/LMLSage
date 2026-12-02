using System; using System.Linq; using System.Collections.Generic;
namespace LmlSage {
public static class MinerTest {
  public static void Main(string[] a) {
    var st = new LmlStore(a[0]); st.Load();
    var an = Analyzer.Run(st); var miner = new Miner(st.Mods, null, Advisor.Relatedness(an));
    Func<string,ModEntry> M = f => st.Mods.First(x => x.Folder == f);
    Func<string,string> nm = f => { var m = st.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
    var cases = new [] {
      new [] {"Gunslinger Improvements", "Use Lenny's Mod Manager to give Gunslinger Improvements priority over CI (and TOR, if you are using that) by placing it below those mods on your load list, and ticking the \"overwrite\" box."},
      new [] {"Graphical issue fixes", "Make sure this mod is loaded after Renewal - Visual Overhaul in LML, otherwise the fixes won't show."},
      new [] {"Rain Particles Fix", "Place it below Renewal in the load order so it overwrites its particle files."},
      new [] {"Visual Fixes", "This mod is not compatible with The Best Graphics Mod of All Time."},
      new [] {"Color Icons", "Put this at the very bottom of your LML list."},
      new [] {"HeadBleed_Gunslinger Improvements_Compatibility", "Catalogue Improvements must be placed above this patch in the load order."},
      new [] {"~Munitions~", "Requires Catalogue Improvements to be installed."},
      new [] {"Terrain Textures Overhaul - South", "After installing, restart your game and enjoy."},
      new [] {"Hat Hair Fixes", "Load Hat Hair Fixes before Gunslinger Improvements so GI's hair textures take priority."},
    };
    foreach (var c in cases) {
      var rs = miner.Mine(c[1], M(c[0]), "test", null, true);
      Console.WriteLine("» " + c[1]);
      if (rs.Count == 0) Console.WriteLine("    (no rule)");
      foreach (var r in rs) Console.WriteLine("    " + (int)(r.Confidence*100) + "%  " + r.Describe(nm));
    }
  }
}}
