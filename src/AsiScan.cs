using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LmlSage
{
    /// What a script plugin's file says about itself, read without running or disassembling it: the PE header
    /// (64-bit or not), the DLLs and functions it needs, which game functions ("natives") it calls, and its INI hotkeys.
    public class ScriptFile
    {
        public string RelPath, FullPath;
        public bool Managed, Valid, Is64;
        public bool Skipped;          // couldn't be read now (locked, too large) — not reported as damaged
        public bool Packed;           // import table unreadable: packed/protected, so dependencies aren't known
        public string Error;
        public List<PeImport> Imports = new List<PeImport>();
        public HashSet<string> Exports = new HashSet<string>(StringComparer.Ordinal);
        public Dictionary<string, SortedSet<string>> Natives = new Dictionary<string, SortedSet<string>>();   // category key → native names
        public bool UsesDotNetHook;
        public List<string> Inis = new List<string>();
        public string Name { get { return Path.GetFileName(RelPath); } }
        public bool Heavy { get { return Natives.Count >= 5; } }     // trainers/menus call nearly everything, but only when asked
    }

    public class PeImport { public string Dll; public List<string> Names = new List<string>(); public bool Delay; }

    public class NativeCategory { public string Key, Label, Verb; public Dictionary<ulong, string> Natives = new Dictionary<ulong, string>(); }

    public class KeyBinding
    {
        public string Plugin, Ini, Section, Key, Value;
        public int Line, Vk, Mods;          // Mods: 1 Ctrl, 2 Shift, 4 Alt
        public string Display { get { return VKeys.Describe(Vk, Mods); } }
    }

    public static class Pe
    {
        public static ScriptFile Read(string path, string rel)
        {
            var sf = new ScriptFile { FullPath = path, RelPath = rel };
            byte[] b;
            try
            {
                var fi = new FileInfo(path);
                if (fi.Length > MaxBytes) { sf.Error = "too large to read"; sf.Skipped = true; return sf; }
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    b = new byte[fs.Length]; int got = 0;
                    while (got < b.Length) { int n = fs.Read(b, got, b.Length - got); if (n <= 0) break; got += n; }
                }
            }
            catch (Exception ex) { sf.Error = ex.Message; sf.Skipped = true; return sf; }
            Parse(b, sf);
            if (sf.Valid && !sf.Packed && !sf.Name.Equals(Watcher.FileName, StringComparison.OrdinalIgnoreCase)) AsiScan.ScanNatives(b, sf);   // Sage's own Watcher only reads game state
            if (sf.Managed) sf.UsesDotNetHook = IndexOf(b, Encoding.ASCII.GetBytes("ScriptHookRDR2DotNet")) >= 0 || IndexOf(b, Encoding.Unicode.GetBytes("ScriptHookRDR2DotNet")) >= 0;
            return sf;
        }

        public const long MaxBytes = 160L * 1024 * 1024;
        const int MaxDescriptors = 256, MaxNamesPerDll = 4096, MaxNamesTotal = 20000;

        static bool LooksLikeDllName(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 120 || s.IndexOf('.') <= 0) return false;
            foreach (char c in s) if (c < 0x20 || c > 0x7E || "<>:\"/\\|?*".IndexOf(c) >= 0) return false;   // must be a valid Windows file name
            return true;
        }

        static int IndexOf(byte[] b, byte[] p)
        {
            for (int i = 0; i + p.Length <= b.Length; i++)
            {
                if (b[i] != p[0]) continue;
                int j = 1; while (j < p.Length && b[i + j] == p[j]) j++;
                if (j == p.Length) return i;
            }
            return -1;
        }

        static uint U32(byte[] b, long o) { return o >= 0 && o + 4 <= b.Length ? BitConverter.ToUInt32(b, (int)o) : 0; }
        static ushort U16(byte[] b, long o) { return o >= 0 && o + 2 <= b.Length ? BitConverter.ToUInt16(b, (int)o) : (ushort)0; }
        static ulong U64(byte[] b, long o) { return o >= 0 && o + 8 <= b.Length ? BitConverter.ToUInt64(b, (int)o) : 0; }

        static string Str(byte[] b, long o, int max = 512)
        {
            if (o < 0 || o >= b.Length) return null;
            int e = (int)o; while (e < b.Length && e - o < max && b[e] != 0) e++;
            return Encoding.ASCII.GetString(b, (int)o, e - (int)o);
        }

        /// Parses the PE headers, the import, delay-import and export tables. Never throws.
        public static void Parse(byte[] b, ScriptFile sf)
        {
            try
            {
                if (b.Length < 0x40 || b[0] != 'M' || b[1] != 'Z') { sf.Error = "not a Windows DLL (no MZ header)"; return; }
                long pe = U32(b, 0x3C);
                if (pe <= 0 || pe + 24 > b.Length || U32(b, pe) != 0x00004550) { sf.Error = "not a Windows DLL (no PE header)"; return; }
                ushort machine = U16(b, pe + 4), nsec = U16(b, pe + 6), optSize = U16(b, pe + 20);
                long opt = pe + 24; ushort magic = U16(b, opt);
                sf.Is64 = magic == 0x20B;
                if (magic != 0x10B && magic != 0x20B) { sf.Error = "unknown PE format"; return; }
                ulong imageBase = sf.Is64 ? U64(b, opt + 24) : U32(b, opt + 28);
                long dd = opt + (sf.Is64 ? 112 : 96);
                uint nDirs = U32(b, opt + (sf.Is64 ? 108 : 92));
                Func<int, uint> dirRva = i => i < nDirs ? U32(b, dd + i * 8) : 0;
                long secs = opt + optSize;
                var sections = new List<uint[]>();   // va, vsize, rawptr, rawsize
                for (int i = 0; i < nsec; i++)
                {
                    long s = secs + i * 40;
                    sections.Add(new[] { U32(b, s + 12), U32(b, s + 8), U32(b, s + 20), U32(b, s + 16) });
                }
                Func<ulong, long> off = rva =>
                {
                    foreach (var s in sections)
                    {
                        uint size = Math.Max(s[1], s[3]);
                        if (rva >= s[0] && rva < (ulong)s[0] + size) return (long)(rva - s[0] + s[2]);
                    }
                    return rva < 0x1000 && rva < (ulong)b.Length ? (long)rva : -1;   // only the headers live outside sections
                };
                sf.Valid = true;
                sf.Managed = dirRva(14) != 0;
                if (machine == 0x14C) sf.Is64 = false;
                int thunk = sf.Is64 ? 8 : 4; ulong ordFlag = sf.Is64 ? 0x8000000000000000UL : 0x80000000UL;
                int total = 0;
                Func<long, List<string>> names = t =>
                {
                    var l = new List<string>();
                    for (int n = 0; t > 0 && t + thunk <= b.Length && n < MaxNamesPerDll && total < MaxNamesTotal; n++, t += thunk)
                    {
                        ulong v = sf.Is64 ? U64(b, t) : U32(b, t);
                        if (v == 0) break;
                        if ((v & ordFlag) != 0) { l.Add("#" + (v & 0xFFFF)); total++; continue; }
                        if (v > int.MaxValue) break;                        // not an RVA: garbage table
                        long o = off(v); if (o < 0) break;
                        var s = Str(b, o + 2, 256); if (string.IsNullOrEmpty(s)) break;
                        l.Add(s); total++;
                    }
                    return l;
                };
                // imports
                long imp = off(dirRva(1));
                for (int i = 0; dirRva(1) != 0 && imp > 0 && imp + 20 <= b.Length && i < MaxDescriptors; i++, imp += 20)
                {
                    uint oft = U32(b, imp), nameRva = U32(b, imp + 12), ft = U32(b, imp + 16);
                    if (nameRva == 0 && ft == 0) break;
                    long no = off(nameRva); string dll = no >= 0 ? Str(b, no, 128) : null;
                    if (!LooksLikeDllName(dll)) { sf.Packed = true; break; }    // packed/protected plugins scramble this table
                    var pi = new PeImport { Dll = dll };
                    pi.Names = names(off(oft != 0 ? oft : ft));
                    sf.Imports.Add(pi);
                }
                // delay imports (loaded on first use: missing ones only break that feature)
                long dimp = off(dirRva(13));
                for (int i = 0; dirRva(13) != 0 && dimp > 0 && dimp + 32 <= b.Length && i < MaxDescriptors; i++, dimp += 32)
                {
                    uint attr = U32(b, dimp), nameRva = U32(b, dimp + 4), intRva = U32(b, dimp + 16);
                    if (nameRva == 0) break;
                    ulong fix = (attr & 1) == 0 ? imageBase : 0;     // version 1 tables hold VAs
                    if (nameRva < fix) break;
                    long no = off(nameRva - fix); string dll = no >= 0 ? Str(b, no, 128) : null;
                    if (!LooksLikeDllName(dll)) break;
                    var pi = new PeImport { Dll = dll, Delay = true };
                    if (intRva != 0 && intRva >= fix) pi.Names = names(off(intRva - fix));
                    sf.Imports.Add(pi);
                }
                // exports
                long exp = off(dirRva(0));
                if (dirRva(0) != 0 && exp > 0)
                {
                    uint n = U32(b, exp + 24), namesRva = U32(b, exp + 32);
                    long na = off(namesRva);
                    for (uint i = 0; i < n && i < 20000 && na > 0 && na + i * 4 + 4 <= b.Length; i++)
                    {
                        long o = off(U32(b, na + i * 4)); if (o < 0) break;
                        var s = Str(b, o, 256); if (string.IsNullOrEmpty(s)) break;
                        sf.Exports.Add(s);
                    }
                }
            }
            catch (Exception ex) { sf.Error = "unreadable: " + ex.Message; sf.Valid = false; }
        }
    }

    public static class AsiScan
    {
        static List<NativeCategory> cats;
        static Dictionary<ulong, NativeCategory> byHash;
        static bool[] prefix;
        static readonly Dictionary<string, ScriptFile> cache = new Dictionary<string, ScriptFile>(StringComparer.OrdinalIgnoreCase);

        public static List<NativeCategory> Categories { get { Load(); return cats; } }

        static void Load()
        {
            if (cats != null) return;
            cats = new List<NativeCategory>(); byHash = new Dictionary<ulong, NativeCategory>(); prefix = new bool[65536];
            try
            {
                string json;
                using (var st = typeof(AsiScan).Assembly.GetManifestResourceStream("asi-natives.json"))
                using (var r = new StreamReader(st)) json = r.ReadToEnd();
                var doc = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                foreach (Dictionary<string, object> c in (System.Collections.ArrayList)doc["categories"])
                {
                    var nc = new NativeCategory { Key = (string)c["key"], Label = (string)c["label"], Verb = (string)c["verb"] };
                    foreach (Dictionary<string, object> n in (System.Collections.ArrayList)c["natives"])
                    {
                        ulong h = Convert.ToUInt64(((string)n["hash"]).Substring(2), 16);
                        nc.Natives[h] = (string)n["name"]; byHash[h] = nc; prefix[(int)(h & 0xFFFF)] = true;
                    }
                    cats.Add(nc);
                }
            }
            catch { }
        }

        /// Native hashes are 64-bit constants: scripts pass them to ScriptHook's nativeInit, so they appear in the file as-is.
        internal static void ScanNatives(byte[] b, ScriptFile sf)
        {
            Load();
            if (byHash.Count == 0) return;
            for (int i = 0; i + 8 <= b.Length; i++)
            {
                if (!prefix[b[i] | (b[i + 1] << 8)]) continue;
                ulong v = BitConverter.ToUInt64(b, i); NativeCategory c;
                if (!byHash.TryGetValue(v, out c)) continue;
                SortedSet<string> set; if (!sf.Natives.TryGetValue(c.Key, out set)) sf.Natives[c.Key] = set = new SortedSet<string>();
                set.Add(c.Natives[v]);
            }
        }

        public static ScriptFile Get(string full, string rel)
        {
            string k;
            try { var fi = new FileInfo(full); k = full + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks; } catch { k = full; }
            ScriptFile sf;
            lock (cache)
                if (cache.TryGetValue(k, out sf)) { sf.RelPath = rel; return sf; }
            Diag.Step("  plugin " + rel);
            sf = Pe.Read(full, rel);
            sf.Inis = FindInis(full);
            lock (cache) cache[k] = sf;
            return sf;
        }

        /// The enabled ASI plugins plus .NET scripts in scripts\ (ScriptHookRDR2DotNet).
        public static List<ScriptFile> ScanGame(string gameDir)
        {
            var res = new List<ScriptFile>();
            foreach (var p in Plugins.Scan(gameDir).Where(p => p.Enabled && !p.Core)) res.Add(Get(p.FullPath, p.RelPath));
            string sd = Path.Combine(gameDir, "scripts");
            if (Directory.Exists(sd))
                foreach (var f in SafeFiles(sd, "*.dll"))
                {
                    var sf = Get(f, "scripts" + Path.DirectorySeparatorChar + Path.GetFileName(f));
                    if (sf.Managed) res.Add(sf);
                }
            return res;
        }

        static string[] SafeFiles(string d, string pat) { try { return Directory.GetFiles(d, pat); } catch { return new string[0]; } }

        /// INI files that belong to a plugin: Name.ini, Name*.ini, or any .ini in a folder named after it.
        public static List<string> FindInis(string plugin)
        {
            var res = new List<string>();
            string dir = Path.GetDirectoryName(plugin), bn = Path.GetFileNameWithoutExtension(plugin);
            string stem = Regex.Replace(bn, @"[\s_\-\.]*(v?\d+([\._]\d+)*)?$", "");
            if (stem.Length < 3) stem = bn;
            foreach (var f in SafeFiles(dir, "*.ini"))
            {
                string n = Path.GetFileNameWithoutExtension(f);
                if (n.StartsWith(stem, StringComparison.OrdinalIgnoreCase)) res.Add(f);
            }
            string sub = Path.Combine(dir, bn);
            if (Directory.Exists(sub)) foreach (var f in SafeFiles(sub, "*.ini")) res.Add(f);
            return res.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ------------------------------------------------------------------ INI hotkeys
        static readonly Regex KeyName = new Regex(@"(key|hotkey|button|bind|toggle|shortcut)", RegexOptions.IgnoreCase);
        static readonly Regex NotKey = new Regex(@"(pad|controller|gamepad|xinput|joy|delay|time|duration|count|mode|speed|hold|modifier|enable|disable|show|sound|color|colour)", RegexOptions.IgnoreCase);

        public static List<KeyBinding> Bindings(ScriptFile sf)
        {
            try { return BindingsUnsafe(sf); } catch { return new List<KeyBinding>(); }
        }

        static List<KeyBinding> BindingsUnsafe(ScriptFile sf)
        {
            var res = new List<KeyBinding>();
            foreach (var ini in sf.Inis)
            {
                string[] lines; try { lines = File.ReadAllLines(ini); } catch { continue; }
                string section = ""; var inSection = new List<KeyBinding>(); int sectionMods = 0;
                Action close = () => { foreach (var kb in inSection) kb.Mods |= sectionMods; res.AddRange(inSection); inSection.Clear(); sectionMods = 0; };
                for (int i = 0; i < lines.Length; i++)
                {
                    string l = lines[i].Trim();
                    if (l.StartsWith("[")) { close(); section = l.Trim('[', ']'); continue; }
                    if (l.Length == 0 || l[0] == ';' || l[0] == '#') continue;
                    int eq = l.IndexOf('='); if (eq <= 0) continue;
                    string k = l.Substring(0, eq).Trim(), v = StripComment(l.Substring(eq + 1));
                    if (Regex.IsMatch(k, "modifier", RegexOptions.IgnoreCase)) { int mv, mm; if (VKeys.Parse(v, false, out mv, out mm)) sectionMods |= mm | VKeys.ModOf(mv); continue; }
                    if (!KeyName.IsMatch(k) || NotKey.IsMatch(k)) continue;
                    int vk, mods;
                    if (!VKeys.Parse(v, Regex.IsMatch(k, "key", RegexOptions.IgnoreCase), out vk, out mods)) continue;
                    inSection.Add(new KeyBinding { Plugin = sf.RelPath, Ini = ini, Section = section, Key = k, Value = v, Line = i, Vk = vk, Mods = mods });
                }
                close();
            }
            return res;
        }

        public static string StripComment(string v)
        {
            int c = v.IndexOfAny(new[] { ';', '#' });
            if (c > 0 && char.IsWhiteSpace(v[c - 1])) v = v.Substring(0, c);
            else if (c == 0) v = "";
            return v.Trim().Trim('"');
        }

        /// Writes a new value for line `line` of an INI, keeping the key, spacing and any trailing comment. Backs the file up first.
        public static string SetIniValue(string ini, int line, string expectKey, string newValue, string backupRoot)
        {
            string[] lines;
            try { lines = File.ReadAllLines(ini); } catch (Exception ex) { return ex.Message; }
            if (line < 0 || line >= lines.Length) return "the file changed since Sage read it";
            var m = Regex.Match(lines[line], @"^(\s*)([^=;#]+?)(\s*=\s*)(""?)([^;#""]*?)(""?)(\s*([;#].*)?)$");
            if (!m.Success || !m.Groups[2].Value.Trim().Equals(expectKey, StringComparison.OrdinalIgnoreCase)) return "the file changed since Sage read it";
            try
            {
                string dir = Path.Combine(backupRoot, "ini-backups", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                Directory.CreateDirectory(dir);
                File.Copy(ini, Path.Combine(dir, Path.GetFileName(ini)), true);
                File.AppendAllText(Path.Combine(dir, "where.txt"), Path.GetFileName(ini) + " ← " + ini + Environment.NewLine);
            }
            catch (Exception ex) { return "couldn't back the file up first: " + ex.Message; }
            lines[line] = m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + m.Groups[4].Value + newValue + m.Groups[6].Value + m.Groups[7].Value;
            try
            {
                var enc = DetectEncoding(ini);
                File.WriteAllText(ini, string.Join("\r\n", lines) + "\r\n", enc);
            }
            catch (Exception ex) { return ex.Message; }
            return null;
        }

        internal static Encoding DetectEncoding(string f)
        {
            try
            {
                var b = new byte[3]; using (var s = File.OpenRead(f)) s.Read(b, 0, 3);
                if (b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return new UTF8Encoding(true);
                if (b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode;
            }
            catch { }
            return new UTF8Encoding(false);
        }

        // ------------------------------------------------------------------ INI options that switch a feature
        static readonly Dictionary<string, string> CatWords = new Dictionary<string, string>
        {
            { "weather", @"weather|snow|rain|wind|storm|fog" },
            { "time", @"clock|hour|time ?of ?day|daytime|day ?night|real ?time|day ?length|freeze ?time|pause ?time|time ?sync|sync ?time" },
            { "screenfx", @"timecycle|tcmod|postfx|post ?fx|filter|vignette|screen ?effect" },
            { "population", @"density|population|spawn|traffic|crowd" },
            { "law", @"wanted|bounty|law|witness" },
            { "hud", @"hud|radar|minimap" },
            { "camera", @"fov|camera|\bcam|shake" },
            { "playermodel", @"model|skin" },
            { "cores", @"core|stamina|deadeye|dead ?eye" },
            { "timescale", @"slow ?mo|time ?scale|bullet ?time" },
        };

        public class IniOption { public string Ini, Key, Value, Off; public int Line; }

        /// Options in the plugin's INI that look like the switch for that feature and are currently on (Enable…Weather=1).
        public static List<IniOption> FeatureSwitches(ScriptFile sf, string cat)
        {
            try { return FeatureSwitchesUnsafe(sf, cat); } catch { return new List<IniOption>(); }
        }

        static List<IniOption> FeatureSwitchesUnsafe(ScriptFile sf, string cat)
        {
            var res = new List<IniOption>(); string words;
            if (!CatWords.TryGetValue(cat, out words)) return res;
            var rx = new Regex(words, RegexOptions.IgnoreCase);
            foreach (var ini in sf.Inis)
            {
                string[] lines; try { lines = File.ReadAllLines(ini); } catch { continue; }
                for (int i = 0; i < lines.Length; i++)
                {
                    string l = lines[i].Trim(); if (l.Length == 0 || l[0] == ';' || l[0] == '#' || l[0] == '[') continue;
                    int eq = l.IndexOf('='); if (eq <= 0) continue;
                    string k = l.Substring(0, eq).Trim(), v = StripComment(l.Substring(eq + 1));
                    if (!rx.IsMatch(Regex.Replace(k, "([a-z])([A-Z])", "$1 $2")) && !rx.IsMatch(k)) continue;
                    string off = OffValue(v); if (off == null) continue;
                    if (KeyName.IsMatch(k) && !Regex.IsMatch(k, "enable|toggle", RegexOptions.IgnoreCase)) continue;
                    res.Add(new IniOption { Ini = ini, Key = k, Value = v, Off = off, Line = i });
                }
            }
            return res;
        }

        static string OffValue(string v)
        {
            switch (v.ToLowerInvariant())
            {
                case "1": return "0";
                case "true": return v == "TRUE" ? "FALSE" : v == "True" ? "False" : "false";
                case "on": return v == "ON" ? "OFF" : v == "On" ? "Off" : "off";
                case "yes": return v == "YES" ? "NO" : v == "Yes" ? "No" : "no";
            }
            return null;
        }

        // ------------------------------------------------------------------ DLL dependencies
        static readonly HashSet<string> SystemDlls = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "kernel32.dll","user32.dll","gdi32.dll","advapi32.dll","shell32.dll","ole32.dll","oleaut32.dll","ws2_32.dll","winmm.dll","version.dll",
            "psapi.dll","dbghelp.dll","d3d11.dll","d3d12.dll","dxgi.dll","d3dcompiler_47.dll","d3dcompiler_43.dll","xinput1_3.dll","xinput1_4.dll","xinput9_1_0.dll",
            "shlwapi.dll","comctl32.dll","comdlg32.dll","crypt32.dll","bcrypt.dll","ntdll.dll","secur32.dll","setupapi.dll","winhttp.dll","wininet.dll",
            "iphlpapi.dll","dwmapi.dll","uxtheme.dll","imm32.dll","msvcrt.dll","ucrtbase.dll","vulkan-1.dll","opengl32.dll","dsound.dll","d3d9.dll",
            "propsys.dll","normaliz.dll","wldap32.dll","rpcrt4.dll","sechost.dll","cfgmgr32.dll","hid.dll","powrprof.dll","wtsapi32.dll","userenv.dll",
            "netapi32.dll","mpr.dll","wintrust.dll","msimg32.dll","mscoree.dll","gdiplus.dll","windowscodecs.dll","mfplat.dll","mfreadwrite.dll","mf.dll",
            "avrt.dll","dbgeng.dll","d2d1.dll","dwrite.dll","dinput8.dll","dinput.dll","xaudio2_9.dll","xaudio2_8.dll","mmdevapi.dll","ksuser.dll","shcore.dll",
            "ncrypt.dll","dnsapi.dll","urlmon.dll","winspool.drv","oleacc.dll","msvcp_win.dll","kernelbase.dll","combase.dll","d3d10.dll","d3d10_1.dll","dxcore.dll"
        };
        public static readonly HashSet<string> VcRuntime = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "vcruntime140.dll","vcruntime140_1.dll","msvcp140.dll","msvcp140_1.dll","msvcp140_2.dll","msvcp140_atomic_wait.dll","msvcp140_codecvt_ids.dll","concrt140.dll","vcomp140.dll","vccorlib140.dll" };

        /// Returns the required (not delay-loaded) DLLs that can't be found next to the plugin, in the game folder or in Windows.
        public static List<string> MissingDlls(ScriptFile sf, string gameDir)
        {
            try { return MissingDllsUnsafe(sf, gameDir); } catch { return new List<string>(); }
        }

        static List<string> MissingDllsUnsafe(ScriptFile sf, string gameDir)
        {
            var res = new List<string>();
            string sys = Environment.SystemDirectory; bool haveSys = !string.IsNullOrEmpty(sys) && Directory.Exists(sys);
            foreach (var im in sf.Imports.Where(i => !i.Delay))
            {
                string d = im.Dll;
                if (d.StartsWith("api-ms-win-", StringComparison.OrdinalIgnoreCase) || d.StartsWith("ext-ms-", StringComparison.OrdinalIgnoreCase)) continue;
                if (SystemDlls.Contains(d)) continue;
                if (File.Exists(Path.Combine(Path.GetDirectoryName(sf.FullPath), d)) || File.Exists(Path.Combine(gameDir, d))) continue;
                if (VcRuntime.Contains(d) && !haveSys) continue;     // can't check outside Windows
                if (haveSys && File.Exists(Path.Combine(sys, d))) continue;
                res.Add(d);
            }
            return res;
        }
    }

    /// Windows virtual-key names as INI files write them.
    public static class VKeys
    {
        static readonly Dictionary<string, int> Names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, string> Pretty = new Dictionary<int, string>();
        static void N(int vk, string pretty, params string[] names) { Pretty[vk] = pretty; Names[pretty.Replace(" ", "")] = vk; foreach (var n in names) Names[n] = vk; }
        static VKeys()
        {
            for (int i = 1; i <= 24; i++) N(0x6F + i, "F" + i);
            for (char c = 'A'; c <= 'Z'; c++) N(c, c.ToString());
            for (int i = 0; i <= 9; i++) { N(0x30 + i, i.ToString(), "D" + i); N(0x60 + i, "Numpad " + i, "NUMPAD" + i, "NUM" + i, "KP" + i); }
            N(0x08, "Backspace", "BACK"); N(0x09, "Tab"); N(0x0D, "Enter", "RETURN"); N(0x10, "Shift"); N(0x11, "Ctrl", "CONTROL", "CTL");
            N(0x12, "Alt", "MENU"); N(0x13, "Pause"); N(0x14, "Caps Lock", "CAPITAL", "CAPS"); N(0x1B, "Esc", "ESCAPE"); N(0x20, "Space", "SPACEBAR");
            N(0x21, "Page Up", "PRIOR", "PGUP", "PAGEUP"); N(0x22, "Page Down", "NEXT", "PGDN", "PAGEDOWN"); N(0x23, "End"); N(0x24, "Home");
            N(0x25, "Left"); N(0x26, "Up"); N(0x27, "Right"); N(0x28, "Down"); N(0x2C, "Print Screen", "SNAPSHOT", "PRTSC"); N(0x2D, "Insert", "INS");
            N(0x2E, "Delete", "DEL"); N(0x6A, "Numpad *", "MULTIPLY"); N(0x6B, "Numpad +", "ADD"); N(0x6D, "Numpad -", "SUBTRACT");
            N(0x6E, "Numpad .", "DECIMAL"); N(0x6F, "Numpad /", "DIVIDE"); N(0x90, "Num Lock", "NUMLOCK"); N(0x91, "Scroll Lock", "SCROLL");
            N(0xA0, "Left Shift", "LSHIFT", "LSHIFTKEY"); N(0xA1, "Right Shift", "RSHIFT", "RSHIFTKEY"); N(0xA2, "Left Ctrl", "LCONTROL", "LCTRL", "LCONTROLKEY");
            N(0xA3, "Right Ctrl", "RCONTROL", "RCTRL", "RCONTROLKEY"); N(0xA4, "Left Alt", "LMENU", "LALT"); N(0xA5, "Right Alt", "RMENU", "RALT");
            N(0xBA, ";", "OEM_1", "SEMICOLON", "OEMSEMICOLON"); N(0xBB, "=", "OEM_PLUS", "PLUS", "OEMPLUS"); N(0xBC, ",", "OEM_COMMA", "COMMA", "OEMCOMMA");
            N(0xBD, "-", "OEM_MINUS", "MINUS", "OEMMINUS"); N(0xBE, ".", "OEM_PERIOD", "PERIOD", "OEMPERIOD"); N(0xBF, "/", "OEM_2", "OEMQUESTION");
            N(0xC0, "`", "OEM_3", "TILDE", "OEMTILDE", "GRAVE"); N(0xDB, "[", "OEM_4", "OEMOPENBRACKETS"); N(0xDC, "\\", "OEM_5", "OEMPIPE", "BACKSLASH");
            N(0xDD, "]", "OEM_6", "OEMCLOSEBRACKETS"); N(0xDE, "'", "OEM_7", "OEMQUOTES");
            // mouse buttons (GetAsyncKeyState reads them like keys), the wheel and Numpad Enter (pseudo codes above 0xFF: not writable as a key code)
            N(0x01, "Mouse Left", "LBUTTON", "MOUSE1", "LEFTMOUSE", "LMB", "LEFTCLICK", "MOUSELEFTBUTTON");
            N(0x02, "Mouse Right", "RBUTTON", "MOUSE2", "RIGHTMOUSE", "RMB", "RIGHTCLICK", "MOUSERIGHTBUTTON");
            N(0x04, "Mouse Middle", "MBUTTON", "MOUSE3", "MIDDLEMOUSE", "MMB", "MIDDLECLICK", "MOUSEWHEELCLICK", "MOUSESCROLLCLICK", "WHEELCLICK");
            N(0x05, "Mouse 4", "XBUTTON1", "MOUSEX1", "MOUSEBUTTON4", "MOUSEBACK", "MB4", "THUMB1");
            N(0x06, "Mouse 5", "XBUTTON2", "MOUSEX2", "MOUSEBUTTON5", "MOUSEFORWARD", "MB5", "THUMB2");
            N(0x100, "Wheel Up", "MOUSEWHEELUP", "SCROLLUP", "MOUSESCROLLUP"); N(0x101, "Wheel Down", "MOUSEWHEELDOWN", "SCROLLDOWN", "MOUSESCROLLDOWN");
            N(0x10D, "Numpad Enter", "NUMPADENTER", "NUMENTER", "KPENTER", "NUMPADRETURN");
            N(0x5B, "Left Win", "LWIN", "WIN", "WINDOWS"); N(0x5C, "Right Win", "RWIN"); N(0x5D, "Apps", "CONTEXTMENU");
            foreach (var kv in new Dictionary<string, int> { { "SLASH", 0xBF }, { "FORWARDSLASH", 0xBF }, { "QUESTION", 0xBF }, { "APOSTROPHE", 0xDE }, { "QUOTE", 0xDE },
                { "LEFTBRACKET", 0xDB }, { "OPENBRACKET", 0xDB }, { "LBRACKET", 0xDB }, { "RIGHTBRACKET", 0xDD }, { "CLOSEBRACKET", 0xDD }, { "RBRACKET", 0xDD },
                { "EQUALS", 0xBB }, { "EQUAL", 0xBB }, { "DOT", 0xBE }, { "UPARROW", 0x26 }, { "DOWNARROW", 0x28 }, { "LEFTARROW", 0x25 }, { "RIGHTARROW", 0x27 },
                { "ARROWUP", 0x26 }, { "ARROWDOWN", 0x28 }, { "ARROWLEFT", 0x25 }, { "ARROWRIGHT", 0x27 }, { "NUMPADDIVIDE", 0x6F }, { "NUMPADMULTIPLY", 0x6A },
                { "NUMPADSUBTRACT", 0x6D }, { "NUMPADMINUS", 0x6D }, { "NUMPADADD", 0x6B }, { "NUMPADPLUS", 0x6B }, { "NUMPADDECIMAL", 0x6E }, { "NUMPADPERIOD", 0x6E },
                { "NUMPADDOT", 0x6E }, { "PRINTSCREEN", 0x2C }, { "PRINT", 0x2C }, { "BREAK", 0x13 }, { "SCROLLLOCK", 0x91 }, { "CAPSLOCK", 0x14 }, { "BACKTICK", 0xC0 }, { "BACKQUOTE", 0xC0 } })
                Names[kv.Key] = kv.Value;
            // System.Windows.Forms.Keys names (.NET scripts write "Keys.D1", "NumPad5", "OemMinus"…)
            for (int i = 0; i <= 9; i++) { Names["D" + i] = '0' + i; Names["NumPad" + i] = 0x60 + i; }
            foreach (var kv in new Dictionary<string, int> { { "OEMMINUS", 0xBD }, { "OEMPLUS", 0xBB }, { "OEMCOMMA", 0xBC }, { "OEMPERIOD", 0xBE }, { "OEMQUESTION", 0xBF }, { "OEMTILDE", 0xC0 },
                { "OEMOPENBRACKETS", 0xDB }, { "OEMCLOSEBRACKETS", 0xDD }, { "OEMPIPE", 0xDC }, { "OEMQUOTES", 0xDE }, { "OEMSEMICOLON", 0xBA }, { "OEMBACKSLASH", 0xE2 },
                { "NEXT", 0x22 }, { "PRIOR", 0x21 }, { "RETURN", 0x0D }, { "CAPITAL", 0x14 }, { "LCONTROLKEY", 0xA2 }, { "RCONTROLKEY", 0xA3 }, { "LSHIFTKEY", 0xA0 },
                { "RSHIFTKEY", 0xA1 }, { "SHIFTKEY", 0x10 }, { "CONTROLKEY", 0x11 }, { "LMENU", 0xA4 }, { "RMENU", 0xA5 }, { "XBUTTON1", 0x05 }, { "XBUTTON2", 0x06 },
                { "SUBTRACT", 0x6D }, { "ADD", 0x6B }, { "MULTIPLY", 0x6A }, { "DIVIDE", 0x6F }, { "DECIMAL", 0x6E }, { "SCROLL", 0x91 }, { "NUMLOCK", 0x90 } })
                if (!Names.ContainsKey(kv.Key)) Names[kv.Key] = kv.Value;
        }

        /// DirectInput scan codes (DIK_*) → Windows key codes, for mods that read the keyboard through DirectInput.
        public static readonly Dictionary<int, int> Dik = new Dictionary<int, int>
        {
            { 0x01, 0x1B }, { 0x0C, 0xBD }, { 0x0D, 0xBB }, { 0x0E, 0x08 }, { 0x0F, 0x09 }, { 0x1A, 0xDB }, { 0x1B, 0xDD }, { 0x1C, 0x0D }, { 0x1D, 0xA2 },
            { 0x27, 0xBA }, { 0x28, 0xDE }, { 0x29, 0xC0 }, { 0x2A, 0xA0 }, { 0x2B, 0xDC }, { 0x33, 0xBC }, { 0x34, 0xBE }, { 0x35, 0xBF }, { 0x36, 0xA1 },
            { 0x37, 0x6A }, { 0x38, 0xA4 }, { 0x39, 0x20 }, { 0x3A, 0x14 }, { 0x45, 0x90 }, { 0x46, 0x91 }, { 0x47, 0x67 }, { 0x48, 0x68 }, { 0x49, 0x69 },
            { 0x4A, 0x6D }, { 0x4B, 0x64 }, { 0x4C, 0x65 }, { 0x4D, 0x66 }, { 0x4E, 0x6B }, { 0x4F, 0x61 }, { 0x50, 0x62 }, { 0x51, 0x63 }, { 0x52, 0x60 },
            { 0x53, 0x6E }, { 0x57, 0x7A }, { 0x58, 0x7B }, { 0x9C, 0x10D }, { 0x9D, 0xA3 }, { 0xB5, 0x6F }, { 0xB8, 0xA5 }, { 0xC5, 0x13 }, { 0xC7, 0x24 },
            { 0xC8, 0x26 }, { 0xC9, 0x21 }, { 0xCB, 0x25 }, { 0xCD, 0x27 }, { 0xCF, 0x23 }, { 0xD0, 0x28 }, { 0xD1, 0x22 }, { 0xD2, 0x2D }, { 0xD3, 0x2E },
        };
        static readonly Dictionary<string, int> DikNames = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "RETURN", 0x0D }, { "LCONTROL", 0xA2 }, { "RCONTROL", 0xA3 }, { "LMENU", 0xA4 }, { "RMENU", 0xA5 }, { "LSHIFT", 0xA0 }, { "RSHIFT", 0xA1 },
            { "SUBTRACT", 0x6D }, { "ADD", 0x6B }, { "DECIMAL", 0x6E }, { "DIVIDE", 0x6F }, { "MULTIPLY", 0x6A }, { "NUMPADENTER", 0x10D }, { "MINUS", 0xBD },
            { "EQUALS", 0xBB }, { "LBRACKET", 0xDB }, { "RBRACKET", 0xDD }, { "SEMICOLON", 0xBA }, { "APOSTROPHE", 0xDE }, { "GRAVE", 0xC0 }, { "BACKSLASH", 0xDC },
            { "COMMA", 0xBC }, { "PERIOD", 0xBE }, { "SLASH", 0xBF }, { "CAPITAL", 0x14 }, { "NUMLOCK", 0x90 }, { "SCROLL", 0x91 }, { "PRIOR", 0x21 }, { "NEXT", 0x22 },
            { "BACK", 0x08 }, { "ESCAPE", 0x1B }, { "SPACE", 0x20 }, { "TAB", 0x09 }, { "HOME", 0x24 }, { "END", 0x23 }, { "INSERT", 0x2D }, { "DELETE", 0x2E },
            { "UP", 0x26 }, { "DOWN", 0x28 }, { "LEFT", 0x25 }, { "RIGHT", 0x27 }, { "PAUSE", 0x13 },
        };
        public static int DikToVk(int dik)
        {
            int v; if (Dik.TryGetValue(dik, out v)) return v;
            if (dik >= 0x02 && dik <= 0x0B) return dik == 0x0B ? '0' : '1' + dik - 2;
            const string r1 = "QWERTYUIOP", r2 = "ASDFGHJKL", r3 = "ZXCVBNM";
            if (dik >= 0x10 && dik <= 0x19) return r1[dik - 0x10]; if (dik >= 0x1E && dik <= 0x26) return r2[dik - 0x1E]; if (dik >= 0x2C && dik <= 0x32) return r3[dik - 0x2C];
            if (dik >= 0x3B && dik <= 0x44) return 0x70 + dik - 0x3B;
            return 0;
        }
        public static int VkToDik(int vk) { for (int d = 1; d < 0xEE; d++) if (DikToVk(d) == vk) return d; if (vk == 0x10) return 0x2A; if (vk == 0x11) return 0x1D; if (vk == 0x12) return 0x38; return 0; }

        /// JavaScript keyCode values (the table some mods link to): the same as Windows' except Firefox's ; = - (59, 61, 173).
        public static int JsToVk(int js) { return js == 59 ? 0xBA : js == 61 ? 0xBB : js == 173 ? 0xBD : js; }

        public static bool IsMouse(int vk) { return vk == 1 || vk == 2 || (vk >= 4 && vk <= 6) || vk == 0x100 || vk == 0x101; }
        /// A key Windows knows by name (anything else is an odd code a mod may not really react to).
        public static bool IsStandard(int vk) { return Pretty.ContainsKey(vk); }
        /// Codes above 0xFF are Sage's own (wheel, Numpad Enter): an INI that stores key codes can't hold them.
        public static bool Writable(int vk) { return vk > 0 && vk <= 0xFE; }

        public static int ModOf(int vk) { return vk == 0x11 || vk == 0xA2 || vk == 0xA3 ? 1 : vk == 0x10 || vk == 0xA0 || vk == 0xA1 ? 2 : vk == 0x12 || vk == 0xA4 || vk == 0xA5 ? 4 : 0; }

        /// "F5", "VK_F5", "0x74", "116" (only where the INI key says it's a key), "Ctrl+F5".
        public static bool Parse(string v, bool numbersAllowed, out int vk, out int mods)
        {
            vk = 0; mods = 0;
            if (string.IsNullOrWhiteSpace(v)) return false;
            var parts = v.Split('+').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            if (parts.Count == 0) return false;
            for (int i = 0; i < parts.Count; i++)
            {
                int one;
                if (!One(parts[i], numbersAllowed, out one)) return false;
                if (i < parts.Count - 1) { int m = ModOf(one); if (m == 0) return false; mods |= m; }
                else vk = one;
            }
            return vk > 0;
        }

        static bool One(string s, bool numbersAllowed, out int vk)
        {
            vk = 0;
            if (s.StartsWith("VK_", StringComparison.OrdinalIgnoreCase)) s = s.Substring(3);
            else if (s.StartsWith("Keys.", StringComparison.OrdinalIgnoreCase)) s = s.Substring(5);                    // .NET Keys enum (ScriptHookRDR2DotNet scripts)
            else if (s.StartsWith("DIK_", StringComparison.OrdinalIgnoreCase)) { int d; return DikNames.TryGetValue(s.Substring(4).Replace("_", ""), out d) && (vk = d) > 0 || Names.TryGetValue(s.Substring(4), out vk); }   // DirectInput names
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return int.TryParse(s.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out vk) && (vk >= 8 || (vk >= 1 && vk != 3)) && vk <= 0xFE;
            if (s.Length == 1 && char.IsLetterOrDigit(s[0])) { vk = char.ToUpperInvariant(s[0]); return true; }
            int n;
            if (int.TryParse(s, out n)) { if (!numbersAllowed || n < 8 || n > 0xFE) return false; vk = n; return true; }
            return Names.TryGetValue(s.Replace(" ", "").Replace("_", ""), out vk) || Names.TryGetValue(s, out vk);
        }

        public static string Describe(int vk, int mods)
        {
            string k; if (!Pretty.TryGetValue(vk, out k)) k = "key 0x" + vk.ToString("X2");
            return ((mods & 1) != 0 ? "Ctrl+" : "") + ((mods & 2) != 0 ? "Shift+" : "") + ((mods & 4) != 0 ? "Alt+" : "") + k;
        }

        /// Formats a key the way the INI already writes its value (decimal, hex, VK_ name or plain name).
        public static string Format(int vk, string like)
        {
            string l = (like ?? "").Trim();
            if (vk > 0xFE && (l.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(l, @"^-?\d+$") || l.StartsWith("VK_", StringComparison.OrdinalIgnoreCase))) return null;
            if (l.StartsWith("0x")) return "0x" + vk.ToString("X2");
            if (l.StartsWith("0X")) return "0X" + vk.ToString("X2");
            int n; if (int.TryParse(l, out n)) return vk.ToString();
            string name = Pretty.ContainsKey(vk) ? Pretty[vk] : null;
            string vkName = VkName(vk);
            if (l.StartsWith("VK_", StringComparison.OrdinalIgnoreCase) && vkName != null) return (l.StartsWith("vk_") ? "vk_" + vkName.ToLowerInvariant() : "VK_" + vkName);
            if (name == null) return vk.ToString();
            if (name.StartsWith("Numpad ") && name.Length == 8 && char.IsDigit(name[7])) name = "NUMPAD" + name[7];
            name = name.Replace(" ", "");
            return l.Length > 0 && l == l.ToUpperInvariant() ? name.ToUpperInvariant() : name;
        }

        static string VkName(int vk)
        {
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if ((vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9')) return ((char)vk).ToString();
            if (vk >= 0x60 && vk <= 0x69) return "NUMPAD" + (vk - 0x60);
            switch (vk)
            {
                case 0x01: return "LBUTTON"; case 0x02: return "RBUTTON"; case 0x04: return "MBUTTON"; case 0x05: return "XBUTTON1"; case 0x06: return "XBUTTON2";
                case 0x08: return "BACK"; case 0x09: return "TAB"; case 0x0D: return "RETURN"; case 0x10: return "SHIFT"; case 0x11: return "CONTROL"; case 0x12: return "MENU";
                case 0x14: return "CAPITAL"; case 0x1B: return "ESCAPE"; case 0x20: return "SPACE"; case 0x25: return "LEFT"; case 0x26: return "UP"; case 0x27: return "RIGHT"; case 0x28: return "DOWN";
                case 0xA0: return "LSHIFT"; case 0xA1: return "RSHIFT"; case 0xA2: return "LCONTROL"; case 0xA3: return "RCONTROL"; case 0xA4: return "LMENU"; case 0xA5: return "RMENU";
                case 0xBA: return "OEM_1"; case 0xBB: return "OEM_PLUS"; case 0xBC: return "OEM_COMMA"; case 0xBD: return "OEM_MINUS"; case 0xBE: return "OEM_PERIOD"; case 0xBF: return "OEM_2";
                case 0xC0: return "OEM_3"; case 0xDB: return "OEM_4"; case 0xDC: return "OEM_5"; case 0xDD: return "OEM_6"; case 0xDE: return "OEM_7";
                case 0x2D: return "INSERT"; case 0x2E: return "DELETE"; case 0x24: return "HOME"; case 0x23: return "END";
                case 0x21: return "PRIOR"; case 0x22: return "NEXT"; case 0x13: return "PAUSE"; case 0x91: return "SCROLL";
                case 0x6A: return "MULTIPLY"; case 0x6B: return "ADD"; case 0x6D: return "SUBTRACT"; case 0x6E: return "DECIMAL"; case 0x6F: return "DIVIDE";
            }
            return null;
        }

        /// Keys that are rarely used by the game or other mods: offered as replacements.
        public static readonly int[] Spare = new[] { 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x2D, 0x24, 0x23, 0x21, 0x22, 0x2E, 0x13, 0x91,
            0x60, 0x61, 0x62, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x6B, 0x6D, 0x6E, 0x6F, 0x70, 0x71, 0x72, 0x73, 0x74 };   // no F12: Steam's screenshot key
    }
}
