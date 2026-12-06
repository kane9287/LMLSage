// Doctor: turns raw analysis into ranked findings with plain-language explanations and one-click fixes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LmlSage
{
    public static class Doctor
    {
        internal static Finding Add(Analysis a, Severity s, string area, string title, string detail, string fix, params string[] mods)
        {
            var f = new Finding { Sev = s, Area = area, Title = title, Detail = detail, Fix = fix };
            foreach (var m in mods) if (m != null) f.Mods.Add(m);
            a.Findings.Add(f); return f;
        }
        static string N(ModEntry m) { return "\"" + m.DisplayName + "\""; }
        static string Pos(Analysis a, ModEntry m) { return "#" + (a.Store.Mods.IndexOf(m) + 1); }

        // ------------------------------------------------------------------ environment
        public static void Environment(Analysis a)
        {
            string g = a.Store.GameDir;
            a.Facts.Add("Game folder: " + g);
            if (!File.Exists(Path.Combine(g, "RDR2.exe")))
                Add(a, Severity.Critical, "Environment", "RDR2.exe not found in the selected folder", "Sage needs the folder that contains RDR2.exe (and the lml folder).", "Pick the correct game folder in Settings.");
            else
            {
                try { var vi = FileVersionInfo.GetVersionInfo(Path.Combine(g, "RDR2.exe")); if (!string.IsNullOrEmpty(vi.FileVersion)) a.Facts.Add("RDR2.exe version: " + vi.FileVersion); } catch { }
                a.Facts.Add("RDR2.exe modified: " + File.GetLastWriteTime(Path.Combine(g, "RDR2.exe")).ToString("yyyy-MM-dd"));
            }

            if (!a.Store.IsCanonicalLml)
                Add(a, Severity.Critical, "Environment", "Your mods are in " + a.Store.LmlDir + ", but LML only loads " + Path.Combine(g, "lml"),
                    "vfs.asi reads exactly one folder: 'lml' directly next to RDR2.exe. Mods anywhere else are ignored by the game, whatever any manager shows.",
                    "Move (or rename) that folder so it sits at " + Path.Combine(g, "lml") + ".");
            a.Facts.Add("lml folder: " + a.Store.LmlDir);
            string vfs = Path.Combine(g, "vfs.asi");
            if (!File.Exists(vfs))
            {
                var alt = SafeFiles(g, "vfs.asi*").FirstOrDefault();
                if (alt != null) Add(a, Severity.High, "Environment", "LML is disabled (vfs.asi renamed to " + Path.GetFileName(alt) + ")", "Without vfs.asi none of the mods in the lml folder are loaded.", "Rename it back to vfs.asi to enable LML.");
                else Add(a, Severity.Critical, "Environment", "Lenny's Mod Loader is not installed in this game folder", "Missing: vfs.asi" + (File.Exists(Path.Combine(g, "ModManager.Core.dll")) ? "" : ", ModManager.Core.dll, ModManager.NativeInterop.dll, NLog.dll") + ".\nSage is an addon for LML; nothing in the lml folder is loaded without it.", "Download LML (" + Lml.DownloadUrl + ") and copy its ModLoader folder next to RDR2.exe.");
            }
            var missingDlls = new[] { "ModManager.Core.dll", "ModManager.NativeInterop.dll", "NLog.dll" }.Where(dll => !File.Exists(Path.Combine(g, dll))).ToList();
            bool lmlAbsent = !File.Exists(vfs) && !SafeFiles(g, "vfs.asi*").Any();
            if (missingDlls.Count > 0 && !lmlAbsent)
                Add(a, Severity.Critical, "Environment", "LML is incomplete: " + string.Join(", ", missingDlls) + " missing", "vfs.asi hosts LML's .NET core (ModManager.Core.dll) inside the game; without these files the mod list is not applied.", "Copy the missing file(s) from LML's ModLoader folder next to RDR2.exe.");

            // Which LML build is installed, and what can it do?
            a.Lml = LmlDetect.Detect(g);
            var L = a.Lml;
            if (L.Kind != "missing")
            {
                a.Facts.Add("LML: " + L.Short + (L.VfsBuilt.HasValue ? " (vfs.asi built " + L.VfsBuilt.Value.ToString("yyyy-MM-dd") + ")" : "") + (L.CoreVersion.Length > 0 ? ", ModManager.Core " + L.CoreVersion : ""));
                if (L.Kind == "community")
                    Add(a, Severity.Info, "Environment", "Community vfs.asi: " + L.Label, L.Detail + "\nCommunity rewrites replace only vfs.asi and keep LML's Mod Manager and mods.xml format, so Sage works the same. Their extra log lines (crash guards, log limits) are read too.", "");
                else if (L.Kind == "unknown")
                    Add(a, Severity.Low, "Environment", "Unrecognised vfs.asi build", L.Detail, "If problems started after changing vfs.asi, compare with the official " + Lml.Releases[0].Version + ".");
                else if (!L.IsLatestOfficial)
                {
                    var newer = Lml.Releases.TakeWhile(r => r != L.Release).Reverse().ToList();
                    Add(a, Lml.Supported.Contains(L.Release) ? Severity.Low : Severity.Medium, "Environment", "Older LML: " + L.Short + " (latest official is " + Lml.Releases[0].Version + ")",
                        "Changes in newer releases:\n" + string.Join("\n", newer.Select(r => "  " + r.Version + " — " + r.Notes)) + (L.Detail.Length > 0 ? "\n\n" + L.Detail : "") + "\n\nPer LML's author, upgrading only requires replacing vfs.asi.",
                        "Download the latest LML and replace vfs.asi (" + Lml.DownloadUrl + ").");
                }
                if (L.CoreVersion.Length > 0 && !L.CoreVersion.StartsWith("0.5.7837"))
                    a.Facts.Add("Note: ModManager.Core.dll is " + L.CoreVersion + "; the last four LML releases all ship 0.5.7837.");
                // features used by mods but not supported by this vfs.asi
                var needs = new List<KeyValuePair<ModEntry, string>>();
                foreach (var m in a.Store.Mods.Where(x => x.Enabled && x.Info != null))
                {
                    if ((L.Features & LmlFeature.DataFiles) == 0 && m.Info.Entries.Any(e => e.Kind == EntryKind.Data && (e.DataType.Length > 0 || !e.FilePath.EndsWith(".gxt2", StringComparison.OrdinalIgnoreCase)))) needs.Add(new KeyValuePair<ModEntry, string>(m, "typed <DataFile> entries (" + string.Join(", ", m.Info.Entries.Where(e => e.Kind == EntryKind.Data && e.DataType.Length > 0).Select(e => e.DataType).Distinct().Take(4)) + ")"));
                    if ((L.Features & LmlFeature.RpfManifest) == 0 && m.Info.Entries.Any(e => e.DataType.Equals("LML_RPF_MANIFEST", StringComparison.OrdinalIgnoreCase))) needs.Add(new KeyValuePair<ModEntry, string>(m, "LML_RPF_MANIFEST"));
                    if ((L.Features & LmlFeature.YmapYtyp) == 0 && m.Info.Entries.Any(e => Regex.IsMatch(e.FilePath + e.GamePath, @"\.(ymap|ytyp)$", RegexOptions.IgnoreCase))) needs.Add(new KeyValuePair<ModEntry, string>(m, "ymap/ytyp files"));
                }
                if (needs.Count > 0)
                    Add(a, Severity.High, "Environment", needs.Select(x => x.Key).Distinct().Count() + " mod(s) use features your LML version doesn't have",
                        string.Join("\n", needs.GroupBy(x => x.Key).Select(gq => "  " + N(gq.Key) + ": " + string.Join(", ", gq.Select(x => x.Value).Distinct()))) +
                        "\n\nThese parts are silently ignored by " + L.Short + ". Data-file and manifest loading arrived in " + Lml.Releases[0].Version + " (" + Lml.Releases[0].Label + ").",
                        "Update vfs.asi to " + Lml.Releases[0].Version + " or newer.", needs.Select(x => x.Key.Folder).Distinct().ToArray());
            }

            // ASI loader(s)
            var loaders = Knowledge.AsiLoaderDlls.Where(d => File.Exists(Path.Combine(g, d))).ToList();
            a.Facts.Add("ASI loader DLLs: " + (loaders.Count == 0 ? "none" : string.Join(", ", loaders)));
            if (loaders.Count == 0)
                Add(a, Severity.High, "Environment", "No ASI loader found", "vfs.asi (and every other .asi) is only loaded by an ASI loader such as ScriptHookRDR2's dinput8.dll or Ultimate ASI Loader (version.dll).", "Install dinput8.dll from ScriptHookRDR2 V2, or Ultimate ASI Loader.");
            else if (loaders.Count > 1)
                Add(a, Severity.Medium, "Environment", "More than one possible ASI loader: " + string.Join(", ", loaders), "Two loaders can load every .asi twice (double hooks, double LML mounts) or fight over the same proxy.", "Keep one loader. dinput8.dll from ScriptHookRDR2 is the usual choice.");
            if (!File.Exists(Path.Combine(g, "ScriptHookRDR2.dll")) && SafeFiles(g, "*.asi").Count() > 1)
                Add(a, Severity.Medium, "Environment", "ScriptHookRDR2.dll not found", "Most script .asi mods need ScriptHookRDR2.", "Install ScriptHookRDR2 V2.");
            var reshade = Knowledge.ReShadeDlls.Where(d => File.Exists(Path.Combine(g, d))).ToList();
            if (reshade.Count > 0 || Directory.Exists(Path.Combine(g, "reshade-shaders")))
                Add(a, Severity.Info, "Graphics", "ReShade / proxy graphics DLL present (" + string.Join(", ", reshade.DefaultIfEmpty("reshade-shaders folder")) + ")", "Post-processing injectors stack on top of LML graphics mods. Depth-based effects (DOF, AO) often flicker with TAA/DLSS or in menus.", "Toggle ReShade off (Home key) when the bug appears to rule it out.");

            // lml.ini
            string ini = Path.Combine(g, "lml.ini");
            if (File.Exists(ini))
            {
                var txt = File.ReadAllText(ini);
                var ll = Regex.Match(txt, @"LogLevel\s*=\s*(\d+)"); if (ll.Success) a.Facts.Add("lml.ini LogLevel=" + ll.Groups[1].Value);
                if (Regex.IsMatch(txt, @"DisableStreamFolder\s*=\s*true", RegexOptions.IgnoreCase)) a.Facts.Add("lml.ini: legacy stream folder disabled");
                if (Regex.IsMatch(txt, @"DisableReplaceFolder\s*=\s*true", RegexOptions.IgnoreCase)) a.Facts.Add("lml.ini: legacy replace folder disabled");
            }
            foreach (var legacy in new[] { "stream", "replace" })
            {
                string d = Path.Combine(a.Store.LmlDir, legacy);
                if (!Directory.Exists(d)) continue;
                int n = 0; try { n = Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Count(); } catch { }
                var gfxLegacy = new List<string>();
                try { gfxLegacy = Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Select(x => x.Substring(d.Length + 1).Replace('\\', '/')).Where(x => Regex.IsMatch(x, @"water|sky|cloud|terrain|timecycle|visualsettings|weather|lod|shader|light", RegexOptions.IgnoreCase)).Take(20).ToList(); } catch { }
                if (gfxLegacy.Count > 0)
                    Add(a, Severity.Medium, "Graphics", "Legacy lml\\" + legacy + " contains graphics files outside the load order", string.Join("\n", gfxLegacy) + "\n\nThese apply no matter how you order your mods and don't show up in conflict lists of other managers.", "Test with them moved out of lml\\" + legacy + ", or convert them into a proper mod so they appear in the order.");
                if (n > 0)
                    Add(a, Severity.Medium, "Load order", n + " file(s) in the legacy lml\\" + legacy + " folder", "Legacy " + legacy + " files are loaded outside the load order, so no list position can override them and they are invisible in the manager. They are a frequent hidden cause of 'my load order does nothing'.", "Convert them to an install.xml mod (Sage: Install → From folder) or delete them.");
            }

            // ASI inventory
            a.AsiFiles = SafeFiles(g, "*.asi").Concat(SafeFiles(Path.Combine(g, "scripts"), "*.asi")).ToList();
            a.Facts.Add(a.AsiFiles.Count + " .asi plugins");
            var bySize = a.AsiFiles.GroupBy(f => new FileInfo(f).Length).Where(x => x.Count() > 1);
            foreach (var grp in bySize)
            {
                var hashes = grp.GroupBy(f => { try { return Analyzer.Md5(f); } catch { return f; } }).Where(x => x.Count() > 1);
                foreach (var h in hashes)
                    Add(a, Severity.High, "Environment", "Same ASI plugin installed twice: " + string.Join(" = ", h.Select(Path.GetFileName)), "Identical binaries under different names run twice: double hooks, duplicated effects, crashes.", "Delete one copy.");
            }
            var memAsi = a.AsiFiles.Where(f => Knowledge.MemoryAsi.IsMatch(Path.GetFileName(f))).Select(Path.GetFileName).ToList();
            if (memAsi.Count > 0) a.Facts.Add("Memory/limit adjusters: " + string.Join(", ", memAsi));
            string pla = Path.Combine(g, "PackfileLimitAdjusterRDR2.log");
            if (File.Exists(pla))
            {
                var t = File.ReadAllText(pla);
                var v = Regex.Match(t, @"Vanilla Max Packfile Count:\s*(\d+)"); var i2 = Regex.Match(t, @"from the ini:\s*(\d+)");
                if (v.Success && i2.Success && int.Parse(i2.Groups[1].Value) <= int.Parse(v.Groups[1].Value))
                    Add(a, Severity.Low, "Environment", "PackfileLimitAdjuster's ini value (" + i2.Groups[1].Value + ") is not above vanilla (" + v.Groups[1].Value + ")", "The plugin falls back to vanilla, so it currently does nothing. With 100+ LML mods and large texture packs the packfile limit can matter.", "Set PACKFILEARRAY_SIZE above " + v.Groups[1].Value + " (e.g. 60000) in PackfileLimitAdjusterRDR2.ini, or remove the plugin.");
            }

            if (Process.GetProcessesByName("RDR2").Length > 0)
                Add(a, Severity.Info, "Environment", "Red Dead Redemption 2 is running", "LML reads mods.xml when the game starts. Changes you save now take effect on the next launch.", "");

            foreach (var w in a.Store.LoadWarnings)
            {
                if (w.StartsWith("No lml/mods.xml"))
                    Add(a, Severity.Info, "Load order", "No lml\\mods.xml yet", "LML's Mod Manager creates mods.xml the first time you open it with mods installed. Until then LML loads mods in its default order, which Sage assumes is alphabetical by folder.", "Open LML's Mod Manager once.");
                else
                    Add(a, Severity.Medium, "Load order", "mods.xml: " + w, "Sage works around this when reading. LML's Mod Manager normally rewrites a clean file the next time it saves; Sage's 'Apply to mods.xml' does the same.", "Open and save in LML's Mod Manager, or Apply from Sage.");
            }
        }

        static IEnumerable<string> SafeFilesDeep(string dir, string pattern)
        {
            try { return Directory.GetFiles(dir, pattern, SearchOption.AllDirectories); } catch { return new string[0]; }
        }

        static IEnumerable<string> SafeFiles(string dir, string pattern)
        {
            try { return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList() : new List<string>(); }
            catch { return new List<string>(); }
        }

        // ------------------------------------------------------------------ mod files
        public static void ModFiles(Analysis a)
        {
            var folders = new HashSet<string>(a.Store.Mods.Select(m => m.Folder), StringComparer.OrdinalIgnoreCase);
            var trimmed = new List<Tuple<ModEntry, int, List<string>>>();
            foreach (var m in a.Store.Mods)
            {
                var st = a.StatsOf(m);
                if (m.FolderMissing)
                {
                    var f = Add(a, Severity.Medium, "Mod files", N(m) + " is in mods.xml but its folder is gone", "lml\\" + m.Folder + " (or its install.xml) no longer exists. LML skips it, but the stale entry keeps its place in your order.", "Remove the entry.", m.Folder);
                    f.Actions.Add(new FixAction { Kind = "removeMissing", Mod = m.Folder, Label = "Remove missing entries" });
                    continue;
                }
                if (m.Info.ParseError != null)
                {
                    Add(a, m.Enabled ? Severity.High : Severity.Low, "Mod files", N(m) + ": install.xml cannot be read", m.Info.ParseError + "\nLML will skip this mod (or the whole parse may fail).", "Fix the XML (Sage shows the line) or reinstall the mod.", m.Folder);
                    continue;
                }
                foreach (var w in m.Info.ParseWarnings) Add(a, Severity.Low, "Mod files", N(m) + ": " + Util.Clip(w, 120), w, "", m.Folder);
                if (m.NewlyDiscovered)
                    Add(a, Severity.Info, "Load order", N(m) + " is installed but not in mods.xml yet", "Found lml\\" + m.Folder + "\\install.xml. Sage analyzes it at the bottom (highest priority), which is where LML's Mod Manager adds new mods.", "Open LML's Mod Manager once so it registers the mod, then position it there.", m.Folder);
                if (!m.Enabled) continue;
                bool trimmedOnly = false;
                if (st.Missing > 0)
                {
                    var risky = new List<string>(); var minor = new List<string>(); var options = new List<string>();
                    foreach (var e in st.MissingEntries)
                    {
                        string why; int r = MissingRisk(a.Store.LmlDir, m, st, e, out why);
                        string line = Util.NormRel(e.FilePath) + (e.Line > 0 ? "  (install.xml line " + e.Line + ")" : "") + (why.Length > 0 ? " — " + why : "");
                        (r == 2 ? risky : r == 1 ? minor : options).Add(line);
                    }
                    if (risky.Count > 0)
                        Add(a, Severity.Medium, "Mod files", N(m) + ": " + risky.Count + " important file(s) listed in install.xml are not in its folder",
                            "Missing on disk means install.xml lists a file or folder that isn't in lml\\" + m.Folder + ". LML skips it quietly (ModManager.log says \"Failed to find…\").\n\n" +
                            "These ones matter:\n" + string.Join("\n", risky.Take(15)) + (risky.Count > 15 ? "\n…" : "") +
                            (minor.Count + options.Count > 0 ? "\n\nAlso missing, probably harmless (" + (minor.Count + options.Count) + "):\n" + string.Join("\n", minor.Concat(options).Take(10)) + (minor.Count + options.Count > 10 ? "\n…" : "") : ""),
                            "Re-extract the mod (or the right optional file) from its download. If you removed these parts on purpose, mute this.", m.Folder);
                    else
                    { trimmed.Add(Tuple.Create(m, options.Count + minor.Count, minor.Concat(options).ToList())); trimmedOnly = true; }
                }
                if (!trimmedOnly && st.Declared >= 4 && st.Missing * 2 >= st.Declared)
                {
                    var gfxMissing = m.Info.Entries.Where(e => (e.Kind == EntryKind.Replace || e.Kind == EntryKind.ReplaceDir) && Knowledge.Classify(Util.NormGame(e.GamePath)).Graphics && st.MissingFiles.Any(x => x.StartsWith(e.FilePath + "  "))).Select(e => Path.GetFileName(Util.NormRel(e.GamePath))).Distinct().ToList();
                    if (gfxMissing.Count > 0)
                    Add(a, Severity.Medium, "Mod files", N(m) + " is mostly absent: " + st.Missing + " of " + st.Declared + " declared entries have no file",
                        "The folder only contains part of what its install.xml describes" + (gfxMissing.Count > 0 ? " — including graphics files it claims to set (" + string.Join(", ", gfxMissing.Take(8)) + (gfxMissing.Count > 8 ? ", …" : "") + "). LML skips those, so this mod does NOT control them even though its name suggests it does." : ".") +
                        "\nThis typically happens when only an optional component of a pack was copied, or files were deleted by hand.",
                        "Either reinstall the full mod, or trim install.xml to what is really there so the list tells the truth.", m.Folder);
                }
                if (st.EmptyStreamDirs.Count > 0)
                    Add(a, Severity.Low, "Mod files", N(m) + ": " + st.EmptyStreamDirs.Count + " streaming folder(s) contain no game assets", string.Join("\n", st.EmptyStreamDirs.Take(15)), "Harmless; usually an optional variant that was removed.", m.Folder);
                if (st.InternalDuplicates.Count > 0)
                    Add(a, Severity.Low, "Mod files", N(m) + " declares the same target " + st.InternalDuplicates.Count + " time(s)", "Duplicate entries inside one install.xml: " + string.Join(", ", st.InternalDuplicates.Distinct().Take(8)) + ". LML warns 'already in list' and keeps the last one.", "Usually an authoring slip; harmless unless the duplicates point at different files.", m.Folder);
                if (st.Targets == 0 && st.DataFiles == 0 && st.Missing == 0)
                    Add(a, Severity.Low, "Mod files", N(m) + " installs nothing", "Its install.xml declares no files that exist.", "Check the mod's folder layout.", m.Folder);
                // nested install.xml inside an enabled parent mod
                foreach (var other in folders)
                    if (other.StartsWith(m.Folder + "/", StringComparison.OrdinalIgnoreCase))
                        Add(a, Severity.Medium, "Mod files", "Mod inside a mod: " + other + " is nested in " + m.Folder, "Both have an install.xml. If the parent streams the child's folder, the same files load twice.", "Move the nested mod to its own top-level folder.", m.Folder, other);
            }
            if (trimmed.Count > 0)
                Add(a, Severity.Info, "Mod files", trimmed.Count + " mod(s) have parts listed in install.xml that aren't in their folder (removed options, harmless)",
                    "\"Missing on disk\" means a mod's install.xml lists a file or folder that isn't in the mod's folder. LML skips those quietly.\n\n" +
                    "Almost always this is on purpose. Many RDR2 mods ship every option in one install.xml and tell you to delete the folders you don't want (outfit pieces, colour variants, optional fixes). Nothing below is a file the rest of the mod depends on.\n\n" +
                    string.Join("\n\n", trimmed.OrderByDescending(t => t.Item2).Select(t => t.Item1.DisplayName + " (" + t.Item2 + "):\n   " + string.Join("\n   ", t.Item3.Take(6)) + (t.Item3.Count > 6 ? "\n   …" : ""))),
                    "Nothing to do. If a removed part was one you actually wanted, re-extract it from the mod's download.", trimmed.Select(t => t.Item1.Folder).ToArray());
            foreach (var g in a.Store.Mods.Where(m => !m.FolderMissing).GroupBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1))
                Add(a, Severity.Info, "Mod files", "Several mods share the name \"" + g.Key + "\"", string.Join(", ", g.Select(m => "lml\\" + m.Folder)) + "\nLML's log identifies mods by name, so identical names make its log ambiguous.", "Rename one in Sage (the name in mods.xml only).", g.Select(m => m.Folder).ToArray());
        }

        /// 0 = a removed option (harmless), 1 = a minor piece not applied, 2 = something the mod relies on.
        public static int MissingRisk(string lmlDir, ModEntry m, ModStats st, InstallEntry e, out string why)
        {
            string path = Util.NormRel(e.FilePath), file = Path.GetFileName(path).ToLowerInvariant();
            // the whole sub-folder it lives in is gone: the user removed that option/module as a unit
            string parent = Path.GetDirectoryName(path.Replace('/', Path.DirectorySeparatorChar)) ?? "";
            if (parent.Length > 0 && lmlDir != null && !Directory.Exists(Path.Combine(lmlDir, m.Folder, parent)))
            {
                string top = parent.Split(Path.DirectorySeparatorChar)[0];
                why = "the whole \"" + top + "\" folder was removed (an option or module)"; return 0;
            }
            bool optionalName = Regex.IsMatch(path, @"optional|option|extra|alt(ernative)?\b|variant|addon|bonus|choose|pick", RegexOptions.IgnoreCase);
            bool hasStreams = st.StreamAssets > 0;
            switch (e.Kind)
            {
                case EntryKind.StreamDir:
                case EntryKind.Stream:
                    why = e.Kind == EntryKind.StreamDir ? "option folder removed" : "streamed file removed";
                    return 0;
                case EntryKind.Data:
                    string t = (e.DataType ?? "").ToUpperInvariant();
                    if (file.EndsWith(".gxt2")) { why = "text labels; some names may show blank"; return optionalName ? 0 : 1; }
                    if (hasStreams && (t.Contains("MANIFEST") || t.Contains("METAPED") || t.Contains("ASSETS") || file.EndsWith(".ymf") || file.EndsWith(".ytyp") || file.Contains("manifest")))
                    { why = "registers the mod's streamed assets; without it items can be invisible or missing"; return optionalName ? 1 : 2; }
                    why = "data file not loaded"; return optionalName ? 0 : 1;
                default:
                    var c = Knowledge.Classify(Util.NormGame(e.GamePath));
                    if (optionalName) { why = "optional replacement removed"; return 0; }
                    if (c.Graphics) { why = c.Family + ": this mod's change doesn't apply, another mod's (or vanilla) is used"; return 2; }
                    if (c.ConflictSeverity >= Severity.High) { why = c.Family + " not applied"; return 2; }
                    why = c.Family + " not applied"; return 1;
            }
        }

        // ------------------------------------------------------------------ conflicts
        public static void Conflicts(Analysis a)
        {
            var pairs = new Dictionary<string, List<Target>>();
            var pairMods = new Dictionary<string, ModEntry[]>();
            foreach (var t in a.Conflicts)
            {
                var w = t.Winner.Mod;
                foreach (var m in t.DistinctMods())
                {
                    if (m == w) continue;
                    string k = m.Folder + "\u0001" + w.Folder;
                    List<Target> l; if (!pairs.TryGetValue(k, out l)) { pairs[k] = l = new List<Target>(); pairMods[k] = new[] { m, w }; }
                    l.Add(t);
                }
            }
            foreach (var kv in pairs.OrderByDescending(p => p.Value.Max(t => t.Class.ConflictSeverity)))
            {
                var loser = pairMods[kv.Key][0]; var winner = pairMods[kv.Key][1]; var list = kv.Value;
                var sev = list.Max(t => t.Class.ConflictSeverity);
                bool expected = IsPatchFor(winner, loser);
                if (expected) sev = Severity.Info;
                bool sameAuthor = !expected && SameAuthor(winner, loser);
                if (sameAuthor && sev > Severity.Low) sev = sev - 1;
                var fams = list.GroupBy(t => t.Class.Family).OrderByDescending(x => x.Max(t => t.Class.ConflictSeverity)).ToList();
                var sb = new StringBuilder();
                sb.AppendLine(N(winner) + " (" + Pos(a, winner) + ") is lower in the load order than " + N(loser) + " (" + Pos(a, loser) + "), so its version of these files is used:");
                foreach (var f in fams)
                {
                    sb.AppendLine();
                    sb.AppendLine("• " + f.Key + " — " + f.Count() + " file(s)");
                    foreach (var t in f.Take(8)) sb.AppendLine("    " + t.Display);
                    if (f.Count() > 8) sb.AppendLine("    … +" + (f.Count() - 8));
                    sb.AppendLine("  Impact: " + f.First().Class.Why);
                }
                if (expected) sb.AppendLine("\n" + N(winner) + " looks like a compatibility patch for " + N(loser) + ", so this override is intended.");
                if (sameAuthor) sb.AppendLine("\nBoth mods share author(s) " + SharedAuthors(winner, loser) + ", so this is most likely an intended update/fix layered on top (keep " + N(winner) + " below).");
                if (loser.Overwrite && !winner.Overwrite) sb.AppendLine("\nNote: " + N(loser) + " has LML's Overwrite box ticked and " + N(winner) + " doesn't. Authors use that box to give a mod priority, so LML may let " + N(loser) + " win despite its position — check ModManager.log ('Overwriting … from …') after a launch.");
                if (list.Any(t => t.Kind == "D")) sb.AppendLine("\nData files: LML notes that 'some data files might appear in reversed load order', so for the data entries above the winner is uncertain.");
                string title = (expected ? "Patch " : "") + N(winner) + " overrides " + N(loser) + " (" + list.Count + " file" + (list.Count > 1 ? "s" : "") + ", " + fams[0].Key.ToLowerInvariant() + ")";
                var fd = Add(a, sev, "Conflict", title, sb.ToString().TrimEnd(),
                    expected ? "" : "Decide which version you want: keep the order if " + N(winner) + " should win, or move " + N(loser) + " below it. For whole-file data (" + string.Join(", ", fams.Where(x => x.First().Class.Monolithic).Select(x => x.Key)) + ") a merged/compatibility file is the only way to keep both.",
                    loser.Folder, winner.Folder);
                if (!expected) fd.Actions.Add(new FixAction { Kind = "moveAfter", Mod = loser.Folder, Other = winner.Folder, Label = "Let " + loser.DisplayName + " win (move it below)" });
                if (!expected)
                    foreach (var t in list.Where(x => x.Key.StartsWith("R|") && !x.Class.Graphics && x.Providers.All(p => p.Source != null && XmlMerge.IsTextXml(p.Source))).Take(2))
                        fd.Actions.Add(new FixAction { Kind = "mergeXml", Other = t.Key, Label = "Merge " + Path.GetFileName(t.Display) + "…" });
            }

            if (a.LegacyCollisions.Count > 0)
            {
                var by = a.LegacyCollisions.GroupBy(x => x.Value.Winner.Mod).ToList();
                Add(a, Severity.Medium, "Load order", a.LegacyCollisions.Count + " legacy stream/replace file(s) collide with installed mods",
                    string.Join("\n", a.LegacyCollisions.Take(30).Select(x => x.Key + "  ⟷  " + N(x.Value.Winner.Mod) + " (" + x.Value.Display + ")")) + (a.LegacyCollisions.Count > 30 ? "\n…" : "") +
                    "\n\nLegacy folders have no list position, so which copy the game uses is not controlled by your load order. Hashed names (0x…) are resolved too, so a mod's readable name and a hashed legacy file for the same asset are matched.",
                    "Move the legacy copies out (or into a proper mod) and decide the winner with the load order.", by.Select(x => x.Key.Folder).ToArray());
            }

            // Mods with no remaining effect
            foreach (var m in a.Store.Mods.Where(x => x.Enabled))
            {
                var st = a.StatsOf(m);
                if (st.Targets > 0 && st.Wins == 0 && st.LosesTo.All(w => SameAuthor(w, m) || IsPatchFor(w, m)))
                {
                    Add(a, Severity.Low, "Conflict", N(m) + " is fully superseded by " + string.Join(", ", st.LosesTo.Select(N)),
                        "Every file of " + N(m) + " is replaced by a newer update or patch from the same author(s). That is usually intended, though the older mod could simply be disabled.", "Optional: disable " + N(m) + ".", m.Folder)
                        .Actions.Add(new FixAction { Kind = "disable", Mod = m.Folder, Label = "Disable " + m.DisplayName });
                }
                else if (st.Targets > 0 && st.Wins == 0)
                {
                    var f = Add(a, Severity.High, "Conflict", N(m) + " has no effect — all " + st.Targets + " of its files are overridden",
                        "Every file it installs is replaced by: " + string.Join(", ", st.LosesTo.Select(N)) + ".\nIt still costs load time and makes the list harder to reason about, and if you thought you were seeing its changes in game, you are not.",
                        "Disable it, or move it below " + string.Join(" / ", st.LosesTo.Select(N)) + " if it is the one you want.", m.Folder);
                    f.Actions.Add(new FixAction { Kind = "disable", Mod = m.Folder, Label = "Disable " + m.DisplayName });
                }
            }

            // Two editions / variants of the same mod
            var enabled = a.Store.Mods.Where(x => x.Enabled && x.Info != null && x.Info.ParseError == null).ToList();
            var reported = new HashSet<string>();
            for (int i = 0; i < enabled.Count; i++)
                for (int j = i + 1; j < enabled.Count; j++)
                {
                    var m1 = enabled[i]; var m2 = enabled[j];
                    int? id1 = Util.NexusModId(m1.Info.Link), id2 = Util.NexusModId(m2.Info.Link);
                    bool sameId = id1.HasValue && id1 == id2;
                    bool sameAuthor = m1.Info.Author.Length > 2 && string.Equals(m1.Info.Author.Trim(), m2.Info.Author.Trim(), StringComparison.OrdinalIgnoreCase)
                        && !(id1.HasValue && id2.HasValue && id1 != id2)
                        && Knowledge.Tokens(m1.DisplayName).Where(x => x.Length >= 4).Intersect(Knowledge.Tokens(m2.DisplayName)).Any();
                    if (!sameId && !sameAuthor) continue;
                    var k1 = new HashSet<string>(a.Targets.Where(t => t.Providers.Any(p => p.Mod == m1)).Select(t => t.Key));
                    var k2 = a.Targets.Where(t => t.Providers.Any(p => p.Mod == m2)).Select(t => t.Key).ToList();
                    if (k1.Count == 0 || k2.Count == 0) continue;
                    int overlap = k2.Count(k1.Contains);
                    double ratio = overlap / (double)Math.Min(k1.Count, k2.Count);
                    if ((sameId && ratio >= 0.3) || (sameAuthor && ratio >= 0.6))
                    {
                        string key = m1.Folder + "|" + m2.Folder; if (!reported.Add(key)) continue;
                        var f = Add(a, Severity.High, "Conflict", "Two variants of the same mod are enabled: " + N(m1) + " and " + N(m2),
                            (sameId ? "Both link to the same Nexus page (mod " + id1 + ")" : "Both are by " + m1.Info.Author) + " and they share " + overlap + " of their files (" + (int)(ratio * 100) + "%). " +
                            "Variants (e.g. 'Vanilla Edition' vs 'Visual Overhaul', or v" + m1.Info.Version + " vs v" + m2.Info.Version + ") are meant as alternatives. Running both means the lower one (" + N(m2) + ") silently replaces the upper one, except for any files only the upper one has, which leak through and mix the two looks.",
                            "Keep one edition and disable the other.", m1.Folder, m2.Folder);
                        f.Actions.Add(new FixAction { Kind = "disable", Mod = m1.Folder, Label = "Disable " + m1.DisplayName });
                        f.Actions.Add(new FixAction { Kind = "disable", Mod = m2.Folder, Label = "Disable " + m2.DisplayName });
                    }
                }

            // Compatibility patches must load after what they patch
            foreach (var p in enabled)
                foreach (var t in enabled)
                    if (p != t && IsPatchFor(p, t) && a.Store.Mods.IndexOf(p) < a.Store.Mods.IndexOf(t))
                    {
                        var f = Add(a, Severity.High, "Load order", "Patch " + N(p) + " is above " + N(t) + " — it must load after it",
                            N(p) + " is a compatibility patch that references " + N(t) + ". A patch only works when it wins, i.e. when it is lower in the list.", "Move the patch below " + N(t) + ".", p.Folder, t.Folder);
                        f.Actions.Add(new FixAction { Kind = "moveAfter", Mod = p.Folder, Other = t.Folder, Label = "Move patch below " + t.DisplayName });
                    }

            // Cross-check with what LML actually did last launch
            if (a.Logs.LastOverwriteWinner.Count > 0)
            {
                DateTime modsTime = File.Exists(a.Store.ModsXmlPath) ? File.GetLastWriteTime(a.Store.ModsXmlPath) : DateTime.MinValue;
                bool stale = a.Logs.ModManagerLogTime.HasValue && a.Logs.ModManagerLogTime.Value < modsTime;
                var disagree = new List<string>(); int agree = 0;
                foreach (var kv in a.Logs.LastOverwriteWinner)
                {
                    Target t; string key = kv.Key.Contains(":/") ? "R|" + Util.NormGame(kv.Key) : "S|" + kv.Key.ToLowerInvariant();
                    if (!a.ByKey.TryGetValue(key, out t)) continue;
                    var w = t.Winner.Mod;
                    if (NameMatches(w, kv.Value)) agree++; else disagree.Add(t.Display + ": LML used \"" + kv.Value + "\", Sage predicts " + N(w));
                }
                a.Facts.Add("Last-launch log agrees with Sage on " + agree + " of " + (agree + disagree.Count) + " logged overrides" + (stale ? " (log is older than mods.xml)" : ""));
                if (disagree.Count > 0)
                    Add(a, stale ? Severity.Info : Severity.Medium, "Load order", "LML's last launch resolved " + disagree.Count + " override(s) differently than the current list predicts",
                        string.Join("\n", disagree.Take(30)) + (stale ? "\n\nThe log is older than mods.xml, so this probably just reflects your edits since then." : "\n\nThe log is newer than mods.xml. A mismatch here usually involves a mod with the Overwrite flag set, or a nested/duplicate mod name."),
                        stale ? "Launch the game once to refresh the evidence." : "Check the Overwrite flag on the mods named.");
            }
        }

        static bool NameMatches(ModEntry m, string logName)
        {
            return string.Equals(m.Name, logName, StringComparison.OrdinalIgnoreCase) || (m.Info != null && string.Equals(m.Info.Name, logName, StringComparison.OrdinalIgnoreCase)) || string.Equals(Path.GetFileName(m.Folder), logName, StringComparison.OrdinalIgnoreCase);
        }

        static List<string> AuthorList(ModEntry m) { return m.Info == null ? new List<string>() : Regex.Split(m.Info.Author, @"\s*(?:,|&|\band\b)\s*", RegexOptions.IgnoreCase).Select(z => z.Trim()).Where(z => z.Length > 2).ToList(); }
        static string SharedAuthors(ModEntry x, ModEntry y) { var ly = AuthorList(y).Select(z => z.ToLowerInvariant()).ToList(); return string.Join(", ", AuthorList(x).Where(z => ly.Contains(z.ToLowerInvariant()))); }
        public static bool SameAuthor(ModEntry x, ModEntry y)
        {
            if (x.Info == null || y.Info == null) return false;
            var ax = Regex.Split(x.Info.Author.ToLowerInvariant(), @"\s*(?:,|&|\band\b)\s*").Where(z => z.Length > 2).ToList();
            var ay = Regex.Split(y.Info.Author.ToLowerInvariant(), @"\s*(?:,|&|\band\b)\s*").Where(z => z.Length > 2).ToList();
            return ax.Intersect(ay).Any();
        }

        public static bool IsPatchFor(ModEntry patch, ModEntry target)
        {
            string pn = patch.DisplayName + " " + patch.Folder;
            if (!Regex.IsMatch(pn, @"compat|patch|compatibility|\bfor\b|\+", RegexOptions.IgnoreCase)) return false;
            var pt = new HashSet<string>(Knowledge.Tokens(pn));
            var tt = Knowledge.Tokens(target.DisplayName).Distinct().ToList();
            if (tt.Count == 0) return false;
            int hit = tt.Count(pt.Contains);
            return hit == tt.Count || hit >= 2;
        }

        // ------------------------------------------------------------------ graphics
        static readonly string[] CoreFamilies = { "Lighting & colour", "Weather & sky" };

        // ------------------------------------------------------------------ known crash quirks + duplicate XML
        static bool IsGameconfig(Target t) { return (t.Display ?? t.Key ?? "").EndsWith("gameconfig.xml", StringComparison.OrdinalIgnoreCase); }

        // ------------------------------------------------------------------ script plugins (ASI / .NET scripts)
        static readonly HashSet<string> StrongCats = new HashSet<string> { "weather", "time", "screenfx", "population", "playermodel", "timescale" };
        static readonly Dictionary<string, string> CatPhrase = new Dictionary<string, string>
        {
            { "weather", "the weather" }, { "time", "the time of day" }, { "screenfx", "screen effects (timecycle modifiers)" }, { "population", "population density" },
            { "law", "the wanted level and bounties" }, { "hud", "the HUD and minimap" }, { "camera", "the camera" }, { "playermodel", "the player model" },
            { "cores", "the health/stamina/Dead Eye cores" }, { "timescale", "the game speed (slow motion)" },
        };
        const string ShUrl = "https://www.dev-c.com/rdr2/scripthookrdr2/";
        const string VcUrl = "https://aka.ms/vs/17/release/vc_redist.x64.exe";

        static FixAction PluginOff(ScriptFile f) { return new FixAction { Kind = "pluginOff", Other = f.RelPath, Label = "Turn off " + f.Name }; }

        public static void Scripts(Analysis a)
        {
            string g = a.Store.GameDir;
            if (string.IsNullOrEmpty(g) || !Directory.Exists(g)) return;
            Diag.Step("reading script plugins");
            var files = AsiScan.ScanGame(g);
            Diag.Step("script plugins read: " + files.Count);
            a.Scripts = files;
            if (files.Count == 0) return;
            var ok = files.Where(f => f.Valid).ToList();
            int dotnet = files.Count(f => f.Managed);
            a.Facts.Add(files.Count + " script plugins read" + (dotnet > 0 ? " (" + dotnet + " .NET)" : "") + "; " + ok.Count(f => f.Natives.Count > 0) + " control shared game state");

            // damaged or 32-bit files never load
            foreach (var f in files.Where(f => !f.Valid && !f.Managed && !f.Skipped))
                Add(a, Severity.Medium, "Plugins", f.Name + " isn't a working plugin file",
                    f.RelPath + ": " + f.Error + ".\n\nThe ASI loader skips (or crashes on) files like this. It is usually an incomplete download, a file renamed to .asi, or a readme saved with the wrong extension.",
                    "Reinstall the plugin from its download, or turn it off.").Actions.Add(PluginOff(f));
            foreach (var f in ok.Where(f => !f.Is64 && !f.Managed))
                Add(a, Severity.High, "Plugins", f.Name + " is a 32-bit plugin — RDR2 is 64-bit, so it never loads",
                    f.RelPath + " is built for 32-bit Windows. A 64-bit game can't load it; some ASI loaders show an error box at start-up instead of skipping it.",
                    "Get the 64-bit build of the plugin, or turn it off.").Actions.Add(PluginOff(f));

            // ScriptHookRDR2: installed? new enough? made for this game build?
            string shPath = Path.Combine(g, "ScriptHookRDR2.dll");
            ScriptFile sh = File.Exists(shPath) ? AsiScan.Get(shPath, "ScriptHookRDR2.dll") : null;
            Func<ScriptFile, PeImport> shImport = f => f.Imports.FirstOrDefault(i => !i.Delay && i.Dll.Equals("ScriptHookRDR2.dll", StringComparison.OrdinalIgnoreCase));
            var needSh = ok.Where(f => shImport(f) != null).ToList();
            if (needSh.Count > 0 && sh == null)
                Add(a, Severity.High, "Plugins", needSh.Count + " plugin(s) need ScriptHookRDR2, which isn't installed",
                    "These plugins link to ScriptHookRDR2.dll, which isn't in the game folder, so Windows refuses to load them:\n  " + string.Join("\n  ", needSh.Select(f => f.RelPath)),
                    "Install ScriptHookRDR2 (" + ShUrl + "): copy ScriptHookRDR2.dll and dinput8.dll into the game folder.");
            if (sh != null && sh.Valid && sh.Exports.Count > 0)
                foreach (var f in needSh)
                {
                    var missing = shImport(f).Names.Where(n => !n.StartsWith("#") && !sh.Exports.Contains(n)).ToList();
                    if (missing.Count == 0) continue;
                    Add(a, Severity.High, "Plugins", f.Name + " needs a newer ScriptHookRDR2",
                        f.RelPath + " uses ScriptHookRDR2 functions that your ScriptHookRDR2.dll doesn't have:\n  " + string.Join("\n  ", missing.Take(8).Select(Demangle)) +
                        "\n\nWindows refuses to load a plugin when a function it links to is missing, so it silently does nothing (or the loader reports an error).",
                        "Update ScriptHookRDR2 (" + ShUrl + "), or turn the plugin off.").Actions.Add(PluginOff(f));
                }
            if (sh != null)
            {
                string build = Updates.GameBuild(g, a.VfsLog), shv = "";
                try { var fv = FileVersionInfo.GetVersionInfo(shPath); shv = (fv.ProductVersion ?? "") + " " + (fv.FileVersion ?? ""); } catch { }
                var mg = Regex.Match(build ?? "", @"1\.0\.(\d{3,4})\.(\d+)"); var ms = Regex.Match(shv, @"1\.0\.(\d{3,4})\.(\d+)");
                if (mg.Success && ms.Success && mg.Groups[1].Value != ms.Groups[1].Value)
                    Add(a, Severity.High, "Plugins", "ScriptHookRDR2 is for game build " + ms.Value + ", but the game is " + mg.Value,
                        "ScriptHookRDR2 is tied to the game build it was made for. With a different build it refuses to start scripts (\"unknown game version\") or crashes the game.",
                        "Download the ScriptHookRDR2 release for your game build (" + ShUrl + ").");
            }
            var dn = ok.Where(f => f.Managed && f.UsesDotNetHook).ToList();
            if (dn.Count > 0 && !Plugins.Scan(g).Any(p => p.Enabled && p.Name.StartsWith("ScriptHookRDR2DotNet", StringComparison.OrdinalIgnoreCase)))
                Add(a, Severity.High, "Plugins", dn.Count + " .NET script(s) need ScriptHookRDR2DotNet, which isn't installed",
                    "These scripts are written for ScriptHookRDR2DotNet, but ScriptHookRDR2DotNet.asi isn't in the game folder, so nothing runs them:\n  " + string.Join("\n  ", dn.Select(f => f.RelPath)),
                    "Install ScriptHookRDR2 .NET (ScriptHookRDR2DotNet.asi and its DLLs in the game folder).");

            // other DLLs a plugin can't start without
            foreach (var f in ok.Where(f => !f.Managed))
            {
                if (f.Packed) continue;
                var miss = AsiScan.MissingDlls(f, g).Where(d => !d.Equals("ScriptHookRDR2.dll", StringComparison.OrdinalIgnoreCase)).ToList();
                if (miss.Count == 0) continue;
                bool vc = miss.All(AsiScan.VcRuntime.Contains);
                Add(a, Severity.High, "Plugins", f.Name + " can't load: it needs " + string.Join(", ", miss),
                    f.RelPath + " links to " + string.Join(", ", miss) + ", which " + (miss.Count == 1 ? "isn't" : "aren't") + " next to it, in the game folder or in Windows. Windows refuses to load the plugin, so it silently does nothing." +
                    (vc ? "\n\nThese are part of the Microsoft Visual C++ Redistributable." : "\n\nUsually the plugin's download includes " + (miss.Count == 1 ? "that file" : "those files") + " and it wasn't copied along."),
                    vc ? "Install the Microsoft Visual C++ Redistributable (x64): " + VcUrl : "Copy the missing file(s) from the plugin's download into the game folder, or turn the plugin off.").Actions.Add(PluginOff(f));
            }

            // two scripts controlling the same thing
            foreach (var cat in AsiScan.Categories)
            {
                var users = ok.Where(f => f.Natives.ContainsKey(cat.Key)).ToList();
                // a plugin installed twice is reported on its own, so count each name once here
                var light = users.Where(f => !f.Heavy).GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToList();
                var heavy = users.Where(f => f.Heavy).GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToList();
                if (light.Count < 2) continue;
                string what = CatPhrase.ContainsKey(cat.Key) ? CatPhrase[cat.Key] : cat.Label.ToLowerInvariant();
                string title = light.Count == 2 ? light[0].Name + " and " + light[1].Name + " both control " + what : light.Count + " scripts all control " + what + ": " + string.Join(", ", light.Take(4).Select(f => f.Name)) + (light.Count > 4 ? ", …" : "");
                var sb = new StringBuilder();
                sb.AppendLine("Each of these scripts " + cat.Verb + ":");
                foreach (var f in light) sb.AppendLine("  " + f.RelPath + "  — " + string.Join(", ", f.Natives[cat.Key].Take(4)) + (f.Natives[cat.Key].Count > 4 ? ", …" : ""));
                sb.AppendLine();
                sb.AppendLine("Scripts run side by side and keep re-applying what they want, so they overwrite each other: " + what + " flickers, jumps back, or only one script's setting sticks, depending on which runs last. This is a frequent cause of 'my weather/time/filter mod stopped working'.");
                if (cat.Key == "screenfx" || cat.Key == "weather" || cat.Key == "time") sb.AppendLine("Visual mods (timecycles, visualsettings) can also look wrong while a script forces its own " + (cat.Key == "screenfx" ? "timecycle modifier" : cat.Key == "weather" ? "weather" : "time") + ".");
                if (heavy.Count > 0) sb.AppendLine("\nMenus/trainers that can also do this, but usually only when you use that option: " + string.Join(", ", heavy.Select(f => f.Name)) + ".");
                var switches = light.SelectMany(f => AsiScan.FeatureSwitches(f, cat.Key).Select(o => new { f, o })).ToList();
                if (switches.Count > 0)
                {
                    sb.AppendLine("\nSettings that look like the switch for this feature:");
                    foreach (var s in switches.Take(8)) sb.AppendLine("  " + Path.GetFileName(s.o.Ini) + ":  " + s.o.Key + "=" + s.o.Value);
                }
                var fd = Add(a, StrongCats.Contains(cat.Key) ? Severity.Medium : Severity.Low, "Plugins", title, sb.ToString().TrimEnd(),
                    "Keep one script in charge of " + what + ": turn the feature off in the other script's settings" + (switches.Count > 0 ? " (Sage can switch the options listed above)" : "") + ", or turn that script off.");
                foreach (var s in switches.Take(3))
                    fd.Actions.Add(new FixAction { Kind = "iniSet", Other = s.o.Ini + "\t" + s.o.Line + "\t" + s.o.Key + "\t" + s.o.Off, Label = "Set " + s.o.Key + "=" + s.o.Off + " (" + Path.GetFileName(s.o.Ini) + ")" });
                foreach (var f in light.Where(f => !f.Managed).Take(3)) fd.Actions.Add(PluginOff(f));
            }
        }

        /// Hotkeys from every mod config (INI/TXT/TOML/JSON): the same key in two mods, and mod keys the game also uses.
        public static void Keys(Analysis a)
        {
            string g = a.Store.GameDir;
            if (string.IsNullOrEmpty(g) || !Directory.Exists(g)) return;
            Diag.Step("reading hotkeys");
            a.Keys = KeyScan.Scan(g, null);
            Diag.Step("hotkeys read: " + a.Keys.Count);
            int kb = a.Keys.Count(b => b.OnKeyboard), act = a.Keys.Count(b => b.Active && b.Kind == BindKind.GameAction);
            if (a.Keys.Count > 0) a.Facts.Add(kb + " mod hotkeys and " + act + " game-action bindings found in " + a.Keys.Select(b => b.Owner).Distinct().Count() + " mods' settings");
            var conflicts = KeyScan.Conflicts(a.Keys, 0);
            foreach (var c in conflicts.Where(c => c.BetweenMods))
            {
                var fd = Add(a, Severity.Medium, "Plugins", c.Title, c.Detail, "Give each mod its own key. Sage shows the line in each file and changes it for you (a backup is kept) — or open the Keys tab to see the whole keyboard.");
                foreach (var b in c.Bindings.Where(b => b.File != null).Skip(1).Concat(c.Bindings.Where(b => b.File != null).Take(1)).Take(3))
                    fd.Actions.Add(new FixAction { Kind = "keyChange", Other = KeyRef(b), Label = "Change " + b.Owner + "'s " + b.Name + "…" });
                fd.Actions.Add(new FixAction { Kind = "openKeys", Other = c.Vk.ToString(), Label = "Show on the keyboard" });
            }
            var game = conflicts.Where(c => !c.BetweenMods).ToList();
            if (game.Count > 0)
            {
                var fd = Add(a, Severity.Low, "Plugins", game.Count + " mod hotkeys are also game controls",
                    "These mod keys do something in the game too (while playing on foot, on horseback or in a wagon):\n  " +
                    string.Join("\n  ", game.Take(14).Select(c => c.Title)) + (game.Count > 14 ? "\n  … and " + (game.Count - 14) + " more" : "") +
                    "\n\nOften that's on purpose (a mod prompt that only shows in its own situation). If pressing one does two things at once, move the mod's key.",
                    "Open the Keys tab: amber keys are shared with the game; click one to see both sides and change the mod's key.");
                fd.Actions.Add(new FixAction { Kind = "openKeys", Other = "", Label = "Open the Keys tab" });
            }
            var odd = a.Keys.Where(b => b.Active && b.Odd).ToList();
            foreach (var b in odd.Take(5))
            {
                var fd = Add(a, Severity.Low, "Plugins", b.Owner + ": " + b.Name + " = " + b.Raw + " isn't a normal key", b.Where + "  " + b.Setting + " = " + b.Raw + "\n\n" + (b.Note ?? "") + ". The mod may not react to it at all.", "Pick a real key for it.");
                if (b.File != null) fd.Actions.Add(new FixAction { Kind = "keyChange", Other = KeyRef(b), Label = "Change " + b.Name + "…" });
            }
        }

        static readonly string[] KnownLogs = { "asiloader.log", "scriptHookRDR2.log", "vfs.log", "modmanager.log", "poolmanager_crash.log", "shaderreplace.log" };

        /// More checks: other plugins' logs with errors, the same mod installed in two folders, Sage's merged mods not at the bottom.
        public static void Extra(Analysis a)
        {
            string g = a.Store.GameDir;
            if (string.IsNullOrEmpty(g) || !Directory.Exists(g)) return;
            // 1. logs written by plugins (Alt-Tab fix, heap/packfile adjusters, shader replacers…): recent errors
            foreach (var log in SafeFiles(g, "*.log"))
            {
                string n = Path.GetFileName(log);
                if (KnownLogs.Any(k => k.Equals(n, StringComparison.OrdinalIgnoreCase))) continue;
                DateTime when; try { when = File.GetLastWriteTime(log); } catch { continue; }
                if (DateTime.Now - when > TimeSpan.FromDays(21)) continue;
                var bad = LogReader.SafeLines(log).Where(l => Regex.IsMatch(l, @"\b(error|exception|fatal|failed|failure|crash(ed)?|access violation|not found|unsupported)\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(l, @"\b(0 errors?|no errors?|without errors?)\b", RegexOptions.IgnoreCase)).Take(200).ToList();
                if (bad.Count == 0) continue;
                Add(a, bad.Any(l => Regex.IsMatch(l, "fatal|crash|access violation", RegexOptions.IgnoreCase)) ? Severity.Medium : Severity.Low, "Logs",
                    n + " reports " + bad.Count + " problem line(s)",
                    n + " (written " + when.ToString("yyyy-MM-dd HH:mm") + " by a plugin) says:\n  " + string.Join("\n  ", bad.Take(6).Select(l => Util.Clip(l.Trim(), 180))) + (bad.Count > 6 ? "\n  …" : ""),
                    "Open the log next to RDR2.exe for the whole story. A plugin that logs errors at start-up is the first suspect when the game misbehaves.");
            }
            // 2. the same mod in two folders (same name and version, both on)
            foreach (var grp in a.Store.Mods.Where(m => m.Enabled && m.Info != null && m.Info.Name.Length > 3).GroupBy(m => m.Info.Name.Trim().ToLowerInvariant() + "|" + (m.Info.Version ?? "").Trim()).Where(x => x.Count() > 1))
            {
                var list = grp.ToList();
                var fd = Add(a, Severity.Medium, "Mod files", "\"" + list[0].Info.Name + "\" is in the list " + list.Count + " times",
                    "The same mod (name and version) is installed in " + list.Count + " folders, all switched on:\n  " + string.Join("\n  ", list.Select(m => m.Folder)) + "\n\nEvery file it changes is loaded twice; the lower copy wins. Usually a re-install into a new folder.",
                    "Keep one copy: turn the other off (or remove its folder in LML's Mod Manager).", list.Select(m => m.Folder).ToArray());
                foreach (var m in list.Take(list.Count - 1)) fd.Actions.Add(new FixAction { Kind = "disable", Mod = m.Folder, Label = "Turn off the copy in \"" + m.Folder + "\"" });
            }
            // 3. Sage's merged mods must stay below the mods they merged
            var last = a.Store.Mods.Where(m => m.Enabled).ToList();
            foreach (var mm in last.Where(m => m.Folder.StartsWith("Sage Merged", StringComparison.OrdinalIgnoreCase)))
            {
                int at = last.IndexOf(mm);
                var below = last.Skip(at + 1).Where(m => !m.Folder.StartsWith("Sage Merged", StringComparison.OrdinalIgnoreCase)).ToList();
                var mergedTargets = a.Targets.Where(t => t.Providers.Any(p => p.Mod == mm)).ToList();
                var beat = below.Where(m => mergedTargets.Any(t => t.Providers.Any(p => p.Mod == m))).ToList();
                if (beat.Count == 0) continue;
                var fd = Add(a, Severity.High, "Mod files", "Sage's merged mod \"" + mm.Folder + "\" isn't below the mods it merged",
                    string.Join(", ", beat.Select(m => m.DisplayName)) + " sit lower in the list and replace the merged file again, so the merge has no effect.",
                    "Move the merged mod to the bottom.", mm.Folder);
                fd.Actions.Add(new FixAction { Kind = "moveBottom", Mod = mm.Folder, Label = "Move \"" + mm.Folder + "\" to the bottom" });
            }
        }

        /// Identifies a binding across a rescan: file, line, column and the value Sage read there.
        public static string KeyRef(ModBinding b) { return b.File + "\t" + b.Line + "\t" + b.Start + "\t" + b.Raw; }

        /// "?nativeInit@@YAX_K@Z" → "nativeInit"
        static string Demangle(string n) { var m = Regex.Match(n, @"^\?([A-Za-z_][A-Za-z0-9_]*)@@"); return m.Success ? m.Groups[1].Value : n; }

        public static void Quirks(Analysis a)
        {
            string g = a.Store.GameDir, lml = a.Store.LmlDir;
            // 1. more than one gameconfig.xml → the classic "Unknown error FFFFFFFF" crash at start-up
            var gcSources = new List<string>(); var gcMods = new List<ModEntry>(); Target gcTarget = null;
            foreach (var t in a.Targets.Where(IsGameconfig))
                foreach (var m in t.DistinctMods().Where(m => m.Enabled)) { gcSources.Add("mod \"" + m.DisplayName + "\"  → " + t.Display); gcMods.Add(m); gcTarget = gcTarget ?? t; }
            foreach (var sub in new[] { "replace", "stream" })
            {
                string d = lml != null ? Path.Combine(lml, sub) : null;
                if (d != null && Directory.Exists(d)) foreach (var f in SafeFilesDeep(d, "gameconfig.xml")) gcSources.Add("loose file lml\\" + sub + f.Substring(d.Length));
            }
            foreach (var loose in new[] { Path.Combine(g, "gameconfig.xml"), Path.Combine(g, "x64", "data", "gameconfig.xml"), Path.Combine(g, "update", "common", "data", "gameconfig.xml") })
                if (File.Exists(loose)) gcSources.Add("loose file " + loose.Substring(g.Length).TrimStart('\\', '/'));
            if (gcSources.Count >= 2)
            {
                var f = Add(a, Severity.Critical, "Environment", "Two or more gameconfig.xml files are active (" + gcSources.Count + ") — the game crashes with \"Unknown error FFFFFFFF\"",
                    "Only one gameconfig.xml may be installed. With two or more, RDR2 typically fails at start-up with the \"Unknown error: FFFFFFFF\" message (or freezes on the loading screen).\n\nActive copies:\n  " + string.Join("\n  ", gcSources) +
                    "\n\nMods that ship a gameconfig.xml (performance packs, big content mods) usually only raise pool sizes, so their changes can be combined.",
                    "Merge them into one (Sage keeps the larger value of every pool), or keep just one and turn the others' copy off. Delete loose copies outside lml.",
                    gcMods.Select(m => m.Folder).Distinct().ToArray());
                if (gcTarget != null && gcMods.Distinct().Count() >= 2)
                {
                    f.Actions.Add(new FixAction { Kind = "mergeXml", Other = gcTarget.Key, Label = "Merge into one gameconfig.xml…" });
                    var keep = gcTarget.Winner.Mod;
                    f.Actions.Add(new FixAction { Kind = "excludeMany", Label = "Keep only " + keep.DisplayName + "'s gameconfig.xml", Other = string.Join("\n", gcMods.Distinct().Where(m => m != keep).Select(m => m.Folder + "\t" + gcTarget.Key)) });
                }
            }
            // 2. gameconfig.xml made for another game build (also crashes at start-up)
            var gcWin = a.Targets.Where(IsGameconfig).Select(t => t.Winner).FirstOrDefault(w => w != null && w.Mod.Enabled);
            string build = Updates.GameBuild(g, a.VfsLog);
            if (gcWin != null && build != null && gcWin.Source != null && File.Exists(gcWin.Source))
            {
                try
                {
                    string text = File.ReadAllText(gcWin.Source);
                    var m = Regex.Match(string.Join(" ", Regex.Matches(text, @"<!--(.*?)-->", RegexOptions.Singleline).Cast<Match>().Select(x => x.Groups[1].Value)), @"(?:build|version|patch|update|game|for)\D{0,15}(?:1\.0\.)?(1[1-9]\d\d)(?:\.(\d+))?", RegexOptions.IgnoreCase);
                    var gb = Regex.Match(build, @"1\.0\.(\d{4})");
                    if (m.Success && gb.Success && m.Groups[1].Value != gb.Groups[1].Value)
                        Add(a, Severity.High, "Environment", "gameconfig.xml looks made for game build " + m.Groups[1].Value + ", you run " + build,
                            "The gameconfig.xml in use (from \"" + gcWin.Mod.DisplayName + "\") mentions build " + m.Groups[1].Value + ". A gameconfig.xml written for a different game version is a common cause of crashes at start-up after a game update.",
                            "Get the version of that mod made for your game build, or remove its gameconfig.xml until it's updated.", gcWin.Mod.Folder);
                }
                catch { }
            }
            // 3. the same ASI plugin in two places → loaded twice
            // (identical copies are already reported above as "Same ASI plugin installed twice")
            var asi = Plugins.Scan(g).Where(p => p.Enabled).GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1)
                       .Where(x => x.Select(p => { try { return Analyzer.Md5(p.FullPath); } catch { return p.FullPath; } }).Distinct().Count() > 1).ToList();
            if (asi.Count > 0)
                Add(a, Severity.High, "Environment", asi.Count + " ASI plugin(s) installed twice, in different versions",
                    "The ASI loader loads the game folder, scripts\\ and plugins\\, so a plugin present in two of them runs twice — double hooks usually crash at start-up or when the script starts:\n  " +
                    string.Join("\n  ", asi.Select(x => x.Key + ":  " + string.Join("  +  ", x.Select(p => p.RelPath)))),
                    "Keep one copy of each (Plugins tab).");
            // 4. paths too long for Windows (260 characters): LML and the game can't open those files
            if (lml != null && Directory.Exists(lml))
            {
                var tooLong = new List<string>(); bool failed = false;
                try { foreach (var f in Directory.EnumerateFiles(lml, "*", SearchOption.AllDirectories)) if (f.Length >= 260) { tooLong.Add(f.Substring(lml.Length).TrimStart('\\', '/')); if (tooLong.Count > 200) break; } }
                catch (PathTooLongException) { failed = true; }
                catch { }
                if (tooLong.Count > 0 || failed)
                    Add(a, Severity.Medium, "Mod files", (failed ? "Some" : tooLong.Count.ToString()) + " mod file path(s) are longer than Windows' 260-character limit",
                        "Files with paths this long can't be opened by LML or the game, so they are silently missing in game.\n" + string.Join("\n", tooLong.Take(10).Select(x => "  …\\" + Util.Clip(x, 150))),
                        "Shorten the long folder names inside those mods, or move the game to a shorter path (for example D:\\Games\\RDR2).");
            }
            // 5. LML can't save its own list
            string mx = a.Store.ModsXmlPath;
            if (mx != null && File.Exists(mx))
            {
                try
                {
                    if ((File.GetAttributes(mx) & FileAttributes.ReadOnly) != 0)
                        Add(a, Severity.Medium, "Environment", "mods.xml is read-only", "LML's Mod Manager can't save your load order while lml\\mods.xml has the read-only attribute, so changes you make there are lost.", "Right-click lml\\mods.xml → Properties → untick Read-only.");
                    else using (new FileStream(mx, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) { }
                }
                catch (UnauthorizedAccessException)
                {
                    Add(a, Severity.High, "Environment", "The lml folder is write-protected", "Windows refuses changes to lml\\mods.xml (typical when the game is under Program Files, or a folder-protection/antivirus feature blocks it). LML's Mod Manager can't save, and neither can Sage.", "Move the game out of Program Files (Steam → Settings → Storage), or allow LML's Mod Manager in your antivirus' protected-folders list.");
                }
                catch { }
            }
            // 6. duplicate XML/meta files: only one copy is used, but they can often be merged
            // (graphics files are tuned as a set — they aren't offered for merging)
            var dup = a.Conflicts.Where(t => t.Key.StartsWith("R|") && !IsGameconfig(t) && !t.Class.Graphics && Regex.IsMatch(t.Display ?? "", @"\.(xml|meta|ymt)$", RegexOptions.IgnoreCase))
                        .Where(t => t.DistinctMods().Count(m => m.Enabled) >= 2 && t.Providers.All(p => p.Source != null && File.Exists(p.Source) && XmlMerge.IsTextXml(p.Source)))
                        .Where(t => t.Providers.Select(p => { try { return new FileInfo(p.Source).Length + ":" + File.ReadAllText(p.Source).GetHashCode(); } catch { return p.Source; } }).Distinct().Count() > 1)
                        .ToList();
            foreach (var t in dup.Take(30))
            {
                var mods = t.DistinctMods().Where(m => m.Enabled).ToList();
                var f = Add(a, Severity.Low, "Conflict", "\"" + Path.GetFileName(t.Display) + "\" is replaced by " + mods.Count + " mods — the copies can be merged",
                    "Only the copy from \"" + t.Winner.Mod.DisplayName + "\" is used; the changes in " + string.Join(", ", mods.Where(m => m != t.Winner.Mod).Select(m => "\"" + m.DisplayName + "\"")) + " are lost.\n" +
                    "Sage can merge them: entries only one mod has are kept, and where both change the same value the load-order winner's value stays.",
                    "Merge… shows every decision before anything is written; the result is a small mod of its own at the bottom of the list.", mods.Select(m => m.Folder).ToArray());
                f.Actions.Add(new FixAction { Kind = "mergeXml", Other = t.Key, Label = "Merge " + Path.GetFileName(t.Display) + "…" });
            }
        }

        // ------------------------------------------------------------------ texture memory
        public static void Textures(Analysis a)
        {
            long total = 0; var huge = new List<Tuple<string, ModEntry, long>>();
            foreach (var t in a.Targets)
            {
                string disp = t.Display ?? "";
                if (!disp.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)) continue;
                var w = t.Winner; long sz = 0;
                try { if (w.Source != null && File.Exists(w.Source)) sz = new FileInfo(w.Source).Length; } catch { }
                if (sz <= 0) continue;
                var st = a.StatsOf(w.Mod); st.TextureBytes += sz; st.TextureFiles++;
                total += sz;
                if (sz >= 150L * 1024 * 1024) huge.Add(Tuple.Create(disp, w.Mod, sz));
            }
            if (total <= 0) return;
            var top = a.Store.Mods.Where(m => m.Enabled).Select(m => new { m, b = a.StatsOf(m).TextureBytes, n = a.StatsOf(m).TextureFiles }).Where(x => x.b > 0).OrderByDescending(x => x.b).ToList();
            a.Facts.Add("Replacement textures: " + Util.HumanSize(total) + " in " + top.Sum(x => x.n) + " .ytd file(s) from " + top.Count + " mod(s)");
            string list = string.Join("\n", top.Take(10).Select(x => "  " + Util.HumanSize(x.b).PadLeft(9) + "  " + x.m.DisplayName + " (" + x.n + " file" + (x.n == 1 ? "" : "s") + ")"));
            const long GB = 1024L * 1024 * 1024;
            if (total >= GB * 3 / 2)
                Add(a, total >= 3 * GB ? Severity.Medium : Severity.Low, "Graphics", "Texture mods put about " + Util.HumanSize(total) + " of textures in the game",
                    "These .ytd texture dictionaries replace the game's own when they are needed, so the extra video memory is the difference from vanilla. HD texture packs often make that 2–4× the original.\n" +
                    "Too much texture data shows up as stutter, textures loading late or staying blurry, and crashes after playing a while — usually not right at start-up.\n\nLargest:\n" + list,
                    "If you see those symptoms: watch VRAM use (the in-game settings meter or an overlay), lower Texture Quality one step, or turn off the largest pack and compare. Troubleshoot → Find the culprit with \"Models and Textures\" ticked narrows it down.",
                    top.Take(10).Select(x => x.m.Folder).ToArray());
            if (huge.Count > 0)
                Add(a, Severity.Low, "Graphics", huge.Count + " very large texture file(s) (150 MB or more each)",
                    "Single texture dictionaries this big take long to stream in and are a common cause of hitches when they first load:\n" +
                    string.Join("\n", huge.OrderByDescending(h => h.Item3).Take(12).Select(h => "  " + Util.HumanSize(h.Item3).PadLeft(9) + "  " + h.Item1 + "  (" + h.Item2.DisplayName + ")")),
                    "Fine on GPUs with plenty of VRAM. If you get hitches in the places that use them, look for a lower-resolution version of the mod.",
                    huge.Select(h => h.Item2.Folder).Distinct().ToArray());
        }

        public static void Graphics(Analysis a)
        {
            var gfx = a.Targets.Where(t => t.Kind == "R" && t.Class.Graphics).ToList();
            var core = gfx.Where(t => CoreFamilies.Contains(t.Class.Family)).ToList();
            var winners = core.GroupBy(t => t.Winner.Mod).OrderByDescending(x => x.Count()).ToList();
            if (winners.Count > 1)
            {
                var sb = new StringBuilder("Your final lighting/weather configuration is stitched together from " + winners.Count + " mods:\n");
                foreach (var w in winners) sb.AppendLine("  " + N(w.Key) + " " + Pos(a, w.Key) + " supplies " + w.Count() + ": " + string.Join(", ", w.Take(5).Select(t => Path.GetFileName(t.Display))) + (w.Count() > 5 ? ", …" : ""));
                var vsT = core.FirstOrDefault(t => t.Key.EndsWith("visualsettings.dat"));
                var wT = core.Where(t => Regex.IsMatch(t.Display, @"/w_[a-z_]+\.xml$")).GroupBy(t => t.Winner.Mod).OrderByDescending(x => x.Count()).FirstOrDefault();
                var tmT = core.Where(t => Regex.IsMatch(t.Display, @"timecycle_mods_\d*\.xml$")).Select(t => t.Winner.Mod).FirstOrDefault();
                if (vsT != null && wT != null && vsT.Winner.Mod != wT.Key)
                    sb.AppendLine("\nKEY MISMATCH: visualsettings.dat comes from " + N(vsT.Winner.Mod) + ", but the per-weather timecycles (w_*.xml, " + wT.Count() + " files) come from " + N(wT.Key) + (tmT != null && tmT != wT.Key ? "; timecycle_mods from " + N(tmT) : "") + ". Exposure, bloom and sky constants in visualsettings.dat are tuned for a specific set of timecycles.");
                sb.AppendLine("\nvisualsettings.dat, the w_*.xml weather timecycles, timecycle_mods and weather*.xml are authored as one matched set. When they come from different packs the game still runs, but specific weathers, times of day or regions look wrong (flashing brightness, purple/black skies, blown-out bloom, fog popping) — which is exactly the kind of bug that only shows up 'sometimes'.");
                var lf = Add(a, Severity.High, "Graphics", "Lighting/weather config is a mix of " + winners.Count + " different mods", sb.ToString(),
                    "Pick ONE lighting/weather pack as your base. Then either let it win everything (move it below the others), or keep the other mods but exclude their visualsettings/timecycle files (Sage: Details tab → right-click file → Exclude from this mod).", winners.Select(w => w.Key.Folder).ToArray());
                // "Make X the only lighting source": exclude, from every other mod, the lighting/weather files X also provides.
                // candidates: mods that ship a complete lighting set (visualsettings + several weather timecycles) first
                var provides = core.SelectMany(t => t.DistinctMods().Select(m => new { m, t })).GroupBy(x => x.m)
                    .Select(g2 => new { M = g2.Key, Count = g2.Count(), Complete = g2.Any(x => x.t.Key.EndsWith("visualsettings.dat")) && g2.Count(x => Regex.IsMatch(x.t.Display, @"/w_[a-z_]+\.xml$")) >= 5 })
                    .OrderByDescending(x => x.Complete).ThenByDescending(x => x.Count).ToList();
                var cands = provides.Where(x => x.Complete).Select(x => x.M).Take(2).ToList();
                if (cands.Count == 0) cands = winners.Take(2).Select(w => w.Key).ToList();
                if (provides.Count(x => x.Complete) > 1) sb.AppendLine("\n" + provides.Count(x => x.Complete) + " complete lighting packs are enabled (" + string.Join(", ", provides.Where(x => x.Complete).Select(x => N(x.M))) + "); normally only one should be.");
                foreach (var cand in cands)
                {
                    var baseKeys = new HashSet<string>(core.Where(t => t.Providers.Any(p => p.Mod == cand)).Select(t => t.Key));
                    var keep = new HashSet<ModEntry>(a.Store.Mods.Where(x => x != cand && (SameAuthor(x, cand) || IsPatchFor(x, cand))));
                    var keptCore = keep.Where(k => core.Any(t => t.Providers.Any(p => p.Mod == k))).ToList();
                    if (keptCore.Count > 0) sb.AppendLine("\nKept as part of " + N(cand) + " (same author or patch): " + string.Join(", ", keptCore.Select(N)));
                    var plan = core.Where(t => baseKeys.Contains(t.Key)).SelectMany(t => t.DistinctMods().Where(x => x != cand && !keep.Contains(x)).Select(x => new { M = x, K = t.Key })).GroupBy(x => x.M).ToList();
                    var unowned = core.Where(t => !baseKeys.Contains(t.Key) && t.Winner.Mod != cand).ToList();
                    if (plan.Count == 0) continue;
                    lf.Actions.Add(new FixAction { Kind = "excludeMany", Mod = cand.Folder, Other = string.Join("\n", plan.SelectMany(g => g.Select(x => x.M.Folder + "\t" + x.K))),
                        Label = "Make " + Util.Clip(cand.DisplayName, 34) + " the only lighting source (" + plan.Sum(g => g.Count()) + " files in " + plan.Count + " mod" + (plan.Count > 1 ? "s" : "") + ")" });
                    if (cand == cands[0] && unowned.Count > 0)
                        sb.AppendLine("\nNote: " + unowned.Count + " lighting file(s) are not part of " + N(cand) + " and would stay with other mods: " + string.Join(", ", unowned.Take(6).Select(t => Path.GetFileName(t.Display))));
                }
                lf.Detail = sb.ToString();
            }
            // partially applied graphics mods
            foreach (var m in a.Store.Mods.Where(x => x.Enabled))
            {
                var mine = gfx.Where(t => t.Class.Family != "Weather particles" && t.Providers.Any(p => p.Mod == m)).ToList();
                if (mine.Count < 2) continue;
                var lost = mine.Where(t => t.Winner.Mod != m && !SameAuthor(t.Winner.Mod, m)).ToList();
                var won = mine.Count - lost.Count;
                if (lost.Count == 0 || won == 0) continue;
                var by = lost.GroupBy(t => t.Winner.Mod).Select(x => N(x.Key) + " (" + x.Count() + ")");
                Add(a, Severity.High, "Graphics", N(m) + " is only partly applied (" + won + " of " + mine.Count + " graphics files)",
                    "Files of " + N(m) + " that are overridden: " + string.Join(", ", lost.Take(10).Select(t => Path.GetFileName(t.Display))) + (lost.Count > 10 ? ", …" : "") + "\nOverridden by: " + string.Join(", ", by) +
                    "\nIts remaining files still load, so the game runs a half-and-half version of it combined with the other mod's settings.",
                    "Either let it win completely (move it below " + string.Join(", ", lost.Select(t => t.Winner.Mod).Distinct().Select(N)) + ") or disable it.", m.Folder);
            }
            // visualsettings tug of war
            var vs = a.Targets.FirstOrDefault(t => t.Key.EndsWith("visualsettings.dat"));
            if (vs != null && vs.DistinctMods().Count >= 3)
                Add(a, Severity.Medium, "Graphics", vs.DistinctMods().Count + " mods ship their own visualsettings.dat — only the copy from " + N(vs.Winner.Mod) + " is used",
                    "Order: " + string.Join(" → ", vs.DistinctMods().Select(m => N(m) + " " + Pos(a, m))) + "\nAll the others' TAA, bloom, sky and tonemapping tweaks are discarded, but their other files (timecycles, water, LOD) still apply on top of " + N(vs.Winner.Mod) + "'s visualsettings.",
                    "Merge the lines you want into one visualsettings.dat, or keep only the pack whose timecycles match the winner.", vs.DistinctMods().Select(m => m.Folder).ToArray());
            // timecycle modifier zones
            var tcm = a.Store.Mods.Where(m => m.Enabled && m.Info != null && m.Info.Entries.Any(e => e.Kind == EntryKind.Data && e.DataType.Equals("TIMECYCLEMOD_FILE", StringComparison.OrdinalIgnoreCase) && a.StatsOf(m).MissingFiles.All(x => !x.StartsWith(e.FilePath)))).ToList();
            if (tcm.Count >= 2)
                Add(a, Severity.Medium, "Graphics", tcm.Count + " mods add timecycle modifier zones on top of the base weather",
                    string.Join(", ", tcm.Select(N)) + "\nTIMECYCLEMOD files (plus their *_box.ymap volumes) switch on only in certain places or conditions. They were tuned against their author's own visualsettings/weather, so on another base they can make a town, interior or region suddenly darker, brighter or tinted.",
                    "If your bug is location-specific, disable these one at a time (Sage: right-click → Disable) and revisit that spot.", tcm.Select(m => m.Folder).ToArray());
            // Graphics-affecting ASIs
            var gAsi = a.AsiFiles.Select(Path.GetFileName).Where(f => Knowledge.GraphicsAsi.IsMatch(f)).ToList();
            if (gAsi.Count > 0 || a.Logs.ShaderReplace != null)
            {
                string d = "ASI plugins that also change rendering (outside LML's load order): " + (gAsi.Count > 0 ? string.Join(", ", gAsi) : "none by name");
                if (a.Logs.ShaderReplace != null)
                {
                    var rm = Regex.Match(a.Logs.ShaderReplace, @"Renderer:\s*(\S+)"); var cnt = Regex.Matches(a.Logs.ShaderReplace, @"\[REPLACED\]").Count;
                    var first = a.Logs.ShaderReplace.Split('\n').FirstOrDefault() ?? "";
                    d += "\nShaderReplace.log: \"" + first.Trim() + "\" replaced " + cnt + " shader(s) on " + (rm.Success ? rm.Groups[1].Value : "?") + ". Replaced shaders apply only to that renderer and are tied to a game build; switching API (Vulkan/DX12) or a game update changes the result.";
                }
                Add(a, Severity.Info, "Graphics", "Rendering is also modified by ASI plugins", d, "When hunting a graphical bug, temporarily rename these to .asi.off to rule them out.");
            }
        }

        // ------------------------------------------------------------------ logs
        public static void LogFindings(Analysis a)
        {
            var L = a.Logs;
            if (L.ModManagerLogTime.HasValue) a.Facts.Add("ModManager.log (last launch): " + L.ModManagerLogTime.Value.ToString("yyyy-MM-dd HH:mm") + ", " + L.Warnings + " warnings, " + L.Errors + " errors");
            if (L.Errors > 0)
                Add(a, Severity.High, "Logs", "LML reported " + L.Errors + " error(s) at last launch", string.Join("\n", L.ErrorLines), "Look up the mod named in each line.");
            if (L.PoolCrashPools.Count > 0)
            {
                var gc = a.Targets.Where(t => t.Key.EndsWith("/gameconfig.xml")).ToList();
                foreach (var pool in L.PoolCrashPools)
                {
                    string detail = "PoolManager_Crash.log shows the '" + pool + "' pool overflowing" + (File.Exists(Path.Combine(a.Store.GameDir, "PoolManager_Crash.log")) ? " (last entry " + File.GetLastWriteTime(Path.Combine(a.Store.GameDir, "PoolManager_Crash.log")).ToString("yyyy-MM-dd HH:mm") + ")" : "") + ".";
                    Severity sev = Severity.High; string fix = "Raise '" + pool + "' in the winning gameconfig.xml (or let PoolManager.asi raise it).";
                    if (gc.Count > 0)
                    {
                        var t = gc[0]; var win = t.Winner;
                        string txt = ""; try { txt = File.ReadAllText(win.Source); } catch { }
                        var m = Regex.Match(txt, "<PoolName>\\s*" + Regex.Escape(pool) + "\\s*</PoolName>\\s*<PoolSize\\s+value=\"(\\d+)\"", RegexOptions.IgnoreCase);
                        detail += "\nThe gameconfig.xml in use comes from " + N(win.Mod) + " (" + Util.Clip(win.Entry.FilePath, 60) + ")" + (t.IsConflict ? ", overriding " + string.Join(", ", t.DistinctMods().Where(x => x != win.Mod).Select(N)) : "") + ".";
                        if (m.Success) detail += "\nIt sets " + pool + " = " + m.Groups[1].Value + ", which was still not enough.";
                        else { detail += "\nIt does not define " + pool + " at all, so the vanilla size applies."; sev = Severity.Critical; }
                        try { if (File.GetLastWriteTime(win.Source) > File.GetLastWriteTime(Path.Combine(a.Store.GameDir, "PoolManager_Crash.log"))) detail += "\n(That gameconfig.xml was edited after the last crash entry — if it hasn't crashed since, it may already be fixed.)"; } catch { }
                    }
                    var losers = a.Store.Mods.Where(mm => mm.Enabled && mm.Info != null && mm.Info.Entries.Any(e => e.GamePath.EndsWith("gameconfig.xml", StringComparison.OrdinalIgnoreCase))).ToList();
                    foreach (var lm in losers.Where(x => a.StatsOf(x).MissingFiles.Any(f => f.IndexOf("gameconfig", StringComparison.OrdinalIgnoreCase) >= 0)))
                        detail += "\n" + N(lm) + " declares its own gameconfig.xml but the file is missing from its folder.";
                    Add(a, sev, "Logs", "Crash evidence: '" + pool + "' pool overflow", detail + "\n\nThis is a stability problem (crashes/props or weapons not spawning), not a graphical one.", fix, gc.Count > 0 ? gc[0].Winner.Mod.Folder : null);
                }
            }
            var V = a.VfsLog = VfsLogFacts.Read(a.Store.GameDir);
            if (V != null)
            {
                a.Facts.Add("vfs.log " + V.Time.Value.ToString("yyyy-MM-dd HH:mm") + ": " + (V.LmlBanner ?? "?") + (V.GameVersion != null ? ", game " + V.GameVersion : "") + ", " + V.Warnings + " warnings, " + V.Errors + " errors");
                if (V.BuildNotRecognised)
                    Add(a, Severity.Critical, "Logs", "vfs.asi did not recognise your game build — mods were NOT loaded", "vfs.log says the game build is not recognised, so vfs.asi skipped hooking and the game started without LML mods.", "Get a vfs.asi that supports your game version" + (V.GameVersion != null ? " (" + V.GameVersion + ")" : "") + ".");
                if (V.CrashHashes.Count > 0 || V.CrashLines.Count > 0)
                {
                    var hits = new List<string>(); var mods = new HashSet<string>();
                    foreach (var h in V.CrashHashes)
                    {
                        var ts = a.Targets.Where(t => t.Key.StartsWith("S|" + h)).ToList();
                        if (ts.Count == 0) { hits.Add("0x" + h.ToUpperInvariant() + " — not a streamed file of any enabled LML mod (vanilla asset or another loader)"); continue; }
                        foreach (var t in ts) { hits.Add("0x" + h.ToUpperInvariant() + " = " + t.Display + " — used from " + N(t.Winner.Mod) + (t.IsConflict ? " (also in " + string.Join(", ", t.DistinctMods().Where(m => m != t.Winner.Mod).Select(N)) + ")" : "")); mods.Add(t.Winner.Mod.Folder); }
                    }
                    Add(a, Severity.High, "Logs", "vfs.asi's crash guard caught " + V.CrashLines.Count + " fault(s) in game data",
                        (hits.Count > 0 ? "Broken assets, matched to your mods by name hash:\n" + string.Join("\n", hits) + "\n\n" : "") + "Log lines:\n" + string.Join("\n", V.CrashLines.Take(8)) +
                        "\n\nThe game kept running by skipping the bad data, which often shows up as missing/stretched models or textures, or a graphics glitch in one area.",
                        hits.Count > 0 ? "Re-download the mod that ships the asset, or disable it to confirm." : "Note what you were doing at that time; the address points at game code, not a mod file.", mods.ToArray());
                }
                if (V.SizeLimitHit)
                    Add(a, Severity.Low, "Logs", "vfs.log hit its size limit", "Once the cap is reached, only errors are written, so later evidence may be missing.", "Raise LogMaxMB in lml.ini (0 = no limit) while diagnosing.");
                if (V.NotStreamable.Count > 0)
                {
                    var byMod = V.NotStreamable.GroupBy(x => x.Split('/')[0]).OrderByDescending(x => x.Count()).ToList();
                    Add(a, Severity.Low, "Mod files", V.NotStreamable.Count + " streamed file(s) LML could not register (unsupported file type)",
                        string.Join("\n", byMod.Take(10).Select(x => "  " + x.Key + ": " + x.Count() + " — e.g. " + Util.Clip(x.First().Substring(x.Key.Length).TrimStart('/'), 80))) +
                        "\n\nThese are usually readmes, previews or option folders inside a streaming folder. Harmless, but if a real asset is listed, it isn't loading.", "");
                }
                if (V.Experimental.Count > 0)
                    Add(a, Severity.Info, "Logs", V.Experimental.Count + " experimental overwrite(s) logged by vfs.asi", string.Join("\n", V.Experimental.Take(15)) + "\n\nThese go through LML's experimental bulk-overwrite path (often legacy replace-folder files); if something looks wrong in game, check these first.", "");
                if (V.Time.HasValue && a.Logs.ModManagerLogTime.HasValue && a.Logs.ModManagerLogTime.Value - V.Time.Value > TimeSpan.FromDays(2))
                    Add(a, Severity.Low, "Logs", "vfs.log is older than the last launch (" + V.Time.Value.ToString("yyyy-MM-dd") + " vs " + a.Logs.ModManagerLogTime.Value.ToString("yyyy-MM-dd") + ")",
                        "The current vfs.asi" + (a.Lml != null ? " (" + a.Lml.Short + ")" : "") + " did not update vfs.log at the last launch" + (V.LmlBanner != null ? "; the log was written by \"" + V.LmlBanner + "\"" : "") + ". Its evidence describes an earlier setup.",
                        a.Lml != null && a.Lml.Kind == "community" ? "Check the rewrite's logging options in lml.ini (log level / LogMaxMB)." : "Rename vfs.log and launch once to get a fresh one.");
            }
            if (L.ScriptErrorsByAsi.Count > 0)
                Add(a, Severity.Medium, "Logs", "ScriptHookRDR2 reported script errors in " + L.ScriptErrorsByAsi.Count + " plugin(s)", string.Join("\n", L.ScriptErrorsByAsi.Select(kv => kv.Key + " — " + kv.Value + "×")), "Update or remove those plugins; ScriptHook stops a script after it errors.");
            if (L.NativeErrors > 0)
                Add(a, Severity.Low, "Logs", L.NativeErrors + " 'Error executing native' lines in ScriptHookRDR2.log", "A script called a native function with bad arguments, usually an outdated script. Not related to LML file mods.", "Note when they appear (time in log) and match them to what you were doing.");
            if (L.AsiLoaderFailures.Count > 0)
                Add(a, Severity.High, "Logs", "ASI loader failed to load " + L.AsiLoaderFailures.Count + " plugin(s)", string.Join("\n", L.AsiLoaderFailures), "Usually a missing dependency (ScriptHookRDR2.dll, VC++ runtime) or a 32-bit plugin.");
        }
    }
}
