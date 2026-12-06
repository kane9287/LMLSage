// Hardened backups: per-install store, verified copies, full snapshots (mods.xml + every install.xml + lml.ini),
// pinned original, safe restore with a pre-restore snapshot, atomic + verified writes with automatic rollback.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace LmlSage
{
    public class BackupEntry
    {
        public string Path, Kind, Reason, Sha256;
        public DateTime Time; public long Size; public int Mods = -1; public bool IsSnapshot; public bool? Verified;
        public string KindLabel
        {
            get
            {
                switch (Kind)
                {
                    case "original": return "Original (pinned)";
                    case "session": return "Session start";
                    case "apply": return "Before apply";
                    case "manual": return "Manual snapshot";
                    case "pre-restore": return "Before restore";
                    case "pre-exclude": return "Before exclude";
                    case "external": return "External change";
                    case "legacy": return "Older Sage backup";
                    default: return Kind;
                }
            }
        }
    }

    public class BackupManager
    {
        public readonly string Root;
        readonly LmlStore store;
        static readonly Dictionary<string, int> Keep = new Dictionary<string, int> { { "session", 30 }, { "apply", 80 }, { "external", 30 }, { "pre-restore", 20 }, { "pre-exclude", 20 }, { "manual", 50 } };
        /// Backups kept from Apply (Settings → Behaviour); 0 keeps them all.
        public static int KeepApply = 80;

        public BackupManager(string dataDir, LmlStore store)
        {
            this.store = store;
            string id = Util.SafeFileName(Path.GetFileName(store.GameDir.TrimEnd('\\', '/'))) + "_" + Sha(Encoding.UTF8.GetBytes(Path.GetFullPath(store.GameDir).ToLowerInvariant())).Substring(0, 8);
            Root = Path.Combine(dataDir, "backups", id);
            Directory.CreateDirectory(Root);
            File.WriteAllText(Path.Combine(Root, "game.txt"), store.GameDir + "\r\n" + store.LmlDir);
        }

        public static string Sha(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }
        static string ShaFile(string p) { using (var h = SHA256.Create()) using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) return BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "").ToLowerInvariant(); }
        static string Stamp() { return DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"); }

        /// Copies mods.xml (verified). Returns null when there is nothing to back up or (onlyIfChanged) it equals the newest backup.
        public string BackupModsXml(string kind, string reason, bool onlyIfChanged = false)
        {
            if (!File.Exists(store.ModsXmlPath)) return null;
            byte[] bytes = ReadShared(store.ModsXmlPath);
            string sha = Sha(bytes);
            var newest = List().Where(e => !e.IsSnapshot).OrderByDescending(e => e.Time).FirstOrDefault();
            if (onlyIfChanged && newest != null && newest.Sha256 == sha) return null;
            if (!List().Any(e => e.Kind == "original")) kind = "original";        // the very first copy is pinned forever
            string path = Path.Combine(Root, Stamp() + "_" + kind + ".xml");
            File.WriteAllBytes(path, bytes);
            if (ShaFile(path) != sha) { File.Delete(path); throw new IOException("Backup verification failed (disk full or antivirus?). Nothing was changed."); }
            WriteMeta(path, kind, reason, sha, CountMods(bytes));
            Prune();
            return path;
        }

        /// Full snapshot: mods.xml + every install.xml under lml + lml.ini, with a hash manifest.
        public string Snapshot(string kind, string reason)
        {
            string path = Path.Combine(Root, Stamp() + "_" + kind + ".zip");
            var manifest = new StringBuilder();
            using (var z = ZipFile.Open(path + ".tmp", ZipArchiveMode.Create))
            {
                Action<string, string> add = (file, name) =>
                {
                    if (!File.Exists(file)) return;
                    var b = ReadShared(file);
                    var e = z.CreateEntry(name, CompressionLevel.Optimal);
                    using (var s = e.Open()) s.Write(b, 0, b.Length);
                    manifest.AppendLine(Sha(b) + "  " + name);
                };
                add(store.ModsXmlPath, "lml/mods.xml");
                add(Path.Combine(store.GameDir, "lml.ini"), "lml.ini");
                if (Directory.Exists(store.LmlDir))
                    foreach (var ix in Directory.EnumerateFiles(store.LmlDir, "install.xml", SearchOption.AllDirectories))
                        add(ix, "lml/" + ix.Substring(store.LmlDir.Length).TrimStart('\\', '/').Replace('\\', '/'));
                var me = z.CreateEntry("manifest.sha256");
                using (var w = new StreamWriter(me.Open(), new UTF8Encoding(false))) w.Write(manifest.ToString());
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".tmp", path);
            var check = VerifySnapshot(path);
            if (check != null) { File.Delete(path); throw new IOException("Snapshot verification failed: " + check); }
            int mods = -1; try { mods = CountMods(ReadShared(store.ModsXmlPath)); } catch { }
            WriteMeta(path, kind, reason, ShaFile(path), mods);
            Prune();
            return path;
        }

        /// null = OK, otherwise the problem.
        public static string VerifySnapshot(string zip)
        {
            try
            {
                using (var z = ZipFile.OpenRead(zip))
                {
                    var m = z.GetEntry("manifest.sha256"); if (m == null) return "manifest missing";
                    string text; using (var r = new StreamReader(m.Open())) text = r.ReadToEnd();
                    foreach (var line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string sha = line.Substring(0, 64), name = line.Substring(66);
                        var e = z.GetEntry(name); if (e == null) return "entry missing: " + name;
                        using (var ms = new MemoryStream()) { using (var s = e.Open()) s.CopyTo(ms); if (Sha(ms.ToArray()) != sha) return "hash mismatch: " + name; }
                    }
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        public bool Verify(BackupEntry e)
        {
            try
            {
                if (e.IsSnapshot) e.Verified = VerifySnapshot(e.Path) == null;
                else { var b = File.ReadAllBytes(e.Path); e.Verified = (e.Sha256 == null || Sha(b) == e.Sha256) && IsValidModsXml(b); }
            }
            catch { e.Verified = false; }
            return e.Verified == true;
        }

        public static bool IsValidModsXml(byte[] b)
        {
            try { var d = XDocument.Parse(Encoding.UTF8.GetString(b).TrimStart('﻿')); return d.Root != null && d.Root.Name.LocalName == "ModsManager"; } catch { return false; }
        }
        static int CountMods(byte[] b) { try { var d = XDocument.Parse(Encoding.UTF8.GetString(b).TrimStart('﻿')); var m = d.Root.Element("Mods"); return m == null ? 0 : m.Elements("Mod").Count(); } catch { return -1; } }
        static byte[] ReadShared(string p) { using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var ms = new MemoryStream()) { fs.CopyTo(ms); return ms.ToArray(); } }

        void WriteMeta(string path, string kind, string reason, string sha, int mods)
        {
            File.WriteAllText(path + ".meta", "kind=" + kind + "\r\nsha256=" + sha + "\r\nmods=" + mods + "\r\ntime=" + DateTime.Now.ToString("o") + "\r\nreason=" + (reason ?? "").Replace("\r", " ").Replace("\n", " · ") + "\r\n", Encoding.UTF8);
        }

        public List<BackupEntry> List(string legacyDir = null)
        {
            var res = new List<BackupEntry>();
            foreach (var f in Directory.GetFiles(Root).Where(x => x.EndsWith(".xml") || x.EndsWith(".zip")))
            {
                var e = new BackupEntry { Path = f, IsSnapshot = f.EndsWith(".zip"), Time = File.GetLastWriteTime(f), Size = new FileInfo(f).Length, Kind = "?" };
                if (File.Exists(f + ".meta"))
                    foreach (var l in File.ReadAllLines(f + ".meta"))
                    {
                        int i = l.IndexOf('='); if (i < 0) continue; string k = l.Substring(0, i), v = l.Substring(i + 1);
                        if (k == "kind") e.Kind = v; else if (k == "sha256") e.Sha256 = v; else if (k == "reason") e.Reason = v; else if (k == "mods") int.TryParse(v, out e.Mods);
                        else if (k == "time") { DateTime t; if (DateTime.TryParse(v, null, System.Globalization.DateTimeStyles.RoundtripKind, out t)) e.Time = t; }
                    }
                res.Add(e);
            }
            if (legacyDir != null && Directory.Exists(legacyDir))   // backups written by Sage 1.0/1.1 (one shared folder)
                foreach (var f in Directory.GetFiles(legacyDir, "mods_*.xml"))
                    res.Add(new BackupEntry { Path = f, Kind = "legacy", Time = File.GetLastWriteTime(f), Size = new FileInfo(f).Length, Reason = File.Exists(f + ".txt") ? File.ReadAllText(f + ".txt").Replace("\n", " · ") : "" });
            return res.OrderByDescending(e => e.Time).ToList();
        }

        void Prune()
        {
            var all = List();
            foreach (var g in all.GroupBy(e => e.Kind))
            {
                int keep; if (g.Key == "original" || !Keep.TryGetValue(g.Key, out keep)) continue;
                if (g.Key == "apply") { if (KeepApply <= 0) continue; keep = KeepApply; }
                foreach (var old in g.OrderByDescending(e => e.Time).Skip(keep))
                    try { File.Delete(old.Path); File.Delete(old.Path + ".meta"); } catch { }
            }
        }

        public void Delete(BackupEntry e)
        {
            if (e.Kind == "original") throw new InvalidOperationException("The original backup is pinned and can't be deleted from Sage.");
            File.Delete(e.Path); if (File.Exists(e.Path + ".meta")) File.Delete(e.Path + ".meta");
        }

        /// Restores a backup. Always validates first and takes a full pre-restore snapshot. Returns a log.
        public List<string> Restore(BackupEntry e)
        {
            var log = new List<string>();
            if (!Verify(e)) throw new IOException("This backup failed verification (damaged or not a valid mods.xml). Nothing was changed.");
            string safety = Snapshot("pre-restore", "Before restoring " + System.IO.Path.GetFileName(e.Path));
            log.Add("Safety snapshot: " + System.IO.Path.GetFileName(safety));
            if (!e.IsSnapshot) { SafeWrite(store.ModsXmlPath, File.ReadAllBytes(e.Path)); log.Add("Restored mods.xml"); return log; }
            using (var z = ZipFile.OpenRead(e.Path))
                foreach (var entry in z.Entries.Where(x => x.FullName != "manifest.sha256"))
                {
                    string target = entry.FullName == "lml.ini" ? System.IO.Path.Combine(store.GameDir, "lml.ini")
                        : System.IO.Path.Combine(store.LmlDir, entry.FullName.Substring(4).Replace('/', System.IO.Path.DirectorySeparatorChar));
                    byte[] b; using (var ms = new MemoryStream()) { using (var s = entry.Open()) s.CopyTo(ms); b = ms.ToArray(); }
                    if (entry.FullName.EndsWith("install.xml") && !Directory.Exists(System.IO.Path.GetDirectoryName(target))) { log.Add("Skipped " + entry.FullName + " (mod folder no longer exists)"); continue; }
                    if (File.Exists(target) && ShaFile(target) == Sha(b)) continue;
                    SafeWrite(target, b); log.Add("Restored " + entry.FullName);
                }
            if (log.Count == 1) log.Add("Everything already matched the snapshot.");
            return log;
        }

        /// Atomic write with verification; rolls back to the previous content if the result doesn't match.
        public static void SafeWrite(string target, byte[] bytes)
        {
            string tmp = target + ".sage.tmp", bak = target + ".sage.bak";
            File.WriteAllBytes(tmp, bytes);
            if (Sha(File.ReadAllBytes(tmp)) != Sha(bytes)) { File.Delete(tmp); throw new IOException("Could not write a verified temporary file next to " + target); }
            if (File.Exists(target)) File.Replace(tmp, target, bak, true); else File.Move(tmp, target);
            bool ok; try { ok = Sha(File.ReadAllBytes(target)) == Sha(bytes); } catch { ok = false; }
            if (!ok)
            {
                if (File.Exists(bak)) File.Copy(bak, target, true);
                throw new IOException("Write verification failed for " + target + "; the previous version was put back.");
            }
            try { if (File.Exists(bak)) File.Delete(bak); } catch { }
        }

        static IEnumerable<string> MovedNames(List<string> then, List<string> now)
        {
            // a mod "moved" if its neighbours changed in both directions
            for (int i = 0; i < then.Count; i++)
            {
                int j = now.IndexOf(then[i]);
                string pt = i > 0 ? then[i - 1] : null, nt = i < then.Count - 1 ? then[i + 1] : null;
                string pn = j > 0 ? now[j - 1] : null, nn = j < now.Count - 1 ? now[j + 1] : null;
                if (pt != pn && nt != nn) yield return then[i];
            }
        }

        /// What would change compared with the current mods.xml (order / enabled / added / removed).
        public List<string> Compare(BackupEntry e)
        {
            var res = new List<string>();
            byte[] b;
            if (e.IsSnapshot) { using (var z = ZipFile.OpenRead(e.Path)) { var en = z.GetEntry("lml/mods.xml"); if (en == null) { res.Add("Snapshot has no mods.xml"); return res; } using (var ms = new MemoryStream()) { using (var s = en.Open()) s.CopyTo(ms); b = ms.ToArray(); } } }
            else b = File.ReadAllBytes(e.Path);
            Func<byte[], List<string[]>> parse = x =>
            {
                var d = XDocument.Parse(Encoding.UTF8.GetString(x).TrimStart('﻿'));
                var lo = d.Root.Element("LoadOrder");
                var mods = d.Root.Element("Mods").Elements("Mod").ToDictionary(m => (string)m.Attribute("folder") ?? "", m => (string)m.Element("Enabled") ?? "true");
                var order = lo != null ? lo.Elements("Mod").Select(m => m.Value).ToList() : mods.Keys.ToList();
                return order.Select(f => new[] { f, mods.ContainsKey(f) ? mods[f] : "true" }).ToList();
            };
            var then = parse(b);
            var now = File.Exists(store.ModsXmlPath) ? parse(File.ReadAllBytes(store.ModsXmlPath)) : new List<string[]>();
            var tf = then.Select(x => x[0]).ToList(); var nf = now.Select(x => x[0]).ToList();
            foreach (var f in tf.Except(nf)) res.Add("+ would re-add " + f);
            foreach (var f in nf.Except(tf)) res.Add("− would drop " + f + " (installed after this backup)");
            foreach (var x in then) { var y = now.FirstOrDefault(n => n[0] == x[0]); if (y != null && y[1] != x[1]) res.Add((x[1] == "true" ? "✓ would enable " : "✗ would disable ") + x[0]); }
            var common = tf.Where(nf.Contains).ToList(); var commonNow = nf.Where(tf.Contains).ToList();
            // mods that really moved = those outside the longest run that kept its relative order (LIS)
            var pos = commonNow.Select((f, i) => new { f, i }).ToDictionary(x => x.f, x => x.i);
            var seq = common.Select(f => pos[f]).ToList();
            var tails = new List<int>();
            foreach (var v in seq) { int lo = 0, hi = tails.Count; while (lo < hi) { int mid = (lo + hi) / 2; if (tails[mid] < v) lo = mid + 1; else hi = mid; } if (lo == tails.Count) tails.Add(v); else tails[lo] = v; }
            int moved = seq.Count - tails.Count;
            if (moved > 0) res.Add("↕ " + moved + " mod(s) at a different position: " + string.Join(", ", common.Where((f, i) => true).Take(0)) + (moved <= 8 ? string.Join(", ", MovedNames(common, commonNow).Take(8)) : "(many)"));
            if (res.Count == 0) res.Add("Identical to the current mods.xml.");
            if (e.IsSnapshot) res.Add("(snapshot also restores install.xml files and lml.ini where they differ)");
            return res;
        }
    }
}
