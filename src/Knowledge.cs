// Knowledge base: what game files mean, so conflicts can be ranked by real-world impact.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LmlSage
{
    public enum Severity { Info = 0, Low = 1, Medium = 2, High = 3, Critical = 4 }

    public class FileClass
    {
        public string Family;        // e.g. "Lighting & colour"
        public bool Graphics;        // affects how the game looks
        public bool Monolithic;      // a whole-file replacement: the loser's edits are lost completely
        public Severity ConflictSeverity;
        public string Why;           // plain-language consequence of a conflict on this file
    }

    public static class Knowledge
    {
        class Rule { public Regex Rx; public FileClass C; }
        static readonly List<Rule> Rules = new List<Rule>();
        static void R(string rx, string fam, bool gfx, bool mono, Severity sev, string why)
        { Rules.Add(new Rule { Rx = new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.Compiled), C = new FileClass { Family = fam, Graphics = gfx, Monolithic = mono, ConflictSeverity = sev, Why = why } }); }

        static Knowledge()
        {
            const string L = "Lighting & colour", W = "Weather & sky", RD = "Render, LOD & water", MEM = "Memory & content manifests",
                P = "Peds & clothing metadata", WP = "Weapons", AN = "Animation", AI = "AI, world & loot", AU = "Audio", UI = "UI & text", TX = "Textures & models";
            R(@"visualsettings\.dat$", L, true, true, Severity.High, "Global lighting/tonemap/TAA/bloom constants. Only one mod's copy is used; it is tuned together with that mod's timecycles, so mixing sources commonly produces flicker, wrong exposure, over-bright/black skies or blurry TAA.");
            R(@"/timecycle/timecycle_mods_\d*\.xml$", L, true, true, Severity.High, "Timecycle modifiers (interiors, regions, effects). The loser's modifier fixes vanish; zones that reference them can flash or change colour when you enter them.");
            R(@"/timecycle/w_[a-z_]+\.xml$", W, true, true, Severity.High, "Per-weather timecycle (sky, fog, light colour for one weather type). Mixed sets make specific weathers look broken while others look fine — the classic 'only sometimes' graphical bug.");
            R(@"/timecycle/", L, true, true, Severity.High, "Timecycle data.");
            R(@"weather(graph|climates)?\.xml$|/levels/rdr3/weather\.xml$", W, true, true, Severity.High, "Weather selection/transition tables. Must match the w_*.xml timecycles from the same pack.");
            R(@"/levels/rdr3/weather/[^/]+\.xml$", "Weather particles", true, true, Severity.Medium, "Rain/snow/thunder particle definitions. Only visible during that weather; independent of the lighting set.");
            R(@"systemsettings\.ymt$", RD, true, true, Severity.Medium, "Graphics menu definitions (adds/hides settings). Only one mod's menu survives.");
            R(@"lodscale|lodsettings|treeinfo\.xml$|terraintessellation\.xml$|grass|mapdatacullboxes|detailfoamsettings|watertune|water\.xml$|vfx(?!weapon)|ptfx|cloudsettings|skyhat|shadow", RD, true, true, Severity.Medium, "Render/LOD/water tuning. The loser's tweaks are lost; usually shows as pop-in, shimmering or water/terrain artefacts.");
            R(@"/textures/ui/|/ui/[^/]+\.ytd$", UI, false, false, Severity.Low, "UI texture dictionary. Only one mod's icons show.");
            R(@"gameconfig\.xml$", MEM, false, true, Severity.Critical, "Pool sizes for the whole game. If the winning copy lacks a pool another mod needs, the game crashes or silently drops entities/weapons/props.");
            R(@"dlclist\.xml$|/content\.xml$|content_[a-z0-9_]+\.xml$", MEM, false, true, Severity.High, "Content/DLC manifest. The loser's added packs or HD-texture entries are not mounted.");
            R(@"\.ymf$", MEM, false, true, Severity.High, "RPF manifest. The loser's asset registrations are dropped (missing/invisible clothing or props).");
            R(@"metapeds[^/]*\.ymt$|/metapeds/assets_[a-z]+\.ymt$|shop_items\.ymt$|catalog_sp\.ymt$|scriptpardata\.ymt$|/data/settings\.ymt$|pedcomponents|outfits", P, false, true, Severity.High, "Ped/clothing database. The loser's outfit/asset definitions vanish: missing textures, invisible items, wrong outfits.");
            R(@"clip_sets|directswap|move_network|\.ycd$|weaponanimations|/anim/", AN, false, true, Severity.Medium, "Animation set table. The loser's animations stop playing.");
            R(@"weapon|pickups\.meta$|quickselect|pbrweaponsurfaces|ammo", WP, false, true, Severity.High, "Weapon data. The loser's weapon/component edits are lost; can crash if pools or components no longer match.");
            R(@"scenario|mech\.meta$|relationships|combatbehaviour|loot_table|compendium|trainconfigs|serendipity|ambient|peddamage|damage", AI, false, true, Severity.Medium, "World/AI data. The loser's behaviour changes are lost.");
            R(@"^audio:", AU, false, false, Severity.Low, "Audio bank. Only one mod's sounds/music play.");
            R(@"/ui/|\.gfx$|\.gxt2$|inputcontexts|/textures/ui/", UI, false, true, Severity.Low, "UI/menu data.");
            R(@"\.(ytd|ydr|ydd|yft|ybn|ymap|ytyp)$", TX, false, false, Severity.Low, "Asset replacement. Purely a choice of which look you get, unless the asset belongs to a matched set (e.g. a .ydd with its own .ytd).");
        }

        static readonly FileClass Default = new FileClass { Family = "Other data", Graphics = false, Monolithic = true, ConflictSeverity = Severity.Medium, Why = "Whole-file replacement; the loser's version is ignored." };

        public static FileClass Classify(string normalizedTarget)
        {
            foreach (var r in Rules) if (r.Rx.IsMatch(normalizedTarget)) return r.C;
            return Default;
        }

        public static bool IsStreamAsset(string fileName)
        {
            return Regex.IsMatch(fileName, @"\.(y[a-z]{2,3}|awc|gfx|mrf|rel|nametable|dat\d*)$", RegexOptions.IgnoreCase);
        }

        /// Data file types that LML merges/adds rather than replaces (duplicates are harmless).
        public static bool IsAdditiveDataFile(string type, string file)
        {
            if (file.EndsWith(".gxt2", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // ---- ASI knowledge ----
        public static readonly string[] AsiLoaderDlls = { "dinput8.dll", "version.dll", "winmm.dll", "dsound.dll", "xinput1_3.dll", "xinput1_4.dll", "d3d11.dll", "wininet.dll", "winhttp.dll" };
        public static readonly string[] ReShadeDlls = { "dxgi.dll", "d3d12.dll", "opengl32.dll", "vulkan-1.dll" };
        public static readonly Regex GraphicsAsi = new Regex(@"shader|(?<![a-z])lod|graphic|texture|ytd|dlss|fsr|reshade|parallax|(?<![a-z])light|weather|timecycle|(?<![a-z])enb|(?<![a-z])fog|shadow|(?<![a-z])render|visual|lens|bloom|(?<![a-z])taa|sharpen|(?<![a-z])cull", RegexOptions.IgnoreCase);
        public static readonly Regex MemoryAsi = new Regex(@"heap|pool|packfile|budget|memory|limit", RegexOptions.IgnoreCase);

        // Words ignored when matching mod names in free text.
        public static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "the","a","an","of","and","or","for","to","in","on","with","by","mod","mods","fix","fixes","v","version","edition","rdr2","rdr","lml","red","dead","redemption","2","1","3","pack","files","file","data","sp","my","this","is","it","all","new","improved","improvements","restored","overhaul","reworked",
            "compatibility","compatible","compat","patch","patches","addon","add","optional","optionals","main","lite","light","enhanced","realistic","immersive","remastered","restoration","enhancement","enhancements","expanded","extended","complete","ultimate","better","more","less","no","remove","removed","tweaks","tweak","texture","textures","outfit","outfits","animation","animations","graphics","graphical","visual","visuals","weather","sound","sounds","audio","weapon","weapons","horse","horses","framework","fixed","issue","issues","settings","menu","online","players","player","arthur","john","vanilla","beta","final","install","installer","manager"
        };

        public static List<string> Tokens(string s)
        {
            return Regex.Split((s ?? "").ToLowerInvariant(), @"[^a-z0-9']+").Where(t => t.Length > 1 && !StopWords.Contains(t)).Select(t => t.Trim('\'')).Where(t => t.Length > 1).ToList();
        }
    }
}
