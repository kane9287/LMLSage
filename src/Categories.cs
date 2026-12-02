using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LmlSage
{
    /// Nexus-style mod categories for RDR2, worked out from what each mod actually changes (plus its name as a hint).
    public static class Categories
    {
        public static readonly string[] All = { "Audio", "Gameplay", "Maps", "Miscellaneous", "Models and Textures", "Player", "Scripts", "Tools", "Transport", "User Interface", "Utilities", "Visuals", "Weapons" };

        public static readonly Dictionary<string, string> Blurb = new Dictionary<string, string>
        {
            { "Audio", "sound banks, music, voice" },
            { "Gameplay", "AI, loot, world and behaviour data, animations" },
            { "Maps", "map placements, props, collisions, interiors" },
            { "Miscellaneous", "anything that fits nowhere else" },
            { "Models and Textures", "replaced models and textures (non-player)" },
            { "Player", "Arthur/John: outfits, hair, face, player animations" },
            { "Scripts", "script files carried by LML mods (most script mods are ASI plugins, outside LML)" },
            { "Tools", "standalone tools aren't managed by LML" },
            { "Transport", "horses, saddles, wagons, trains, boats" },
            { "User Interface", "HUD, menus, icons, text, loading screens" },
            { "Utilities", "memory pools, content manifests, texture unlockers, crash fixes" },
            { "Visuals", "lighting, weather, timecycles, render/LOD and water settings" },
            { "Weapons", "weapon data, models and textures" },
        };

        public class Info
        {
            public Dictionary<string, double> Score = new Dictionary<string, double>();
            public string Primary = "Miscellaneous";
            public List<string> Member = new List<string>();     // categories this mod clearly belongs to (Primary first)
        }

        static readonly Regex Horse = new Regex(@"(^|[/_ ])(a_c_horse|horse|saddle|bridle|stirrup|horn_|mane|tail_|wagon|cart|coach|stagecoach|buggy|train|tram|boat|canoe|rowboat|veh|vehicle)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex PlayerRx = new Regex(@"player_zero|player_three|/player/|mp_male|mp_female|metapeds_player|_player_|^player", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex WeaponRx = new Regex(@"(^|/)w_(?!.*\.xml$)|weapon|_gun|rifle|revolver|pistol|repeater|shotgun|bow_|knife|holster|ammo", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex MapRx = new Regex(@"\.(ymap|ytyp|ybn)$|/levels/rdr3/(?!weather)|/props/|interior|mapdata", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex ScriptRx = new Regex(@"\.(ysc|lua|xsc)$|/scripts?/", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex AudioRx = new Regex(@"^audio:|\.awc$|\.(dat\d*\.rel|rel)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly KeyValuePair<string, Regex>[] NameHints =
        {
            new KeyValuePair<string, Regex>("Transport", new Regex(@"\b(horse|horses|equine|saddle|bridle|stable|wagon|stagecoach|coach|train|boat|canoe|cart)s?\b", RegexOptions.IgnoreCase)),
            new KeyValuePair<string, Regex>("Audio", new Regex(@"\b(sound|sounds|audio|music|soundtrack|scream|voice|sfx)\b", RegexOptions.IgnoreCase)),
            new KeyValuePair<string, Regex>("Weapons", new Regex(@"\b(weapon|weapons|gun|guns|munitions|rifle|revolver|pistol|holster|holstering|ammo)\b", RegexOptions.IgnoreCase)),
            new KeyValuePair<string, Regex>("Player", new Regex(@"\b(outfit|outfits|arthur|john|marston|player|hair|beard|face|clothing|hat|coat|cowboy)\b", RegexOptions.IgnoreCase)),
            new KeyValuePair<string, Regex>("User Interface", new Regex(@"\b(ui|hud|menu|icons?|loading|tips|saves|online button|options)\b", RegexOptions.IgnoreCase)),
            new KeyValuePair<string, Regex>("Visuals", new Regex(@"\b(graphic|graphics|graphical|visual|visuals|lighting|weather|reshade|lod|lods|fog|sky|clouds?|particles?|taa|enb|terrain)\b", RegexOptions.IgnoreCase)),
            new KeyValuePair<string, Regex>("Utilities", new Regex(@"\b(unlocker|performance|booster|crash|crashes|limit|pool|optimi[sz]ation)\b", RegexOptions.IgnoreCase)),
            new KeyValuePair<string, Regex>("Gameplay", new Regex(@"\b(ai|loot|crime|bounty|brawling|combat|animals?|gang|world|realistic|immersive|economy)\b", RegexOptions.IgnoreCase)),
            new KeyValuePair<string, Regex>("Maps", new Regex(@"\b(ranch|house|town|station|ruins|map|interior|apartment|camp|fort|building)\b", RegexOptions.IgnoreCase)),
        };

        public static string OfTarget(Target t)
        {
            string d = (t.Display ?? "") + " " + t.Key, fam = t.Class.Family ?? "";
            if (AudioRx.IsMatch(t.Display ?? "") || fam == "Audio") return "Audio";
            if (ScriptRx.IsMatch(t.Display ?? "")) return "Scripts";
            if (fam == "Lighting & colour" || fam == "Weather & sky" || fam == "Weather particles" || fam == "Render, LOD & water") return "Visuals";
            if (fam == "Memory & content manifests") return "Utilities";
            if (fam == "UI & text") return "User Interface";
            if (fam == "Weapons" || WeaponRx.IsMatch(t.Display ?? "")) return "Weapons";
            if (Horse.IsMatch(t.Display ?? "")) return "Transport";
            if (PlayerRx.IsMatch(d)) return "Player";
            if (MapRx.IsMatch(d)) return "Maps";
            if (fam == "Textures & models") return "Models and Textures";
            if (fam == "AI, world & loot" || fam == "Animation" || fam == "Peds & clothing metadata") return "Gameplay";
            return "Gameplay";   // other .meta/.ymt data
        }

        public static Dictionary<ModEntry, Info> Compute(Analysis a)
        {
            var res = new Dictionary<ModEntry, Info>();
            foreach (var m in a.Store.Mods) res[m] = new Info();
            foreach (var t in a.Targets)
            {
                string c = OfTarget(t);
                foreach (var m in t.DistinctMods())
                {
                    Info i; if (!res.TryGetValue(m, out i)) continue;
                    double w = c == "Utilities" ? 0.3 : 1.0;      // manifests come with almost every content mod; they decide little
                    double v; i.Score.TryGetValue(c, out v); i.Score[c] = v + w;
                }
            }
            foreach (var kv in res)
            {
                var m = kv.Key; var i = kv.Value;
                double total = i.Score.Values.Sum();
                string name = (m.DisplayName + " " + (m.Info != null ? m.Info.Name : "")).Replace("_", " ");
                foreach (var h in NameHints)
                    if (h.Value.IsMatch(name)) { double v; i.Score.TryGetValue(h.Key, out v); i.Score[h.Key] = v + Math.Max(2, total * 0.9); }
                total = i.Score.Values.Sum();
                if (total <= 0) { i.Primary = "Miscellaneous"; i.Member.Add("Miscellaneous"); continue; }
                var ordered = i.Score.OrderByDescending(x => x.Value).ToList();
                i.Primary = ordered[0].Key;
                i.Member.Add(i.Primary);
                foreach (var x in ordered.Skip(1)) if (x.Value >= total * 0.2) i.Member.Add(x.Key);
            }
            return res;
        }
    }
}
