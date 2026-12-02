// Self-contained HTML report (shareable on forums / Discord when asking for help).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LmlSage
{
    public static class Report
    {
        static readonly string[] SevColor = { "#6b7a90", "#5b8def", "#e0a526", "#ff7a45", "#ff4d5e" };

        public static string Html(Analysis a, IEnumerable<OrderRule> rules = null)
        {
            var sb = new StringBuilder();
            Func<string, string> E = Util.Html;
            sb.Append("<!DOCTYPE html><html><head><meta charset='utf-8'><title>LML Sage " + AppInfo.Version + " report</title><style>")
              .Append("body{font:14px/1.45 'Segoe UI',system-ui,sans-serif;background:#14171c;color:#dfe3ea;margin:0;padding:28px 36px;max-width:1200px}")
              .Append("h1{font-weight:600;margin:0 0 4px}h2{margin:34px 0 10px;border-bottom:1px solid #2a3039;padding-bottom:6px;font-weight:600}")
              .Append(".muted{color:#8b95a5}.card{background:#1b1f26;border:1px solid #2a3039;border-radius:8px;padding:12px 16px;margin:10px 0}")
              .Append(".sev{display:inline-block;min-width:64px;text-align:center;border-radius:4px;padding:1px 6px;font-size:12px;font-weight:600;color:#111;margin-right:8px}")
              .Append("pre{white-space:pre-wrap;font:12.5px/1.5 Consolas,monospace;color:#c8ced8;margin:8px 0 0}table{border-collapse:collapse;width:100%}")
              .Append("td,th{border-bottom:1px solid #262c35;padding:5px 8px;text-align:left;vertical-align:top;font-size:13px}th{color:#8b95a5;font-weight:600}")
              .Append(".fix{color:#7fd1a8;margin-top:6px}.pill{display:inline-block;background:#262c35;border-radius:10px;padding:0 8px;margin:2px;font-size:12px}")
              .Append(".win{color:#7fd1a8}.lose{color:#ff8a8a;text-decoration:line-through}</style></head><body>");
            sb.Append("<h1>LML Sage — load order report</h1><div class='muted'>").Append(E(a.When.ToString("yyyy-MM-dd HH:mm"))).Append(" · ")
              .Append(a.Store.Mods.Count).Append(" mods, ").Append(a.Store.Mods.Count(m => m.Enabled)).Append(" enabled · ")
              .Append(a.Targets.Count).Append(" game files touched · ").Append(a.Conflicts.Count()).Append(" contested</div>");
            sb.Append("<div class='card'>");
            for (int s = 4; s >= 0; s--) sb.Append("<span class='sev' style='background:").Append(SevColor[s]).Append("'>").Append((Severity)s).Append(" ").Append(a.Count((Severity)s)).Append("</span>");
            sb.Append("<pre>").Append(E(string.Join("\n", a.Facts))).Append("</pre></div>");

            sb.Append("<h2>Findings</h2>");
            foreach (var f in a.Findings)
            {
                sb.Append("<div class='card'><span class='sev' style='background:").Append(SevColor[(int)f.Sev]).Append("'>").Append(f.Sev).Append("</span><b>").Append(E(f.Title)).Append("</b> <span class='muted'>· ").Append(E(f.Area)).Append("</span>");
                if (!string.IsNullOrEmpty(f.Detail)) sb.Append("<pre>").Append(E(f.Detail)).Append("</pre>");
                if (!string.IsNullOrEmpty(f.Fix)) sb.Append("<div class='fix'>➜ ").Append(E(f.Fix)).Append("</div>");
                sb.Append("</div>");
            }

            var gfx = a.Targets.Where(t => t.Kind == "R" && t.Class.Graphics).OrderBy(t => t.Class.Family).ThenBy(t => t.Display).ToList();
            if (gfx.Count > 0)
            {
                sb.Append("<h2>Effective graphics stack</h2><p class='muted'>Which mod's file the game actually uses for every graphics-related file (winner = lowest in load order).</p><table><tr><th>Family</th><th>Game file</th><th>Used</th><th>Overridden</th></tr>");
                foreach (var t in gfx)
                    sb.Append("<tr><td>").Append(E(t.Class.Family)).Append("</td><td>").Append(E(t.Display)).Append("</td><td class='win'>").Append(E(t.Winner.Mod.DisplayName)).Append("</td><td>")
                      .Append(string.Join(" ", t.DistinctMods().Where(m => m != t.Winner.Mod).Select(m => "<span class='lose'>" + E(m.DisplayName) + "</span>"))).Append("</td></tr>");
                sb.Append("</table>");
            }

            sb.Append("<h2>Load order</h2><table><tr><th>#</th><th>Mod</th><th>Folder</th><th>Files</th><th>Wins</th><th>Loses</th><th>Flags</th></tr>");
            int i = 0;
            foreach (var m in a.Store.Mods)
            {
                i++; var st = a.StatsOf(m);
                sb.Append("<tr").Append(m.Enabled ? "" : " class='muted'").Append("><td>").Append(i).Append("</td><td>").Append(E(m.DisplayName)).Append("</td><td class='muted'>").Append(E(m.Folder)).Append("</td><td>").Append(st.Targets)
                  .Append("</td><td>").Append(st.Wins).Append("</td><td>").Append(st.Losses).Append("</td><td>")
                  .Append(m.Enabled ? "" : "<span class='pill'>disabled</span>").Append(m.Overwrite ? "<span class='pill'>overwrite</span>" : "").Append(st.Missing > 0 ? "<span class='pill'>" + st.Missing + " missing</span>" : "").Append("</td></tr>");
            }
            sb.Append("</table>");

            if (rules != null && rules.Any())
            {
                Func<string, string> nm = f => { var m = a.Store.Mods.FirstOrDefault(x => x.Folder == f); return m != null ? m.DisplayName : f; };
                sb.Append("<h2>Author instructions found</h2><table><tr><th>Rule</th><th>Now</th><th>Conf.</th><th>Evidence</th></tr>");
                foreach (var r in rules.OrderByDescending(r => r.Confidence))
                {
                    var ok = Advisor.Satisfied(r, a.Store.Mods);
                    sb.Append("<tr><td>").Append(E(r.Describe(nm))).Append("</td><td>").Append(ok == null ? "–" : ok.Value ? "<span class='win'>OK</span>" : "<span style='color:#ff8a8a'>VIOLATED</span>")
                      .Append("</td><td>").Append((int)(r.Confidence * 100)).Append("%</td><td><i>“").Append(E(Util.Clip(r.Evidence, 260))).Append("”</i><br><span class='muted'>").Append(E(r.Source)).Append("</span></td></tr>");
                }
                sb.Append("</table>");
            }
            sb.Append("<p class='muted' style='margin-top:40px'>Generated by LML Sage, a companion manager for Lenny's Mod Loader. Predictions assume LML's rule that the lower mod in the list wins.</p></body></html>");
            return sb.ToString();
        }

        public static string Text(Analysis a)
        {
            var sb = new StringBuilder();
            sb.AppendLine("LML Sage " + AppInfo.Version + " report " + a.When.ToString("yyyy-MM-dd HH:mm"));
            foreach (var f in a.Facts) sb.AppendLine("  " + f);
            sb.AppendLine();
            foreach (var f in a.Findings)
            {
                sb.AppendLine("[" + f.Sev.ToString().ToUpperInvariant() + "] (" + f.Area + ") " + f.Title);
                if (!string.IsNullOrEmpty(f.Detail)) foreach (var l in f.Detail.Split('\n')) sb.AppendLine("      " + l.TrimEnd('\r'));
                if (!string.IsNullOrEmpty(f.Fix)) sb.AppendLine("   -> " + f.Fix);
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
