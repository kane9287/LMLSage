using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LmlSage
{
    /// More for the Plugins tab: search, sorting, a details pane, plugin profiles, "everything off but the essentials", copy list.
    public partial class MainForm
    {
        TextBox tbPlugFind; RichTextBox rtPlug; int plugSortCol = -1; bool plugSortDesc;

        static readonly Regex Essential = new Regex(@"^(vfs|PoolManager|PackfileLimitAdjuster|HeapAdjuster|PedMemoryBudget|ScriptHookRDR2DotNet|RedLua|AltTabBlackScreenFix)", RegexOptions.IgnoreCase);

        void BuildPluginsExtras(FlowLayoutPanel bar, Action<string, string, EventHandler> ab)
        {
            tbPlugFind = new TextBox { Width = 160, Margin = new Padding(8, 2, 6, 0) };
            tipMain.SetToolTip(tbPlugFind, "Filter by name, folder, version or notes");
            tbPlugFind.TextChanged += (s, e) => FillPlugins();
            bar.Controls.Add(new Label { Text = "Find:", AutoSize = true, Margin = new Padding(8, 5, 0, 0) });
            bar.Controls.Add(tbPlugFind);
            ab("Open its INI", "Open the selected plugin's settings file", (s, e) => { var p = SelectedPlugin(); if (p == null) return; var ini = PluginInis(p).FirstOrDefault(); if (ini != null) OpenPath(ini); else MessageBox.Show(this, "No settings file found for " + p.Name + ".", "Plugins"); });
            ab("Show in folder", "Open the folder the plugin is in", (s, e) => { var p = SelectedPlugin(); if (p != null) OpenPath(Path.GetDirectoryName(p.FullPath)); });
            ab("Find on Nexus", "Search Nexus for the selected plugin", (s, e) => { var p = SelectedPlugin(); if (p != null) SettingsDialog.Open("https://www.nexusmods.com/reddeadredemption2/search/?gsearch=" + Uri.EscapeDataString(Path.GetFileNameWithoutExtension(p.Name)) + "&gsearchtype=mods"); });
            var prof = new DropButton { Caption = "", Text = "Profiles ▾", AutoSize = true, Margin = new Padding(0, 0, 5, 4) };
            prof.Click += (s, e) => PluginProfileMenu(prof);
            tipMain.SetToolTip(prof, "Save which plugins are on, and switch between sets (for example \"everything\" and \"just the fixes\")");
            bar.Controls.Add(prof);
            ab("Only essentials on", "Turn every plugin off except LML and memory/limit fixes (PoolManager, PackfileLimitAdjuster…) — for tracking down a crash. The current set is saved as a profile first.", (s, e) => EssentialsOnly());
            ab("Copy list", "Copy the plugin list (name, version, on/off) to the clipboard", (s, e) => { try { Clipboard.SetText(string.Join("\r\n", plugins.Select(p => (p.Enabled ? "[on]  " : "[off] ") + p.RelPath + (p.Version.Length > 0 ? "  " + p.Version : "")))); Log("Plugin list copied"); } catch { } });
        }

        PluginInfo SelectedPlugin() { return lvPlugins != null && lvPlugins.SelectedItems.Count > 0 ? lvPlugins.SelectedItems[0].Tag as PluginInfo : null; }

        List<string> PluginInis(PluginInfo p)
        {
            var sf = analysis != null ? analysis.Scripts.FirstOrDefault(x => x.RelPath.Equals(p.RelPath, StringComparison.OrdinalIgnoreCase)) : null;
            if (sf != null && sf.Inis.Count > 0) return sf.Inis;
            return store != null ? AsiScan.FindInis(Path.Combine(store.GameDir, p.RelPath)) : new List<string>();
        }

        bool PluginMatches(PluginInfo p, string notes)
        {
            string f = tbPlugFind != null ? tbPlugFind.Text.Trim() : "";
            return f.Length == 0 || (p.RelPath + " " + p.Version + " " + p.Product + " " + p.Description + " " + notes).IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        IEnumerable<ListViewItem> SortPluginItems(List<ListViewItem> items)
        {
            if (plugSortCol < 0) return items;
            Func<ListViewItem, IComparable> key;
            switch (plugSortCol)
            {
                case 3: key = i => ((PluginInfo)i.Tag).Size; break;
                default: key = i => i.SubItems[plugSortCol].Text.ToLowerInvariant(); break;
            }
            return plugSortDesc ? items.OrderByDescending(key) : items.OrderBy(key);
        }

        void ShowPluginDetails()
        {
            if (rtPlug == null) return;
            var p = SelectedPlugin();
            rtPlug.Clear();
            if (p == null) { AppendRt(rtPlug, "Select a plugin to see what it is, what it needs, which game systems it touches and its hotkeys.", Theme.UiFont, Theme.Muted); return; }
            AppendRt(rtPlug, p.Name + "\n", Theme.Title, Theme.Accent);
            AppendRt(rtPlug, p.RelPath + "   ·   " + Util.HumanSize(p.Size) + "   ·   " + p.Modified.ToString("yyyy-MM-dd") + (p.Enabled ? "" : "   ·   OFF (in " + Plugins.HoldDir + ")") + "\n", Theme.UiFont, Theme.Muted);
            if (p.Product.Length > 0 || p.Version.Length > 0) AppendRt(rtPlug, (p.Product + " " + p.Version).Trim() + (p.Description.Length > 0 ? " — " + p.Description : "") + "\n", Theme.UiFont, Theme.Text);
            var sf = analysis != null ? analysis.Scripts.FirstOrDefault(x => x.RelPath.Equals(p.RelPath, StringComparison.OrdinalIgnoreCase)) : null;
            if (p.Core) AppendRt(rtPlug, "\nLenny's Mod Loader itself. Managed by LML; Sage never turns it off.\n", Theme.UiFont, Theme.Text);
            if (sf != null)
            {
                AppendRt(rtPlug, "\nFile: ", Theme.UiBold, Theme.Text);
                AppendRt(rtPlug, (sf.Managed ? ".NET script (ScriptHookRDR2DotNet)" : sf.Valid ? (sf.Is64 ? "64-bit plugin" : "32-bit — the game never loads it") : "not a valid plugin file" + (sf.Error != null ? " (" + sf.Error + ")" : "")) + (sf.Packed ? ", packed/protected (its needs can't be read)" : "") + "\n", Theme.UiFont, Theme.Text);
                var dlls = sf.Imports.Select(i => i.Dll).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (dlls.Count > 0) { AppendRt(rtPlug, "Needs: ", Theme.UiBold, Theme.Text); AppendRt(rtPlug, string.Join(", ", dlls) + "\n", Theme.UiFont, Theme.Text); }
                var miss = sf.Valid && store != null ? AsiScan.MissingDlls(sf, store.GameDir) : new List<string>();
                if (miss.Count > 0) AppendRt(rtPlug, "Missing: " + string.Join(", ", miss) + " — it can't load until these are installed.\n", Theme.UiBold, Theme.Bad);
                if (sf.Natives.Count > 0)
                {
                    AppendRt(rtPlug, "\nGame systems it controls" + (sf.Heavy ? " (a menu or trainer: only when you use it)" : "") + ":\n", Theme.UiBold, Theme.Text);
                    foreach (var c in AsiScan.Categories.Where(c => sf.Natives.ContainsKey(c.Key)))
                        AppendRt(rtPlug, "  " + c.Label + ": " + string.Join(", ", sf.Natives[c.Key].Take(5)) + (sf.Natives[c.Key].Count > 5 ? " …" : "") + "\n", Theme.UiFont, Theme.Muted);
                }
            }
            var inis = PluginInis(p);
            if (inis.Count > 0) { AppendRt(rtPlug, "\nSettings: ", Theme.UiBold, Theme.Text); AppendRt(rtPlug, string.Join(", ", inis.Select(Path.GetFileName)) + "\n", Theme.UiFont, Theme.Text); }
            string owner = Path.GetFileNameWithoutExtension(p.Name);
            var keys = keyBinds.Concat(analysis != null && analysis.Keys != null ? analysis.Keys : new List<ModBinding>()).Where(b => b.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase) && b.Kind != BindKind.Unset).GroupBy(b => b.File + b.Line + b.Start).Select(g => g.First()).ToList();
            if (keys.Count > 0)
            {
                AppendRt(rtPlug, "\nHotkeys:\n", Theme.UiBold, Theme.Text);
                foreach (var b in keys.Take(20)) AppendRt(rtPlug, "  " + b.Setting + " = " + b.Display + "\n", Theme.UiFont, Theme.Muted);
                if (keys.Count > 20) AppendRt(rtPlug, "  … " + (keys.Count - 20) + " more (Keys tab)\n", Theme.UiFont, Theme.Muted);
            }
            var fs = analysis != null ? analysis.Findings.Where(f => f.Area == "Plugins" && (f.Title.IndexOf(p.Name, StringComparison.OrdinalIgnoreCase) >= 0 || f.Title.IndexOf(owner, StringComparison.OrdinalIgnoreCase) >= 0)).ToList() : new List<Finding>();
            if (fs.Count > 0)
            {
                AppendRt(rtPlug, "\nDoctor:\n", Theme.UiBold, Theme.Text);
                foreach (var f in fs.Take(8)) AppendRt(rtPlug, "  [" + f.Sev + "] " + f.Title + "\n", Theme.UiFont, f.Sev >= Severity.Medium ? Theme.Sev[(int)f.Sev] : Theme.Muted);
            }
        }

        // ---- profiles
        string PluginProfilesPath { get { return Path.Combine(dataDir, "plugin-profiles.json"); } }

        Dictionary<string, List<string>> LoadPluginProfiles()
        {
            try { if (File.Exists(PluginProfilesPath)) return new JavaScriptSerializer().Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(PluginProfilesPath)) ?? new Dictionary<string, List<string>>(); } catch { }
            return new Dictionary<string, List<string>>();
        }

        void SavePluginProfile(string name)
        {
            var all = LoadPluginProfiles();
            all[name] = plugins.Where(p => p.Enabled && !p.Core).Select(p => p.RelPath).ToList();
            try { File.WriteAllText(PluginProfilesPath, new JavaScriptSerializer().Serialize(all)); Log("Plugin profile \"" + name + "\" saved (" + all[name].Count + " on)"); } catch (Exception ex) { Log("Couldn't save the plugin profile: " + ex.Message); }
        }

        void PluginProfileMenu(Control under)
        {
            var cm = new ContextMenuStrip { Renderer = Theme.Renderer(), Font = Theme.UiFont, BackColor = Theme.Panel };
            cm.Items.Add(new ToolStripMenuItem("Save the current set as…", null, (s, e) => { var n = Prompt.Text(this, "Plugin profile", "Name for this set of plugins:", "My plugins"); if (!string.IsNullOrWhiteSpace(n)) SavePluginProfile(n.Trim()); }) { ForeColor = Theme.Text });
            var all = LoadPluginProfiles();
            if (all.Count > 0) cm.Items.Add(new ToolStripSeparator());
            foreach (var kv in all)
            {
                var name = kv.Key; var set = kv.Value;
                var it = new ToolStripMenuItem(name + "  (" + set.Count + " on)") { ForeColor = Theme.Text };
                it.DropDownItems.Add(new ToolStripMenuItem("Switch to this set", null, (s, e) => ApplyPluginSet(name, set)) { ForeColor = Theme.Text });
                it.DropDownItems.Add(new ToolStripMenuItem("Delete", null, (s, e) => { var a = LoadPluginProfiles(); a.Remove(name); try { File.WriteAllText(PluginProfilesPath, new JavaScriptSerializer().Serialize(a)); } catch { } }) { ForeColor = Theme.Text });
                cm.Items.Add(it);
            }
            cm.Show(under, new Point(0, under.Height));
        }

        void ApplyPluginSet(string name, List<string> on)
        {
            if (store == null) return;
            var want = new HashSet<string>(on, StringComparer.OrdinalIgnoreCase);
            var changes = plugins.Where(p => !p.Core && p.Enabled != want.Contains(p.RelPath)).ToList();
            if (changes.Count == 0) { MessageBox.Show(this, "That set is already active.", "Plugins"); return; }
            if (Plugins.GameRunning()) { MessageBox.Show(this, "Close the game first.", "Plugins"); return; }
            if (MessageBox.Show(this, "Switch to \"" + name + "\"?\n\n" + string.Join("\n", changes.Take(25).Select(p => (want.Contains(p.RelPath) ? "  on:  " : "  off: ") + p.RelPath)) + (changes.Count > 25 ? "\n  …" : "") +
                "\n\nPlugins that are turned off move to " + Plugins.HoldDir + " (and back).", "Plugin profile", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            int done = 0;
            foreach (var p in changes) { var err = Plugins.SetEnabled(store.GameDir, p, want.Contains(p.RelPath)); if (err == null) done++; else Log(p.Name + ": " + err); }
            Log("Plugin profile \"" + name + "\": " + done + " change(s)");
            plugins = Plugins.Scan(store.GameDir); FillPlugins(); AddSessionFindings(); FillFindings();
        }

        void EssentialsOnly()
        {
            if (store == null) return;
            var keep = plugins.Where(p => p.Core || Essential.IsMatch(p.Name)).Select(p => p.RelPath).ToList();
            if (MessageBox.Show(this, "Turn off every plugin except LML and these essentials?\n\n  " + string.Join("\n  ", plugins.Where(p => !p.Core && Essential.IsMatch(p.Name)).Select(p => p.Name).DefaultIfEmpty("(none)")) +
                "\n\nYour current set is saved first as the profile \"Before essentials only\" (Profiles ▾ → switch back).", "Only essentials on", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            SavePluginProfile("Before essentials only");
            var want = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
            if (Plugins.GameRunning()) { MessageBox.Show(this, "Close the game first.", "Plugins"); return; }
            int done = 0;
            foreach (var p in plugins.Where(p => !p.Core && p.Enabled && !want.Contains(p.RelPath)).ToList()) { var err = Plugins.SetEnabled(store.GameDir, p, false); if (err == null) done++; else Log(p.Name + ": " + err); }
            Log("Only essentials on: " + done + " plugin(s) turned off");
            plugins = Plugins.Scan(store.GameDir); FillPlugins(); AddSessionFindings(); FillFindings();
        }
    }
}
