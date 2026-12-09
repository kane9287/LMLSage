using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LmlSage
{
    /// Advice that doesn't come from a mod's own page: what you write yourself, and #SAGE-TIP# posts other players leave
    /// on Sage's Nexus page. Tips are shown in the Advisor; each one is yours to accept or reject; links in them are kept.
    public class SageTip
    {
        public string Id, Author, Text, Mod, Other, Kind = "tip";   // Kind: tip | below | above | incompatible
        public List<string> Links = new List<string>();
        public bool Mine;                                          // written in Sage by you
        public bool? Decision;                                     // community tips: null until you decide
        public DateTime Added = DateTime.Now;
    }

    public partial class MainForm
    {
        List<SageTip> tips;
        string TipsPath { get { return Path.Combine(dataDir, "advice.json"); } }
        public const string TipTag = "#SAGE-TIP#";
        static readonly Regex TipRx = new Regex(@"#\s*SAGE[\s_-]*TIP\s*#", RegexOptions.IgnoreCase);

        List<SageTip> Tips
        {
            get
            {
                if (tips != null) return tips;
                try { if (File.Exists(TipsPath)) tips = new JavaScriptSerializer().Deserialize<List<SageTip>>(File.ReadAllText(TipsPath)); } catch { }
                return tips ?? (tips = new List<SageTip>());
            }
        }

        void SaveTips() { try { File.WriteAllText(TipsPath, new JavaScriptSerializer().Serialize(Tips)); } catch (Exception ex) { Log("Couldn't save advice: " + ex.Message); } }

        /// The tips as Advisor rules: order advice becomes an order rule; anything else a Tip row with its text and links.
        IEnumerable<OrderRule> TipRules()
        {
            if (store == null) yield break;
            foreach (var t in Tips)
            {
                if (!t.Mine && t.Decision == false) continue;
                var mod = store.Mods.FirstOrDefault(m => m.Folder.Equals(t.Mod ?? "", StringComparison.OrdinalIgnoreCase));
                var other = store.Mods.FirstOrDefault(m => m.Folder.Equals(t.Other ?? "", StringComparison.OrdinalIgnoreCase));
                string src = t.Mine ? "You" : TipTag + " " + t.Author;
                string ev = t.Text + (t.Links.Count > 0 ? "\n" + string.Join("\n", t.Links) : "");
                bool? dec = t.Mine ? true : t.Decision;
                if (mod != null && other != null && (t.Kind == "below" || t.Kind == "above"))
                    yield return new OrderRule { Kind = RuleKind.After, Mod = t.Kind == "below" ? mod.Folder : other.Folder, Other = t.Kind == "below" ? other.Folder : mod.Folder, Evidence = ev, Source = src, SourceUrl = t.Links.FirstOrDefault(), Confidence = t.Mine ? 1 : 0.6, Decision = dec, Community = !t.Mine };
                else if (mod != null && other != null && t.Kind == "incompatible")
                    yield return new OrderRule { Kind = RuleKind.Incompatible, Mod = mod.Folder, Other = other.Folder, Evidence = ev, Source = src, SourceUrl = t.Links.FirstOrDefault(), Confidence = t.Mine ? 1 : 0.6, Decision = dec, Community = !t.Mine };
                else
                    yield return new OrderRule { Kind = RuleKind.Tip, Mod = mod != null ? mod.Folder : "~" + (t.Mod ?? "Sage tip"), Other = other != null ? other.Folder : null, Evidence = ev, Source = src, SourceUrl = t.Links.FirstOrDefault(), Confidence = t.Mine ? 1 : 0.5, Decision = dec, Community = !t.Mine };
            }
        }

        // ------------------------------------------------------------------ community tips from Sage's Nexus page
        /// Reads the posts on Sage's Nexus page and picks up every "#SAGE-TIP# …" post: its text, the mods it names that
        /// you have, its links. New tips are listed for you to accept or reject.
        void ScanCommunityTips(bool quiet)
        {
            if (store == null) return;
            stMid.Text = "Reading #SAGE-TIP# advice on Sage's Nexus page and GitHub…";
            var w = web; var mods = store.Mods.ToList();
            Task.Run(() =>
            {
                string nNote, gNote;
                var nexus = w.FetchNexusComments(Updates.NexusModId, null, quiet, out nNote);
                var gh = w.FetchGitHubTips(SharedRules.RepoSlug, quiet, out gNote);
                return Tuple.Create(nexus, nNote, gh, gNote);
            }).ContinueWith(t =>
            {
                stMid.Text = "";
                if (t.Exception != null) { Log("Community tips: " + t.Exception.GetBaseException().Message); return; }
                var nexus = t.Result.Item1; string nNote = t.Result.Item2; var gh = t.Result.Item3; string gNote = t.Result.Item4;
                var found = ParseTips(nexus.Concat(gh), new Miner(mods, memory.Aliases), FolderByLink);
                int added = AddFoundTips(found);
                var relevant = found.Where(f => f.Mod != null).ToList();
                Log("Community tips: Nexus " + (nexus.Count > 0 ? nexus.Count + " post(s)" : "not readable" + (nNote != null ? " (" + nNote + ")" : "")) + ", GitHub " + (gNote == null ? gh.Count + " tip post(s)" : "not readable (" + gNote + ")") + "; " + found.Count + " valid " + TipTag + " tip(s), " + added + " new");
                if (quiet) return;
                string summary = found.Count == 0 ? "No " + TipTag + " advice found yet." : found.Count + " tip(s) found, " + added + " new" + (relevant.Count > 0 ? ", " + relevant.Count + " about mods you have" : "") + ". They're in the Advisor marked " + TipTag + ": tick the ones you want to keep, untick to reject.";
                summary += "\n\nGitHub issues: " + (gNote == null ? "read." : "couldn't be read (" + gNote + ").");
                if (nexus.Count == 0)
                {
                    if (MessageBox.Show(this, summary + "\nSage's Nexus page: Nexus doesn't let programs read its posts" + (nNote != null ? " (" + nNote + ")" : "") + ".\n\nRead them through your browser instead? You can paste the posts, the page source, or open a saved copy of the page.", "Community tips", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        PasteTips();
                    return;
                }
                MessageBox.Show(this, summary + "\nSage's Nexus page: " + nexus.Count + " post(s) read.", "Community tips");
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        int AddFoundTips(List<SageTip> found)
        {
            int added = 0;
            foreach (var f in found) if (!Tips.Any(x => x.Id == f.Id)) { Tips.Add(f); added++; }
            if (added > 0) { SaveTips(); RebuildRules(); }
            return added;
        }

        /// A mod-page link in a tip → the mod you have with that page (Nexus mods by their id).
        string FolderByLink(string url)
        {
            if (store == null) return null;
            int? id = Util.NexusModId(url);
            foreach (var m in store.Mods)
                foreach (var u in UrlsFor(m))
                    if (id.HasValue ? Util.NexusModId(u) == id : u.TrimEnd('/').Equals(url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)) return m.Folder;
            return null;
        }

        /// Every "#SAGE-TIP# …" in the posts: the text after the tag (up to the next tag), its links, the installed mods it
        /// names, and — when it names two — whether it says one goes below/above the other or that they clash.
        /// A link to a mod's page: Nexus, GitHub, rdr2mods.com, GameBanana or ModDB.
        public static bool IsModLink(string url)
        {
            return url != null && Regex.IsMatch(url, @"^https?://(www\.)?(nexusmods\.com/[^/\s]+/mods/\d+|github\.com/[\w.-]+/[\w.-]+|rdr2mods\.com/downloads/\S+|gamebanana\.com/mods/\d+|moddb\.com/mods/\S+)", RegexOptions.IgnoreCase);
        }

        /// A tip counts only when it points at a mod: a link to a mod's page, or the name of a mod Sage knows.
        /// folderByLink maps a mod-page link to one of your mods (by its Nexus page), when you have it.
        public static List<SageTip> ParseTips(IEnumerable<ForumPost> posts, Miner miner, Func<string, string> folderByLink = null)
        {
            var found = new List<SageTip>();
            foreach (var p in posts)
                foreach (Match m in TipRx.Matches(p.Text ?? ""))
                {
                    string rest = p.Text.Substring(m.Index + m.Length);
                    var nx = TipRx.Match(rest); if (nx.Success) rest = rest.Substring(0, nx.Index);
                    rest = rest.Trim(' ', '-', ':', '–', '—', '\r', '\n', '\t');
                    if (rest.Length < 6) continue;
                    if (rest.Length > 800) rest = rest.Substring(0, 800) + "…";
                    var tip = new SageTip { Author = string.IsNullOrWhiteSpace(p.Author) ? "a Nexus user" : p.Author.Trim(), Text = rest };
                    tip.Links.AddRange(Regex.Matches(rest, @"https?://[^\s\]\[""<>)]+").Cast<Match>().Select(x => x.Value.TrimEnd('.', ',')).Distinct());
                    var ments = miner.FindMentions(rest, null).OrderBy(x => x.Pos).Select(x => x.Mod).Distinct().ToList();
                    if (ments.Count > 0) tip.Mod = ments[0].Folder;
                    if (folderByLink != null)
                        foreach (var l in tip.Links)
                        {
                            var f = folderByLink(l); if (f == null) continue;
                            if (tip.Mod == null) tip.Mod = f; else if (tip.Other == null && f != tip.Mod) { tip.Other = f; ments.Add(null); }
                        }
                    if (tip.Mod == null && !tip.Links.Any(IsModLink)) continue;   // not about any mod: not a tip Sage can use
                    if (ments.Count > 1)
                    {
                        if (tip.Other == null && ments[1] != null) tip.Other = ments[1].Folder;
                        if (Regex.IsMatch(rest, @"\b(incompatible|conflicts? with|don'?t (use|mix)|not compatible)\b", RegexOptions.IgnoreCase)) tip.Kind = "incompatible";
                        else if (Regex.IsMatch(rest, @"\b(below|after|lower than|under|overwrites?)\b", RegexOptions.IgnoreCase)) tip.Kind = "below";
                        else if (Regex.IsMatch(rest, @"\b(above|before|higher than)\b", RegexOptions.IgnoreCase)) tip.Kind = "above";
                    }
                    tip.Id = Util.Sha1Hex(tip.Author + "|" + rest).Substring(0, 16);
                    found.Add(tip);
                }
            return found;
        }

        /// Reads the posts through your browser: paste the posts as text, paste the page source (view-source:), or open a
        /// saved copy of the page (Ctrl+S). Every #SAGE-TIP# that points at a mod becomes a tip to keep or reject.
        void PasteTips()
        {
            string posts = Updates.NexusPage + "?tab=posts";
            SettingsDialog.Open(posts);
            using (var f = new Form { Text = "Read the posts from Sage's Nexus page", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(800, 520), Font = Theme.UiFont, MinimizeBox = false, Padding = new Padding(12) })
            {
                var l = new Label { Dock = DockStyle.Top, Height = 92, UseMnemonic = false, Text =
                    "The Posts tab is opening in your browser. Any of these works:\n" +
                    "•  Select the posts (Ctrl+A), copy (Ctrl+C) and paste them here (Ctrl+V).\n" +
                    "•  Or view the page source (Ctrl+U, or paste the view-source address Sage copies for you into the address bar), then Ctrl+A, Ctrl+C and paste it here.\n" +
                    "•  Or save the page (Ctrl+S, \"Webpage, Complete\") and open the saved file here: it holds the posts as your browser shows them." };
                var tb = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, Font = Theme.Mono, MaxLength = 0 };
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
                var cancel = new RetroButton { Text = "Cancel", AutoSize = true }; cancel.Click += (s, e) => f.Close();
                var ok = new RetroButton { Text = "Read the tips", AutoSize = true, Primary = true, Margin = new Padding(0, 0, 8, 0) }; ok.Click += (s, e) => { f.DialogResult = DialogResult.OK; f.Close(); };
                var open = new RetroButton { Text = "Open saved page…", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
                open.Click += (s, e) =>
                {
                    using (var d = new OpenFileDialog { Filter = "Saved web page (*.html;*.htm;*.mhtml)|*.html;*.htm;*.mhtml|All files|*.*" })
                        if (d.ShowDialog(f) == DialogResult.OK) try { tb.Text = File.ReadAllText(d.FileName); } catch (Exception ex) { MessageBox.Show(f, "Couldn't read it: " + ex.Message, "Community tips"); }
                };
                var vs = new RetroButton { Text = "Copy view-source address", AutoSize = true, Margin = new Padding(0, 0, 8, 0) };
                vs.Click += (s, e) => { try { Clipboard.SetText("view-source:" + posts); } catch { } vs.Text = "Copied: paste it in the address bar"; };
                bar.Controls.Add(cancel); bar.Controls.Add(ok); bar.Controls.Add(open); bar.Controls.Add(vs);
                f.Controls.Add(tb); f.Controls.Add(l); f.Controls.Add(bar);
                Dialogs.Dress(f, "tips", "Read the posts", "Through your browser, when Nexus won't let Sage read them itself."); Theme.Apply(f); f.CancelButton = cancel;
                if (f.ShowDialog(this) != DialogResult.OK || tb.Text.Trim().Length == 0) return;
                bool html;
                var read = PostsFromPaste(tb.Text, out html);
                var found = ParseTips(read, new Miner(store.Mods, memory.Aliases), FolderByLink);
                int added = AddFoundTips(found);
                string msg = found.Count > 0 ? found.Count + " tip(s) found, " + added + " new. They're in the Advisor marked " + TipTag + "." :
                    html && !TipRx.IsMatch(tb.Text) ? "That page source doesn't hold the posts: Nexus loads them after the page opens. Save the page instead (Ctrl+S, \"Webpage, Complete\") and open the saved file, or copy the posts as text." :
                    TipRx.IsMatch(tb.Text) ? "The " + TipTag + " posts found don't point at a mod (no link to a mod page, no mod Sage knows), so they were skipped." :
                    "No " + TipTag + " found in it.";
                MessageBox.Show(this, msg, "Community tips");
            }
        }

        /// Pasted text, page source or a saved page → posts (one per comment when the HTML has them, else the whole text).
        public static List<ForumPost> PostsFromPaste(string text, out bool html)
        {
            html = Regex.IsMatch(text, @"<(html|body|div|article|li)\b", RegexOptions.IgnoreCase);
            if (!html) return new List<ForumPost> { new ForumPost { Author = "a Nexus post", Text = text } };
            var posts = TextTools.SplitPosts(text).Where(p => TipRx.IsMatch(p.Text)).ToList();
            foreach (var p in posts) if (string.IsNullOrWhiteSpace(p.Author)) p.Author = "a Nexus post";
            if (posts.Count == 0) posts.Add(new ForumPost { Author = "a Nexus post", Text = TextTools.HtmlToText(text) });
            return posts;
        }

        void RebuildRules()
        {
            rules.RemoveAll(r => r.Source == "You" || (r.Source ?? "").StartsWith(TipTag));
            rules.AddRange(TipRules());
            FillRules();
        }

        /// A rule from a tip was ticked or unticked in the Advisor: remember it on the tip.
        void TipDecided(OrderRule r)
        {
            if (!(r.Source ?? "").StartsWith(TipTag)) return;
            var t = Tips.FirstOrDefault(x => !x.Mine && (r.Evidence ?? "").StartsWith(x.Text));
            if (t != null) { t.Decision = r.Decision; SaveTips(); }
        }

        // ------------------------------------------------------------------ writing your own advice
        void AddAdvice()
        {
            if (store == null) return;
            var cur = CurrentMod();
            using (var f = new Form { Text = "Add advice", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(700, 430), Font = Theme.UiFont, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, Padding = new Padding(12) })
            {
                var names = store.Mods.Select(m => m.DisplayName).ToArray();
                Func<int, int, ComboBox> combo = (x, y) => { var c = new ComboBox { Left = x, Top = y, Width = 520, DropDownStyle = ComboBoxStyle.DropDownList }; c.Items.Add("(none)"); c.Items.AddRange(names); c.SelectedIndex = 0; return c; };
                var lk = new Label { Left = 12, Top = 16, Width = 150, Text = "What kind:" };
                var kind = new ComboBox { Left = 160, Top = 12, Width = 520, DropDownStyle = ComboBoxStyle.DropDownList };
                kind.Items.AddRange(new object[] { "A tip about a mod (anything worth knowing)", "Mod A must be BELOW mod B (A wins)", "Mod A must be ABOVE mod B", "Mod A and mod B don't work together" });
                kind.SelectedIndex = 0;
                var la = new Label { Left = 12, Top = 52, Width = 150, Text = "Mod A:" }; var ca = combo(160, 48);
                var lb = new Label { Left = 12, Top = 88, Width = 150, Text = "Mod B:" }; var cb = combo(160, 84);
                if (cur != null) ca.SelectedIndex = store.Mods.IndexOf(cur) + 1;
                var lt = new Label { Left = 12, Top = 124, Width = 150, Text = "Advice:" };
                var tt = new TextBox { Left = 160, Top = 120, Width = 520, Height = 130, Multiline = true, ScrollBars = ScrollBars.Vertical };
                var ll = new Label { Left = 12, Top = 264, Width = 150, Text = "Mod link:" };
                var tl = new TextBox { Left = 160, Top = 260, Width = 520 };
                string autoLink = "";
                ca.SelectedIndexChanged += (s, e) => { if (tl.Text == autoLink) { autoLink = ca.SelectedIndex > 0 ? LinkOf(store.Mods[ca.SelectedIndex - 1]) : ""; tl.Text = autoLink; } };
                if (cur != null) { autoLink = LinkOf(cur); tl.Text = autoLink; }
                var lsh = new Label { Left = 12, Top = 300, Width = 150, Text = "Share it:" };
                var share = new ComboBox { Left = 160, Top = 296, Width = 520, DropDownStyle = ComboBoxStyle.DropDownList };
                share.Items.AddRange(new object[] { "No, just for me", "As a GitHub issue on Sage's repo (a form opens, filled in)", "As a post on Sage's Nexus page (Sage copies it; you paste and post)" });
                share.SelectedIndex = 0;
                var lnote = new Label { Left = 160, Top = 326, Width = 520, Height = 40, ForeColor = Theme.Muted, Text = "Shared advice must point at a mod: Sage fills in the mod's page when it knows it. Other players' Sage skips tips without one." };
                var ok = new RetroButton { Text = "Add", AutoSize = true, Primary = true, Left = 520, Top = 380 };
                var cancel = new RetroButton { Text = "Cancel", AutoSize = true, Left = 600, Top = 380 }; cancel.Click += (s, e) => f.Close();
                ok.Click += (s, e) =>
                {
                    if (tt.Text.Trim().Length < 4 && kind.SelectedIndex == 0) { MessageBox.Show(f, "Write the advice first.", "Add advice"); return; }
                    if (kind.SelectedIndex > 0 && (ca.SelectedIndex <= 0 || cb.SelectedIndex <= 0 || ca.SelectedIndex == cb.SelectedIndex)) { MessageBox.Show(f, "Pick two different mods.", "Add advice"); return; }
                    if (share.SelectedIndex > 0 && !IsModLink(tl.Text.Trim())) { MessageBox.Show(f, "To share it, add a link to the mod's page (Nexus, GitHub, rdr2mods.com…), so players can tell which mod you mean.", "Add advice"); tl.Focus(); return; }
                    f.DialogResult = DialogResult.OK; f.Close();
                };
                f.Controls.AddRange(new Control[] { lk, kind, la, ca, lb, cb, lt, tt, ll, tl, lsh, share, lnote, ok, cancel });
                Dialogs.Dress(f, "tips", "Add advice", "A tip, a load-order rule or an incompatibility. Keep it for yourself or share it."); Theme.Apply(f); f.CancelButton = cancel;
                if (f.ShowDialog(this) != DialogResult.OK) return;
                var A = ca.SelectedIndex > 0 ? store.Mods[ca.SelectedIndex - 1] : null; var B = cb.SelectedIndex > 0 ? store.Mods[cb.SelectedIndex - 1] : null;
                var tip = new SageTip { Mine = true, Author = "you", Kind = new[] { "tip", "below", "above", "incompatible" }[kind.SelectedIndex], Mod = A != null ? A.Folder : null, Other = B != null ? B.Folder : null };
                string auto = tip.Kind == "below" ? A.DisplayName + " should be below " + B.DisplayName : tip.Kind == "above" ? A.DisplayName + " should be above " + B.DisplayName : tip.Kind == "incompatible" ? A.DisplayName + " and " + B.DisplayName + " don't work together" : "";
                tip.Text = (auto + (auto.Length > 0 && tt.Text.Trim().Length > 0 ? ". " : "") + tt.Text.Trim()).Trim();
                if (tl.Text.Trim().StartsWith("http")) tip.Links.Add(tl.Text.Trim());
                tip.Id = Util.Sha1Hex("me|" + tip.Text + DateTime.Now.Ticks).Substring(0, 16);
                Tips.Add(tip); SaveTips(); RebuildRules();
                Log("Advice added: " + tip.Text);
                if (share.SelectedIndex == 1) ShareTipGitHub(tip); else if (share.SelectedIndex == 2) ShareTip(tip);
            }
        }

        /// Copies a ready "#SAGE-TIP# …" post and opens the posts tab of Sage's Nexus page (posting needs your Nexus login).
        /// The mod links for a tip: its own, plus the pages Sage knows for the mods it names. Empty → ask for one.
        List<string> ModLinksFor(SageTip t, IWin32Window owner)
        {
            var links = t.Links.Where(IsModLink).ToList();
            foreach (var f in new[] { t.Mod, t.Other })
            {
                var m = f != null && store != null ? store.Mods.FirstOrDefault(x => x.Folder == f) : null;
                var u = m != null ? LinkOf(m) : null;
                if (IsModLink(u) && !links.Contains(u)) links.Add(u);
            }
            if (links.Count == 0)
            {
                var u = Prompt.Text(this, "Share a tip", "Shared tips must point at a mod. Paste the link to the mod's page (Nexus, GitHub, rdr2mods.com…):", "");
                if (u == null) return null;
                u = u.Trim(); if (!IsModLink(u)) { MessageBox.Show(this, "That isn't a link to a mod's page, so the tip wasn't shared.", "Share a tip"); return null; }
                links.Add(u); if (!t.Links.Contains(u)) { t.Links.Add(u); SaveTips(); }
            }
            return links;
        }

        /// Opens Sage's "#SAGE-TIP#" issue form on GitHub, filled in (posting needs your GitHub login).
        void ShareTipGitHub(SageTip t)
        {
            var links = ModLinksFor(t, this); if (links == null) return;
            Func<string, string> nm = f => { var m = store != null ? store.Mods.FirstOrDefault(x => x.Folder == f) : null; return m != null ? m.DisplayName : f; };
            string title = TipTag + " " + Util.Clip(t.Text, 90);
            string advice = t.Text + (t.Mod != null && t.Text.IndexOf(nm(t.Mod), StringComparison.OrdinalIgnoreCase) < 0 ? " (mod: " + nm(t.Mod) + ")" : "");
            var extra = t.Links.Where(l => !links.Contains(l)).ToList(); if (extra.Count > 0) advice += "\n" + string.Join("\n", extra);
            string url = SharedRules.RepoUrl + "/issues/new?template=sage-tip.yml&title=" + Uri.EscapeDataString(title) +
                "&mod_link=" + Uri.EscapeDataString(links[0]) + (links.Count > 1 ? "&other_link=" + Uri.EscapeDataString(links[1]) : "") + "&advice=" + Uri.EscapeDataString(advice);
            SettingsDialog.Open(url);
            Log("Opened a " + TipTag + " issue form on GitHub for: " + t.Text);
        }

        void ShareTip(SageTip t)
        {
            var links = ModLinksFor(t, this); if (links == null) return;
            foreach (var l in links) if (!t.Links.Contains(l)) t.Links.Add(l);
            Func<string, string> nm = f => { var m = store != null ? store.Mods.FirstOrDefault(x => x.Folder == f) : null; return m != null ? m.DisplayName : f; };
            string text = TipTag + " " + t.Text + (t.Links.Count > 0 ? " " + string.Join(" ", t.Links) : "");
            if (t.Mod != null && t.Text.IndexOf(nm(t.Mod), StringComparison.OrdinalIgnoreCase) < 0) text += " (mod: " + nm(t.Mod) + ")";
            try { Clipboard.SetText(text); } catch { }
            SettingsDialog.Open(Updates.NexusPage + "?tab=posts");
            MessageBox.Show(this, "Copied to the clipboard:\n\n" + text + "\n\nSage's Nexus page is opening on the Posts tab: paste it in a new post. Every Sage user who reads community tips will see it, with your name.", "Share a tip", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void ManageAdvice()
        {
            using (var f = new Form { Text = "Your advice and community tips", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(920, 480), Font = Theme.UiFont, MinimizeBox = false, Padding = new Padding(12) })
            {
                var lv = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
                Theme.DarkList(lv); lv.Columns.Add("From", 150); lv.Columns.Add("Advice", 560); lv.Columns.Add("Status", 140);
                Action fill = () =>
                {
                    lv.Items.Clear();
                    foreach (var t in Tips.OrderByDescending(x => x.Mine).ThenByDescending(x => x.Added))
                        lv.Items.Add(new ListViewItem(new[] { t.Mine ? "you" : t.Author, t.Text + (t.Links.Count > 0 ? "  " + string.Join(" ", t.Links) : ""), t.Mine ? "yours" : t.Decision == true ? "kept" : t.Decision == false ? "rejected" : "undecided" }) { Tag = t, ForeColor = t.Decision == false ? Theme.Muted : Theme.Text });
                };
                fill();
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 6, 0, 0) };
                Func<SageTip> sel = () => lv.SelectedItems.Count > 0 ? (SageTip)lv.SelectedItems[0].Tag : null;
                Action<string, Action<SageTip>> btn = (t, a) => { var b = new RetroButton { Text = t, AutoSize = true, Margin = new Padding(0, 0, 6, 0) }; b.Click += (s, e) => { var x = sel(); if (x != null) { a(x); SaveTips(); fill(); } }; bar.Controls.Add(b); };
                btn("Keep", x => x.Decision = true);
                btn("Reject", x => x.Decision = false);
                btn("Open link", x => { if (x.Links.Count > 0) SettingsDialog.Open(x.Links[0]); });
                btn("Share on GitHub", x => ShareTipGitHub(x));
                btn("Share on Nexus", x => ShareTip(x));
                btn("Delete", x => Tips.Remove(x));
                f.Controls.Add(Theme.Sunk(lv)); f.Controls.Add(bar);
                Dialogs.Dress(f, "tips", "Your advice and community tips", "Keep the tips you trust, reject the rest, and share your own."); Theme.Apply(f);
                f.ShowDialog(this);
                RebuildRules();
            }
        }
    }
}
