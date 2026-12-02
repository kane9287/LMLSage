using System; using System.IO; using System.Linq;
namespace LmlSage { public static class FolderTest { public static void Main(string[] a) {
  foreach (var p in a) { var g = Lml.ResolveGameDir(p); Console.WriteLine("pick " + p + " -> game " + (g ?? "NONE"));
    if (g != null) { var c = Lml.FindLmlDirs(g, null).FirstOrDefault(); Console.WriteLine("     lml -> " + (c == null ? "NONE" : c.Dir + " loaded=" + c.IsLoadedByLml + " (" + c.Why + ")")); } }
}}}
