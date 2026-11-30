using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;

namespace Hd2Mod
{
    /// <summary>One mod's update check.</summary>
    public class UpdateInfo
    {
        public string ModId, Name, Channel, Page;
        /// <summary>"update" (newer there), "skipped" (newer there, but the player skipped that one),
        /// "current", "unknown" (the mod's own version is not known), "no_source", "no_check" (a site
        /// without a check), "error".</summary>
        public string Status;
        public string Current, Latest, Why;
        /// <summary>GitHub: the release asset to download; Nexus: the newest file's id.</summary>
        public string Download;
        public long LatestFile, LatestTime;
        /// <summary>GitHub: the release and the file of the newest (GitHubUpdates).</summary>
        public string LatestTag, LatestAsset;
        /// <summary>A page's file: the site's label for the newest (GameBanana: "SA-8 NO HELM").</summary>
        public string LatestLabel;
        /// <summary>Nexus Mods: what each version since the installed one changed, newest first, as
        /// its author wrote it on the page (the user, 2026-11-04); empty when the page says nothing.</summary>
        public List<Change> Changes = new List<Change>();
    }

    /// <summary>One version's changes: its version and the author's lines.</summary>
    public class Change
    {
        public string Version;
        public List<string> Lines = new List<string>();
    }

    /// <summary>Update checks on each mod's own channel (the user, 2026-10-24: "从 GitHub 下下来的，
    /// 就从 GitHub 检查更新"): Nexus Mods through its public API (v2: the files, their groups and
    /// categories), with no key, in every build; GitHub through its releases (GitHubUpdates: the
    /// mod's own file by its manifest Guid, the newest by the time GitHub received it); AyakaMods,
    /// GameBanana, ModWorkshop and direct links through Sites. Read only; nothing is downloaded
    /// unless the player asks.</summary>
    public static class Updates
    {
        public static string GitHubApi = Environment.GetEnvironmentVariable("HD2QD_GITHUB_API") ?? "https://api.github.com";

        static readonly HttpClient http = MakeClient();

        static HttpClient MakeClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("HD2ModQuickDeploy/" + StateDoc.Version);
            c.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
            return c;
        }

        /// <summary>A text; wait, when given, is how long to wait before calling it offline (a list
        /// that has a copy elsewhere: Mirror).</summary>
        internal static string Get(string url, TimeSpan? wait = null)
        {
            HttpResponseMessage r;
            using (var cut = new System.Threading.CancellationTokenSource(wait ?? System.Threading.Timeout.InfiniteTimeSpan))
            {
                try { r = http.GetAsync(url, cut.Token).GetAwaiter().GetResult(); }
                catch (HttpRequestException e) { throw new ModError("cannot be reached: " + e.Message, "offline"); }
                catch (OperationCanceledException) { throw new ModError("cannot be reached: no answer in time", "offline"); }
            }
            using (r)
            {
                var body = r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                if ((int)r.StatusCode == 404) throw new ModError("no such repository or no release", "missing");
                if ((int)r.StatusCode == 403 || (int)r.StatusCode == 429) throw new ModError("too many requests for now", "busy");
                if (!r.IsSuccessStatusCode) throw new ModError("answered " + (int)r.StatusCode, "error");
                return body;
            }
        }

        /// <summary>A file, as bytes (a release's asset: GitHub sends it on to its storage).</summary>
        internal static byte[] GetBytes(string url)
        {
            var q = new HttpRequestMessage(HttpMethod.Get, url);
            q.Headers.Accept.Clear();
            q.Headers.Accept.ParseAdd("application/octet-stream");
            HttpResponseMessage r;
            try { r = http.SendAsync(q).GetAwaiter().GetResult(); }
            catch (Exception e) when (Broken(e)) { throw Unreached(e); }
            using (r)
            {
                if ((int)r.StatusCode == 404) throw new ModError("no such file: " + url, "missing");
                if ((int)r.StatusCode == 403 || (int)r.StatusCode == 429) throw new ModError("too many requests for now", "busy");
                if (!r.IsSuccessStatusCode) throw new ModError("answered " + (int)r.StatusCode, "error");
                try { return r.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult(); }
                catch (Exception e) when (Broken(e)) { throw Unreached(e); }
            }
        }

