using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace LmlSage
{
    public class PluginInfo
    {
        public string RelPath;          // where it lives when enabled, relative to the game folder (e.g. "scripts\\Foo.asi")
        public string FullPath;         // current location
        public bool Enabled, Core, Graphics;
        public long Size;
        public DateTime Modified;
        public string Product = "", Version = "", Description = "";
        public string Name { get { return Path.GetFileName(RelPath); } }
    }

    /// ASI plugins (loaded by an ASI loader, outside LML). Disabling moves a plugin into a holding folder inside the
    /// game folder, mirroring its original location, so enabling puts it back exactly where it was.
    public static class Plugins
    {
        public const string HoldDir = "Sage_disabled_plugins";
        /// Holding folder used by pre-release builds (named "LML Sage"): plugins left there are still listed and can be turned on.
        public const string LegacyHoldDir = "LMLSage_disabled_plugins";
        static readonly string[] Places = { "", "scripts", "plugins" };

        public static List<PluginInfo> Scan(string gameDir)
        {
            var res = new List<PluginInfo>();
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir)) return res;
            foreach (var place in Places)
            {
                string dir = place.Length == 0 ? gameDir : Path.Combine(gameDir, place);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in SafeFiles(dir, "*.asi")) res.Add(Describe(f, Rel(place, Path.GetFileName(f)), true));
            }
            foreach (var hd in new[] { HoldDir, LegacyHoldDir })
            {
                string hold = Path.Combine(gameDir, hd);
                if (!Directory.Exists(hold)) continue;
                foreach (var f in SafeFiles(hold, "*.asi", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(hold.Length).TrimStart('\\', '/');
                    if (res.Any(p => p.RelPath.Equals(rel, StringComparison.OrdinalIgnoreCase))) continue;
                    res.Add(Describe(f, rel, false));
                }
            }
            return res.OrderBy(p => p.Core ? 0 : 1).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static string Rel(string place, string name) { return place.Length == 0 ? name : place + Path.DirectorySeparatorChar + name; }

        static IEnumerable<string> SafeFiles(string dir, string pattern, SearchOption opt = SearchOption.TopDirectoryOnly)
        {
            try { return Directory.GetFiles(dir, pattern, opt); } catch { return new string[0]; }
        }

        static PluginInfo Describe(string file, string rel, bool enabled)
        {
            var p = new PluginInfo { FullPath = file, RelPath = rel, Enabled = enabled };
            try { var fi = new FileInfo(file); p.Size = fi.Length; p.Modified = fi.LastWriteTime; } catch { }
            try
            {
                var v = FileVersionInfo.GetVersionInfo(file);
                p.Product = (v.ProductName ?? "").Trim(); p.Version = (v.FileVersion ?? v.ProductVersion ?? "").Trim(); p.Description = (v.FileDescription ?? "").Trim();
            }
            catch { }
            p.Core = p.Name.Equals("vfs.asi", StringComparison.OrdinalIgnoreCase);
            p.Graphics = Knowledge.GraphicsAsi.IsMatch(p.Name + " " + p.Product + " " + p.Description);
            return p;
        }

        public static bool GameRunning()
        {
            try { return Process.GetProcessesByName("RDR2").Length > 0; } catch { return false; }
        }

        /// Moves the plugin in or out of the holding folder. Never overwrites anything; returns an error message or null.
        public static string SetEnabled(string gameDir, PluginInfo p, bool enable)
        {
            if (p.Core) return "vfs.asi is Lenny's Mod Loader itself; Sage doesn't disable it.";
            if (p.Enabled == enable) return null;
            if (GameRunning()) return "The game is running; close it first.";
            string target = enable ? Path.Combine(gameDir, p.RelPath) : Path.Combine(gameDir, HoldDir, p.RelPath);
            try
            {
                if (File.Exists(target)) return "A file is already at " + target + "; nothing was moved.";
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Move(p.FullPath, target);
                Journal(gameDir, (enable ? "enabled  " : "disabled ") + p.RelPath);
                p.FullPath = target; p.Enabled = enable;
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        static void Journal(string gameDir, string line)
        {
            try
            {
                string dir = Path.Combine(gameDir, HoldDir); Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, "README_Sage.txt");
                if (!File.Exists(f)) File.WriteAllText(f, "ASI plugins that Sage turned off are kept here, in the same sub-folders they came from.\r\nTo turn one back on by hand, move it back to the same place under the game folder.\r\n\r\n", Encoding.UTF8);
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + "\r\n", Encoding.UTF8);
            }
            catch { }
        }
    }
}
