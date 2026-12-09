using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LmlSage
{
    /// One of RDR2's input actions (INPUT_*), with its default keyboard/mouse keys, controller buttons and the
    /// situations ("contexts") it is active in. Data: femga/rdr3_discoveries, Controls (rules/game-controls.json).
    public class GameControl
    {
        public string Name;
        public uint Hash;
        public int[] Keys = new int[0];
        public string[] Pad = new string[0];
        public string[] Contexts = new string[0];
        public string Short { get { return Name.StartsWith("INPUT_") ? Name.Substring(6) : Name; } }
        /// "INPUT_INTERACT_OPTION1" → "Interact option1"
        public string Friendly { get { var s = Short.Replace('_', ' ').ToLowerInvariant(); return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); } }
        public string KeysText { get { return Keys.Length == 0 ? "no keyboard key" : string.Join(" / ", Keys.Select(k => VKeys.Describe(k, 0))); } }
        public string PadText { get { return Pad.Length == 0 ? "" : string.Join(" / ", Pad.Select(p => p.Replace('_', ' '))); } }
    }

    public static class GameControls
    {
        static List<GameControl> all;
        static Dictionary<uint, GameControl> byHash;
        static Dictionary<string, GameControl> byName;

        /// Where a key matters: the scope filter on the Keys tab.
        public static readonly string[] Scopes = { "Gameplay (on foot, horse, wagon)", "On foot", "On horse", "In a wagon or boat", "Menus and catalogues", "Everything" };

        public static List<GameControl> All { get { Load(); return all; } }

        static void Load()
        {
            if (all != null) return;
            var a = new List<GameControl>(); var bh = new Dictionary<uint, GameControl>(); var bn = new Dictionary<string, GameControl>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string json;
                using (var st = typeof(GameControls).Assembly.GetManifestResourceStream("game-controls.json"))
                using (var r = new StreamReader(st)) json = r.ReadToEnd();
                var doc = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(json);
                foreach (Dictionary<string, object> c in (System.Collections.ArrayList)doc["controls"])
                {
                    var g = new GameControl
                    {
                        Name = (string)c["name"],
                        Hash = Convert.ToUInt32(((string)c["hash"]).Substring(2), 16),
                        Keys = ((System.Collections.ArrayList)c["keys"]).Cast<object>().Select(Convert.ToInt32).ToArray(),
                        Pad = ((System.Collections.ArrayList)c["pad"]).Cast<object>().Select(o => (string)o).ToArray(),
                        Contexts = ((System.Collections.ArrayList)c["contexts"]).Cast<object>().Select(o => (string)o).ToArray(),
                    };
                    a.Add(g); bh[g.Hash] = g; bn[g.Name] = g;
                }
            }
            catch { }
            byHash = bh; byName = bn; all = a;
        }

        public static GameControl ByHash(uint h) { Load(); GameControl g; return byHash.TryGetValue(h, out g) ? g : null; }

        /// "INPUT_JUMP", "input_jump" or "JUMP".
        public static GameControl ByName(string n)
        {
            Load(); if (string.IsNullOrEmpty(n)) return null; GameControl g;
            if (byName.TryGetValue(n, out g)) return g;
            return byName.TryGetValue("INPUT_" + n, out g) ? g : null;
        }

        public static bool InScope(GameControl c, int scope)
        {
            switch (scope)
            {
                case 0: return c.Contexts.Any(x => x == "OnFoot" || x == "OnMount" || x == "InVehicle");
                case 1: return c.Contexts.Contains("OnFoot");
                case 2: return c.Contexts.Contains("OnMount");
                case 3: return c.Contexts.Contains("InVehicle");
                case 4: return c.Contexts.Any(x => x.Contains("Menu") || x.Contains("Satchel") || x.Contains("Catalogue") || x.Contains("Shop") || x.StartsWith("Frontend"));
                default: return true;
            }
        }

        /// The game's actions on a key (left/right Shift, Ctrl and Alt also match the plain key).
        public static IEnumerable<GameControl> OnKey(int vk, int scope)
        {
            return All.Where(c => InScope(c, scope) && c.Keys.Any(k => KeyScan.SameKey(k, vk))).OrderByDescending(Rank).ThenBy(c => c.Name);
        }

        /// Story-mode gameplay actions first; menu, editor, minigame and Online-only actions last.
        public static int Rank(GameControl c)
        {
            int r = (c.Contexts.Contains("OnFoot") ? 4 : 0) + (c.Contexts.Contains("OnMount") ? 2 : 0) + (c.Contexts.Contains("InVehicle") ? 1 : 0);
            if (Regex.IsMatch(c.Name, "^INPUT_(FRONTEND|CREATOR|MULTIPLAYER|MP_|MINIGAME|CURSOR|CELLPHONE|SC_|SOCIAL|PHOTO|REPLAY|SPECTATOR|SNIPER|CINEMATIC|HUD_SPECIAL|QUICK_USE|EMOTE|SELECT_RADAR|SWITCH_SHOULDER)")) r -= 10;
            return r;
        }

        public static string ContextsText(GameControl c)
        {
            var nice = new List<string>();
            if (c.Contexts.Contains("OnFoot")) nice.Add("on foot");
            if (c.Contexts.Contains("OnMount")) nice.Add("on horseback");
            if (c.Contexts.Contains("InVehicle")) nice.Add("in wagons/boats");
            if (InScope(c, 4)) nice.Add("in menus");
            int other = c.Contexts.Count(x => x != "OnFoot" && x != "OnMount" && x != "InVehicle");
            if (nice.Count == 0) return other > 0 ? "special situations (" + string.Join(", ", c.Contexts.Take(3)) + (c.Contexts.Length > 3 ? "…" : "") + ")" : "unknown";
            return string.Join(", ", nice);
        }
    }

    public enum BindKind { Keyboard, Mouse, GameAction, Controller, Unset }

    /// What a number in a mod's settings means. Most mods use Windows virtual-key codes; some point to the JavaScript
    /// keyCode table (identical for nearly every key), some read DirectInput scan codes (DIK_*), which are different.
    public enum KeyCodec { WindowsVk, JavaScript, DirectInput }

    /// One hotkey setting found in a mod's config file (or entered by hand for a key a mod hard-codes).
    public class ModBinding
    {
        public string Owner, File, Section = "", Name, Raw = "", Note;
        public int Line = -1, Start, Length;           // where Raw sits in the file: line index and character span
        public int ListIndex = -1;                      // position in a list such as ScrubKeys=E,R,Space
        public BindKind Kind;
        public int Vk, Mods;                            // keyboard/mouse: key and Ctrl(1)/Shift(2)/Alt(4)
        public int SectionMods;                         // held keys that come from another line (ScriptHook's "Hold Key")
        public GameControl Action;                      // game action the mod listens to
        public string Pad;                              // controller button text
        public bool PadOnly, Manual, OwnerOff, Odd;
        public KeyCodec Codec;                          // how the number is meant: Windows key code, JavaScript keyCode, DirectInput scan code
        public bool FromComment;                        // recognised because the comment above talks about keys/buttons

        public bool Active { get { return !OwnerOff && Kind != BindKind.Unset; } }
        public bool OnKeyboard { get { return Active && (Kind == BindKind.Keyboard || Kind == BindKind.Mouse); } }
        public int AllMods { get { return Mods | SectionMods; } }
        public string Where { get { return File == null ? "entered by hand" : Path.GetFileName(File) + (Line >= 0 ? ":" + (Line + 1) : ""); } }
        public string Setting { get { return (Section.Length > 0 ? "[" + Section + "] " : "") + Name; } }

        public string Display
        {
            get
            {
                switch (Kind)
                {
                    case BindKind.Keyboard: case BindKind.Mouse: return VKeys.Describe(Vk, AllMods);
                    case BindKind.GameAction: return Action != null ? Action.Short + " (" + Action.KeysText + (Action.PadText.Length > 0 ? " · pad " + Action.PadText : "") + ")" : Raw + " (unknown game action)";
                    case BindKind.Controller: return "pad " + Pad;
                    default: return "not set";
                }
            }
        }

        public string KindText
        {
            get
            {
                switch (Kind)
                {
                    case BindKind.Keyboard: return "Key"; case BindKind.Mouse: return "Mouse";
                    case BindKind.GameAction: return PadOnly ? "Game action (pad)" : "Game action";
                    case BindKind.Controller: return "Controller"; default: return "Unset";
                }
            }
        }
    }

    /// The state of one key on the Keys grid.
    public enum SlotState { Free, Game, Mod, ModGame, ModMod }

    public class KeySlot
    {
        public int Vk;
        public List<GameControl> Game = new List<GameControl>();
        public List<ModBinding> Direct = new List<ModBinding>();      // mods bound straight to this key
        public List<ModBinding> ViaAction = new List<ModBinding>();   // mods that listen to a game action whose default is this key
        public SlotState State;
        public IEnumerable<string> Owners { get { return Direct.Concat(ViaAction).Select(b => b.Owner).Distinct(StringComparer.OrdinalIgnoreCase); } }
    }

    public class KeyConflict
    {
        public bool BetweenMods;
        public int Vk, Mods;
        public List<ModBinding> Bindings = new List<ModBinding>();
        public List<GameControl> Game = new List<GameControl>();
        public string Title, Detail;
    }

    /// Finds every hotkey in the game folder's mod configs (INI, TXT, TOML, JSON), in all the shapes mods write them,
    /// works out clashes with the game's own controls and between mods, and rewrites a single value in place.
    public static class KeyScan
    {
        public static string DataDir;   // SageData: hand-entered bindings live here

        static readonly HashSet<string> KeyWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "key", "keys", "hotkey", "hotkeys", "button", "buttons", "control", "controls", "input", "inputs", "bind", "binding", "bindings", "shortcut", "vk", "keycode", "keybind" };
        static readonly HashSet<string> NotKeyWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "icon", "delay", "time", "duration", "count", "speed", "sound", "color", "colour", "amount", "price", "cost", "sensitivity", "deadzone", "mode", "interval", "chance", "radius", "distance", "volume", "scale", "multiplier" };
        static readonly HashSet<string> PadWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "pad", "controller", "gamepad", "xinput", "joy", "joystick", "dpad" };
        static readonly Regex PadName = new Regex(@"^(d-?pad[ _-]?(up|down|left|right)|(up|down|left|right)[ _-]?d-?pad|rb|lb|rt|lt|rs|ls|r1|l1|r2|l2|r3|l3|start|select|view|cross|circle|square|triangle|rs[ _-]?click|ls[ _-]?click)$", RegexOptions.IgnoreCase);
        static readonly Regex PadLetter = new Regex(@"^(a|b|x|y|back|menu)$", RegexOptions.IgnoreCase);
        static readonly string[] SkipFiles = { "lml.ini", "modmanager.ini", "steam_appid.txt", "installscript.vdf", "commandline.txt" };
        static readonly string[] SkipDirs = { "lml", "x64", "ModManager", "Redistributables", Plugins.HoldDir, Plugins.LegacyHoldDir, "SageData", "Sage_disabled_plugins", "Launcher", "update", "shadercache", "_CommonRedist" };

        static List<string> Tokens(string name)
        {
            string s = Regex.Replace(name, "([a-z0-9])([A-Z])", "$1 $2");
            s = Regex.Replace(s, "([A-Z]+)([A-Z][a-z])", "$1 $2");
            s = Regex.Replace(s, "([A-Za-z])([0-9])", "$1 $2");
            return Regex.Split(s, "[^A-Za-z0-9]+").Where(t => t.Length > 0).ToList();
        }

        /// Left/right Shift, Ctrl and Alt also count as the plain key (and the plain key as both sides).
        public static bool SameKey(int a, int b)
        {
            if (a == b) return true;
            int na = Plain(a), nb = Plain(b);
            return na == nb && na != 0 && (a == na || b == nb);
        }
        static int Plain(int vk) { return vk == 0xA0 || vk == 0xA1 ? 0x10 : vk == 0xA2 || vk == 0xA3 ? 0x11 : vk == 0xA4 || vk == 0xA5 ? 0x12 : vk; }

        // ------------------------------------------------------------------ scanning
        public static List<ModBinding> Scan(string gameDir, List<PluginInfo> plugins)
        {
            var res = new List<ModBinding>();
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir)) return res;
            plugins = plugins ?? Plugins.Scan(gameDir);
            // which plugin owns which config file
            var owner = new Dictionary<string, PluginInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in plugins.Where(p => !p.Core))
            {
                string home = Path.Combine(gameDir, p.RelPath);
                foreach (var f in Related(home)) if (!owner.ContainsKey(f) || (p.Enabled && !owner[f].Enabled)) owner[f] = p;
            }
            foreach (var f in ConfigFiles(gameDir))
            {
                PluginInfo p; owner.TryGetValue(f, out p);
                string own = p != null ? Path.GetFileNameWithoutExtension(p.Name) : OwnerFromPath(gameDir, f);
                try { res.AddRange(ScanFile(f, own, p != null && !p.Enabled)); } catch { }
            }
            res.AddRange(LoadManual());
            return res;
        }

        static string OwnerFromPath(string gameDir, string f)
        {
            string rel = f.Substring(gameDir.Length).TrimStart('\\', '/');
            int sl = rel.IndexOfAny(new[] { '\\', '/' });
            if (sl > 0 && !rel.StartsWith("scripts", StringComparison.OrdinalIgnoreCase) && !rel.StartsWith("plugins", StringComparison.OrdinalIgnoreCase)) return rel.Substring(0, sl);
            string n = Path.GetFileNameWithoutExtension(f);
            if (n.Equals("ScriptHookConfig", StringComparison.OrdinalIgnoreCase)) return "ScriptHookRDR2";
            return Regex.Replace(n, @"[_\- ]?(settings|config|cfg|options)$", "", RegexOptions.IgnoreCase);
        }

        /// Config files that belong to a plugin: Name*.ini/.txt/.toml/.json next to it, or anything in a folder named after it.
        static IEnumerable<string> Related(string plugin)
        {
            var res = new List<string>(AsiScan.FindInis(plugin));
            string dir = Path.GetDirectoryName(plugin), bn = Path.GetFileNameWithoutExtension(plugin);
            string stem = Regex.Replace(bn, @"[\s_\-\.]*(v?\d+([\._]\d+)*)?$", ""); if (stem.Length < 3) stem = bn;
            foreach (var ext in new[] { "*.txt", "*.toml", "*.json", "*.cfg" })
                foreach (var f in Files(dir, ext)) if (Path.GetFileNameWithoutExtension(f).StartsWith(stem, StringComparison.OrdinalIgnoreCase)) res.Add(f);
            string sub = Path.Combine(dir, bn);
            if (Directory.Exists(sub)) foreach (var ext in new[] { "*.ini", "*.txt", "*.toml", "*.json", "*.cfg" }) res.AddRange(Files(sub, ext));
            return res;
        }

        static string[] Files(string d, string pat) { try { return Directory.GetFiles(d, pat); } catch { return new string[0]; } }

        public static List<string> ConfigFiles(string gameDir)
        {
            var res = new List<string>();
            Action<string, int> walk = null;
            walk = (dir, depth) =>
            {
                foreach (var ext in new[] { "*.ini", "*.txt", "*.toml", "*.json", "*.cfg" })
                    foreach (var f in Files(dir, ext))
                    {
                        if (res.Count >= 600) return;
                        string n = Path.GetFileName(f);
                        if (SkipFiles.Any(x => x.Equals(n, StringComparison.OrdinalIgnoreCase))) continue;
                        if (Regex.IsMatch(n, @"(readme|licen[cs]e|changelog|credits|install|copying|notice|_backup|\.bak)", RegexOptions.IgnoreCase)) continue;
                        try { if (new FileInfo(f).Length > 1024 * 1024) continue; } catch { continue; }
                        res.Add(f);
                    }
                if (depth >= 2) return;
                string[] subs; try { subs = Directory.GetDirectories(dir); } catch { return; }
                foreach (var s in subs)
                {
                    string n = Path.GetFileName(s);
                    if (SkipDirs.Any(x => x.Equals(n, StringComparison.OrdinalIgnoreCase)) || n.StartsWith(".")) continue;
                    try { if ((new DirectoryInfo(s).Attributes & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                    walk(s, depth + 1);
                }
            };
            walk(gameDir, 0);
            return res;
        }

        static readonly Regex JsonPair = new Regex(@"""([^""\\]{1,80})""\s*:\s*(?:""([^""\\]*)""|(-?\d+))");

        public static List<ModBinding> ScanFile(string file, string owner, bool ownerOff)
        {
            var res = new List<ModBinding>();
            string text;
            try { text = File.ReadAllText(file, AsiScan.DetectEncoding(file)); } catch { return res; }
            var lines = text.Replace("\r\n", "\n").Split('\n');
            bool json = file.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            string section = ""; var inSection = new List<ModBinding>(); int sectionMods = 0; string modsFrom = null;
            var notKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ctx = new KeyCtx { Codec = DetectCodec(text) };
            // a run of settings with F-key codes (112 = F1 … 135 = F24) under names that don't say "key":
            // EnhancedBrawling's "Player = 112, Player_Winter1 = 113, Bruiser = 114…" picks brawling styles with F1, F2, F3…
            var fRun = new List<Tuple<int, string, int, string>>();   // line, name, value start, value
            Action flushF = () =>
            {
                if (fRun.Count >= 3 && fRun.Select(x => x.Item4).Distinct().Count() == fRun.Count)
                {
                    var fctx = new KeyCtx { Codec = ctx.Codec, KeyComment = true };
                    foreach (var x in fRun)
                    {
                        var b = Classify(x.Item2, x.Item4, false, fctx);
                        if (b == null) continue;
                        b.Line = x.Item1; b.Start = x.Item3; b.Length = x.Item4.Length; b.Raw = x.Item4; b.Section = section;
                        b.Owner = owner; b.File = file; b.OwnerOff = ownerOff; b.ListIndex = -1;
                        b.Note = "a key code: one of " + fRun.Count + " settings in a row set to F-key numbers (112 = F1, 113 = F2…)";
                        inSection.Add(b); notKeys.Remove(x.Item2);
                    }
                }
                fRun.Clear();
            };
            Action close = () =>
            {
                flushF();
                foreach (var b in inSection) if ((b.Kind == BindKind.Keyboard || b.Kind == BindKind.Mouse) && sectionMods != 0) { b.SectionMods = sectionMods & ~b.Mods; b.Note = Join(b.Note, "held together with " + ModsText(sectionMods) + " (" + modsFrom + ")"); }
                res.AddRange(inSection); inSection.Clear(); sectionMods = 0; modsFrom = null;
            };
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (json)
                {
                    foreach (Match m in JsonPair.Matches(l))
                    {
                        var g = m.Groups[2].Success ? m.Groups[2] : m.Groups[3];
                        var b = Classify(m.Groups[1].Value, g.Value, false, ctx);
                        if (b == null) continue;
                        b.Line = i; b.Start = g.Index; b.Length = g.Length; b.Raw = g.Value;
                        b.Owner = owner; b.File = file; b.OwnerOff = ownerOff; res.Add(b);
                    }
                    continue;
                }
                string t = l.Trim();
                if (t.StartsWith("[")) { close(); int cb = t.IndexOf(']'); section = (cb > 0 ? t.Substring(1, cb - 1) : t.Substring(1)).Trim(); ctx.KeyComment = false; continue; }
                if (t.Length == 0) { flushF(); ctx.KeyComment = false; continue; }
                if (t[0] == ';' || t[0] == '#' || t.StartsWith("//")) { if (KeyTalk.IsMatch(t)) ctx.KeyComment = true; continue; }
                int eq = l.IndexOf('='); if (eq <= 0) continue;
                string name = l.Substring(0, eq).Trim().Trim('"');
                if (name.Length == 0 || name.Length > 80) continue;
                // the value: after '=', up to a trailing comment, without quotes
                int vs = eq + 1, ve = l.Length;
                for (int k = vs; k < l.Length; k++)
                    if ((l[k] == ';' || l[k] == '#' || (l[k] == '/' && k + 1 < l.Length && l[k + 1] == '/')) && k > vs && char.IsWhiteSpace(l[k - 1])) { ve = k; break; }
                while (vs < ve && char.IsWhiteSpace(l[vs])) vs++;
                while (ve > vs && char.IsWhiteSpace(l[ve - 1])) ve--;
                if (ve - vs >= 2 && (l[vs] == '"' || l[vs] == '\'') && l[ve - 1] == l[vs]) { vs++; ve--; }
                string val = l.Substring(vs, ve - vs);
                var toks = Tokens(name);
                // ScriptHook-style "Hold Key = 16" / "Modifier = Ctrl": a key held together with the others in the section
                if (toks.Count > 0 && (toks[0].Equals("hold", StringComparison.OrdinalIgnoreCase) || toks.Any(x => x.Equals("modifier", StringComparison.OrdinalIgnoreCase))))
                {
                    int mv, mm;
                    if (VKeys.Parse(val, true, out mv, out mm) && (VKeys.ModOf(mv) != 0 || mm != 0)) { sectionMods |= mm | VKeys.ModOf(mv); modsFrom = name + " = " + val; continue; }
                }
                // lists: ScrubKeys=E,R,Space  ·  settingFidgetsInterruptControls = INPUT_AIM, INPUT_OPEN_WHEEL_MENU
                var parts = new List<KeyValuePair<int, string>>();
                if (val.Contains(",") && !val.Contains("+"))
                {
                    int p0 = 0;
                    foreach (var piece in val.Split(','))
                    {
                        int lead = piece.Length - piece.TrimStart().Length;
                        if (piece.Trim().Length > 0) parts.Add(new KeyValuePair<int, string>(vs + p0 + lead, piece.Trim()));
                        p0 += piece.Length + 1;
                    }
                }
                else parts.Add(new KeyValuePair<int, string>(vs, val));
                int idx = 0;
                foreach (var part in parts)
                {
                    var b = Classify(name, part.Value, parts.Count > 1, ctx);
                    if (b == null) { if (parts.Count > 1) { idx = -1; break; } continue; }
                    b.Line = i; b.Start = part.Key; b.Length = part.Value.Length; b.Raw = part.Value; b.Section = section;
                    b.Owner = owner; b.File = file; b.OwnerOff = ownerOff; b.ListIndex = parts.Count > 1 ? idx : -1; idx++;
                    inSection.Add(b);
                }
                if (idx < 0) inSection.RemoveAll(b => b.Line == i);   // a list where one item isn't a key: probably not a key list
                else if (parts.Count == 1 && val.Length > 0 && !inSection.Any(b => b.Line == i)) notKeys.Add(name);
                int fv;
                if (ctx.Codec != KeyCodec.DirectInput && parts.Count == 1 && !inSection.Any(b => b.Line == i) && int.TryParse(val, out fv) && fv >= 112 && fv <= 135 && !toks.Any(x => NumberWords.Contains(x)))
                    fRun.Add(Tuple.Create(i, name, vs, val));
                else if (fRun.Count > 0) flushF();
            }
            close();
            res.RemoveAll(b => b.Kind == BindKind.Unset && notKeys.Contains(b.Name));
            return res;
        }

        public static string ModsText(int m) { return string.Join("+", new[] { (m & 1) != 0 ? "Ctrl" : null, (m & 2) != 0 ? "Shift" : null, (m & 4) != 0 ? "Alt" : null }.Where(x => x != null)); }

        static string Join(string a, string b) { return string.IsNullOrEmpty(a) ? b : a + "; " + b; }

        /// Decides whether `name = value` is a binding, and of which kind. Null = not a binding.
        /// While reading a file: its key codec, and whether the comment just above the current block talks about keys.
        public class KeyCtx { public KeyCodec Codec; public bool KeyComment; }

        /// A comment that really says the numbers below are keys: "Hold one of these buttons and press X", "key codes",
        /// "set other kick inputs to -1 … instead of 71", a link to a key-code table.
        static readonly Regex KeyTalk = new Regex(@"\b(press|hold)(ing)?\s+(down\s+)?(one of\s+)?(these|this|the|a|any)?\s*(key|keys|button|buttons)\b|\b(key|button)s?\s*(code|number)s?\b|keycode|virtual.?key|jvdhtmlckbk|\binputs?\b[^.;]*\b(instead of \d+|key ?numbers?|keyboard key|to -1)|\binstead of \d{2,3}\b", RegexOptions.IgnoreCase);
        static readonly HashSet<string> NumberWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "fov", "seconds", "sec", "secs", "ms", "within", "pitch", "yaw", "roll", "turn", "rotation", "mix", "angle", "offset", "size", "width", "height", "max", "min", "percent", "level", "rate", "threshold", "timeout", "limit", "degrees", "taper", "chance", "mash", "resistance", "radius", "range", "volume", "weight", "health", "damage", "force", "time", "times", "count", "amount" };

        /// A file that says how its numbers are meant: DirectInput scan codes, or the JavaScript keyCode table some mods link to.
        public static KeyCodec DetectCodec(string text)
        {
            if (Regex.IsMatch(text, @"\bDIK_[A-Z0-9]|scan ?codes?\b|directinput", RegexOptions.IgnoreCase)) return KeyCodec.DirectInput;
            if (Regex.IsMatch(text, @"jvdhtmlckbk|keycode\.info|toptal\.com/developers/keycode|javascript key ?codes?|\bkeyCode\b|key numbers", RegexOptions.IgnoreCase)) return KeyCodec.JavaScript;
            return KeyCodec.WindowsVk;
        }

        public static string CodecText(KeyCodec c) { return c == KeyCodec.DirectInput ? "DirectInput scan code" : c == KeyCodec.JavaScript ? "JavaScript keyCode (same as Windows for this key)" : "Windows key code"; }

        public static ModBinding Classify(string name, string v, bool inList) { return Classify(name, v, inList, null); }

        public static ModBinding Classify(string name, string v, bool inList, KeyCtx ctx)
        {
            ctx = ctx ?? new KeyCtx();
            var toks = Tokens(name);
            if (toks.Count == 0) return null;
            if (toks.Any(t => NotKeyWords.Contains(t))) return null;
            string last = toks.LastOrDefault(t => !t.All(char.IsDigit)) ?? "";
            bool keyish = KeyWords.Contains(last) || (toks.Count == 1 && KeyWords.Contains(toks[0]));
            bool keyNamed = last.Equals("key", StringComparison.OrdinalIgnoreCase) || last.Equals("hotkey", StringComparison.OrdinalIgnoreCase) || last.Equals("vk", StringComparison.OrdinalIgnoreCase) || last.Equals("keycode", StringComparison.OrdinalIgnoreCase) || last.Equals("keys", StringComparison.OrdinalIgnoreCase);
            bool padNamed = toks.Any(t => PadWords.Contains(t));
            string first = toks[0].ToLowerInvariant();
            v = (v ?? "").Trim();
            string lv = v.ToLowerInvariant();
            bool boolish = lv == "0" || lv == "1" || lv == "true" || lv == "false" || lv == "on" || lv == "off" || lv == "yes" || lv == "no";
            if ((first == "enable" || first == "disable" || first == "use" || first == "show" || first == "is" || first == "allow") && boolish) return null;
            var b = new ModBinding { Name = name, PadOnly = padNamed, Codec = ctx.Codec };
            // a number under a comment about keys/buttons ("Hold one of these buttons…") is a key code even without "Key" in its name
            bool byComment = !keyish && ctx.KeyComment && Regex.IsMatch(v ?? "", @"^\s*(-1|\d{1,3})\s*$") && !toks.Any(t => NumberWords.Contains(t));
            if (byComment) { keyish = true; keyNamed = true; b.FromComment = true; }

            // a game action by name: INPUT_JUMP (any setting), CUT_FREE / JUMP (key-like settings)
            if (Regex.IsMatch(v, @"^INPUT_[A-Z0-9_]+$", RegexOptions.IgnoreCase))
            {
                b.Kind = BindKind.GameAction; b.Action = GameControls.ByName(v);
                if (b.Action == null) b.Note = "Sage doesn't know this game action";
                return b;
            }
            if (!keyish) return null;
            if (v.Length == 0 || lv == "-1" || lv == "none" || lv == "null" || lv == "0" || lv == "0x0" || lv == "0x00" || lv == "disabled" || lv == "unbound" || lv == "nothing")
            {
                if (inList) return null;
                b.Kind = BindKind.Unset; return b;
            }
            if (Regex.IsMatch(v, @"^[A-Z][A-Z0-9]*(_[A-Z0-9]+)+$") || (Regex.IsMatch(v, @"^[A-Z]{4,}$") && !VKeyName(v)))
            {
                var g = GameControls.ByName(v);
                if (g != null) { b.Kind = BindKind.GameAction; b.Action = g; return b; }
            }
            // a game action by hash: 0x760A9C6F
            var hm = Regex.Match(v, @"^0[xX]([0-9A-Fa-f]{5,8})$");
            if (hm.Success)
            {
                uint h = Convert.ToUInt32(hm.Groups[1].Value, 16);
                var g = GameControls.ByHash(h);
                if (g == null) return null;            // some other hash (a room, a model…)
                b.Kind = BindKind.GameAction; b.Action = g; return b;
            }
            // controller buttons
            if (PadName.IsMatch(v) || ((padNamed || last.Equals("button", StringComparison.OrdinalIgnoreCase)) && PadLetter.IsMatch(v)))
            {
                b.Kind = BindKind.Controller; b.Pad = v; return b;
            }
            // keyboard / mouse
            int vk, mods;
            bool numeric = Regex.IsMatch(v, @"^\d+$");
            if (numeric)
            {
                int n = int.Parse(v.Length > 6 ? "0" : v);
                if (!keyNamed) return null;
                if (b.Codec == KeyCodec.DirectInput)
                {
                    int dv = VKeys.DikToVk(n); if (dv == 0) return null;
                    b.Vk = dv; b.Kind = BindKind.Keyboard; b.Note = "DirectInput scan code " + n; return b;
                }
                if (!b.FromComment && n >= 4 && n <= 6) { b.Kind = BindKind.Mouse; b.Vk = n; return b; }
                if (n < 8 || n > 0xFE) return null;
                int vk2 = b.Codec == KeyCodec.JavaScript ? VKeys.JsToVk(n) : n;
                if (b.FromComment && !VKeys.IsStandard(vk2)) return null;
                b.Vk = vk2; b.Kind = BindKind.Keyboard;
                if (b.FromComment) b.Note = "a key code (the comment above it talks about keys)";
                if (!VKeys.IsStandard(vk2)) { b.Odd = true; b.Note = "code " + n + " isn't a standard " + (b.Codec == KeyCodec.JavaScript ? "key code" : "Windows key"); }
                return b;
            }
            if (!VKeys.Parse(v, keyNamed, out vk, out mods)) return null;
            if (padNamed && v.Length == 1 && char.IsLetter(v[0])) { b.Kind = BindKind.Controller; b.Pad = v; return b; }
            b.Vk = vk; b.Mods = mods; b.Kind = VKeys.IsMouse(vk) ? BindKind.Mouse : BindKind.Keyboard;
            if (!VKeys.IsStandard(vk)) { b.Odd = true; b.Note = "0x" + vk.ToString("X2") + " isn't a standard Windows key"; }
            return b;
        }

        static bool VKeyName(string v) { int vk, m; return VKeys.Parse(v, false, out vk, out m); }

        // ------------------------------------------------------------------ hand-entered bindings (keys a mod hard-codes)
        public class ManualEntry { public string Owner, Note; public int Vk, Mods; }

        static string ManualPath { get { return DataDir == null ? null : Path.Combine(DataDir, "keybinds-manual.json"); } }

        public static List<ManualEntry> ManualEntries()
        {
            try
            {
                if (ManualPath == null || !File.Exists(ManualPath)) return new List<ManualEntry>();
                return new JavaScriptSerializer().Deserialize<List<ManualEntry>>(File.ReadAllText(ManualPath)) ?? new List<ManualEntry>();
            }
            catch { return new List<ManualEntry>(); }
        }

        public static void SaveManual(List<ManualEntry> list)
        {
            if (ManualPath == null) return;
            try { Directory.CreateDirectory(DataDir); File.WriteAllText(ManualPath, new JavaScriptSerializer().Serialize(list)); } catch { }
        }

        static IEnumerable<ModBinding> LoadManual()
        {
            return ManualEntries().Select(e => new ModBinding
            {
                Owner = e.Owner, Name = "hard-coded key", Note = e.Note, Vk = e.Vk, Mods = e.Mods, Manual = true,
                Kind = VKeys.IsMouse(e.Vk) ? BindKind.Mouse : BindKind.Keyboard, Raw = VKeys.Describe(e.Vk, e.Mods)
            });
        }

        // ------------------------------------------------------------------ conflicts
        public static KeySlot Slot(int vk, List<ModBinding> binds, int scope)
        {
            var s = new KeySlot { Vk = vk };
            s.Game.AddRange(GameControls.OnKey(vk, scope));
            foreach (var b in binds)
            {
                if (b.OnKeyboard && SameKey(b.Vk, vk)) s.Direct.Add(b);
                else if (b.Active && b.Kind == BindKind.GameAction && b.Action != null && b.Action.Keys.Any(k => SameKey(k, vk))) s.ViaAction.Add(b);
            }
            bool modMod = s.Direct.GroupBy(b => b.AllMods).Any(g => g.Select(b => b.Owner).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1);
            int owners = s.Owners.Count();
            if (modMod) s.State = SlotState.ModMod;
            else if (s.Direct.Count > 0 && (s.Game.Count > 0 || s.ViaAction.Any(b => !s.Direct.Any(d => d.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase))))) s.State = SlotState.ModGame;
            else if (s.Direct.Count > 0) s.State = SlotState.Mod;
            else if (s.ViaAction.Count > 0) s.State = owners > 1 ? SlotState.ModGame : SlotState.Mod;
            else if (s.Game.Count > 0) s.State = SlotState.Game;
            else s.State = SlotState.Free;
            return s;
        }

        /// Clashes worth telling the user about: the same key (with the same Ctrl/Shift/Alt) in two mods, and mod keys the
        /// game also uses during play.
        public static List<KeyConflict> Conflicts(List<ModBinding> binds, int scope)
        {
            var res = new List<KeyConflict>();
            var kb = binds.Where(b => b.OnKeyboard).ToList();
            foreach (var g in kb.GroupBy(b => Plain(b.Vk) * 8 + b.AllMods))
            {
                var owners = g.GroupBy(b => b.Owner, StringComparer.OrdinalIgnoreCase).ToList();
                if (owners.Count < 2) continue;
                var first = g.First();
                var c = new KeyConflict { BetweenMods = true, Vk = first.Vk, Mods = first.AllMods };
                c.Bindings.AddRange(owners.Select(o => o.First()));
                c.Game.AddRange(GameControls.OnKey(first.Vk, scope));
                c.Title = VKeys.Describe(first.Vk, first.AllMods) + " is a hotkey in " + owners.Count + " mods: " + string.Join(", ", owners.Select(o => o.Key));
                c.Detail = "Pressing " + VKeys.Describe(first.Vk, first.AllMods) + " triggers all of them at once:\n  " +
                    string.Join("\n  ", c.Bindings.Select(b => b.Owner + "  — " + b.Where + "  " + b.Setting + " = " + b.Raw)) +
                    (c.Game.Count > 0 ? "\n\nThe game also uses it: " + string.Join(", ", c.Game.Take(4).Select(x => x.Friendly)) + "." : "") +
                    "\n\nA menu opening together with another mod's toggle is the typical symptom.";
                res.Add(c);
            }
            foreach (var g in kb.Where(b => b.AllMods == 0).GroupBy(b => b.Vk))
            {
                var game = GameControls.OnKey(g.Key, scope).ToList();
                if (game.Count == 0) continue;
                foreach (var o in g.GroupBy(b => b.Owner, StringComparer.OrdinalIgnoreCase))
                {
                    var b = o.First();
                    // a mod that mirrors a game action it also listens to (AcceptKey=G next to AcceptControl=INTERACT_OPTION1) does it on purpose
                    if (binds.Any(x => x.Active && x.Kind == BindKind.GameAction && x.Action != null && x.Owner.Equals(b.Owner, StringComparison.OrdinalIgnoreCase) && x.Action.Keys.Any(k => SameKey(k, g.Key)))) continue;
                    // a mod listening to the same game action on purpose (AcceptKey=G next to AcceptControl=INTERACT_OPTION1) is by design
                    var c = new KeyConflict { Vk = g.Key, Mods = 0 };
                    c.Bindings.Add(b); c.Game.AddRange(game);
                    c.Title = b.Owner + ": " + VKeys.Describe(g.Key, 0) + " is also the game's " + string.Join(" / ", game.Take(2).Select(x => x.Friendly)) + (game.Count > 2 ? " (+" + (game.Count - 2) + ")" : "");
                    c.Detail = b.Where + "  " + b.Setting + " = " + b.Raw + "\n\nIn the game " + VKeys.Describe(g.Key, 0) + " does: " +
                        string.Join("; ", game.Take(6).Select(x => x.Friendly + " (" + GameControls.ContextsText(x) + ")")) +
                        "\n\nOften that's fine (a mod prompt that only shows in its own situation); if pressing it does two things at once, move the mod's key.";
                    res.Add(c);
                }
            }
            return res;
        }

        /// Keys nothing uses in the scope (no mod, no game control): offered first when picking a new key.
        public static List<int> FreeKeys(List<ModBinding> binds, int scope, int mods)
        {
            var cand = new List<int>();
            for (int k = 0x70; k <= 0x7B; k++) cand.Add(k);
            cand.AddRange(new[] { 0x2D, 0x24, 0x23, 0x21, 0x22, 0x2E, 0x13, 0x91 });
            for (int k = 0x60; k <= 0x6F; k++) if (k != 0x6C) cand.Add(k);
            for (int k = 'A'; k <= 'Z'; k++) cand.Add(k);
            for (int k = '0'; k <= '9'; k++) cand.Add(k);
            cand.AddRange(new[] { 0xBA, 0xBB, 0xBC, 0xBD, 0xBE, 0xBF, 0xC0, 0xDB, 0xDC, 0xDD, 0xDE });
            return cand.Where(k => k != 0x7B && !binds.Any(b => b.OnKeyboard && SameKey(b.Vk, k) && b.AllMods == mods) && (mods != 0 || !GameControls.OnKey(k, scope).Any())).ToList();
        }

        /// Any INI-style setting as an editable span (for the setting wizard): the value of `key` on line `line`.
        public static ModBinding SettingAt(string file, int line, string key)
        {
            try
            {
                var lines = File.ReadAllText(file, AsiScan.DetectEncoding(file)).Replace("\r\n", "\n").Split('\n');
                if (line < 0 || line >= lines.Length) return null;
                string l = lines[line]; int eq = l.IndexOf('='); if (eq <= 0) return null;
                if (!l.Substring(0, eq).Trim().Trim('"').Equals(key, StringComparison.OrdinalIgnoreCase)) return null;
                int vs = eq + 1, ve = l.Length;
                for (int k = vs; k < l.Length; k++)
                    if ((l[k] == ';' || l[k] == '#') && k > vs && char.IsWhiteSpace(l[k - 1])) { ve = k; break; }
                while (vs < ve && char.IsWhiteSpace(l[vs])) vs++;
                while (ve > vs && char.IsWhiteSpace(l[ve - 1])) ve--;
                if (ve - vs >= 2 && l[vs] == '"' && l[ve - 1] == '"') { vs++; ve--; }
                return new ModBinding { File = file, Line = line, Start = vs, Length = ve - vs, Raw = l.Substring(vs, ve - vs), Name = key, Owner = Path.GetFileNameWithoutExtension(file) };
            }
            catch { return null; }
        }

        // ------------------------------------------------------------------ rewriting a value
        /// Text to write for a new key, in the same style as the old value (hex, decimal, name, VK_ name; same case).
        /// Null when the setting can't hold that key (the wheel in a key-code setting, Ctrl+… in a single-code setting).
        public static string FormatKey(ModBinding b, int vk, int mods, string likeHint = null)
        {
            string raw = b.Kind == BindKind.Unset && !string.IsNullOrEmpty(likeHint) ? likeHint : b.Raw ?? "";
            string last = raw.Contains("+") ? raw.Substring(raw.LastIndexOf('+') + 1).Trim() : raw;
            if ((b.Kind == BindKind.Unset && string.IsNullOrEmpty(likeHint)) || last.Length == 0 || last == "-1" || last == "0" || last.Equals("none", StringComparison.OrdinalIgnoreCase))
                last = b.File != null && b.File.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? "0" : (raw == "-1" || raw == "0" ? "0" : "Fx");
            string k;
            if (b.Codec == KeyCodec.DirectInput && Regex.IsMatch(last, @"^(0[xX][0-9A-Fa-f]+|\d+)$"))
            {
                int d = VKeys.VkToDik(vk); if (d == 0) return null;
                k = last.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? "0x" + d.ToString("X2") : d.ToString();
            }
            else if (last.StartsWith("DIK_", StringComparison.OrdinalIgnoreCase)) { var vn = VKeys.Format(vk, "VK_A"); k = vn == null ? null : "DIK_" + vn.Substring(3); }
            else if (last.StartsWith("Keys.", StringComparison.OrdinalIgnoreCase)) { var vn = VKeys.Format(vk, "Insert"); k = vn == null ? null : "Keys." + vn; }
            else k = VKeys.Format(vk, last);
            if (k == null) return null;
            if (mods == 0) return k;
            bool numericStyle = Regex.IsMatch(last, @"^(0[xX][0-9A-Fa-f]+|\d+)$");
            if (numericStyle && !raw.Contains("+")) return null;
            return ((mods & 1) != 0 ? "Ctrl+" : "") + ((mods & 2) != 0 ? "Shift+" : "") + ((mods & 4) != 0 ? "Alt+" : "") + k;
        }

        public static string FormatAction(ModBinding b, GameControl g)
        {
            string raw = b.Raw ?? "";
            if (Regex.IsMatch(raw, @"^0[xX]")) return (raw.StartsWith("0X") ? "0X" : "0x") + g.Hash.ToString(raw.Skip(2).Any(char.IsLower) ? "x8" : "X8");
            if (raw.StartsWith("INPUT_", StringComparison.OrdinalIgnoreCase) || raw.Length == 0) return g.Name;
            return g.Short;
        }

        /// The line as it will read after the change (for the preview).
        public static string Preview(ModBinding b, string newValue, out string oldLine)
        {
            oldLine = null;
            try
            {
                var lines = File.ReadAllText(b.File, AsiScan.DetectEncoding(b.File)).Replace("\r\n", "\n").Split('\n');
                if (b.Line < 0 || b.Line >= lines.Length) return null;
                oldLine = lines[b.Line];
                if (b.Start + b.Length > oldLine.Length || oldLine.Substring(b.Start, b.Length) != b.Raw) return null;
                return oldLine.Substring(0, b.Start) + newValue + oldLine.Substring(b.Start + b.Length);
            }
            catch { return null; }
        }

        /// Replaces exactly the value Sage read (same line, same position), keeping everything else in the file byte for byte
        /// (encoding, line endings, comments). A copy goes to SageData\ini-backups first. Returns an error or null.
        public static string Rewrite(ModBinding b, string newValue, string backupRoot)
        {
            if (b.File == null) return "this key is entered by hand, not read from a file";
            if (newValue == null) return "that key can't be written in this setting";
            // Work on the bytes (as Latin-1, one char per byte) unless the file is UTF-16: the value and what precedes it are
            // plain ASCII, so the rest of the file — accents in comments, any code page, BOM, line endings — stays untouched.
            byte[] bytes;
            try { bytes = File.ReadAllBytes(b.File); } catch (Exception ex) { return ex.Message; }
            bool wide = bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF));
            Encoding enc = wide ? AsiScan.DetectEncoding(b.File) : Encoding.GetEncoding(28591);
            string text = enc.GetString(bytes);
            if (wide && text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            int bom = !wide && bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            int pos = bom, line = 0;
            while (line < b.Line && pos < text.Length) { int nl = text.IndexOf('\n', pos); if (nl < 0) { pos = text.Length; break; } pos = nl + 1; line++; }
            if (line != b.Line) return "the file changed since Sage read it — rescan and try again";
            int end = text.IndexOf('\n', pos); if (end < 0) end = text.Length;
            string ln = text.Substring(pos, end - pos);
            // the value's place on the line (the line may hold non-ASCII text before it in another code page: take the nearest match)
            int at = -1, best = int.MaxValue;
            for (int k = ln.IndexOf(b.Raw, StringComparison.Ordinal); k >= 0 && b.Raw.Length > 0; k = ln.IndexOf(b.Raw, k + 1, StringComparison.Ordinal))
                if (Math.Abs(k - b.Start) < best) { best = Math.Abs(k - b.Start); at = k; }
            if (b.Raw.Length == 0) at = Math.Min(b.Start, ln.TrimEnd('\r').Length);
            if (at < 0) return "the file changed since Sage read it — rescan and try again";
            at += pos;
            try
            {
                string dir = Path.Combine(backupRoot, "ini-backups", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                Directory.CreateDirectory(dir);
                string dest = Path.Combine(dir, Path.GetFileName(b.File));
                if (!File.Exists(dest)) File.Copy(b.File, dest, false);
                File.AppendAllText(Path.Combine(dir, "where.txt"), Path.GetFileName(b.File) + " ← " + b.File + Environment.NewLine);
            }
            catch (Exception ex) { return "couldn't back the file up first: " + ex.Message; }
            string nt = text.Substring(0, at) + newValue + text.Substring(at + b.Raw.Length);
            try
            {
                if (wide) File.WriteAllText(b.File, nt, enc);
                else File.WriteAllBytes(b.File, enc.GetBytes(nt));
            }
            catch (Exception ex) { return ex.Message; }
            return null;
        }
    }
}