        /// <summary>A download that did not come: the server not reached, the client's time up
        /// (HttpClient ends a request that takes too long with TaskCanceledException), or the
        /// connection lost while the file came.</summary>
        static bool Broken(Exception e) => e is HttpRequestException || e is System.Threading.Tasks.TaskCanceledException || e is IOException;

        static ModError Unreached(Exception e) => new ModError("cannot be reached: " + (e is System.Threading.Tasks.TaskCanceledException ? "no answer in time" : e.Message), "offline");

        /// <summary>Bytes from to to (inclusive) of a file, by an HTTP range; null when the server
        /// sends the whole file instead (it is not read).</summary>
        internal static byte[] GetRange(string url, long from, long to)
        {
            var q = new HttpRequestMessage(HttpMethod.Get, url);
            q.Headers.Accept.Clear();
            q.Headers.Accept.ParseAdd("application/octet-stream");
            q.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(from, to);
            HttpResponseMessage r;
            try { r = http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult(); }
            catch (Exception e) when (Broken(e)) { throw Unreached(e); }
            using (r)
            {
                if ((int)r.StatusCode == 403 || (int)r.StatusCode == 429) throw new ModError("too many requests for now", "busy");
                if ((int)r.StatusCode != 206) return null;
                try { return r.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult(); }
                catch (Exception e) when (Broken(e)) { throw Unreached(e); }
            }
        }

        /// <summary>Every mod checked (progress: done, all). Mods without an origin first learn it
        /// (Learn), unless the caller did already.</summary>
        public static List<UpdateInfo> Check(Library lib, Action<int, int> progress = null, bool learn = true)
        {
            if (learn && Learn(lib, out _)) lib.Save();
            Sites.BeginCheck();
            var out_ = new List<UpdateInfo>();
            int i = 0;
            bool busy = false;
            // when each Nexus mod was last updated there, asked once for the whole check
            Dictionary<long, long> recent = null;
            var pageVersions = new Dictionary<long, string>();
            if (lib.Mods.Any(m => m.Nexus != null))
                try { recent = UpdatedAt(lib.Mods.Where(m => m.Nexus != null).Select(m => m.Nexus), pageVersions); }
                catch (ModError e) { busy = e.Kind == "nexus_busy"; }
            foreach (var m in lib.Mods)
            {
                UpdateInfo u;
                if (!busy && recent != null && m.Nexus != null && Unchanged(m, recent) is UpdateInfo kept) u = kept;
                else
                // once Nexus Mods says too many requests, it is not asked again in this check:
                // the rest of its mods say so without a request
                u = busy && m.Nexus != null
                    ? new UpdateInfo { ModId = m.Id, Name = m.Name, Channel = Origins.Of(m).Channel, Page = Origins.Of(m).Page, Status = "error", Why = "nexus_busy" }
                    : One(m, false);
                Versions.Skipped(m, Installed(m, u));
                busy |= u.Why == "nexus_busy";
                out_.Add(u);
                progress?.Invoke(++i, lib.Mods.Count);
            }
            SaveChecks();
            Keep(lib.Mods, out_, true);
            if (PageVersions(lib, pageVersions, out_)) lib.Save();
            return out_;
        }

        /// <summary>The page's newest version kept with what the site says of the mod (Site.Version),
        /// brought up to date by every check: it was written once, when the mod was matched with its
        /// page, and stayed (the user, 2026-11-05: Boot Mod Loader's page said 0.13.4, the details
        /// 0.7.0, the version on the page the day it was matched). Nexus Mods: the page's own
        /// version, asked with the times the check asks for anyway; GitHub: the newest file's
        /// version (GitHubUpdates.Label). Whether a mod's changed.</summary>
        static bool PageVersions(Library lib, Dictionary<long, string> nexus, List<UpdateInfo> results)
        {
            bool changed = false;
            var by = results.Where(u => u.ModId != null).GroupBy(u => u.ModId).ToDictionary(g => g.Key, g => g.First());
            foreach (var m in lib.Mods.Where(x => x.Site != null))
            {
                string now = null;
                if (m.Nexus != null) nexus.TryGetValue(m.Nexus.Mod, out now);
                else if (m.GitHub != null && by.TryGetValue(m.Id, out var u) && u.Channel == "GitHub" && u.Status != "error") now = u.Latest;
                // a page of AyakaMods, GameBanana or ModWorkshop: the version it writes (not a time in its place)
                else if (m.Page != null && Sites.Of(m.Page).Site is string site && site != Sites.Direct && by.TryGetValue(m.Id, out var su)
                         && su.Status != "error" && su.Latest != null && !su.Latest.EndsWith(" UTC", StringComparison.Ordinal)) now = su.Latest;
                if (string.IsNullOrWhiteSpace(now) || string.Equals(now.Trim(), m.Site.Version, StringComparison.Ordinal)) continue;
                m.Site.Version = now.Trim();
                changed = true;
            }
            return changed;
        }

