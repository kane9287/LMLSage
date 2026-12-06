// Web access: polite cached HTTP, Nexus Mods API (personal key) with HTML fallback, HTML/BBCode to text.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace LmlSage
{
    public class ForumPost { public string Author = "", Text = ""; public bool IsFirst; }

    public class FetchResult
    {
        public List<ForumPost> Posts = new List<ForumPost>();   // community posts (forum threads, Nexus comments)
        public string RawHtml;
        public string Url, Text, Title, Error, Version, Author, Name, Updated;
        public bool FromCache;
        public List<string> Links = new List<string>();
        public long UpdatedTs;                                   // Nexus: last upload (unix seconds)
        public List<NexusFile> Files = new List<NexusFile>();    // Nexus: current files (main, optional, update…)
    }

    public class NexusFile { public string Name, FileName, Version, Category; public long Uploaded; }

    public class WebFetcher
    {
        public string CacheDir;
        public TimeSpan CacheTtl = TimeSpan.FromHours(24);
        public string NexusApiKey = "";
        public string UserAgent = "Sage/" + AppInfo.Version + " (RDR2 LML companion mod manager)";
        readonly Dictionary<string, DateTime> lastHit = new Dictionary<string, DateTime>();
        public const string NexusGame = "reddeadredemption2";

        public WebFetcher(string cacheDir)
        {
            CacheDir = cacheDir; Directory.CreateDirectory(cacheDir);
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288; } catch { try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } }
        }

        string CachePath(string key)
        {
            using (var sha = SHA1.Create()) return Path.Combine(CacheDir, BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "").Substring(0, 24) + ".txt");
        }

        public string Get(string url, Dictionary<string, string> headers, bool useCache, out bool fromCache, string method = "GET", string body = null)
        {
            fromCache = false;
            string ck = CachePath(method + " " + url + " " + (body ?? ""));
            if (useCache && File.Exists(ck) && DateTime.Now - File.GetLastWriteTime(ck) < CacheTtl) { fromCache = true; return File.ReadAllText(ck, Encoding.UTF8); }
            var host = new Uri(url).Host;
            lock (lastHit)
            {
                DateTime t; if (lastHit.TryGetValue(host, out t)) { var wait = TimeSpan.FromMilliseconds(1200) - (DateTime.Now - t); if (wait > TimeSpan.Zero) Thread.Sleep(wait); }
                lastHit[host] = DateTime.Now;
            }
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method; req.UserAgent = UserAgent; req.Timeout = 25000; req.ReadWriteTimeout = 25000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Accept = "text/html,application/json;q=0.9,*/*;q=0.8";
            if (headers != null) foreach (var h in headers) req.Headers[h.Key] = h.Value;
            if (body != null)
            {
                req.ContentType = "application/json";
                var b = Encoding.UTF8.GetBytes(body);
                using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string txt = r.ReadToEnd();
                try { File.WriteAllText(ck, txt, Encoding.UTF8); } catch { }
                return txt;
            }
        }

        public static string Describe(Exception ex) { return ErrText(ex); }

        /// Set when the user has a Nexus API key, so messages don't ask for one again.
        public static bool KeySet;

        static string ErrText(Exception ex)
        {
            var we = ex as WebException;
            if (we != null && we.Response is HttpWebResponse)
            {
                var code = (int)((HttpWebResponse)we.Response).StatusCode;
                if (code == 401) return "401 Unauthorized — check your Nexus API key.";
                if (code == 403) return KeySet
                    ? "403 Forbidden — Nexus blocks programs from reading its web pages (your API key covers the official API, but comments and posts aren't in it). Open the page in your browser and paste the text into Sage."
                    : "403 Forbidden — the site blocked automated access (Cloudflare/adult-content gate). Add a Nexus API key in Settings, or open the page and paste the text.";
                if (code == 404) return "404 Not found.";
                if (code == 429) return "429 Rate limited — try again later.";
                return code + " " + ((HttpWebResponse)we.Response).StatusDescription;
            }
            return ex.Message;
        }

        /// Nexus mod page: API v1 when a key is set (description is BBCode), else the public HTML page.
        public FetchResult FetchNexus(int modId, bool useCache)
        {
            var fr = new FetchResult { Url = "https://www.nexusmods.com/" + NexusGame + "/mods/" + modId };
            if (!string.IsNullOrWhiteSpace(NexusApiKey))
            {
                try
                {
                    bool c;
                    var json = Get("https://api.nexusmods.com/v1/games/" + NexusGame + "/mods/" + modId + ".json",
                        new Dictionary<string, string> { { "apikey", NexusApiKey.Trim() }, { "Application-Name", "Sage" }, { "Application-Version", AppInfo.Version } }, useCache, out c);
                    fr.FromCache = c;
                    var d = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
                    fr.Name = S(d, "name"); fr.Version = S(d, "version"); fr.Author = S(d, "author");
                    fr.Updated = S(d, "updated_time");
                    long ts; if (long.TryParse(S(d, "updated_timestamp"), out ts)) fr.UpdatedTs = ts;
                    fr.Title = fr.Name;
                    string desc = S(d, "description");
                    fr.Links.AddRange(Regex.Matches(desc, @"https?://[^\s\]\[""<>]+").Cast<Match>().Select(m => m.Value));
                    fr.Text = (S(d, "summary") + "\n\n" + TextTools.BbToText(desc)).Trim();
                    try
                    {
                        bool c2;
                        var fj = Get("https://api.nexusmods.com/v1/games/" + NexusGame + "/mods/" + modId + "/files.json",
                            new Dictionary<string, string> { { "apikey", NexusApiKey.Trim() }, { "Application-Name", "Sage" }, { "Application-Version", AppInfo.Version } }, useCache, out c2);
                        var fd = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(fj);
                        object files; var sb = new StringBuilder();
                        if (fd.TryGetValue("files", out files) && files is System.Collections.ArrayList)
                            foreach (Dictionary<string, object> f in (System.Collections.ArrayList)files)
                            {
                                string cat = S(f, "category_name");
                                if (cat == "OLD_VERSION" || cat == "ARCHIVED" || cat == "DELETED") continue;
                                long up; long.TryParse(S(f, "uploaded_timestamp"), out up);
                                fr.Files.Add(new NexusFile { Name = S(f, "name"), FileName = S(f, "file_name"), Version = S(f, "version"), Category = cat, Uploaded = up });
                                string fdesc = TextTools.BbToText(S(f, "description"));
                                if (fdesc.Length > 0) sb.AppendLine("Installation:\n" + S(f, "name") + ": " + fdesc);
                            }
                        if (sb.Length > 0) fr.Text += "\n\n" + sb;
                    }
                    catch { }
                    return fr;
                }
                catch (Exception ex) { fr.Error = "Nexus API: " + ErrText(ex); }
            }
            try
            {
                bool c;
                string html = Get(fr.Url + "?tab=description", null, useCache, out c);
                fr.FromCache = c; fr.RawHtml = html;
                var t = Regex.Match(html, @"<title>(.*?)</title>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                fr.Title = t.Success ? WebUtility.HtmlDecode(t.Groups[1].Value).Trim() : "";
                var v = Regex.Match(html, @"<li class=""stat-version"">.*?<div class=""stat"">\s*(.*?)\s*</div>", RegexOptions.Singleline);
                if (v.Success) fr.Version = WebUtility.HtmlDecode(Regex.Replace(v.Groups[1].Value, "<.*?>", "")).Trim();
                int i = html.IndexOf("mod_description_container", StringComparison.OrdinalIgnoreCase);
                string part = i >= 0 ? html.Substring(i, Math.Min(html.Length - i, 200000)) : html;
                int end = part.IndexOf("<div class=\"tabbed-block", 1, StringComparison.OrdinalIgnoreCase); if (end > 0) part = part.Substring(0, end);
                fr.Links.AddRange(Regex.Matches(part, @"href=""(https?://[^""]+)""").Cast<Match>().Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)));
                fr.Text = TextTools.HtmlToText(part);
                if (fr.Text.Length < 200 && html.IndexOf("challenge", StringComparison.OrdinalIgnoreCase) >= 0) { fr.Error = (fr.Error == null ? "" : fr.Error + " | ") + (KeySet ? "Nexus returned a browser check page instead of the mod page." : "Nexus returned a browser check page; set a Nexus API key in Settings."); fr.Text = ""; }
                else if (fr.Version == null && fr.Error != null) { }   // keep the API's reason (e.g. a bad key): the page gave no version either
                else fr.Error = null;
            }
            catch (Exception ex) { fr.Error = (fr.Error == null ? "" : fr.Error + " | ") + "Page: " + ErrText(ex); }
            return fr;
        }

        /// User comments of a Nexus mod (best effort). The mod page embeds its comment thread; when found, its posts are read.
        public List<ForumPost> FetchNexusComments(int modId, string pageHtml, bool useCache, out string note)
        {
            note = null; var res = new List<ForumPost>();
            try
            {
                if (string.IsNullOrEmpty(pageHtml)) { bool c0; pageHtml = Get("https://www.nexusmods.com/" + NexusGame + "/mods/" + modId + "?tab=posts", null, useCache, out c0); }
                var topic = Regex.Match(pageHtml, @"forums\.nexusmods\.com/(?:index\.php\?/)?topic/(\d+)[^""'\s<]*", RegexOptions.IgnoreCase);
                var thread = Regex.Match(pageHtml, @"thread_id[""':=\s]+(\d+)", RegexOptions.IgnoreCase);
                var game = Regex.Match(pageHtml, @"game_id[""':=\s]+(\d+)", RegexOptions.IgnoreCase);
                if (topic.Success)
                {
                    var fr = FetchPage("https://forums.nexusmods.com/topic/" + topic.Groups[1].Value + "/", useCache);
                    res.AddRange(fr.Posts); if (fr.Error != null) note = fr.Error;
                }
                else if (thread.Success && game.Success)
                {
                    for (int page = 1; page <= 3; page++)
                    {
                        bool c;
                        string url = "https://www.nexusmods.com/Core/Libs/Common/Widgets/CommentContainer?RH_CommentContainer=game_id:" + game.Groups[1].Value + ",object_id:" + modId + ",object_type:1,thread_id:" + thread.Groups[1].Value + ",skip_opening_post:0,display_items:50,page:" + page;
                        string h = Get(url, null, useCache, out c);
                        var posts = TextTools.SplitPosts(h);
                        if (posts.Count == 0) break;
                        res.AddRange(posts);
                    }
                }
                else note = "comment thread not found on the page (Nexus loads it dynamically)";
            }
            catch (Exception ex) { note = ErrText(ex); }
            return res;
        }

        /// #SAGE-TIP# advice left as issues (and issue comments) on Sage's GitHub repo. GitHub's API is open (no key,
        /// 60 requests an hour), so this works even when Nexus refuses to let programs read its posts.
        public List<ForumPost> FetchGitHubTips(string repo, bool useCache, out string note)
        {
            note = null; string issues = null, comments = null;
            var h = new Dictionary<string, string> { { "Accept", "application/vnd.github+json" } };
            try { bool c; issues = Get("https://api.github.com/repos/" + repo + "/issues?state=all&per_page=100", h, useCache, out c); }
            catch (Exception ex) { note = "GitHub issues: " + ErrText(ex); }
            try { bool c; comments = Get("https://api.github.com/repos/" + repo + "/issues/comments?per_page=100&sort=updated&direction=desc", h, useCache, out c); }
            catch (Exception ex) { if (note == null) note = "GitHub comments: " + ErrText(ex); }
            return TextTools.GitHubPosts(issues, comments);
        }

        /// Any page (forum thread, rdr2mods.com, GitHub readme, Nexus forum topic…).
        public FetchResult FetchPage(string url, bool useCache)
        {
            int? id = Util.NexusModId(url);
            if (id.HasValue && !url.Contains("tab=posts")) return FetchNexus(id.Value, useCache);
            var fr = new FetchResult { Url = url };
            try
            {
                bool c; string html = Get(url, null, useCache, out c); fr.FromCache = c; fr.RawHtml = html;
                var t = Regex.Match(html, @"<title>(.*?)</title>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                fr.Title = t.Success ? WebUtility.HtmlDecode(t.Groups[1].Value).Trim() : url;
                fr.Links.AddRange(Regex.Matches(html, @"href=""(https?://[^""]+)""").Cast<Match>().Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)));
                fr.Text = html.TrimStart().StartsWith("<") ? TextTools.HtmlToText(html) : html;
                fr.Posts = TextTools.SplitPosts(html);
                // follow up to 4 more pages of a thread (Invision "page/N/" or "?page=N" links)
                var seen = new HashSet<string> { url };
                for (int p = 2; p <= 5 && fr.Posts.Count > 0; p++)
                {
                    var next = Regex.Match(html, @"<a[^>]+rel=""next""[^>]+href=""([^""]+)""|<a[^>]+href=""([^""]+)""[^>]+rel=""next""", RegexOptions.IgnoreCase);
                    string nu = next.Success ? WebUtility.HtmlDecode(next.Groups[1].Value + next.Groups[2].Value) : null;
                    if (nu == null || !seen.Add(nu)) break;
                    bool c2; html = Get(nu, null, useCache, out c2);
                    fr.Posts.AddRange(TextTools.SplitPosts(html).Where(x => !x.IsFirst));
                }
            }
            catch (Exception ex) { fr.Error = ErrText(ex); }
            return fr;
        }

        /// Nexus search (needs a personal API key; uses the v2 GraphQL endpoint). Returns (modId, name, author, version).
        /// Nexus mod search (GraphQL v2). Works without a key for public data; the key only raises limits.
        /// Returns [modId, name, author, version].
        public List<string[]> SearchNexus(string name)
        {
            var res = new List<string[]>();
            if (string.IsNullOrWhiteSpace(name)) return res;
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            string q = "query($filter: ModsFilter, $count: Int){ mods(filter: $filter, count: $count){ nodes { modId name author version } } }";
            var headers = new Dictionary<string, string> { { "Application-Name", "Sage" }, { "Application-Version", AppInfo.Version } };
            if (!string.IsNullOrWhiteSpace(NexusApiKey)) headers["apikey"] = NexusApiKey.Trim();
            Exception last = null;
            foreach (var mode in new[] { "nameStemmed|MATCHES|{0}", "name|WILDCARD|*{0}*" })
            {
                var parts = mode.Split('|');
                var vars = new Dictionary<string, object>
                {
                    { "filter", new Dictionary<string, object> {
                        { "gameDomainName", new object[] { new Dictionary<string, object> { { "value", NexusGame }, { "op", "EQUALS" } } } },
                        { parts[0], new object[] { new Dictionary<string, object> { { "value", string.Format(parts[2], name) }, { "op", parts[1] } } } } } },
                    { "count", 10 }
                };
                string body = ser.Serialize(new Dictionary<string, object> { { "query", q }, { "variables", vars } });
                foreach (var endpoint in new[] { "https://api.nexusmods.com/v2/graphql", "https://api-router.nexusmods.com/graphql" })
                {
                    try
                    {
                        bool c;
                        string json = Get(endpoint, headers, true, out c, "POST", body);
                        var d = ser.Deserialize<Dictionary<string, object>>(json);
                        object data; if (!d.TryGetValue("data", out data) || data == null) { last = new Exception("Nexus search returned no data"); continue; }
                        var mods = (Dictionary<string, object>)((Dictionary<string, object>)data)["mods"];
                        foreach (var n in (System.Collections.ArrayList)mods["nodes"])
                        {
                            var nd = (Dictionary<string, object>)n;
                            res.Add(new[] { Convert.ToString(nd["modId"]), S(nd, "name"), S(nd, "author"), S(nd, "version") });
                        }
                        if (res.Count > 0) return res;
                        break;   // endpoint worked, just no hits: try the next filter mode
                    }
                    catch (Exception ex) { last = ex; }
                }
            }
            if (res.Count == 0 && last != null) throw last;
            return res;
        }

        static string Norm(string s) { return Regex.Replace((s ?? "").ToLowerInvariant().Replace("&", "and"), @"[^a-z0-9]+", " ").Trim(); }

        /// Picks the search hit that is clearly this mod (same name, or near-same name by the same author). Null when unsure.
        public static string[] BestMatch(List<string[]> hits, string name, string author)
        {
            string n = Norm(name), au = Norm(author);
            string[] best = null; double bestScore = 0, second = 0;
            foreach (var h in hits)
            {
                string hn = Norm(h[1]), ha = Norm(h[2]);
                double sc;
                if (hn == n) sc = 1.0;
                else
                {
                    var A = new HashSet<string>(n.Split(' ').Where(x => x.Length > 1)); var B = new HashSet<string>(hn.Split(' ').Where(x => x.Length > 1));
                    if (A.Count == 0 || B.Count == 0) continue;
                    sc = A.Intersect(B).Count() / (double)A.Union(B).Count();
                }
                bool sameAuthor = au.Length > 2 && ha.Length > 2 && (au.Contains(ha) || ha.Contains(au));
                if (sameAuthor) sc += 0.35; else if (au.Length > 2 && ha.Length > 2) sc -= 0.15;
                if (sc > bestScore) { second = bestScore; bestScore = sc; best = h; } else if (sc > second) second = sc;
            }
            return best != null && bestScore >= 0.8 && bestScore - second >= 0.15 ? best : null;
        }

        static string S(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) && o != null ? Convert.ToString(o) : ""; }
    }

    public static class TextTools
    {
        public static string HtmlToText(string html)
        {
            string s = Regex.Replace(html, @"<(script|style|noscript|svg|head)[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<a [^>]*href=""(https?://www\.nexusmods\.com/[^""]*mods/\d+)[^""]*""[^>]*>(.*?)</a>", "$2 [$1]", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<(br|/p|/div|/li|/h\d|/tr|hr)[^>]*>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<li[^>]*>", "\n• ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", " ");
            s = WebUtility.HtmlDecode(s);
            s = Regex.Replace(s, @"[ \t ]+", " ");
            s = Regex.Replace(s, @"\n\s*\n+", "\n\n");
            return s.Trim();
        }
        /// Splits forum/comment HTML into posts. Works with Invision (forums.nexusmods.com, rdr2mods.com),
        /// Nexus comment widgets and most bulletin boards (article/li.comment/div.post blocks).
        public static List<ForumPost> SplitPosts(string html)
        {
            var res = new List<ForumPost>();
            if (string.IsNullOrEmpty(html)) return res;
            var blocks = Regex.Matches(html, @"<article\b[^>]*>(.*?)</article>", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            if (blocks.Count < 2) blocks = Regex.Matches(html, @"<li[^>]+class=""[^""]*comment[^""]*""[^>]*>(.*?)</li>\s*(?=<li[^>]+class=""[^""]*comment|</ol>|</ul>)", RegexOptions.Singleline | RegexOptions.IgnoreCase).Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            if (blocks.Count < 2) blocks = Regex.Split(html, @"<div[^>]+class=""[^""]*\b(?:post|comment|message)(?:-body|_body|Content|-content)?\b[^""]*""", RegexOptions.IgnoreCase).Skip(1).ToList();
            bool first = true;
            foreach (var b in blocks)
            {
                var au = Regex.Match(b, @"data-author=[""']([^""']{2,40})[""']|class=[""'][^""']*(?:author|username|comment-name|cAuthorPane_author)[^""']*[""'][^>]*>\s*(?:<[^>]+>\s*)*([^<]{2,40})<", RegexOptions.IgnoreCase);
                string text = HtmlToText(b);
                if (text.Length < 20) continue;
                res.Add(new ForumPost { Author = au.Success ? WebUtility.HtmlDecode(au.Groups[1].Value + au.Groups[2].Value).Trim() : "", Text = text, IsFirst = first });
                first = false;
            }
            return res;
        }

        /// GitHub issues and issue comments (API JSON) as posts. An issue whose title carries #SAGE-TIP# keeps the title as
        /// the start of the tip and its body (issue-form headings and "No response" dropped) as the rest.
        public static List<ForumPost> GitHubPosts(string issuesJson, string commentsJson)
        {
            var res = new List<ForumPost>();
            var js = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            Func<object, string, string> str = (o, k) => { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; };
            Func<object, string> login = o => { var d = o as Dictionary<string, object>; object u; return d != null && d.TryGetValue("user", out u) ? str(u, "login") : ""; };
            var tag = new Regex(@"#\s*SAGE[\s_-]*TIP\s*#", RegexOptions.IgnoreCase);
            foreach (var json in new[] { issuesJson, commentsJson })
            {
                if (string.IsNullOrWhiteSpace(json)) continue;
                object[] items; try { items = js.DeserializeObject(json) as object[]; } catch { continue; }
                if (items == null) continue;
                foreach (var it in items)
                {
                    var d = it as Dictionary<string, object>; if (d == null || d.ContainsKey("pull_request")) continue;
                    string title = str(it, "title"), body = CleanIssueBody(str(it, "body"));
                    string text;
                    if (tag.IsMatch(title)) text = title.Trim() + (body.Length > 0 ? ". " + tag.Replace(body, " ").Trim() : "");
                    else text = (title.Length > 0 ? title + "\n" : "") + body;
                    if (!tag.IsMatch(text)) continue;
                    var who = login(it);
                    res.Add(new ForumPost { Author = (who.Length > 0 ? who : "a GitHub user") + " (GitHub)", Text = text });
                }
            }
            return res;
        }

        static string CleanIssueBody(string b)
        {
            if (string.IsNullOrEmpty(b)) return "";
            var lines = b.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("###") && !l.Equals("_No response_", StringComparison.OrdinalIgnoreCase) && !l.StartsWith("<!--"));
            return string.Join(" ", lines).Trim();
        }

        public static string BbToText(string bb)
        {
            if (string.IsNullOrEmpty(bb)) return "";
            string s = bb.Replace("<br />", "\n").Replace("<br/>", "\n").Replace("<br>", "\n");
            s = Regex.Replace(s, @"\[url=([^\]]+)\](.*?)\[/url\]", "$2 [$1]", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\[\*\]", "\n• ");
            s = Regex.Replace(s, @"\[(/?)(b|i|u|s|size|color|font|center|left|right|quote|spoiler|list|line|heading|youtube|img|code)(=[^\]]*)?\]", " ", RegexOptions.IgnoreCase);
            s = WebUtility.HtmlDecode(Regex.Replace(s, "<[^>]+>", " "));
            s = Regex.Replace(s, @"[ \t]+", " ");
            return s.Trim();
        }
    }
}
