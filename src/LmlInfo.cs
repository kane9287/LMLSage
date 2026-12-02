// Which Lenny's Mod Loader is installed, what it supports, and what its own vfs.log says.
// Identification only uses file metadata (PE build timestamp, version resource) and LML's own log banner.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace LmlSage
{
    [Flags]
    public enum LmlFeature { None = 0, LmlIni = 1, YmapYtyp = 2, Bk2 = 4, HashedReplace = 8, ManifestOverride = 16, DataFiles = 32, RpfManifest = 64, Build1436 = 128 }

    public class LmlRelease
    {
        public string Version, Label; public DateTime Built; public LmlFeature Adds; public string Notes;
    }

    public class LmlInfo
    {
        public string VfsPath, Kind = "missing";   // official | community | unknown | missing
        public string Version = "", Label = "", Detail = "";
        public LmlRelease Release;                  // matched official release (or the base of a community rewrite)
        public LmlFeature Features;
        public string CoreVersion = "", UiVersion = "";
        public DateTime? VfsBuilt;
        public bool IsLatestOfficial { get { return Release != null && Release.Version == Lml.Releases[0].Version; } }
        public string Short
        {
            get
            {
                if (Kind == "missing") return "LML not installed";
                if (Kind == "community") return "vfs.asi " + Label;
                return "LML " + (Release != null ? Release.Version + (Release.Label.Length > 0 ? " (" + Release.Label + ")" : "") : Version.Length > 0 ? Version : "unknown build");
            }
        }
    }

    public static partial class LmlDetect
    {
        public static LmlInfo Detect(string gameDir)
        {
            var info = new LmlInfo { VfsPath = Path.Combine(gameDir, "vfs.asi") };
            info.CoreVersion = AsmVersion(Path.Combine(gameDir, "ModManager.Core.dll"));
            if (!File.Exists(info.VfsPath)) return info;
            info.VfsBuilt = PeTimestamp(info.VfsPath);
            // 1) version resource: community rewrites describe themselves there
            string desc = "", prod = "", comments = "";
            try { var vi = FileVersionInfo.GetVersionInfo(info.VfsPath); desc = vi.FileDescription ?? ""; prod = vi.ProductVersion ?? vi.FileVersion ?? ""; comments = vi.Comments ?? ""; } catch { }
            string resText = desc + " " + comments;
            string banner = Banner(info.VfsPath);
            if (Regex.IsMatch(resText + " " + banner, @"replacement|rewrite|unofficial|fork", RegexOptions.IgnoreCase))
            {
                info.Kind = "community";
                var m = Regex.Match(banner, @"rewrite\s+([0-9][0-9.]*)", RegexOptions.IgnoreCase);
                info.Version = m.Success ? m.Groups[1].Value : prod.Trim();
                info.Label = "community rewrite " + info.Version;
                var b = Regex.Match(banner + " " + resText, @"vfs\.asi\s+(0\.\d+\.\d+)", RegexOptions.IgnoreCase);
                info.Release = b.Success ? Lml.Releases.FirstOrDefault(r => r.Version.StartsWith(b.Groups[1].Value)) : null;
                info.Release = info.Release ?? Lml.Releases[0];
                info.Detail = (desc.Length > 0 ? desc : "Unofficial vfs.asi") + (banner.Length > 0 ? " — " + banner : "") + ". Treated as compatible with " + info.Release.Version + " (" + info.Release.Label + ").";
                info.Features = Lml.FeaturesUpTo(info.Release);
                return info;
            }
            // 2) official builds: PE link time matches the release's build stamp (version = days/2-seconds since 2000-01-01)
            if (info.VfsBuilt.HasValue)
            {
                var t = info.VfsBuilt.Value;
                var exact = Lml.Releases.OrderBy(r => Math.Abs((r.Built - t).TotalHours)).First();
                if (Math.Abs((exact.Built - t).TotalDays) <= 2) { info.Kind = "official"; info.Release = exact; }
                else if (t > Lml.Releases[0].Built.AddDays(2)) { info.Kind = "unknown"; info.Release = Lml.Releases[0]; info.Detail = "vfs.asi was built " + t.ToString("yyyy-MM-dd") + ", after the last official LML release (" + Lml.Releases[0].Version + "). It is probably a community build; Sage assumes " + Lml.Releases[0].Version + " features."; }
                else { info.Kind = "official"; info.Release = Lml.Releases.Where(r => r.Built <= t.AddDays(2)).OrderByDescending(r => r.Built).FirstOrDefault() ?? Lml.Releases.Last(); info.Detail = "Build date " + t.ToString("yyyy-MM-dd") + " is between official releases; closest earlier: " + info.Release.Version + "."; }
            }
            // 3) LML's own vfs.log banner, if it was written by this vfs.asi
            var logged = LogBanner(gameDir);
            if (logged != null && info.Release == null) { info.Release = Lml.Releases.FirstOrDefault(r => r.Version == logged); info.Kind = info.Release != null ? "official" : "unknown"; }
            if (info.Release == null) { info.Kind = "unknown"; info.Release = Lml.Releases[0]; info.Detail = "Could not identify vfs.asi; assuming the latest official feature set."; }
            info.Version = info.Release.Version; info.Label = info.Release.Label;
            info.Features = Lml.FeaturesUpTo(info.Release);
            return info;
        }

        public static DateTime? PeTimestamp(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var br = new BinaryReader(fs))
                {
                    fs.Position = 0x3C; int pe = br.ReadInt32(); if (pe <= 0 || pe > fs.Length - 12) return null;
                    fs.Position = pe; if (br.ReadUInt32() != 0x00004550) return null;
                    fs.Position = pe + 8; uint ts = br.ReadUInt32();
                    return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts);
                }
            }
            catch { return null; }
        }

        /// The self-description line a vfs.asi prints into vfs.log (stored as plain text in the file).
        static string Banner(string path)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                var s = Encoding.ASCII.GetString(bytes);
                var m = Regex.Match(s, @"LML vfs\.asi rewrite [^\x00]{0,160}");   // community rewrites only; official builds are identified by their build stamp
                return m.Success ? m.Value.Trim() : "";
            }
            catch { return ""; }
        }

        static string LogBanner(string gameDir)
        {
            string log = Path.Combine(gameDir, "vfs.log");
            if (!File.Exists(log)) return null;
            foreach (var l in LogReader.SafeLines(log).Take(20)) { var m = Regex.Match(l, @"Lenny's Mod Loader .*?Version ([0-9.]+)"); if (m.Success) return m.Groups[1].Value; }
            return null;
        }

        public static string AsmVersion(string path)
        {
            try { return File.Exists(path) ? AssemblyName.GetAssemblyName(path).Version.ToString() : ""; } catch { return ""; }
        }
    }

    public static partial class Lml
    {
        // Newest first. Build stamps decode the version numbers (days since 2000-01-01, seconds/2).
        public static readonly LmlRelease[] Releases =
        {
            new LmlRelease { Version = "0.6.8470.31280", Label = "beta 11", Built = new DateTime(2023, 3, 11, 17, 22, 40), Adds = LmlFeature.DataFiles | LmlFeature.RpfManifest, Notes = "Data file and manifest loading; better overriding at game start." },
            new LmlRelease { Version = "0.5.8262.28299", Label = "", Built = new DateTime(2022, 8, 15, 15, 43, 18), Adds = LmlFeature.None, Notes = "Fixed replace-folder detection." },
            new LmlRelease { Version = "0.5.8154.2388", Label = "", Built = new DateTime(2022, 4, 29, 1, 19, 36), Adds = LmlFeature.Build1436, Notes = "Support for game build 1436.31." },
            new LmlRelease { Version = "0.5.7872.2247", Label = "", Built = new DateTime(2021, 7, 21, 1, 14, 54), Adds = LmlFeature.None, Notes = "Pattern cache; fix for random DRM crashes." },
            new LmlRelease { Version = "0.5.7852.27033", Label = "", Built = new DateTime(2021, 7, 1, 15, 1, 6), Adds = LmlFeature.ManifestOverride | LmlFeature.HashedReplace, Notes = "manifest.ymf / _cache.ych overrides, hashed files." },
            new LmlRelease { Version = "0.5.7837.34504", Label = "", Built = new DateTime(2021, 6, 16, 19, 8, 0), Adds = LmlFeature.LmlIni | LmlFeature.YmapYtyp | LmlFeature.Bk2, Notes = "lml.ini, experimental ymap/ytyp, bk2." },
        };
        /// The four releases Sage is tested against (all share Mod Manager / ModManager.Core 0.5.7837 and the same mods.xml format).
        public static IEnumerable<LmlRelease> Supported { get { return Releases.Take(4); } }

        public static LmlFeature FeaturesUpTo(LmlRelease r)
        {
            var f = LmlFeature.None;
            foreach (var x in Releases.Where(x => x.Built <= r.Built)) f |= x.Adds;
            return f;
        }
        public static LmlRelease FirstWith(LmlFeature f) { return Releases.Where(r => (r.Adds & f) != 0).OrderBy(r => r.Built).FirstOrDefault(); }
    }

    /// LML's own vfs.log (official builds and community rewrites).
    public class VfsLogFacts
    {
        public DateTime? Time; public string LmlBanner, GameVersion;
        public int Warnings, Errors;
        public List<string> NotStreamable = new List<string>();     // "Failed to find strStreamingModule for addonDLC:/<mod>/<file>"
        public List<string> Experimental = new List<string>();      // "Experimental overwrite …"
        public List<string> CrashHashes = new List<string>();       // community rewrite: "skipped broken data, asset hash 0x…"
        public List<string> CrashLines = new List<string>();
        public bool BuildNotRecognised, SizeLimitHit;

        public static VfsLogFacts Read(string gameDir)
        {
            string p = Path.Combine(gameDir, "vfs.log");
            if (!File.Exists(p)) return null;
            var f = new VfsLogFacts { Time = File.GetLastWriteTime(p) };
            foreach (var l in LogReader.SafeLines(p))
            {
                if (f.LmlBanner == null) { var b = Regex.Match(l, @"(Lenny's Mod Loader .*?Version [0-9.]+|LML vfs\.asi rewrite [0-9.]+)"); if (b.Success) f.LmlBanner = b.Value; }
                var gv = Regex.Match(l, @"Game File Version:\s*([0-9.]+)"); if (gv.Success) f.GameVersion = gv.Groups[1].Value;
                if (Regex.IsMatch(l, @"\sWARN\s")) f.Warnings++;
                if (Regex.IsMatch(l, @"\s(ERROR|FATAL)\s")) f.Errors++;
                var ns = Regex.Match(l, @"Failed to find strStreamingModule for addonDLC:/(.+?)\s*$"); if (ns.Success) f.NotStreamable.Add(ns.Groups[1].Value);
                var ex = Regex.Match(l, @"Experimental overwrite (.+?)\s*$"); if (ex.Success) f.Experimental.Add(ex.Groups[1].Value);
                if (l.IndexOf("Crash prevented", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("Unrecoverable fault", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (f.CrashLines.Count < 50) f.CrashLines.Add(l.Trim());
                    var h = Regex.Match(l, @"asset hash 0x([0-9A-Fa-f]{8})"); if (h.Success && !f.CrashHashes.Contains(h.Groups[1].Value.ToLowerInvariant())) f.CrashHashes.Add(h.Groups[1].Value.ToLowerInvariant());
                }
                if (l.IndexOf("game build is not recognised", StringComparison.OrdinalIgnoreCase) >= 0) f.BuildNotRecognised = true;
                if (l.IndexOf("reached its size limit", StringComparison.OrdinalIgnoreCase) >= 0) f.SizeLimitHit = true;
            }
            return f;
        }
    }
}