        /// <summary>Origins learnt before a check: the one HD2 Arsenal recorded, then what Nexus Mods
        /// knows the archive's bytes as (Fingerprints). Whether the library changed (an MD5 taken
        /// counts), and how many mods learnt their source from the fingerprint.</summary>
        public static bool Learn(Library lib, out int known)
        {
            int arsenal = Origins.FromArsenal(lib);
            var had = lib.Mods.Count(m => m.ArchiveMd5 != null);
            known = Fingerprints.Learn(lib);
            return arsenal > 0 || known > 0 || lib.Mods.Count(m => m.ArchiveMd5 != null) != had;
        }

        /// <summary>One mod checked on its own channel. A check that cannot be made is a
        /// result too: "no_source", "no_check", or "error" with its reason in Why.</summary>
        public static UpdateInfo One(Mod m)
        {
            var u = Versions.Skipped(m, Installed(m, One(m, true)));
            Keep(new[] { m }, new List<UpdateInfo> { u }, false);
            return u;
        }

        /// <summary>The installed files' own version over a record that no longer describes them.
        /// A record is the file downloaded; files put in its place from elsewhere (a replace, a
        /// drop of a zip without its download source) left the old file's record, and every check
        /// then called the newest version an update (the user, 2026-11-05: "即使是最新版也会测成
        /// 旧版", players said the same; Boot Mod Loader 0.13.4 installed, 0.7.0 recorded). When
        /// the version the folder or the name says is not the record's, or there is no record of
        /// the file, and it is the newest's version written the same way, the mod is current. A
        /// record that does describe the files keeps its answer: a file re-uploaded under the
        /// same version is still an update.</summary>
        static UpdateInfo Installed(Mod m, UpdateInfo u)
        {
            if ((u.Status != "update" && u.Status != "unknown") || string.IsNullOrWhiteSpace(u.Latest)) return u;
            var (mine, from) = Origins.VersionOf(m);
            if (mine == null || from == "nexus" || from == "github") return u;
            if (!string.Equals(mine.Trim().TrimStart('v', 'V'), u.Latest.Trim().TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase)) return u;
            u.Status = "current";
            u.Current = mine;
            u.Latest = null; u.Download = null; u.LatestFile = 0; u.LatestTime = 0;
            u.Changes = new List<Change>();
            return u;
        }

        // ------------------------------------------------------------ the last results, and the check at start

        // The window checks every mod by itself when it opens, once a day, unless turned off (the
        // user, 2026-11-04). Nexus Mods is asked through its public API with no key, so no player's
        // key is used for what the player did not start (Nexus Mods' API Acceptable Use Policy is
        // about keys); GitHub allows 60 requests an hour without a key, hence once a day. The last
        // results are kept in mod_updates.json, so a window opened again shows them without asking.

        const string KeptFile = "mod_updates.json";
        const long Day = 24L * 3600;

        /// <summary>Whether the window checks every mod when it opens (on unless turned off).</summary>
        public static bool AtStart
        {
            get => Json.Bool(Store.Load(KeptFile), "at_start", true);
            set { var d = Store.Load(KeptFile); d["at_start"] = value; Store.Save(KeptFile, d); }
        }

        /// <summary>Whether the check at start is due: on, and no whole check in the last day.</summary>
        public static bool DueAtStart() => AtStart && Now() - Json.Long(Store.Load(KeptFile), "checked_at") >= Day;

        /// <summary>What a result was checked for: the mod's folder, its recorded version and its
        /// page. A mod changed since (a new version, another source) is not shown the old result.</summary>
        public static string As(Mod m) => m.Path + "\u001f" + (m.Nexus?.Version ?? m.GitHub?.Tag ?? m.PageGot?.Version) + (m.GitHub?.Asset != null ? "/" + m.GitHub.Asset : "") + "\u001f" + Origins.Of(m).Page;

