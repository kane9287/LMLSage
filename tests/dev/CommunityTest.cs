using System; using System.Linq; using System.Collections.Generic;
namespace LmlSage { public static class CommunityTest { public static void Main(string[] a) {
  var st = new LmlStore(a[0]); st.Load(); var an = Analyzer.Run(st); Advisor.GameDir = a[0];
  var miner = new Miner(st.Mods, null, Advisor.Relatedness(an));
  Func<string,string> nm = f => { var m = st.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
  string html = @"<html><body>
<article id='c1'><aside><h3 class='cAuthorPane_author'><a>ModAuthorGuy</a></h3></aside><div class='cPost_contentWrap'><p>Thanks for downloading. Load order questions below please.</p></div></article>
<article id='c2'><aside><h3 class='cAuthorPane_author'><a>userA</a></h3></aside><div><p>For anyone with flickering skies: put Graphical issue fixes below Renewal - Visual Overhaul in LML, fixed it for me.</p></div></article>
<article id='c3'><aside><h3 class='cAuthorPane_author'><a>userB</a></h3></aside><div><p>Can confirm, load Graphical issue fixes after Renewal in the load order and the bug is gone.</p></div></article>
<article id='c4'><aside><h3 class='cAuthorPane_author'><a>userC</a></h3></aside><div><p>Weird, I had to place Renewal - Visual Overhaul below Graphical issue fixes in the load order.</p></div></article>
</body></html>";
  var posts = TextTools.SplitPosts(html);
  Console.WriteLine(posts.Count + " posts: " + string.Join(", ", posts.Select(p => p.Author + (p.IsFirst ? "*" : ""))));
  var self = st.Mods.First(m => m.Folder == "Graphical issue fixes");
  var raw = new List<OrderRule>();
  foreach (var p in posts) { var rs = miner.Mine(p.Text, self, "user " + p.Author, null, false); foreach (var r in rs) r.Community = true; raw.AddRange(rs); }
  foreach (var r in raw) Console.WriteLine("  raw " + r.Describe(nm) + " [" + r.Source + "] " + Util.Clip(r.Evidence,60));
  foreach (var r in Advisor.Consolidate(raw)) Console.WriteLine((int)(r.Confidence*100) + "%  " + r.Describe(nm) + "  [" + r.Source + "]");
}}}
