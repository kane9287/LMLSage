using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;

namespace LmlSage.Tests
{
    /// Self-contained checks against tests/fixtures/basic (a tiny fake RDR2 + LML install made by make_fixture.py).
    /// Usage: Sage.Tests.exe [path to tests/fixtures/basic]. Exit code 0 = all passed.
    public static class Runner
    {
        static int pass, fail;
        static uint Joaat(string s) { uint h = 0; foreach (char c in s) { h += (byte)c; h += h << 10; h ^= h >> 6; } h += h << 3; h ^= h >> 11; h += h << 15; return h; }

        static void Check(string name, bool ok, string detail = null)
        {
            if (ok) pass++; else fail++;
            Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + name + (!ok && detail != null ? "  — " + detail : ""));
        }

        static string Copy(string from)
        {
            string to = Path.Combine(Path.GetTempPath(), "sage-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(d.Replace(from, to));
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) File.Copy(f, f.Replace(from, to));
            return to;
        }

        public static int Main(string[] args)
        {
            try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
            string fixture = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixtures", "basic"));
            if (!Directory.Exists(fixture)) { Console.WriteLine("Fixture not found: " + fixture); return 2; }
            string game = Copy(fixture);
            try { Run(game); }
            catch (Exception ex) { fail++; Console.WriteLine("  CRASH " + ex); }
            finally { try { Directory.Delete(game, true); } catch { } }
            Console.WriteLine();
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        static void Run(string game)
        {
            Console.WriteLine("Doctor");
            var st = new LmlStore(game); st.Load();
            Check("loads 9 mods", st.Mods.Count == 9, st.Mods.Count.ToString());
            var a = Analyzer.Run(st);
            Func<string, Finding> find = s => a.Findings.FirstOrDefault(f => f.Title.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0);
            var gc = find("Two or more gameconfig.xml files are active");
            Check("two or more gameconfig.xml → critical FFFFFFFF warning", gc != null && gc.Sev == Severity.Critical);
            Check("…offers a merge", gc != null && gc.Actions.Any(x => x.Kind == "mergeXml"));
            Check("lighting/weather mix found", find("Lighting/weather config is a mix") != null);
            Check("same plugin in two folders found", find("installed twice, in different versions") != null);
            Check("weapons.meta offered for merging", find("\"weapons.meta\" is replaced by") != null);
            Check("timecycles not offered for merging", find("\"w_rain.xml\" is replaced by") == null);
            Check("missing manifest flagged as important", find("\"Outfit Pack\": 1 important file") != null);
            var outfit = st.Mods.First(m => m.Folder == "OutfitPack");
            string why; var opt = a.StatsOf(outfit).MissingEntries.FirstOrDefault(e => Util.NormRel(e.FilePath).Contains("Options"));
            Check("removed option folder counts as harmless", opt != null && Doctor.MissingRisk(st.LmlDir, outfit, a.StatsOf(outfit), opt, out why) == 0);
            Check("texture bytes counted", a.StatsOf(outfit).TextureBytes == 300000, a.StatsOf(outfit).TextureBytes.ToString());

            Console.WriteLine("Script plugins");
            Check("32-bit plugin flagged", find("OldMenu.asi is a 32-bit plugin") != null);
            Check("missing ScriptHook export flagged", find("TimeTweaks.asi needs a newer ScriptHookRDR2") != null);
            Check("missing DLL flagged", find("NeedsLib.asi can't load: it needs FancyLib.dll") != null);
            Check(".NET script without ScriptHookRDR2DotNet flagged", find("need ScriptHookRDR2DotNet") != null);
            var tod = find("control the time of day");
            Check("three scripts controlling the clock found", tod != null && tod.Title.StartsWith("3 scripts"), tod != null ? tod.Title : null);
            Check("…with the INI switch offered", tod != null && tod.Actions.Any(x => x.Kind == "iniSet" && x.Other.Contains("SyncTimeWithPC") && x.Other.EndsWith("\tfalse")));
            Check("a plugin installed twice isn't counted against itself", find("both control the camera") == null);
            var f5 = find("F5 is a hotkey in 2 mods");
            Check("same hotkey in two scripts (F5 and 0x74)", f5 != null && f5.Actions.Count(x => x.Kind == "keyChange") == 2, f5 != null ? f5.Title : string.Join(" | ", a.Findings.Where(x => x.Title.Contains("hotkey")).Select(x => x.Title)));
            var ws = a.Scripts.First(x => x.Name == "WeatherSync.asi");
            Check("natives read from the binary", ws.Natives.ContainsKey("weather") && ws.Natives["weather"].Contains("SET_WEATHER_TYPE") && ws.Is64);
            var kb = AsiScan.Bindings(a.Scripts.First(x => x.RelPath == "PlayerTweaks.asi"));
            Check("Ctrl+F5 isn't F5", kb.Any(b => b.Key == "FovKey" && b.Mods == 1 && b.Vk == 0x74));
            string ini = Path.Combine(game, "PlayerTweaks.ini");
            var tk = kb.First(b => b.Key == "ToggleKey");
            Check("change a hotkey keeps the INI's format", AsiScan.SetIniValue(ini, tk.Line, "ToggleKey", VKeys.Format(0x77, tk.Value), Path.Combine(game, "SageData")) == null && File.ReadAllText(ini).Contains("ToggleKey=0x77"));
            Check("…and refuses a stale line", AsiScan.SetIniValue(ini, 0, "ToggleKey", "F9", Path.Combine(game, "SageData")) != null);
            string wsi = Path.Combine(game, "scripts", "WeatherSync.ini");
            var sw = AsiScan.FeatureSwitches(ws, "time").First();
            Check("switch a feature off, keeping the comment", AsiScan.SetIniValue(wsi, sw.Line, sw.Key, sw.Off, Path.Combine(game, "SageData")) == null && File.ReadAllText(wsi).Contains("SyncTimeWithPC=false ; follow the PC clock"));
            Check("INI backups kept", Directory.GetFiles(Path.Combine(game, "SageData", "ini-backups"), "*.ini", SearchOption.AllDirectories).Length == 2);
            Check("key names", VKeys.Format(0x77, "VK_F5") == "VK_F8" && VKeys.Format(0x77, "116") == "119" && VKeys.Format(0x62, "f5") == "NUMPAD2" && VKeys.Format(0x77, "F5") == "F8");

            Console.WriteLine("Community tips (#SAGE-TIP#)");
            {
                var tm = new List<ModEntry> { new ModEntry { Folder = "Weather Pack B", Name = "Weather Pack B" }, new ModEntry { Folder = "Lighting Pack A", Name = "Lighting Pack A" }, new ModEntry { Folder = "Perf Booster", Name = "Perf Booster" } };
                var posts = new List<ForumPost>
                {
                    new ForumPost { Author = "Arthur", Text = "Great tool! #SAGE-TIP# Weather Pack B must be below Lighting Pack A, see https://example.com/guide. Thanks" },
                    new ForumPost { Author = "Sadie", Text = "#sage tip# Perf Booster needs the latest ScriptHook to work well" },
                    new ForumPost { Author = "Dutch", Text = "no tags here, just a plan" },
                    new ForumPost { Author = "John", Text = "#SAGE-TIP# ok" },
                };
                var tp = MainForm.ParseTips(posts, new Miner(tm));
                Check("two tips found (tag variants, too-short one skipped)", tp.Count == 2, string.Join(" | ", tp.Select(x => x.Text)));
                var t1 = tp.FirstOrDefault(x => x.Author == "Arthur");
                Check("tip names two mods and their order, keeps its link", t1 != null && t1.Mod == "Weather Pack B" && t1.Other == "Lighting Pack A" && t1.Kind == "below" && t1.Links.Contains("https://example.com/guide"), t1 == null ? "" : t1.Mod + "/" + t1.Other + "/" + t1.Kind + "/" + string.Join(",", t1.Links));
                var t2 = tp.FirstOrDefault(x => x.Author == "Sadie");
                Check("a plain tip about one mod", t2 != null && t2.Mod == "Perf Booster" && t2.Kind == "tip");
                var tv = MainForm.ParseTips(new[]
                {
                    new ForumPost { Author = "Micah", Text = "#SAGE-TIP# always back up your saves before modding" },
                    new ForumPost { Author = "Bill", Text = "#SAGE-TIP# lower the grass draw distance with https://www.nexusmods.com/reddeadredemption2/mods/999 for fps" },
                    new ForumPost { Author = "Hosea", Text = "#SAGE-TIP# put this one [https://www.nexusmods.com/reddeadredemption2/mods/12] below Lighting Pack A" },
                }, new Miner(tm), l => l.Contains("/mods/12") ? "Weather Pack B" : null);
                Check("a tip that points at no mod (no mod link, no known mod) is skipped", !tv.Any(x => x.Author == "Micah"));
                Check("a tip with a link to a mod's page counts, even for a mod you don't have", tv.Any(x => x.Author == "Bill" && x.Mod == null));
                var th = tv.FirstOrDefault(x => x.Author == "Hosea");
                Check("a mod link is matched to your mod; with a named mod it becomes an order rule", th != null && th.Mod == "Lighting Pack A" && th.Other == "Weather Pack B" || th != null && th.Mod == "Weather Pack B" && th.Other == "Lighting Pack A", th == null ? "" : th.Mod + "/" + th.Other + "/" + th.Kind);
                Check("mod links: Nexus, GitHub, rdr2mods yes; a random page no", MainForm.IsModLink("https://www.nexusmods.com/reddeadredemption2/mods/1") && MainForm.IsModLink("https://github.com/a/b") && MainForm.IsModLink("https://www.rdr2mods.com/downloads/rdr2/x/") && !MainForm.IsModLink("https://example.com/guide"));
                string issues = "[{\"title\":\"#SAGE-TIP# Weather Pack B below Lighting Pack A\",\"body\":\"### Mod link\\n\\nhttps://www.nexusmods.com/reddeadredemption2/mods/12\\n\\n### Other mod link (if the advice is about two mods)\\n\\n_No response_\\n\\n### Advice\\n\\nOtherwise the sky flickers\",\"user\":{\"login\":\"kieran\"}}," +
                    "{\"title\":\"Crash on start\",\"body\":\"help\",\"user\":{\"login\":\"x\"}},{\"title\":\"#SAGE-TIP# a PR\",\"body\":\"\",\"pull_request\":{},\"user\":{\"login\":\"y\"}}]";
                string comments = "[{\"body\":\"Agreed. #SAGE-TIP# Perf Booster needs ScriptHook 1.0.1491\",\"user\":{\"login\":\"sean\"}}]";
                var gp = TextTools.GitHubPosts(issues, comments);
                Check("GitHub: tip issues and comments read; other issues and pull requests left out", gp.Count == 2 && gp[0].Author == "kieran (GitHub)" && gp[0].Text.Contains("mods/12") && !gp[0].Text.Contains("No response") && !gp[0].Text.Contains("###"), string.Join(" | ", gp.Select(x => x.Author + ": " + x.Text)));
                var gt = MainForm.ParseTips(gp, new Miner(tm));
                Check("GitHub tips parse like Nexus posts", gt.Count == 2 && gt.Any(x => x.Mod == "Weather Pack B" && x.Other == "Lighting Pack A" && x.Kind == "below") && gt.Any(x => x.Mod == "Perf Booster"), string.Join(" | ", gt.Select(x => x.Mod + "/" + x.Other + "/" + x.Kind)));
                bool isHtml;
                var pp = MainForm.PostsFromPaste("<html><body><ol><li class=\"comment\"><span class=\"comment-name\">Arthur</span><div>#SAGE-TIP# Weather Pack B must be below Lighting Pack A, see the guide</div></li><li class=\"comment\"><span class=\"comment-name\">Dutch</span><div>I have a plan, just need more money</div></li></ol></body></html>", out isHtml);
                Check("pasted page source / saved page: split into posts, only tip posts kept, authors kept", isHtml && pp.Count == 1 && pp[0].Author == "Arthur" && MainForm.ParseTips(pp, new Miner(tm)).Count == 1, string.Join(" | ", pp.Select(x => x.Author + ": " + x.Text)));
            }

            Console.WriteLine("Sage Watcher");
            {
                string wd = Path.Combine(Path.GetTempPath(), "sage_watch_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(wd); File.WriteAllText(Path.Combine(wd, "RDR2.exe"), "");
                Check("needs ScriptHookRDR2 to install", Watcher.Install(wd) != null && !Watcher.Installed(wd));
                File.WriteAllText(Path.Combine(wd, "ScriptHookRDR2.dll"), "");
                Check("installs the embedded 64-bit plugin", Watcher.Install(wd) == null && Watcher.Installed(wd) && new FileInfo(Watcher.AsiPath(wd)).Length > 10000);
                var sfw = AsiScan.Get(Watcher.AsiPath(wd), wd);
                Check("the Watcher is a valid 64-bit ScriptHook script that imports ScriptHook's real (C++) names", sfw.Valid && sfw.Is64 && sfw.Imports.Any(i => i.Dll.Equals("ScriptHookRDR2.dll", StringComparison.OrdinalIgnoreCase) && i.Names.Any(n => n.StartsWith("?scriptRegister@@"))), sfw.Error);
                string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                File.WriteAllText(Watcher.LogPath(wd),
                    "[" + now + "] SESSION start sage=0.2 build=x watcher=1 ram=10MB\r\n" +
                    "[" + now + "] STATE fps=58.5 worst=120ms frames=1700 pos=1.0,2.0,3.0 clock=10:15 weather=0x12345678 onfoot health=100 ram=6000MB commit=9000MB sysfree=800MB load=91%\r\n" +
                    "[" + now + "] EXC 0xC0000005 access violation at BadMod.asi+0x0012AB reading 0x000000000000 (first chance — the game may handle it)\r\n" +
                    "[" + now + "] CRASH 0xC0000005 access violation at BadMod.asi+0x0012AB reading 0x000000000010\r\n" +
                    "[" + now + "] SESSION start sage=0.2 build=x watcher=1\r\n" +
                    "[" + now + "] STATE fps=60.0 worst=40ms frames=1800 pos=1.0,2.0,3.0 clock=11:00 weather=0x1 onfoot health=100 ram=6000MB commit=9000MB sysfree=4000MB load=50%\r\n" +
                    "[" + now + "] EXIT after 600 s\r\n");
                var ss = Watcher.Read(wd);
                Check("log read into sessions (crash, clean exit, fps, memory)", ss.Count == 2 && ss[0].Crashed && Watcher.ModuleOf(ss[0].Crashes[0]) == "BadMod.asi" && ss[1].Exited && ss[0].MinSysFreeMb == 800 && Math.Abs(ss[1].Fps[0] - 60) < 0.01);
                var wa = new Analysis { Store = new LmlStore(wd) };
                DoctorWatcher.Check(wa);
                Check("Doctor: a crash inside a plugin is critical, with a turn-off fix", wa.Findings.Any(f => f.Sev == Severity.Critical && f.Title.Contains("BadMod.asi") && f.Actions.Any(x => x.Kind == "pluginOff")), string.Join(" | ", wa.Findings.Select(f => f.Title)));
                Check("Doctor: says the Watcher is on", wa.Findings.Any(f => f.Title == "Sage Watcher is on"));
                Watcher.WriteIni(wd, "fade", 0, true);
                var wini = File.ReadAllBytes(Watcher.IniPath(wd)); var wtxt = Encoding.ASCII.GetString(wini);
                Check("overlay INI: plain ASCII the plugin can read, mode, fade at least 1 s, corner", wini.All(b => b < 128) && wtxt.Contains("[Overlay]") && wtxt.Contains("Mode=fade") && wtxt.Contains("FadeSeconds=1") && wtxt.Contains("Corner=top-right"), wtxt);
                Check("overlay modes the plugin knows (full is the default)", Watcher.Modes[0] == "full" && Watcher.Modes.Length == Watcher.ModeNames.Length);
                Check("turns off again", Watcher.Remove(wd) == null && !Watcher.Installed(wd));
                Check("turning off removes the overlay INI too", !File.Exists(Watcher.IniPath(wd)));
                try { Directory.Delete(wd, true); } catch { }
            }

            Console.WriteLine("Keys (every format mods use)");
            {
                string kd = Path.Combine(Path.GetTempPath(), "sage_keys_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(Path.Combine(kd, "RedLua"));
                File.WriteAllText(Path.Combine(kd, "RDR2.exe"), "");
                File.WriteAllText(Path.Combine(kd, "Alpha.ini"), "[General]\r\nAcceptControl=0x760A9C6F\r\nAcceptKey=G\r\nMenuKey=0x76\r\nXKey = 88 \r\nScrubKeys=E,R,Space\r\nRoomKey=0x64BFAACE\r\nRoomKey=\r\nWatchKey = Mouse4\r\nPadControl=0xD51B784F\r\nPromptKey=CUT_FREE\r\nClimbKey=INPUT_JUMP\r\nSkipKey=-1\r\nWatchButton = DpadDown\r\nFlipButton = INSERT\r\nENABLE_CUSTOM_KEYS=0\r\nWhiskey = 3\r\nHumpButton=1\r\n[CUSTOM]   # see https://example.com]\r\nDISABLE_KEY_2=16   # shift\r\n");
                File.WriteAllBytes(Path.Combine(kd, "Beta.ini"), System.Text.Encoding.GetEncoding(1252).GetBytes("; Configuração — não mexa\r\n[Hotkeys]\r\nToggleKey=F7 ; abre o menú\r\nKeyboardMenuKey = NUMPAD/\r\n"));
                File.WriteAllText(Path.Combine(kd, "ScriptHookConfig.ini"), "[Open Key]\nHold Key = 16\nPress Key = 45\n");
                File.WriteAllText(Path.Combine(kd, "RedLua", "Settings.json"), "{\n    \"menu_hotkey\": 118,\n    \"autorun\": true\n}");
                File.WriteAllText(Path.Combine(kd, "Gamma.ini"), "[Defenestration]\r\n; (Hold one of these buttons and press X)\r\nWindowThrowFront = 87\r\nWindowThrowLeft  = 65\r\n\r\n[GrappleReversals]\r\nMash        = 8\r\n[KickNPCs]\r\n; (You can set other kick inputs to -1 … For example you can enter INPUT_INTERACT_LOCKON_ANIMAL instead of 71.)\r\nKickToChest = 38\r\nKick1NoRagdoll = 71\r\n; (the camera: how far it turns, hold the key for longer)\r\nEyesFov=55\r\n; Go to this site to see key numbers: \"https://docstore.mik.ua/orelly/webprog/DHTML_javascript/0596004672_jvdhtmlckbk-app-b.html\"\r\n");
                File.WriteAllText(Path.Combine(kd, "Delta.ini"), "; keys are DirectInput scan codes (DIK_)\r\n[Keys]\r\nMenuKey = 59\r\nToggleKey = DIK_F2\r\n");
                File.WriteAllText(Path.Combine(kd, "Epsilon.ini"), "[BrawlingStyleSwitcher]\r\n; (When enabled it gives a random brawling style to your current melee target.)\r\nRandomAIBrawlingStyle = 1 \r\nPlayer                = 112\r\nPlayer_Winter1        = 113\r\nBruiser               = 114\r\nMicah_Finale          = 118\r\n\r\n[Camera]\r\nDistance = 112\r\nShake = 113\r\n\r\n[Odd]\r\nA = 115\r\nB = 116\r\n");
                var kb2 = KeyScan.Scan(kd, new List<PluginInfo>());
                Func<string, string, ModBinding> kf = (fn, name) => kb2.FirstOrDefault(x => x.File != null && Path.GetFileName(x.File) == fn && x.Name == name);
                Check("game action by hash (0x760A9C6F = INTERACT_OPTION1)", kf("Alpha.ini", "AcceptControl") != null && kf("Alpha.ini", "AcceptControl").Action != null && kf("Alpha.ini", "AcceptControl").Action.Name == "INPUT_INTERACT_OPTION1");
                Check("letter, hex, decimal, mouse name", kf("Alpha.ini", "AcceptKey").Vk == 'G' && kf("Alpha.ini", "MenuKey").Vk == 0x76 && kf("Alpha.ini", "XKey").Vk == 88 && kf("Alpha.ini", "WatchKey").Vk == 5);
                Check("a key list gives one binding per key", kb2.Count(x => x.Name == "ScrubKeys") == 3 && kb2.Any(x => x.Name == "ScrubKeys" && x.Vk == 0x20));
                Check("hashes that aren't controls are skipped (RoomKey)", !kb2.Any(x => x.Name == "RoomKey"));
                Check("action names with and without INPUT_", kf("Alpha.ini", "PromptKey").Action.Name == "INPUT_CUT_FREE" && kf("Alpha.ini", "ClimbKey").Action.Name == "INPUT_JUMP");
                Check("pad settings and buttons", kf("Alpha.ini", "PadControl").PadOnly && kf("Alpha.ini", "WatchButton").Kind == BindKind.Controller && kf("Alpha.ini", "FlipButton").Vk == 0x2D);
                Check("unset (-1) and switches/words that aren't keys", kf("Alpha.ini", "SkipKey").Kind == BindKind.Unset && kf("Alpha.ini", "ENABLE_CUSTOM_KEYS") == null && kf("Alpha.ini", "Whiskey") == null && kf("Alpha.ini", "HumpButton") == null);
                Check("section name with a comment, key with a comment", kf("Alpha.ini", "DISABLE_KEY_2") != null && kf("Alpha.ini", "DISABLE_KEY_2").Section == "CUSTOM" && kf("Alpha.ini", "DISABLE_KEY_2").Vk == 0x10);
                var shk = kf("ScriptHookConfig.ini", "Press Key");
                Check("ScriptHook's Hold Key + Press Key = Shift+Insert", shk != null && shk.Vk == 0x2D && shk.AllMods == 2 && shk.Owner == "ScriptHookRDR2");
                Check("JSON hotkey (RedLua menu_hotkey 118 = F7)", kb2.Any(x => x.Owner == "RedLua" && x.Vk == 0x76));
                Check("ANSI file read (NUMPAD/)", kf("Beta.ini", "KeyboardMenuKey") != null && kf("Beta.ini", "KeyboardMenuKey").Vk == 0x6F);
                Check("numbers under a comment about keys are key codes (JavaScript table file)", kf("Gamma.ini", "WindowThrowFront") != null && kf("Gamma.ini", "WindowThrowFront").Vk == 'W' && kf("Gamma.ini", "WindowThrowFront").Codec == KeyCodec.JavaScript && kf("Gamma.ini", "KickToChest") != null && kf("Gamma.ini", "KickToChest").Vk == 0x26 && kf("Gamma.ini", "Kick1NoRagdoll").Vk == 'G');
                Check("…but not counts or camera values", kf("Gamma.ini", "Mash") == null && kf("Gamma.ini", "EyesFov") == null);
                Check("a run of settings set to F-key codes is a set of hotkeys (EnhancedBrawling's style switcher: F1, F2, F3, F7)", kf("Epsilon.ini", "Player") != null && kf("Epsilon.ini", "Player").Vk == 0x70 && kf("Epsilon.ini", "Player_Winter1").Vk == 0x71 && kf("Epsilon.ini", "Bruiser").Vk == 0x72 && kf("Epsilon.ini", "Micah_Finale").Vk == 0x76 && kf("Epsilon.ini", "RandomAIBrawlingStyle") == null, string.Join(", ", kb2.Where(x => x.File != null && x.File.EndsWith("Epsilon.ini")).Select(x => x.Name + "=" + x.Vk)));
                Check("…but not two stray numbers, or distance values", kf("Epsilon.ini", "Distance") == null && kf("Epsilon.ini", "A") == null);
                var dk = kf("Delta.ini", "MenuKey");
                Check("DirectInput scan codes (59 = F1) and DIK_ names", dk != null && dk.Vk == 0x70 && dk.Codec == KeyCodec.DirectInput && kf("Delta.ini", "ToggleKey") != null && kf("Delta.ini", "ToggleKey").Vk == 0x71 && KeyScan.FormatKey(dk, 0x71, 0) == "60" && KeyScan.FormatKey(kf("Delta.ini", "ToggleKey"), 0x72, 0) == "DIK_F3", dk == null ? "" : dk.Vk + " " + KeyScan.FormatKey(dk, 0x71, 0) + " " + KeyScan.FormatKey(kf("Delta.ini", "ToggleKey"), 0x72, 0));
                var conf = KeyScan.Conflicts(kb2, 0);
                Check("F7 clash between three mods found", conf.Any(c => c.BetweenMods && c.Vk == 0x76 && c.Bindings.Count >= 3));
                Check("a key mirroring the mod's own game action isn't a game clash", !conf.Any(c => !c.BetweenMods && c.Vk == 'G' && c.Bindings.Any(x => x.Owner == "Alpha")));
                var bt = kf("Beta.ini", "ToggleKey");
                string before = System.Text.Encoding.GetEncoding(1252).GetString(File.ReadAllBytes(bt.File));
                Check("rewrite one value byte-exact (ANSI comment kept)", KeyScan.Rewrite(bt, KeyScan.FormatKey(bt, 0x78, 0), kd) == null &&
                    System.Text.Encoding.GetEncoding(1252).GetString(File.ReadAllBytes(bt.File)) == before.Replace("ToggleKey=F7", "ToggleKey=F9"));
                Check("…and refuses after the file changed", KeyScan.Rewrite(bt, "F10", kd) != null);
                var hx = kf("Alpha.ini", "MenuKey");
                Check("new key written in the old style (hex) and wheel refused there", KeyScan.FormatKey(hx, 0x77, 0) == "0x77" && KeyScan.FormatKey(hx, 0x100, 0) == null && KeyScan.FormatKey(kf("Alpha.ini", "XKey"), 0x41, 0) == "65");
                var ac = kf("Alpha.ini", "AcceptControl");
                Check("game action written back as a hash", KeyScan.FormatAction(ac, GameControls.ByName("INPUT_JUMP")) == "0xD9D0E1C0");
                Check("every game control hash is right (joaat of its name)", GameControls.All.Count > 600 && GameControls.All.All(g => Joaat(g.Name.ToLowerInvariant()) == g.Hash));
                try { Directory.Delete(kd, true); } catch { }
            }

            Console.WriteLine("Skins and hoot");
            bool skinsOk = true;
            foreach (var k in Theme.Skins) { Theme.SetSkin(k.Name); skinsOk &= Theme.SkinName == k.Name && Theme.UiFont != null && Theme.Sev.Length == 5; }
            var b0 = Theme.Snapshot(); Theme.SetSkin("Underground"); var b1 = Theme.Snapshot(); Theme.SetSkin(Theme.Skins[0].Name);
            Check("every skin loads; names select by prefix", skinsOk && ((Color)b1["Text"]).ToArgb() != ((Color)b0["Text"]).ToArgb());
            foreach (var call in Hoot.Natural.Concat(Hoot.Funny))
            {
                var wv = Hoot.Wav("", 5, call, 0.3);
                short mx = 0; for (int i = 44; i + 1 < wv.Length; i += 2) mx = (short)Math.Max(mx, Math.Abs((int)BitConverter.ToInt16(wv, i)));
                if (!(wv.Length > 22050 && mx > 5000 && mx < 32767 * 0.3)) Check("owl call " + call + " at 30 %", false, "peak " + mx);
            }
            Check("every owl call renders, at 30 % volume", true);
            foreach (var fl in new[] { "", "western", "hack" })
            {
                var wav = Hoot.Wav(fl, 3);
                Check("hoot (" + (fl.Length == 0 ? "plain" : fl) + ") is a 1-5 s 16-bit WAV", System.Text.Encoding.ASCII.GetString(wav, 0, 4) == "RIFF" && wav.Length > 22050 * 2 && wav.Length < 22050 * 2 * 5 + 44);
            }

            Console.WriteLine("Merge");
            var pb = st.Mods.First(m => m.Folder == "PerfBooster"); var bc = st.Mods.First(m => m.Folder == "BigContent");
            var r = XmlMerge.Merge(new List<MergeSource> { new MergeSource { Mod = bc, File = Path.Combine(st.LmlDir, "BigContent", "gameconfig.xml") }, new MergeSource { Mod = pb, File = Path.Combine(st.LmlDir, "PerfBooster", "gameconfig.xml") } }, true);
            Func<string, string> pool = n => r.Doc.Descendants("Item").Where(i => (string)i.Element("PoolName") == n).Select(i => (string)i.Element("PoolSize").Attribute("value")).FirstOrDefault();
            Check("gameconfig: larger pool kept (AnimatedBuilding 50)", pool("AnimatedBuilding") == "50", pool("AnimatedBuilding"));
            Check("gameconfig: winner's larger pool kept (Building 6000)", pool("Building") == "6000", pool("Building"));
            Check("gameconfig: pools from both kept", pool("ScenarioPoint") == "9000" && pool("CWeaponComponentInfo") == "2000");
            var wt = st.Mods.First(m => m.Folder == "WeaponTweaks");
            var r2 = XmlMerge.Merge(new List<MergeSource> { new MergeSource { Mod = wt, File = Path.Combine(st.LmlDir, "WeaponTweaks", "weapons.meta") }, new MergeSource { Mod = bc, File = Path.Combine(st.LmlDir, "BigContent", "weapons.meta") } }, false);
            var names = r2.Doc.Descendants("Name").Select(x => x.Value).ToList();
            Check("weapons.meta: items from both", names.Contains("WEAPON_BOW") && names.Contains("WEAPON_RIFLE_SPRINGFIELD") && names.Count == 3, string.Join(",", names));
            var dmg = r2.Doc.Descendants("Item").First(i => (string)i.Element("Name") == "WEAPON_REVOLVER_CATTLEMAN").Element("Damage").Attribute("value").Value;
            Check("weapons.meta: load-order winner's value kept", dmg == "45", dmg);
            var gsrc = new List<MergeSource> { new MergeSource { Mod = bc, File = Path.Combine(st.LmlDir, "BigContent", "gameconfig.xml") }, new MergeSource { Mod = pb, File = Path.Combine(st.LmlDir, "PerfBooster", "gameconfig.xml") } };
            var plan = XmlMerge.DefaultPlan("update:/common/data/gameconfig.xml", gsrc);
            plan.Strategy = MergeStrategy.Smaller;
            var rs = XmlMerge.Merge(gsrc, plan);
            Func<MergeResult, string, string> poolOf = (rr, n) => rr.Doc.Descendants("Item").Where(i => (string)i.Element("PoolName") == n).Select(i => (string)i.Element("PoolSize").Attribute("value")).FirstOrDefault();
            Check("merge: smaller-number strategy", poolOf(rs, "AnimatedBuilding") != "50" && rs.Choices.Count > 0, poolOf(rs, "AnimatedBuilding"));
            var bld = rs.Choices.First(c => !c.IsAddition && c.Where.Contains("Building") && !c.Where.Contains("Animated"));
            var add = rs.Choices.FirstOrDefault(c => c.IsAddition);
            plan.Overrides.Add(new MergeOverride { Id = bld.Id, Custom = "7777" });
            if (add != null) plan.Overrides.Add(new MergeOverride { Id = add.Id, Exclude = true });
            var ro = XmlMerge.Merge(gsrc, plan);
            Check("merge: a custom value for one decision", poolOf(ro, "Building") == "7777" && ro.Choices.First(c => c.Id == bld.Id).Overridden, poolOf(ro, "Building"));
            Check("merge: an added entry left out", add != null && ro.Excluded == 1 && ro.Choices.First(c => c.Id == add.Id).Pick == -1);
            Check("merge: each option shows its mod's line", bld.Options.All(o => o.LineNo > 0 && o.Line.Contains("value=")), string.Join(" | ", bld.Options.Select(o => o.LineNo + ":" + o.Line)));
            string mfold = XmlMerge.WriteMod(st.LmlDir, null, new List<XmlMerge.MergedFile> { new XmlMerge.MergedFile { GamePath = "update:/common/data/gameconfig.xml", Doc = ro.Doc, Sources = gsrc, Plan = plan, Result = ro } });
            string md = Path.Combine(st.LmlDir, mfold);
            var lp = XmlMerge.LoadPlan(st.LmlDir, "update:/common/data/gameconfig.xml");
            Check("merged folder: files\\, sources\\, merge.json, report, readme", File.Exists(Path.Combine(md, "files", "update", "common", "data", "gameconfig.xml")) && Directory.GetFiles(Path.Combine(md, "sources"), "*.xml", SearchOption.AllDirectories).Length == 2 &&
                File.ReadAllText(Path.Combine(md, "merge_report.txt")).Contains("7777") && File.Exists(Path.Combine(md, "readme_sage.txt")));
            Check("merge.json reloads your picks", lp != null && lp.Strategy == MergeStrategy.Smaller && lp.Overrides.Any(o => o.Custom == "7777"));
            Directory.Delete(md, true);
            string folder = XmlMerge.WriteMod(st.LmlDir, "update:/common/data/gameconfig.xml", r.Doc, new[] { "a", "b" });
            var st2 = new LmlStore(game); st2.Load();
            Check("merged mod is picked up as a new mod at the bottom", st2.Mods.Last().Folder == folder && st2.Mods.Last().Info != null && st2.Mods.Last().Info.Entries.Count == 1);
            Directory.Delete(Path.Combine(st.LmlDir, folder), true);

            Console.WriteLine("Shared rules and sorting");
            var sh = SharedRules.Load(Path.GetTempPath(), null, false);
            Check("built-in shared rules load", sh.Doc != null && sh.RuleCount > 0, sh.Origin);
            var rules = SharedRules.Rules(sh.Doc, st.Mods, m => { var i = Util.NexusModId(m.Info != null ? m.Info.Link : null); return i.HasValue ? new[] { i.Value } : new int[0]; });
            var gsAfterCi = rules.FirstOrDefault(x => x.Kind == RuleKind.After && x.Mod == "GunslingerImprovements" && x.Other == "CatalogueImprovements");
            Check("shared rule matched to installed mods", gsAfterCi != null);
            Check("…and is broken by the fixture's order", gsAfterCi != null && Advisor.Satisfied(gsAfterCi, st.Mods) == false);
            var all = rules.Concat(Advisor.BuiltinRules(a)).ToList();
            var res = Advisor.Reorder(st.Mods, all);
            Check("sorting satisfies every order rule", all.Where(x => x.Kind == RuleKind.After).All(x => Advisor.Satisfied(x, res.Order) != false));
            Check("patch moved below its base", res.Order.FindIndex(m => m.Folder == "WeatherBPatch") > res.Order.FindIndex(m => m.Folder == "LightingA"));

            Console.WriteLine("Categories and culprit finder");
            var cats = Categories.Compute(a);
            Check("weather pack is Visuals", cats[st.Mods.First(m => m.Folder == "WeatherB")].Primary == "Visuals");
            Check("weapon mod is Weapons", cats[wt].Member.Contains("Weapons"));
            var half = Bisect.PickHalf(st.Mods.Select(m => m.Folder).ToList(), (x, y) => Doctor.IsPatchFor(st.Mods.First(m => m.Folder == x), st.Mods.First(m => m.Folder == y)));
            Check("half split keeps a patch with its base", half.Contains("WeatherBPatch") == half.Contains("LightingA"));
            Check("half split is a real split", half.Count > 0 && half.Count < st.Mods.Count);

            Console.WriteLine("Plugins");
            var pl = Plugins.Scan(game);
            Check("finds 8 plugins (vfs.asi locked)", pl.Count == 8 && pl.Count(p => p.Core) == 1, pl.Count.ToString());
            var pt = pl.First(p => p.RelPath == "PlayerTweaks.asi");
            Check("turn off moves to holding folder", Plugins.SetEnabled(game, pt, false) == null && File.Exists(Path.Combine(game, Plugins.HoldDir, "PlayerTweaks.asi")) && !File.Exists(Path.Combine(game, "PlayerTweaks.asi")));
            Check("scan shows it off", Plugins.Scan(game).Any(p => p.RelPath == "PlayerTweaks.asi" && !p.Enabled));
            var back = Plugins.Scan(game).First(p => p.RelPath == "PlayerTweaks.asi" && !p.Enabled);
            Check("turn on puts it back", Plugins.SetEnabled(game, back, true) == null && File.Exists(Path.Combine(game, "PlayerTweaks.asi")));
            Check("vfs.asi can't be turned off", Plugins.SetEnabled(game, pl.First(p => p.Core), false) != null);

            string legacy = Path.Combine(game, Plugins.LegacyHoldDir); Directory.CreateDirectory(legacy);
            File.Copy(Path.Combine(game, "OldMenu.asi"), Path.Combine(legacy, "LegacyOff.asi"));
            var lg = Plugins.Scan(game).FirstOrDefault(p => p.RelPath == "LegacyOff.asi");
            Check("plugins turned off by older builds are still listed", lg != null && !lg.Enabled);
            Check("…and can be turned back on", lg != null && Plugins.SetEnabled(game, lg, true) == null && File.Exists(Path.Combine(game, "LegacyOff.asi")));

            var src0 = File.ReadAllBytes(Path.Combine(game, "scripts", "WeatherSync.asi")); var rnd = new Random(5); var sw0 = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < 500; k++) { var bb = (byte[])src0.Clone(); for (int i = 0; i < 40; i++) bb[rnd.Next(64, Math.Min(bb.Length, 1024))] = (byte)rnd.Next(256); Pe.Parse(bb, new ScriptFile()); }
            Check("damaged or packed plugins are read quickly (500 in " + sw0.ElapsedMilliseconds + " ms)", sw0.ElapsedMilliseconds < 5000);

            Console.WriteLine("Data saved by older versions");
            string old = Path.Combine(game, "OldSageData"); Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old, "settings.ini"), "; LML Sage settings\nGameDir=C:\\Games\\RDR2\nSkin=Retro Dark (Windows 7 Classic)\nNexusKey=dpapi:not-valid\nCacheHours=abc\nUnknownKey=1\n");
            var os = Settings.Load(old);
            Check("0.1 settings load (bad values ignored)", os.Skin == "Retro Dark (Windows 7 Classic)" && os.OwlSound && os.SharedRules);
            File.WriteAllText(Path.Combine(old, "memory.xml"), "<SageMemory><Mod folder=\"A\"><Url>https://www.nexusmods.com/reddeadredemption2/mods/1</Url></Mod><Mod");
            Check("damaged memory.xml doesn't stop start-up", SageMemory.Load(Path.Combine(old, "memory.xml")) != null);
            File.WriteAllText(Path.Combine(old, "bisect.txt"), "round\tx\nS\tA\nT\nnonsense\n");
            File.WriteAllText(Path.Combine(old, "knowngood.txt"), "when\tnot a date\nM\tA\nW\tR|x\n");
            Check("old/damaged culprit-finder and known-good files load", Bisect.Load(Path.Combine(old, "bisect.txt")) != null && KnownGood.Load(Path.Combine(old, "knowngood.txt")) != null);
            File.WriteAllBytes(Path.Combine(old, "updates.txt"), new byte[] { 0xFF, 0xFE, 0, 0, 1, 2 });
            DateTime? uw; int un; Check("damaged updates list is ignored", Updates.Load(Path.Combine(old, "updates.txt"), out uw, out un) != null);

            Console.WriteLine("Sharing, updates, known good");
            var setup = SetupShare.Build(a, m => m.Info != null ? m.Info.Link : "", m => cats[m].Primary, pl, "1.0.1491.50");
            string file = Path.Combine(game, "test" + SetupShare.Extension);
            SetupShare.Export(file, setup, "<html>" + game + "</html>", game);
            var loaded = SetupShare.Load(file);
            Check("setup export round-trips", loaded.Mods.Count == 9 && loaded.Game == "1.0.1491.50");
            var mine = st.Mods.Where(m => m.Folder != "WeaponTweaks").ToList(); mine.Reverse();
            var cmp = SetupShare.Compare(loaded, mine, m => "", pl, "1.0.1491.50");
            Check("compare: missing mod and order differences", cmp.OnlyTheirs.Count == 1 && cmp.OrderDiffs.Count > 0);
            var adopted = SetupShare.AdoptOrder(loaded, mine, m => "");
            Check("adopt order follows theirs", adopted.Select(m => m.Folder).SequenceEqual(st.Mods.Where(m => m.Folder != "WeaponTweaks").Select(m => m.Folder)));
            using (var z = System.IO.Compression.ZipFile.OpenRead(file))
            using (var rd = new StreamReader(z.GetEntry("report.html").Open()))
                Check("export hides the game path", !rd.ReadToEnd().Contains(game));
            Check("version compare", Updates.IsNewer("1.10", "1.9") && !Updates.IsNewer("1.0", "1.0.0") && Updates.IsNewer("v2.0.1", "2.0") && !Updates.IsNewer("beta", "1.0"));
            var kg = KnownGood.Capture(a, "t");
            wt.Enabled = false; var a2 = Analyzer.Run(st);
            var diff = kg.Compare(a2); wt.Enabled = true;
            Check("known good: disabled mod and winner change seen", diff.Disabled.Count == 1 && diff.WinnerChanges.Count > 0);

            Console.WriteLine("mods.xml and backups");
            var bm = new BackupManager(Path.Combine(game, "SageData"), st);
            bm.BackupModsXml("manual", "test", false);
            var first = st.Mods[0]; st.Mods.RemoveAt(0); st.Mods.Add(first); st.Save(null, null);
            var st3 = new LmlStore(game); st3.Load();
            Check("save keeps the new order", st3.Mods.Last().Folder == first.Folder);
            st.Signature = LmlStore.CommentSafe("Written by Sage test -- with dashes\nChanges: a > b"); st.Save(null, null);
            string mx2 = File.ReadAllText(st.ModsXmlPath);
            var st4 = new LmlStore(game); st4.Load();
            Check("mods.xml signature: a comment that LML's format tolerates", mx2.Contains("<!--") && mx2.Contains("Written by Sage test") && !mx2.Substring(mx2.IndexOf("<!--") + 4, mx2.IndexOf("-->") - mx2.IndexOf("<!--") - 4).Contains("--") && st4.Mods.Count == st.Mods.Count && st4.LoadWarnings.Count == 0, string.Join(";", st4.LoadWarnings));
            st.Signature = null; st.Save(null, null);
            Check("backups listed and verified", bm.List(null).Any(b => b.Kind == "original") && bm.List(null).All(b => BackupManager.IsValidModsXml(File.ReadAllBytes(b.Path)) || b.Path.EndsWith(".zip")));
        }
    }
}