        /// <summary>Results kept: a whole check's replace the last ones and set its time; one mod's
        /// replace only that mod's.</summary>
        static void Keep(IEnumerable<Mod> mods, List<UpdateInfo> results, bool whole)
        {
            try
            {
                var d = Store.Load(KeptFile);
                var kept = whole ? new Dictionary<string, object>() : Json.Obj(d, "mods") ?? new Dictionary<string, object>();
                var by = mods.ToDictionary(m => m.Id);
                foreach (var u in results)
                    if (u.ModId != null && by.TryGetValue(u.ModId, out var m))
                        kept[u.ModId] = new Dictionary<string, object>
                        {
                            ["as"] = As(m), ["name"] = u.Name, ["channel"] = u.Channel, ["page"] = u.Page, ["status"] = u.Status,
                            ["current"] = u.Current, ["latest"] = u.Latest, ["why"] = u.Why, ["download"] = u.Download,
                            ["latest_file"] = u.LatestFile, ["latest_time"] = u.LatestTime,
                            ["latest_tag"] = u.LatestTag, ["latest_asset"] = u.LatestAsset, ["latest_label"] = u.LatestLabel,
                            ["changes"] = u.Changes.Select(c => (object)new Dictionary<string, object> { ["version"] = c.Version, ["lines"] = c.Lines.Cast<object>().ToList() }).ToList(),
                        };
                d["mods"] = kept;
                if (whole) d["checked_at"] = Now();
                Store.Save(KeptFile, d);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        /// <summary>The last results, for the mods of the library that are still as they were
        /// checked (As), each with the player's skip as it is now.</summary>
        public static List<UpdateInfo> Kept(Library lib)
        {
            var kept = Json.Obj(Store.Load(KeptFile), "mods") ?? new Dictionary<string, object>();
            var out_ = new List<UpdateInfo>();
            foreach (var m in lib.Mods)
            {
                var d = Json.Obj(kept, m.Id);
                if (d == null || Json.Str(d, "as") != As(m)) continue;
                var u = new UpdateInfo
                {
                    ModId = m.Id, Name = Json.Str(d, "name"), Channel = Json.Str(d, "channel"), Page = Json.Str(d, "page"), Status = Json.Str(d, "status"),
                    Current = Json.Str(d, "current"), Latest = Json.Str(d, "latest"), Why = Json.Str(d, "why"), Download = Json.Str(d, "download"),
                    LatestFile = Json.Long(d, "latest_file"), LatestTime = Json.Long(d, "latest_time"),
                    LatestTag = Json.Str(d, "latest_tag"), LatestAsset = Json.Str(d, "latest_asset"), LatestLabel = Json.Str(d, "latest_label"),
                    Changes = Json.List(d, "changes").OfType<Dictionary<string, object>>()
                        .Select(c => new Change { Version = Json.Str(c, "version"), Lines = Json.List(c, "lines").OfType<string>().Select(Words).Where(x => x.Length > 0).ToList() }).ToList(),
                };
                // a skip taken back, or a skip made, since the check
                if (u.Status == "skipped") u.Status = "update";
                out_.Add(Versions.Skipped(m, u));
            }
            return out_;
        }

        static UpdateInfo One(Mod m, bool save)
        {
            var (channel, page) = Origins.Of(m);
            var u = new UpdateInfo { ModId = m.Id, Name = m.Name, Channel = channel, Page = page };
            try
            {
                // (2026-11-30) a member mod its author's site hands this member: checked there,
                // whatever else it came from (a member's update is the member package)
                if (MemberPackages.IsMemberMod(m) && MemberPackages.Offered() && MemberPackages.List() is var members && MemberPackages.Has(m, members))
                    MemberPackages.Check(m, u, members);
                else if (m.Nexus != null)
                {
                    CheckNexus(m.Nexus, u);
                    if (save) SaveChecks();
                }
                else if (m.GitHub != null) GitHubUpdates.Check(m, u);
                else if (m.Page != null) Sites.Check(m, u);       // AyakaMods, GameBanana, ModWorkshop, a direct link; else no_check
                else u.Status = "no_source";
            }
            catch (ModError e) { u.Status = "error"; u.Why = e.Kind ?? e.Message; }
            return u;
        }

        // ------------------------------------------------------------ Nexus Mods, without a key

        // Nexus Mods' public GraphQL API (v2) answers what a mod's page shows to anyone, with no key
        // and no sign-in, so every build checks Nexus mods (the user, 2026-11-03). A file's updates
        // share its groupId; the files' categories say which are main and which are old.

        const string FilesQuery = "query Files($mod: ID!, $game: ID!) { modFiles(modId: $mod, gameId: $game) { fileId name version category date groupId changelogText } }";
        const string UpdatedQuery = "query Updated($ids: [CompositeDomainWithIdInput!]!) { legacyModsByDomain(ids: $ids, count: 50) { nodes { modId updatedAt version } } }";
        const string GameQuery = "query Game($domain: String) { game(domainName: $domain) { id } }";

        static readonly Dictionary<string, long> gameIds = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A game's number on Nexus Mods (helldivers2: 6119), asked once.</summary>
        internal static long GameId(string domain)
        {
            lock (gameIds)
                if (gameIds.TryGetValue(domain, out var known)) return known;
            var id = Json.Long(Json.Obj(Nexus.PostGraphQL(GameQuery, new Dictionary<string, object> { ["domain"] = domain }), "game"), "id");
            if (id <= 0) throw new ModError("Nexus Mods has no game " + domain, "nexus_missing");
            lock (gameIds) gameIds[domain] = id;
            return id;
        }

        /// <summary>A mod's files on its page: fileId, name, version, category, date, groupId, changelogText.</summary>
        internal static List<Dictionary<string, object>> Files(NexusRef r)
        {
            var d = Nexus.PostGraphQL(FilesQuery, new Dictionary<string, object>
            {
                ["mod"] = r.Mod.ToString(CultureInfo.InvariantCulture), ["game"] = GameId(r.Game).ToString(CultureInfo.InvariantCulture),
            });
            return Json.List(d, "modFiles").OfType<Dictionary<string, object>>().ToList();
        }

        /// <summary>When each mod was last updated on Nexus Mods (Unix seconds), and the page's own
        /// version, fifty mods a request. The answer is a page of 20 unless asked for more: without
        /// count, a library of 36 Nexus mods got 16 of them back without a time, each then asked for
        /// its files on every check, and Boot Mod Loader's page version never came (2026-11-05).</summary>
        static Dictionary<long, long> UpdatedAt(IEnumerable<NexusRef> refs, Dictionary<long, string> versions = null)
        {
            var out_ = new Dictionary<long, long>();
            var all = refs.GroupBy(r => (r.Game, r.Mod)).Select(g => g.First()).ToList();
            for (int at = 0; at < all.Count; at += 50)
            {
                var ids = all.Skip(at).Take(50).Select(r => (object)new Dictionary<string, object> { ["gameDomain"] = r.Game, ["modId"] = r.Mod }).ToList();
                var d = Nexus.PostGraphQL(UpdatedQuery, new Dictionary<string, object> { ["ids"] = ids });
                foreach (var n in Json.List(Json.Obj(d, "legacyModsByDomain"), "nodes").OfType<Dictionary<string, object>>())
                {
                    out_[Json.Long(n, "modId")] = Unix(Json.Str(n, "updatedAt"));
                    if (versions != null) versions[Json.Long(n, "modId")] = Json.Str(n, "version");
                }
            }
            return out_;
        }

        static long Unix(string iso) =>
            DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t.ToUnixTimeSeconds() : 0;

        static void CheckNexus(NexusRef r, UpdateInfo u)
        {
            var files = Files(r);
            u.Current = r.Version;
            Dictionary<string, object> latest = null;
            // the installed file's upload time, the start of what changed since
            long since = r.Time;
            if (r.File > 0)
            {
                var mine = files.FirstOrDefault(f => Json.Long(f, "fileId") == r.File);
                if (mine != null) since = Json.Long(mine, "date");
                if (mine != null)
                {
                    if (string.IsNullOrEmpty(u.Current)) u.Current = Json.Str(mine, "version");
                    // the newest file of the mod's own line (its updates share the group), else, when
                    // the file itself is now old or archived, the page's newest main file
                    var group = Json.Long(mine, "groupId");
                    var newest = group == 0 ? null : files.Where(f => Json.Long(f, "groupId") == group).OrderByDescending(f => Json.Long(f, "date")).FirstOrDefault();
                    if (newest != null && Json.Long(newest, "fileId") != r.File && Json.Long(newest, "date") > Json.Long(mine, "date")) latest = newest;
                    else
                    {
                        var cat = Json.Str(mine, "category") ?? "";
                        if (cat == "OLD_VERSION" || cat == "ARCHIVED") latest = NewestMain(files);
                    }
                }
                // the file is no longer on the page: the page's newest main file
                else latest = NewestMain(files);
                if (latest != null && Json.Long(latest, "fileId") == r.File) latest = null;
                u.Status = latest != null ? "update" : "current";
            }
            else
            {
                latest = NewestMain(files);
                if (latest == null) u.Status = "current";
                else if (r.Time > 0) u.Status = Json.Long(latest, "date") > r.Time + 3600 ? "update" : "current";
                else u.Status = "unknown";
                if (u.Status != "update" && u.Status != "unknown") latest = null;
            }
            if (latest != null)
            {
                u.Latest = Json.Str(latest, "version") ?? Json.Str(latest, "name");
                u.LatestFile = Json.Long(latest, "fileId");
                u.LatestTime = Json.Long(latest, "date");
                u.Download = u.LatestFile.ToString(CultureInfo.InvariantCulture);
                u.Page = Nexus.Page(r) + "?tab=files";
                u.Changes = ChangesSince(files, latest, since);
            }
            Remember(r, u);
        }

        /// <summary>What the versions after the installed one, up to the newest, changed: the files of
        /// the newest one's line uploaded after the installed file, newest first, each version once.
        /// A line is every file that shares a group or a name (without an archive's extension) with
        /// the newest, or with a file that does, and so on: on the page the versions of one file are
        /// often in groups of their own and named with or without ".zip" (Nexus mod 8073,
        /// 2026-11-04: eight files, five groups, two names, every one linked); an optional file has
        /// a name and group of its own. Only the newest's own when the installed file's time is not
        /// known.</summary>
        static List<Change> ChangesSince(List<Dictionary<string, object>> files, Dictionary<string, object> latest, long since)
        {
            long until = Json.Long(latest, "date");
            var line = Line(files, latest);
            var shown = since <= 0 ? new List<Dictionary<string, object>> { latest }
                      : line.Where(f => f == latest || (Json.Long(f, "date") > since && Json.Long(f, "date") <= until)).ToList();
            var out_ = new List<Change>();
            foreach (var f in shown.OrderByDescending(f => Json.Long(f, "date")))
            {
                var lines = Json.List(f, "changelogText").OfType<string>().Select(Words).Where(x => x.Length > 0).ToList();
                var version = Json.Str(f, "version") ?? Json.Str(f, "name") ?? "";
                // one version uploaded twice (an old and an archived copy) says it once
                if (lines.Count == 0 || out_.Any(c => c.Version == version && c.Lines.SequenceEqual(lines))) continue;
                out_.Add(new Change { Version = version, Lines = lines });
            }
            return out_;
        }

        /// <summary>A file's name on its page without an archive's extension, in lower case.</summary>
        internal static string FileNameKey(string name) =>
            System.Text.RegularExpressions.Regex.Replace((name ?? "").Trim(), @"\.(zip|7z|rar)$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).ToLowerInvariant();

        /// <summary>The versions of one file on a page: the file, every file that shares a group or
        /// a name with it, and every file that shares one with those, and so on (see ChangesSince).
        /// The other files on the page are mods of their own (Nexus mod 16633, 2026-11-24:
        /// Foundation, Cache and Style Library, each its own group and name).</summary>
        internal static HashSet<Dictionary<string, object>> Line(List<Dictionary<string, object>> files, Dictionary<string, object> start)
        {
            var line = new HashSet<Dictionary<string, object>> { start };
            var groups = new HashSet<long>();
            var names = new HashSet<string>();
            for (bool grew = true; grew;)
            {
                foreach (var f in line)
                {
                    if (Json.Long(f, "groupId") != 0) groups.Add(Json.Long(f, "groupId"));
                    if (FileNameKey(Json.Str(f, "name")).Length > 0) names.Add(FileNameKey(Json.Str(f, "name")));
                }
                grew = false;
                foreach (var f in files)
                    if (!line.Contains(f) && (groups.Contains(Json.Long(f, "groupId")) || names.Contains(FileNameKey(Json.Str(f, "name"))))) { line.Add(f); grew = true; }
            }
            return line;
        }

        // ------------------------------------------------------------ fewer requests to Nexus Mods

        // A check asks Nexus Mods once when each of the library's mods was last updated there; a mod
        // whose last full check is newer than that, and less than a month old, keeps that check's
        // answer without a request of its own (the user, 2026-10-27: a check of 150 mods was 150
        // requests). The answers are kept in nexus_checks.json, by the file the mod is.

        /// <summary>The time, in Unix seconds; tests move it on.</summary>
        public static Func<long> Now = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        /// <summary>A check this old is done in full again.</summary>
        const long Month = 27L * 24 * 3600;

        // the answers, read once for the settings folder they belong to (another library, another file)
        static Dictionary<string, object> checks;
        static string checksFrom;

        static Dictionary<string, object> Checks()
        {
            var from = Store.PathOf("nexus_checks.json");
            if (checks == null || checksFrom != from)
            {
                checks = Json.Obj(Store.Load("nexus_checks.json"), "mods") ?? new Dictionary<string, object>();
                checksFrom = from;
            }
            return checks;
        }

        static void SaveChecks()
        {
            if (checks == null || checksFrom != Store.PathOf("nexus_checks.json")) return;
            try { Store.Save("nexus_checks.json", new Dictionary<string, object> { ["mods"] = checks }); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        static string CheckKey(NexusRef r) => r.Game + "/" + r.Mod + "/" + r.File + "/" + r.Version + "/" + r.Time;

        static void Remember(NexusRef r, UpdateInfo u)
        {
            if (u.Status != "update" && u.Status != "current" && u.Status != "unknown") return;
            Checks()[CheckKey(r)] = new Dictionary<string, object>
            {
                ["checked_at"] = Now(), ["status"] = u.Status, ["current"] = u.Current, ["latest"] = u.Latest,
                ["download"] = u.Download, ["latest_file"] = u.LatestFile, ["latest_time"] = u.LatestTime, ["page"] = u.Page,
                ["changes"] = u.Changes.Select(c => (object)new Dictionary<string, object> { ["version"] = c.Version, ["lines"] = c.Lines.Cast<object>().ToList() }).ToList(),
            };
        }

        /// <summary>The last full check's answer, when Nexus Mods says the mod was not updated since
        /// and the check is less than a month old; else null (a request is needed).</summary>
        static UpdateInfo Unchanged(Mod m, Dictionary<long, long> recent)
        {
            var d = Json.Obj(Checks(), CheckKey(m.Nexus));
            if (d == null) return null;
            var at = Json.Long(d, "checked_at");
            if (Now() - at > Month) return null;
            // an update kept from before the changes were kept is asked again, for them
            if (Json.Str(d, "status") == "update" && !d.ContainsKey("changes")) return null;
            if (!recent.TryGetValue(m.Nexus.Mod, out var changed) || changed >= at - 3600) return null;
            var (channel, page) = Origins.Of(m);
            return new UpdateInfo
            {
                ModId = m.Id, Name = m.Name, Channel = channel, Page = Json.Str(d, "page") ?? page, Status = Json.Str(d, "status"),
                Current = Json.Str(d, "current"), Latest = Json.Str(d, "latest"), Download = Json.Str(d, "download"),
                LatestFile = Json.Long(d, "latest_file"), LatestTime = Json.Long(d, "latest_time"),
                Changes = Json.List(d, "changes").OfType<Dictionary<string, object>>()
                    .Select(c => new Change { Version = Json.Str(c, "version"), Lines = Json.List(c, "lines").OfType<string>().Select(Words).Where(x => x.Length > 0).ToList() }).ToList(),
            };
        }

        /// <summary>A changelog line as words: the page keeps it as HTML, so "&amp;" stood in the
        /// window for "&" (HUDdle 0.7.1, the user, 2026-11-06). Line breaks become spaces, other
        /// tags go, the characters' names become the characters.</summary>
        internal static string Words(string line)
        {
            if (string.IsNullOrEmpty(line)) return "";
            var x = System.Text.RegularExpressions.Regex.Replace(line, @"<br\s*/?>", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            x = System.Text.RegularExpressions.Regex.Replace(x, @"</?[A-Za-z][^<>]*>", "");
            return WebUtility.HtmlDecode(x).Trim();
        }

        static Dictionary<string, object> NewestMain(List<Dictionary<string, object>> files) =>
            files.Where(f => (Json.Str(f, "category") ?? "") == "MAIN").OrderByDescending(f => Json.Long(f, "date")).FirstOrDefault();

        /// <summary>A GitHub release's archive downloaded into the mod folder and put in the library as
        /// the mod's new version (its place, on/off and options kept); the archive is not kept.</summary>
        public static Mod ApplyGitHub(string modId, UpdateInfo u, Action<long, long> progress = null)
        {
            var file = FetchGitHub(u, progress);
            try { return PutGitHub(modId, u, file, Ops.SourceFolder(file, Store.Config())); }
            finally { try { File.Delete(file); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }
        }

        /// <summary>A GitHub release's archive downloaded into the mod folder, whole or not at all,
        /// with its progress (bytes so far, bytes in all or 0): the first of ApplyGitHub's three
        /// steps, which the window takes apart so the download and the unpacking run with the
        /// window free and only the last step waits its turn among the changes.</summary>
        public static string FetchGitHub(UpdateInfo u, Action<long, long> progress = null)
        {
            if (string.IsNullOrEmpty(u.Download)) throw new ModError("the release has no zip, 7z or rar to download", "no_asset");
            var folder = Store.ModsDir();
            Directory.CreateDirectory(folder);
            var name = Uri.UnescapeDataString(Path.GetFileName(new Uri(u.Download).AbsolutePath));
            var file = Paths.Join(folder, name);
            var tmp = file + ".part";
            HttpResponseMessage r;
            try { r = http.SendAsync(new HttpRequestMessage(HttpMethod.Get, u.Download), HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult(); }
            catch (HttpRequestException e) { throw new ModError("the download did not start: " + e.Message, "offline"); }
            using (r)
            {
                if (!r.IsSuccessStatusCode) throw new ModError("the download was refused: " + (int)r.StatusCode, "error");
                long total = r.Content.Headers.ContentLength ?? 0, done = 0;
                try
                {
                    using (var src = r.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                    {
                        var buf = new byte[1 << 16];
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0) { dst.Write(buf, 0, n); done += n; progress?.Invoke(done, total); }
                    }
                }
                catch (Exception e) when (e is IOException || e is HttpRequestException || e is System.Net.WebException)
                {
                    try { File.Delete(tmp); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { }
                    throw new ModError("the download broke off at " + done + " of " + total + " bytes: " + e.Message, "download_cut");
                }
                if (total > 0 && done != total)
                {
                    try { File.Delete(tmp); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { }
                    throw new ModError("the download broke off at " + done + " of " + total + " bytes", "download_cut");
                }
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            return file;
        }

        /// <summary>The last of ApplyGitHub's steps: the release unpacked (Ops.SourceFolder of the
        /// downloaded archive) put in the library as the mod's new version. The archive is left to
        /// the caller.</summary>
        public static Mod PutGitHub(string modId, UpdateInfo u, string file, string unpacked)
        {
            var lib = Library.Load();
            var mod = lib.Mods.FirstOrDefault(m => m.Id == modId) ?? throw new ModError("not in the library any more", "gone");
            var manifest = Manifest.Read(unpacked);
            Versions.Keep(lib, Store.Config(), mod, unpacked);
            mod.Options = Manifest.Merged(manifest, mod.Options);
            mod.Path = unpacked;
            mod.Source = u.Page;
            mod.ArchiveMd5 = null;
            mod.GitHub = new GitHubRef
            {
                Owner = mod.GitHub?.Owner, Repo = mod.GitHub?.Repo, Tag = u.LatestTag ?? u.Latest,
                Asset = u.LatestAsset ?? Path.GetFileName(file), Uploaded = u.LatestTime,
            };
            if (!string.IsNullOrEmpty(manifest?.Name)) mod.Name = manifest.Name;
            lib.Save();
            return mod;
        }
    }
}
