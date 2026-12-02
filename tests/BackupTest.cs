using System; using System.IO; using System.Linq;
namespace LmlSage {
public static class BackupTest {
  public static void Main(string[] a) {
    string game = a[0], data = Path.Combine(Path.GetTempPath(), "sage_bt"); if (Directory.Exists(data)) Directory.Delete(data, true);
    var cands = Lml.FindLmlDirs(game, null);
    foreach (var c in cands) Console.WriteLine("lml candidate: " + c.Dir + " score=" + c.Score + " loaded=" + c.IsLoadedByLml + " mods=" + c.Mods + " (" + c.Why + ")");
    var st = new LmlStore(game, cands.Count > 0 ? cands[0].Dir : null); st.Load();
    Console.WriteLine("canonical=" + st.IsCanonicalLml + " mods=" + st.Mods.Count);
    var bm = new BackupManager(data, st);
    Console.WriteLine("1st backup: " + Path.GetFileName(bm.BackupModsXml("session", "start", true)));
    Console.WriteLine("unchanged → skipped: " + (bm.BackupModsXml("session", "again", true) == null));
    var snap = bm.Snapshot("manual", "test"); Console.WriteLine("snapshot verify: " + (BackupManager.VerifySnapshot(snap) ?? "OK"));
    // change the order, apply with backup, then compare/restore
    string before = File.ReadAllText(st.ModsXmlPath);
    bm.BackupModsXml("apply", "move first mod to bottom");
    var m0 = st.Mods[0]; st.Mods.RemoveAt(0); st.Mods.Add(m0); m0.Enabled = false; st.Save(null, null);
    var list = bm.List();
    Console.WriteLine("entries: " + string.Join(", ", list.Select(e => e.KindLabel + (e.IsSnapshot ? "[zip]" : ""))));
    var orig = list.First(e => e.Kind == "original");
    Console.WriteLine("compare original vs now: " + string.Join(" | ", bm.Compare(orig)));
    // tamper with a backup -> must be refused
    var apply = list.First(e => e.Kind == "apply"); File.AppendAllText(apply.Path, "garbage");
    try { bm.Restore(apply); Console.WriteLine("TAMPER NOT DETECTED"); } catch (Exception ex) { Console.WriteLine("tampered backup refused: " + ex.Message.Split('.')[0]); }
    // restore the snapshot (mods.xml + install.xml)
    File.AppendAllText(Path.Combine(st.LmlDir, st.Mods[3].Folder, "install.xml"), "<!-- edited -->");
    var log = bm.Restore(bm.List().First(e => e.Kind == "manual"));
    Console.WriteLine("restore log: " + string.Join(" | ", log));
    Console.WriteLine("mods.xml back to original: " + (File.ReadAllText(st.ModsXmlPath) == before));
    try { bm.Delete(bm.List().First(e => e.Kind == "original")); Console.WriteLine("ORIGINAL DELETED?!"); } catch (Exception ex) { Console.WriteLine("original pinned: " + ex.Message.Split('.')[0]); }
  }
}}
