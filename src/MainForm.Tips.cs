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
            stMid.Text = "Reading #SAGE-TIP# posts on Sage's Nexus page…";
            var w = web; var mods = store.Mods.ToList();
            Task.Run(() =>
            {
                string note; var posts = w.FetchNexusComments(Updates.NexusModId, null, !quiet ? false : true, out note);
                return Tuple.Create(posts, note);
            }).ContinueWith(t =>
            {
                stMid.Text = "";
                if (t.Exception != null) { Log("Community tips: " + t.Exception.GetBaseException().Message); return; }
                var posts = t.Result.Item1; string note = t.Result.Item2;
                var found = ParseTips(posts, new Miner(mods, memory.Aliases));
                int added = 0;
                foreach (var f in found) if (!Tips.Any(x => x.Id == f.Id)) { Tips.Add(f); added++; }
                if (added > 0) SaveTips();
                var relevant = found.Where(f => f.Mod != null).ToList();
                Log("Community tips: " + posts.Count + " post(s) read, " + found.Count + " " + TipTag + " tip(s), " + added + " new" + (note != null && posts.Count == 0 ? " (" + note + ")" : ""));
                if (added > 0) { RebuildRules(); }
                if (!quiet && posts.Count == 0)
                {
                    if (MessageBox.Show(this, "Sage couldn't read the posts on its Nexus page" + (note != null ? ":\n" + note : ".") + "\n\nOpen the page in your browser, select the posts (Ctrl+A, Ctrl+C) and paste them into Sage? It picks up every " + TipTag + " in the text.", "Community tips", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        PasteTips();
                    return;
                }
                if (!quiet)
                    MessageBox.Show(this, posts.Count == 0 ? "Couldn't read the posts on Sage's Nexus page" + (note != null ? " (" + note + ")" : "") + "." :
                        found.Count == 0 ? "No " + TipTag + " posts yet on Sage's Nexus page. Be the first: Advisor → Add advice… → Share." :
                        found.Count + " tip(s) found, " + added + " new" + (relevant.Count > 0 ? ", " + relevant.Count + " about mods you have" : "") + ".\n\nThey're in the Advisor marked " + TipTag + ": tick the ones you want to keep, untick to reject. Links in a tip open from its card.", "Community tips");
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// Every "#SAGE-TIP# …" in the posts: the text after the tag (up to the next tag), its links, the installed mods it
        /// names, and — when it names two — whether it says one goes below/above the other or that they clash.
        public static List<SageTip> ParseTips(IEnumerable<ForumPost> posts, Miner miner)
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
                    if (ments.Count > 1)
                    {
                        tip.Other = ments[1].Folder;
                        if (Regex.IsMatch(rest, @"\b(incompatible|conflicts? with|don'?t (use|mix)|not compatible)\b", RegexOptions.IgnoreCase)) tip.Kind = "incompatible";
                        else if (Regex.IsMatch(rest, @"\b(below|after|lower than|under|overwrites?)\b", RegexOptions.IgnoreCase)) tip.Kind = "below";
                        else if (Regex.IsMatch(rest, @"\b(above|before|higher than)\b", RegexOptions.IgnoreCase)) tip.Kind = "above";
                    }
                    tip.Id = Util.Sha1Hex(tip.Author + "|" + rest).Substring(0, 16);
                    found.Add(tip);
                }
            return found;
        }

        /// Opens the posts tab and takes the text you copy from it: every #SAGE-TIP# in it becomes a tip to keep or reject.
        void PasteTips()
        {
            SettingsDialog.Open(Updates.NexusPage + "?tab=posts");
            using (var f = new Form { Text = "Paste the posts from Sage's Nexus page", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(760, 480), Font = Theme.UiFont, MinimizeBox = false, Padding = new Padding(12) })
            {
                var l = new Label { Dock = DockStyle.Top, Height = 44, UseMnemonic = false, Text = "The Posts tab is opening in your browser. Select the posts (Ctrl+A), copy (Ctrl+C) and paste them here (Ctrl+V). Sage keeps only the " + TipTag + " parts, with their links and the mods they name." };
                var tb = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, Font = Theme.Mono };
                var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
                var cancel = new RetroButton { Text = "Cancel", AutoSize = true }; cancel.Click += (s, e) => f.Close();
                var ok = new RetroButton { Text = "Read the tips", AutoSize = true, Primary = true, Margin = new Padding(0, 0, 8, 0) }; ok.Click += (s, e) => { f.DialogResult = DialogResult.OK; f.Close(); };
                bar.Controls.Add(cancel); bar.Controls.Add(ok);
                f.Controls.Add(tb); f.Controls.Add(l); f.Controls.Add(bar);
                Theme.Apply(f); f.CancelButton = cancel;
                if (f.ShowDialog(this) != DialogResult.OK || tb.Text.Trim().Length == 0) return;
                // the pasted page: each tip's author is usually on a line just above it; keep it simple and credit "Nexus post"
                var found = ParseTips(new[] { new ForumPost { Author = "a Nexus post", Text = tb.Text } }, new Miner(store.Mods, memory.Aliases));
                int added = 0; foreach (var t in found) if (!Tips.Any(x => x.Id == t.Id)) { Tips.Add(t); added++; }
                if (added > 0) { SaveTips(); RebuildRules(); }
                MessageBox.Show(this, found.Count == 0 ? "No " + TipTag + " found in the pasted text." : found.Count + " tip(s) found, " + added + " new. They're in the Advisor marked " + TipTag + ".", "Community tips");
            }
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
                var ll = new Label { Left = 12, Top = 264, Width = 150, Text = "Link (optional):" };
                var tl = new TextBox { Left = 160, Top = 260, Width = 520 };
                var share = new CheckBox { Left = 160, Top = 296, Width = 520, Height = 40, Text = "Share it on Sage's Nexus page as a " + TipTag + " post (Sage copies the post and opens the page; you paste it and post)" };
                var ok = new RetroButton { Text = "Add", AutoSize = true, Primary = true, Left = 520, Top = 380 };
                var cancel = new RetroButton { Text = "Cancel", AutoSize = true, Left = 600, Top = 380 }; cancel.Click += (s, e) => f.Close();
                ok.Click += (s, e) =>
                {
                    if (tt.Text.Trim().Length < 4 && kind.SelectedIndex == 0) { MessageBox.Show(f, "Write the advice first.", "Add advice"); return; }
                    if (kind.SelectedIndex > 0 && (ca.SelectedIndex <= 0 || cb.SelectedIndex <= 0 || ca.SelectedIndex == cb.SelectedIndex)) { MessageBox.Show(f, "Pick two different mods.", "Add advice"); return; }
                    f.DialogResult = DialogResult.OK; f.Close();
                };
                f.Controls.AddRange(new Control[] { lk, kind, la, ca, lb, cb, lt, tt, ll, tl, share, ok, cancel });
                Theme.Apply(f); f.CancelButton = cancel;
                if (f.ShowDialog(this) != DialogResult.OK) return;
                var A = ca.SelectedIndex > 0 ? store.Mods[ca.SelectedIndex - 1] : null; var B = cb.SelectedIndex > 0 ? store.Mods[cb.SelectedIndex - 1] : null;
                var tip = new SageTip { Mine = true, Author = "you", Kind = new[] { "tip", "below", "above", "incompatible" }[kind.SelectedIndex], Mod = A != null ? A.Folder : null, Other = B != null ? B.Folder : null };
                string auto = tip.Kind == "below" ? A.DisplayName + " should be below " + B.DisplayName : tip.Kind == "above" ? A.DisplayName + " should be above " + B.DisplayName : tip.Kind == "incompatible" ? A.DisplayName + " and " + B.DisplayName + " don't work together" : "";
                tip.Text = (auto + (auto.Length > 0 && tt.Text.Trim().Length > 0 ? ". " : "") + tt.Text.Trim()).Trim();
                if (tl.Text.Trim().StartsWith("http")) tip.Links.Add(tl.Text.Trim());
                tip.Id = Util.Sha1Hex("me|" + tip.Text + DateTime.Now.Ticks).Substring(0, 16);
                Tips.Add(tip); SaveTips(); RebuildRules();
                Log("Advice added: " + tip.Text);
                if (share.Checked) ShareTip(tip);
            }
        }

        /// Copies a ready "#SAGE-TIP# …" post and opens the posts tab of Sage's Nexus page (posting needs your Nexus login).
        void ShareTip(SageTip t)
        {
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
                btn("Share on Nexus", x => ShareTip(x));
                btn("Delete", x => Tips.Remove(x));
                f.Controls.Add(Theme.Sunk(lv)); f.Controls.Add(bar);
                Theme.Apply(f);
                f.ShowDialog(this);
                RebuildRules();
            }
        }
    }
}
