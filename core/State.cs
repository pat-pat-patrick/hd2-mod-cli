using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Hd2Mod
{
    public static class StateDoc
    {
        public const string Version = "0.29.0";
        /// <summary>How many of a conflict's resources the state names; the count says how many there are.</summary>
        const int Shown = 30;

        /// <summary>What a state read is doing, for the window's band: step, done, all. Steps:
        /// 0 the conflict pass planning every mod, 1 reading the archives' resource tables,
        /// 2 grouping the conflicts into cards, 3 reading each mod's details. Null on the command
        /// line (and between the window's owned reads).</summary>
        public static Action<int, int, int> Progress;

        /// <summary>Patch files (not companions) and bytes (with companions) in folders, not recursive.
        /// The sizes come with the folder's listing: asking each file for its own slowed
        /// every state read.</summary>
        static (long Files, long Bytes) FolderStats(IEnumerable<string> folders)
        {
            long files = 0, size = 0;
            foreach (var folder in folders)
            {
                if (!Directory.Exists(folder)) continue;
                var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                foreach (var fi in new DirectoryInfo(folder).EnumerateFiles()) sizes[fi.Name] = fi.Length;
                foreach (var kv in sizes)
                {
                    if (!Deploy.Patch.IsMatch(kv.Key)) continue;
                    files++;
                    size += kv.Value;
                    foreach (var c in Deploy.Companions) if (sizes.TryGetValue(kv.Key + c, out var cs)) size += cs;
                }
            }
            return (files, size);
        }

        /// <summary>An image for a mod or an option: the manifest's path, else icon.png in its
        /// folder or its first included folder.</summary>
        /// <summary>The names a mod's own picture goes by, besides the one its manifest gives:
        /// mods are packed by hand and the file is called all sorts of things (for example,
        /// a mod with a picture showed none here).</summary>
        static readonly string[] PictureNames = { "icon", "cover", "preview", "thumbnail", "thumb", "image", "logo" };
        static readonly string[] PictureKinds = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" };

        /// <summary>A deploy another program is in the middle of, for the window's own line.</summary>
        static Dictionary<string, object> Deploying()
        {
            var busy = Deploy.Running();
            return busy == null ? null : new Dictionary<string, object>
            {
                ["pid"] = (long)busy.Pid, ["since"] = busy.Since.ToLocalTime().ToString("HH:mm:ss"), ["game"] = busy.Game,
            };
        }

        /// <summary>Whether the game folder is exactly what the library asks for, for the
        /// window's own line: names and file ids only, no bytes read.</summary>
        static Dictionary<string, object> CheckBlock(Deploy.CheckResult c)
        {
            return new Dictionary<string, object>
            {
                ["ok"] = c.Ok, ["checked"] = (long)c.Checked, ["copies"] = (long)c.Copies,
                ["missing"] = c.Missing.Take(40).Cast<object>().ToList(),
                ["extra"] = c.Extra.Take(40).Cast<object>().ToList(),
                ["changed"] = c.Changed.Take(40).Cast<object>().ToList(),
                ["missing_n"] = (long)c.Missing.Count, ["extra_n"] = (long)c.Extra.Count, ["changed_n"] = (long)c.Changed.Count,
                ["wrong"] = c.Wrong.Take(40).Cast<object>().ToList(), ["wrong_n"] = (long)c.Wrong.Count,
                // changed by another program since the last deploy (Deploy.CheckResult.Altered)
                ["altered"] = c.Altered.Take(40).Select(x => (object)new Dictionary<string, object> { ["name"] = x.Name, ["mod"] = x.Mod, ["how"] = x.How }).ToList(),
                ["altered_n"] = (long)c.Altered.Count, ["added_n"] = (long)c.Altered.Count(x => x.How == "added"),
            };
        }

        /// <summary>A mod's own word on its files another program changed since the last deploy:
        /// those in the library itself first (a deploy does not undo them), then those a deploy
        /// puts back. The manager's own words, by key and arguments (the window words them in its
        /// language): altered_library, altered_game, each with the number of files.</summary>
        static IEnumerable<Dictionary<string, object>> AlteredNotes(Deploy.CheckResult c, string mod)
        {
            int lib = c.Altered.Count(x => x.Mod == mod && x.How == "library"), game = c.Altered.Count(x => x.Mod == mod && x.How == "game");
            if (lib > 0)
                yield return new Dictionary<string, object> { ["colour"] = "Yellow", ["key"] = "altered_library", ["args"] = new List<object> { (long)lib } };
            if (game > 0)
                yield return new Dictionary<string, object> { ["colour"] = "Yellow", ["key"] = "altered_game", ["args"] = new List<object> { (long)game } };
        }

        static string Picture(string folder, string rel, List<string> includes)
        {
            // what the manifest says, whatever it is called
            if (!string.IsNullOrEmpty(rel))
            {
                var said = Paths.Norm(Paths.Join(folder, rel));
                if (File.Exists(said)) return said;
            }
            // an option's own folder first when there is one, then the mod's folder
            var where = new List<string>();
            if (includes != null && includes.Count > 0) where.Add(Paths.Join(folder, includes[0]));
            else where.Add(folder);
            foreach (var dir in where)
            {
                var found = InFolder(dir);
                if (found != null) return found;
            }
            // one step down, for a mod packed as a single folder inside its own
            if (includes == null || includes.Count == 0)
                try
                {
                    foreach (var sub in Directory.EnumerateDirectories(folder).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Take(8))
                    {
                        var found = InFolder(sub);
                        if (found != null) return found;
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            return null;
        }

        /// <summary>A picture in one folder: one of the usual names first, else the only image
        /// there when there is just one.</summary>
        static string InFolder(string dir)
        {
            List<string> images;
            try
            {
                if (!Directory.Exists(dir)) return null;
                images = Directory.EnumerateFiles(dir)
                    .Where(f => PictureKinds.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
            if (images.Count == 0) return null;
            foreach (var name in PictureNames)
            {
                var hit = images.FirstOrDefault(f => string.Equals(System.IO.Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return Paths.Norm(hit);
            }
            return images.Count == 1 ? Paths.Norm(images[0]) : null;
        }

        // a folder's answer, kept while its patch files (names, sizes, times) stay the same:
        // opening every archive on each state read slowed it
        static readonly Dictionary<string, (string Sig, bool Lua, bool Loader)> luaKnown =
            new Dictionary<string, (string, bool, bool)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether any patch archive under a mod's folder (any option) holds a Lua script,
        /// and whether any of them replaces a script a loader replaces. Only an archive that holds
        /// Lua at all is read row by row.</summary>
        static long Unix(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();

        /// <summary>The mods' Lua before a deploy (LuaMods): each mod's facts go into its own
        /// entry as "lua_info"; the load order's into the block returned.</summary>
        static Dictionary<string, object> LuaBlock(Library lib, List<object> mods)
        {
            List<ModLua> all;
            int missing;
            try { all = LuaMods.Of(lib, LuaMods.Lazy, out missing); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
            // some archives not read yet (the window reads them in the background): nothing
            // half known is said
            if (missing > 0) return new Dictionary<string, object> { ["pending"] = true };
            var (owner, boots, running, issues) = LuaMods.Check(lib, all);
            var outcomes = LuaMods.Outcomes(lib, all);
            var session = LuaMods.LastSession();
            var byId = all.ToDictionary(x => x.Mod.Id);
            foreach (var entry in mods.OfType<Dictionary<string, object>>())
            {
                if (!byId.TryGetValue((string)entry["id"], out var ml)) continue;
                var addons = ml.Addons.ToList();
                var last = session?.Mods.LastOrDefault(x => addons.Contains(x.Name));
                entry["lua_info"] = new Dictionary<string, object>
                {
                    ["needs"] = ml.Needs, ["needs_why"] = ml.NeedsWhy, ["loader"] = ml.Loader, ["loader_version"] = ml.LoaderVersion,
                    ["caps"] = ml.Caps.Cast<object>().ToList(), ["boot"] = ml.Boot?.BootKind,
                    ["scripts"] = addons.Cast<object>().ToList(),
                    ["broken"] = ml.Broken.Select(b => (object)new Dictionary<string, object>
                    {
                        ["script"] = b.Name ?? (b.Id == LuaMods.BootId ? "boot" : b.Id.ToString("x16")),
                        ["line"] = (long)(b.Error?.Line ?? 0), ["message"] = b.Error?.Message, ["error_kind"] = b.ErrorKind,
                        ["jit"] = b.Jit.Cast<object>().ToList(), ["luajit_bytecode"] = b.LuaJitBytecode,
                    }).ToList(),
                    ["pack_of"] = ml.PackOf?.Id, ["pack_of_name"] = ml.PackOfName, ["guest"] = ml.Guest, ["helper"] = ml.Helper, ["chef_runs"] = ml.ChefRuns, ["uses_mdl3"] = ml.UsesMdl3, ["mdl3_runs"] = ml.Mdl3Runs, ["mdl3_chef"] = ml.Mdl3Chef,
                    // its biggest script that would start (Chef Shared Loader reads none over 4 MB)
                    ["biggest"] = ml.Scripts.Where(s => s.Header == "Addon" || s.Header == "Boot").Select(s => s.Size).DefaultIfEmpty(0).Max(),
                    ["last"] = last == null ? null : new Dictionary<string, object> { ["state"] = last.State, ["ms"] = (long)last.Ms, ["why"] = last.Why },
                };
            }
            Dictionary<string, object> crash = null;
            var newest = LuaMods.Crashes(1).FirstOrDefault();
            if (newest.File != null)
            {
                var then = LuaMods.DeployedAt(newest.When);
                var (site, times, of) = LuaMods.SiteCount(newest.File);
                var added = LuaMods.AddedAt(newest.When);
                crash = new Dictionary<string, object>
                {
                    ["file"] = newest.File, ["when"] = Unix(newest.When),
                    ["deployed_when"] = then == null ? (object)null : Unix(then.Value.When),
                    ["mods"] = (then?.Mods ?? new List<string>()).Cast<object>().ToList(),
                    // where it happened, and whether the game crashes there all the time
                    ["site"] = site, ["site_times"] = (long)times, ["recent"] = (long)of,
                    ["common"] = site != null && times >= LuaMods.Common,
                    ["added"] = added?.Cast<object>().ToList(),
                };
            }
            return new Dictionary<string, object>
            {
                ["boot_owner"] = owner?.Mod.Id, ["boot_kind"] = owner?.Boot.BootKind, ["running"] = running,
                ["boot_mods"] = boots.Select(b => (object)b.Mod.Id).ToList(),
                ["issues"] = issues.Select(i => (object)new Dictionary<string, object>
                {
                    ["kind"] = i.Kind, ["mods"] = i.Mods.Select(m => (object)m.Id).ToList(), ["detail"] = i.Detail,
                }).ToList(),
                // under each choice of loader ("none": no loader), the mods that would not start
                ["outcomes"] = outcomes.ToDictionary(c => c.Choice?.Id ?? Loaders.None, c => (object)c.Outcomes.Select(o => (object)new Dictionary<string, object>
                {
                    ["why"] = o.Why, ["mods"] = o.Mods.Select(m => (object)m.Id).ToList(), ["over"] = o.Over?.Id,
                }).ToList()),
                ["session"] = session == null ? null : new Dictionary<string, object>
                {
                    ["loader"] = session.Loader, ["when"] = session.When == default(DateTime) ? 0L : Unix(session.When),
                    ["started"] = (long)session.StartedCount, ["total"] = (long)session.Total,
                },
                ["crash"] = crash,
                ["mdl3_native"] = Mdl3NativeState(lib),
            };
        }

        /// <summary>MDL3's native part for the Lua loaders page: the package the deploy uses (its
        /// mod), and whether its part is installed ("installed", or why not: Mdl3Native.Need); null
        /// when no enabled mod is an MDL3 package.</summary>
        static Dictionary<string, object> Mdl3NativeState(Library lib)
        {
            try
            {
                var mod = Loaders.DeployOrder(lib).Concat(lib.Mods.Where(m => m.Enabled && Profiles.InProfile(lib, m)))
                                 .FirstOrDefault(m => Mdl3Native.Find(m.Path) != null);
                if (mod == null) return null;
                var p = Mdl3Native.Find(mod.Path);
                return new Dictionary<string, object>
                {
                    ["mod"] = mod.Id, ["version"] = p.Version, ["native_version"] = p.NativeVersion,
                    ["state"] = Mdl3Native.Need(p, Store.GameDir(required: false)) ?? "installed", ["problem"] = p.Problem,
                };
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        internal static (bool Lua, bool Loader) HasLua(DirectoryInfo folder)
        {
            var patches = folder.EnumerateFiles("*", SearchOption.AllDirectories).Where(f => Deploy.Patch.IsMatch(f.Name)).ToList();
            var sig = string.Join("|", patches.Select(f => f.FullName + ":" + f.Length + ":" + f.LastWriteTimeUtc.Ticks));
            lock (luaKnown)
                if (luaKnown.TryGetValue(folder.FullName, out var known) && known.Sig == sig) return (known.Lua, known.Loader);
            bool lua = false, loader = false;
            foreach (var f in patches)
            {
                try
                {
                    if (!Deploy.Types(f.FullName).Contains(Deploy.LuaType)) continue;
                    lua = true;
                    if (loader || !Deploy.HoldsLua(f.FullName, Deploy.LoaderScripts)) continue;
                    loader = true;
                    break;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
            lock (luaKnown) luaKnown[folder.FullName] = (sig, lua, loader);
            return (lua, loader);
        }

        /// <summary>Every file's size under a folder, from the listing itself (no file is
        /// opened or looked up again).</summary>
        public static long LibraryBytes(DirectoryInfo folder)
        {
            long n = 0;
            foreach (var f in folder.EnumerateFiles()) n += f.Length;
            foreach (var d in folder.EnumerateDirectories())
                if ((d.Attributes & FileAttributes.ReparsePoint) == 0) n += LibraryBytes(d);
            return n;
        }

        static string Or(string a, string b) => string.IsNullOrEmpty(a) ? b : a;

        /// <summary>Everything a window needs to show, in one piece: each mod with its options
        /// and its patch files and what a deploy would do to each, the files a deploy would
        /// delete, the totals (files and bytes), the hard links in the game folder, and the
        /// conflicts.</summary>
        /// <summary>The deploy targets as the window shows them.</summary>
        static Dictionary<string, object> TargetBlock(Library lib, Dictionary<string, object> host)
        {
            var now = Targets.Current(lib);
            var offers = PluginTargets.All(host);
            var d = new Dictionary<string, object>
            {
                ["id"] = now,
                ["offers"] = offers.Select(o => (object)new Dictionary<string, object>
                {
                    ["id"] = o.Id, ["title"] = o.Title, ["found"] = o.Found, ["why"] = o.Why, ["file"] = o.File,
                }).ToList(),
            };
            var inUse = offers.FirstOrDefault(o => o.Id == now);
            if (now != Targets.Official)
            {
                d["offered"] = inUse != null;
                if (inUse != null)
                {
                    d["title"] = inUse.Title;
                    d["found"] = inUse.Found;
                    if (inUse.Loaders != null) d["loaders"] = inUse.Loaders.Cast<object>().ToList();
                    var st = PluginTargets.Status(inUse, host);
                    d["pending"] = Json.Long(st, "pending");
                    d["running"] = Json.Bool(st, "running");
                    d["said"] = Json.Str(st, "said");
                    if (Json.Obj(st, "mods") is Dictionary<string, object> ms) d["mods"] = ms;
                }
            }
            return d;
        }

        public static Dictionary<string, object> Build(Library lib, string game, bool verify = false)
        {
            using (Loaders.Pass()) return BuildNow(lib, game, verify);
        }

        /// <summary>A mod's patch archives, as its chosen options give them; none when it cannot be read.</summary>
        static List<string> PatchArchives(Mod m)
        {
            try
            {
                return Deploy.IncludedFolders(m).Where(Directory.Exists)
                             .SelectMany(f => Deploy.List(f).Where(x => Deploy.Patch.IsMatch(x)).Select(x => Paths.Join(f, x))).ToList();
            }
            catch (Exception e) when (e is ModError || e is IOException || e is UnauthorizedAccessException) { return new List<string>(); }
        }

        /// <summary>The option (and sub-option, else -1) of a mod whose folder holds an archive;
        /// null when it is in none (a mod without options).</summary>
        static (int Option, int Sub)? OptionAt(Mod mod, string archive)
        {
            if (mod == null) return null;
            Manifest man;
            try { man = Manifest.Of(mod); }
            catch (ModError) { return null; }
            if (man == null) return null;
            var dir = Paths.Norm(Path.GetDirectoryName(archive));
            var root = Deploy.BaseOf(mod) ?? mod.Path;          // a protected mod's archives are in its stage folder
            bool Holds(List<string> include) => include.Any(inc => string.Equals(Paths.Norm(Paths.Join(root, inc)), dir, StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < man.Options.Count; i++)
            {
                for (int j = 0; j < man.Options[i].SubOptions.Count; j++)
                    if (Holds(man.Options[i].SubOptions[j].Include)) return (i, j);
                if (Holds(man.Options[i].Include)) return (i, -1);
            }
            return null;
        }

        static Dictionary<string, object> BuildNow(Library lib, string game, bool verify)
        {
            var errors = new Dictionary<string, string>();
            var d = game != null ? Deploy.Compute(lib, game, verify, errors) : null;
            var check = Deploy.Check(lib, game, d);
            var data = game != null ? Paths.Join(game, "data") : null;
            var action = new Dictionary<string, (string What, string From)>();
            if (d != null)
            {
                foreach (var w in d.Keep) action[w.Name] = ("keep", null);
                foreach (var (a, b) in d.Moves) action[b] = ("move", a);
                foreach (var w in d.Writes) action[w.Name] = ("write", null);
            }
            var files = new Dictionary<string, List<Dictionary<string, object>>>();
            foreach (var w in d?.All ?? new List<Wanted>())
            {
                if (!Deploy.Patch.IsMatch(w.Name)) continue;
                if (!action.TryGetValue(w.Name, out var act)) act = ("write", null);
                var companions = Deploy.Companions.Where(c => File.Exists(w.Src + c)).ToList();
                bool linked = act.What == "keep" && Native.SameFile(Paths.Join(data, w.Name), w.Src) == true;
                if (!files.TryGetValue(w.Mod, out var mine)) files[w.Mod] = mine = new List<Dictionary<string, object>>();
                mine.Add(new Dictionary<string, object>
                {
                    ["name"] = w.Name, ["src"] = w.Src, ["action"] = act.What, ["from"] = act.From, ["companions"] = (long)companions.Count,
                    ["bytes"] = Deploy.SizeOrZero(w.Src) + companions.Sum(c => Deploy.SizeOrZero(w.Src + c)), ["linked"] = linked,
                });
            }
            var clashes = new List<object>();
            var allClashes = new List<object>();
            // the same mods are one entry, and the resources they ship identically another:
            // those are shared, not fought over; winner: whose copy a deploy gives
            // which option of a mod brings a conflict: by the archives it comes from (from: an
            // archive's mod), each mod's options and sub-options whose folder holds one
            // every resource of a set, grouped by what it is: its type and its name, else the game
            // items whose archives hold it, with how many; the ones with no name by type (for example,
            // the same "护甲：O-3 Free Spirit" was listed eight times, then "8 more")
            List<object> Groups(List<Deploy.Clash> all)
            {
                var groups = new Dictionary<string, (string Type, string Name, List<(string Category, string Name)> Of, List<string> Ids)>();
                var order = new List<string>();
                foreach (var c in all)
                {
                    var type = ResourceNames.Type(c.Type);
                    var name = ResourceNames.Name(c.Id);
                    var of = GameArchives.Of(c.Id, game);
                    var key = type + "\u001f" + name + "\u001f" + string.Join("\u001e", of.Select(a => a.Category + "\u001d" + a.Name));
                    if (!groups.TryGetValue(key, out var g)) { groups[key] = g = (type, name, of, new List<string>()); order.Add(key); }
                    g.Ids.Add(c.Id.ToString("x16"));
                }
                return order.Select(k => groups[k])
                    .OrderBy(g => g.Name == null && g.Of.Count == 0 ? 1 : 0).ThenByDescending(g => g.Ids.Count)
                    .Select(g => (object)new Dictionary<string, object>
                    {
                        ["type"] = g.Type, ["name"] = g.Name, ["count"] = (long)g.Ids.Count,
                        ["archives"] = g.Of.Select(a => (object)new Dictionary<string, object> { ["category"] = a.Category, ["name"] = a.Name }).ToList(),
                        ["ids"] = g.Ids.Take(3).Cast<object>().ToList(),
                    }).ToList();
            }

            // now: for a set of every option's files (the conflicts view), whether it conflicts with
            // the options chosen and the mods on ("conflict", or why not: "options", "one_on",
            // "none_on"), and whose copy a deploy gives
            // itemOf (the conflicts view): a resource's game item, and the sets are by item, every
            // mod that replaces any of its resources in one (for example, "护甲：O-3 Free
            // Spirit" was a set of six mods for 10 resources and another of four for 6); rank: the
            // deploy order the mods of an item are listed in. A resource of no item: by its mods
            void Sets(List<Deploy.Clash> found, List<object> into, Func<List<string>, string> winner, Dictionary<string, string> from = null,
                      Func<List<string>, List<Deploy.Clash>, (string State, string Winner)> now = null,
                      Func<Deploy.Clash, string> itemOf = null, Dictionary<string, int> rank = null, Action<int, int> progress = null)
            {
                var pairs = new List<(List<string> Mods, bool Same, bool Boot, long Count, List<Deploy.Clash> Some, List<Deploy.Clash> All)>();
                var at = new Dictionary<string, int>();
                foreach (var c in found)
                {
                    bool boot = c.Type == Deploy.LuaType && c.Id == LuaMods.BootId;
                    var item = c.Same || boot ? null : itemOf?.Invoke(c);
                    var key = item != null ? "item\u001f" + item : (c.Same ? "s" : "-") + (boot ? "b" : "-") + string.Join("\u001f", c.Mods);
                    if (!at.TryGetValue(key, out var i))
                    {
                        at[key] = pairs.Count;
                        pairs.Add((new List<string>(c.Mods), c.Same, boot, 1, new List<Deploy.Clash> { c }, new List<Deploy.Clash> { c }));
                    }
                    else
                    {
                        var p = pairs[i];
                        if (p.Some.Count < Shown) p.Some.Add(c);
                        p.All.Add(c);
                        var mods = item == null || c.Mods.All(p.Mods.Contains) ? p.Mods
                                 : p.Mods.Union(c.Mods).OrderBy(m => rank != null && rank.TryGetValue(m, out var r) ? r : int.MaxValue).ToList();
                        pairs[i] = (mods, p.Same, p.Boot, p.Count + 1, p.Some, p.All);
                    }
                }
                // which resources they are: the first ones of each pair,
                // with the type and, when HD2SDK's list is installed, the name; and whose copy the
                // game has now ("deployed"), which a choice changes only at the next deploy
                var deployedFiles = Json.Obj(Store.Load("deployed.json"), "files");
                int k = 0;
                foreach (var p in pairs.OrderByDescending(p => p.Count))      // stable, as Python's sorted
                {
                    progress?.Invoke(++k, pairs.Count);
                    into.Add(new Dictionary<string, object>
                    {
                        ["mods"] = p.Mods.Cast<object>().ToList(), ["count"] = p.Count,
                        ["winner"] = now != null ? now(p.Mods, p.All).Winner : winner(p.Mods),
                        ["now"] = now?.Invoke(p.Mods, p.All).State,
                        ["deployed"] = Deploy.DeployedWinner(p.Some[0], deployedFiles),
                        ["same"] = p.Same,
                        ["from"] = from == null ? new List<object>() : p.Some.SelectMany(c => c.Sources).Distinct()
                            .Select(src => from.TryGetValue(src, out var mod) ? (mod, OptionAt(lib.Mods.FirstOrDefault(x => x.Name == mod), src)) : ((string)null, ((int, int)?)null))
                            .Where(x => x.Item2 != null).Distinct()
                            .Select(x => (object)new Dictionary<string, object> { ["mod"] = x.Item1, ["option"] = (long)x.Item2.Value.Item1, ["sub"] = (long)x.Item2.Value.Item2 })
                            .ToList(),
                        ["groups"] = Groups(p.All),
                        ["resources"] = p.Some.Select(c => (object)new Dictionary<string, object>
                        {
                            ["type"] = ResourceNames.Type(c.Type), ["id"] = c.Id.ToString("x16"), ["name"] = ResourceNames.Name(c.Id),
                            // the game item it belongs to, by the game archive that holds it (GameArchives)
                            ["archives"] = GameArchives.Of(c.Id, game).Select(a => (object)new Dictionary<string, object> { ["category"] = a.Category, ["name"] = a.Name }).ToList(),
                        }).ToList(),
                    });
                }
            }
            if (d != null)
            {
                Sets(Deploy.Clashes(d.All), clashes, ms => ms[ms.Count - 1]);
                // every mod in a conflict, on or off (the conflicts view): the last one a deploy takes wins
                var on = new HashSet<string>(d.All.Select(w => w.Mod));
                // every option's files, chosen or not: what conflicts now and what could
                var everything = Deploy.PlanEvery(lib, (i, n) => Progress?.Invoke(0, i, n));
                var archiveOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var w in everything) archiveOf[w.Src] = w.Mod;
                // who gives each resource now: the mods on, with their chosen options, in deploy order
                var givenNow = new Dictionary<(ulong, ulong), List<string>>();
                foreach (var c in Deploy.Clashes(d.All).Where(c => !c.Same)) givenNow[(c.Type, c.Id)] = c.Mods;
                var onCount = new HashSet<string>(d.All.Select(w => w.Mod));
                // whose version: of an item's resources the mods replace differently, the one
                // whose copy most of them take
                (string, string) Now(List<string> mods, List<Deploy.Clash> all)
                {
                    var wins = new Dictionary<string, int>();
                    foreach (var c in all)
                        if (!c.Same && givenNow.TryGetValue((c.Type, c.Id), out var who) && who.Count(mods.Contains) > 1)
                        {
                            var w = who.Last(mods.Contains);
                            wins[w] = wins.TryGetValue(w, out var n) ? n + 1 : 1;
                        }
                    if (wins.Count > 0) return ("conflict", wins.OrderByDescending(kv => kv.Value).First().Key);
                    int onHere = mods.Count(onCount.Contains);
                    return (onHere > 1 ? "options" : onHere == 1 ? "one_on" : "none_on", null);
                }
                // an item: the game archives that hold a resource, joined with every archive that
                // shares a resource with them (one body model in two armour sets is one card)
                var found = Deploy.Clashes(everything, (i, n) => Progress?.Invoke(1, i, n));
                var parent = new Dictionary<string, string>();
                string Root(string x)
                {
                    if (!parent.ContainsKey(x)) parent[x] = x;
                    while (parent[x] != x) x = parent[x] = parent[parent[x]];
                    return x;
                }
                // by category and name: an armour and the helmet of its name are two items
                // (they are separate things, not to be put together)
                string Arch((string Category, string Name) a) => a.Category + "\u001d" + a.Name;
                foreach (var c in found.Where(c => !c.Same))
                {
                    var of = GameArchives.Of(c.Id, game);
                    for (int k = 1; k < of.Count; k++) parent[Root(Arch(of[k]))] = Root(Arch(of[0]));
                }
                string ItemOf(Deploy.Clash c)
                {
                    var of = GameArchives.Of(c.Id, game);
                    return of.Count == 0 ? null : Root(Arch(of[0]));
                }
                var rank = new Dictionary<string, int>();
                foreach (var w in everything) if (!rank.ContainsKey(w.Mod)) rank[w.Mod] = rank.Count;
                Sets(found, allClashes, ms => ms.LastOrDefault(on.Contains), archiveOf, Now, ItemOf, rank, (i, n) => Progress?.Invoke(2, i, n));
            }
            Dictionary<string, object> summary = null;
            if (d != null)
            {
                long Sz(IEnumerable<Wanted> items) => items.Sum(w => Deploy.SizeOrZero(w.Src));
                var byName = new Dictionary<string, Wanted>();
                foreach (var w in d.All) byName[w.Name] = w;
                summary = new Dictionary<string, object>
                {
                    ["kept"] = (long)d.Kept, ["moved"] = (long)d.Moves.Count, ["written"] = (long)d.Writes.Count,
                    ["deleted"] = (long)d.Deleted, ["files"] = (long)d.All.Count,
                    ["kept_bytes"] = Sz(d.Keep), ["moved_bytes"] = Sz(d.Moves.Select(m => byName[m.To])),
                    ["written_bytes"] = Sz(d.Writes),
                    ["copied_bytes"] = Sz(d.Writes.Where(w => !Deploy.SameDrive(w.Src, data))),
                    ["deleted_bytes"] = d.Deletes.Concat(d.Replaced).Sum(f => Deploy.SizeOrZero(Paths.Join(data, f))),
                };
            }
            long lf = 0, lb = 0, cf = 0, cb = 0;
            if (data != null && Directory.Exists(data))
                foreach (var f in Deploy.List(data))
                {
                    if (!Deploy.Managed.IsMatch(f)) continue;
                    var p = Paths.Join(data, f);
                    long size = Deploy.SizeOrZero(p);
                    if (Native.Links(p) > 1) { lf++; lb += size; }
                    else { cf++; cb += size; }
                }
            var links = new Dictionary<string, object> { ["files"] = lf, ["bytes"] = lb, ["copies"] = cf, ["copy_bytes"] = cb };
            var record = Store.Load("deployed.json");
            // a deploy made before the library was kept with it (undo-changes): while
            // nothing is left to deploy, the library is what the game has, and is kept as that
            // deploy's (else the button never came, the last deploy being older)
            if (d != null && Json.Obj(record, "library") == null && Json.Obj(record, "files") != null
                && d.Writes.Count == 0 && d.Moves.Count == 0 && d.Deletes.Count == 0 && d.Replaced.Count == 0)
            {
                record["library"] = lib.Snapshot();
                record["names"] = lib.Mods.ToDictionary(m => m.Id, m => (object)m.Name);
                try { Store.Save("deployed.json", record); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
            var mods = new List<object>();
            int index = 0;
            var pluginHost = PluginHost.Make();             // what the plugins say of each mod (PluginFiles.Notes), in the manager's language
            // every resource a deploy gives the game, with the mods and archives it comes from:
            // what each option of a mod would conflict with, chosen or not
            // (a conflict often comes from an option, and another option avoids it)
            var given = new Dictionary<(ulong, ulong), List<(string Mod, string Src)>>();
            foreach (var w in d?.All ?? new List<Wanted>())
            {
                if (!Deploy.Patch.IsMatch(w.Name)) continue;
                List<(ulong, ulong)> keys;
                try { keys = Deploy.Resources(w.Src); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { continue; }
                foreach (var k in keys.Distinct())
                {
                    if (!given.TryGetValue(k, out var who)) given[k] = who = new List<(string, string)>();
                    who.Add((w.Mod, w.Src));
                }
            }
            // the enabled mods, other than this one, whose files replace a resource of these folders with other bytes
            List<object> Clashing(Mod self, IEnumerable<string> includes)
            {
                var hit = new List<object>();
                if (given.Count == 0) return hit;
                var root = Deploy.BaseOf(self);
                if (root == null) return hit;
                foreach (var folder in includes.Select(x => Paths.Join(root, x)).Where(Directory.Exists))
                    foreach (var f in Deploy.List(folder).Where(x => Deploy.Patch.IsMatch(x)))
                    {
                        var src = Paths.Join(folder, f);
                        List<(ulong, ulong)> keys;
                        try { keys = Deploy.Resources(src); }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { continue; }
                        foreach (var k in keys.Distinct())
                        {
                            if (!given.TryGetValue(k, out var who)) continue;
                            foreach (var (mod, other) in who)
                                if (mod != self.Name && !hit.Contains(mod) && !Deploy.SameBytes(k, src, other)) hit.Add(mod);
                        }
                    }
                return hit;
            }
            foreach (var m in lib.Mods)
            {
                index++;
                Progress?.Invoke(3, index, lib.Mods.Count);
                bool exists = Directory.Exists(m.Path);
                Manifest manifest = null;
                if (exists)
                {
                    try { manifest = Manifest.Of(m); }
                    catch (ModError e) { if (!errors.ContainsKey(m.Name)) errors[m.Name] = e.Message; }
                }
                var options = new List<object>();
                if (manifest != null)
                {
                    var chosen = Manifest.Merged(manifest, m.Options);
                    var root = (exists ? Deploy.BaseOf(m) : null) ?? m.Path;     // a protected mod's files: its stage folder
                    for (int i = 0; i < manifest.Options.Count; i++)
                    {
                        var o = manifest.Options[i];
                        var c = chosen[i];
                        var (n, b) = FolderStats(o.Include.Select(x => Paths.Join(root, x)));
                        var subs = new List<object>();
                        for (int j = 0; j < o.SubOptions.Count && j < c.Subs.Count; j++)
                        {
                            var s = o.SubOptions[j];
                            var (sn, sb) = FolderStats(s.Include.Select(y => Paths.Join(root, y)));
                            subs.Add(new Dictionary<string, object>
                            {
                                ["name"] = c.Subs[j].Name, ["description"] = s.Description, ["enabled"] = c.Subs[j].Enabled,
                                ["files"] = sn, ["bytes"] = sb, ["icon"] = Picture(m.Path, Or(s.IconPath, s.Image), s.Include),
                                ["clashes"] = Clashing(m, s.Include),
                            });
                        }
                        options.Add(new Dictionary<string, object>
                        {
                            ["name"] = c.Name, ["description"] = o.Description, ["enabled"] = c.Enabled,
                            ["files"] = n, ["bytes"] = b, ["subs"] = subs, ["clashes"] = Clashing(m, o.Include),
                            ["icon"] = o.Include.Count > 0 ? Picture(m.Path, Or(o.IconPath, o.Image), o.Include) : null,
                        });
                    }
                }
                files.TryGetValue(m.Name, out var own);
                own = own ?? new List<Dictionary<string, object>>();
                errors.TryGetValue(m.Name, out var error);
                // a protected mod's own folder holds only ciphertext: its scripts are read where its
                // plugin decrypted them, once it has (for example, the sealed HUD lost LUA)
                var scripts = exists ? HasLua(new DirectoryInfo(Protected.Of(m) is Protected.Source ps && ps.Ready ? ps.Folder : m.Path)) : (Lua: false, Loader: false);
                var loaderKind = exists ? Loaders.KindOf(m) : null;
                // what the added plugins say of it, and the official plugins it needs that are not
                // added; a protected mod left out of the game, and why (Protected.Note). "Needs the
                // license plugin" is said once: the protected mod's own words, not again as the
                // official plugin its hd2_license.json asks for
                var pn = exists ? Protected.Note(lib, m) : null;
                var plugNotes = exists ? PluginFiles.Notes(m.Path, pluginHost) : new List<Dictionary<string, object>>();
                if (pn != null && Json.Str(pn, "key") == "protected_no_plugin")
                {
                    var license = PluginFiles.WantedBy(Protected.LicenseFile);
                    plugNotes = plugNotes.Where(n => !(Json.Str(n, "key") == "needs_plugin" && string.Equals(Json.Str(n, "plugin"), license, StringComparison.OrdinalIgnoreCase))).ToList();
                }
                mods.Add(new Dictionary<string, object>
                {
                    ["index"] = (long)index, ["id"] = m.Id, ["name"] = m.Name, ["real_name"] = m.RealName, ["enabled"] = m.Enabled, ["path"] = m.Path,
                    ["for"] = m.For, ["for_declared"] = m.ForDeclared, ["pair"] = m.Pair,
                    ["in_profile"] = Profiles.InProfile(lib, m),
                    ["source"] = m.Source, ["exists"] = exists, ["manifest"] = manifest != null,
                    ["description"] = Or(manifest?.Description, m.Description) ?? "", ["options"] = options,
                    ["icon"] = (exists ? Picture(m.Path, manifest?.IconPath, null) : null) ?? Site.PictureOf(m.Id),
                    ["same_drive"] = data != null && exists && Deploy.SameDrive(m.Path, data),
                    ["files"] = own.Cast<object>().ToList(), ["deploy_bytes"] = own.Sum(f => (long)f["bytes"]),
                    ["library_bytes"] = exists ? LibraryBytes(new DirectoryInfo(m.Path)) : 0L,
                    ["lua"] = scripts.Lua, ["loader"] = loaderKind != null, ["loader_kind"] = loaderKind,
                    ["nexus_mod"] = m.Nexus?.Mod ?? 0L, ["nexus_page"] = m.Nexus != null ? Nexus.Page(m.Nexus) : null,
                    ["channel"] = Origins.Of(m).Channel, ["page"] = Origins.Of(m).Page, ["version"] = m.Nexus?.Version ?? m.GitHub?.Tag,
                    ["shown_version"] = Origins.VersionOf(m).Version, ["version_from"] = Origins.VersionOf(m).From,
                    ["site_author"] = m.Site?.Author, ["site_summary"] = m.Site?.Summary, ["site_version"] = m.Site?.Version,
                    ["tags"] = m.Tags.Cast<object>().ToList(), ["group"] = m.Group,
                    // what it holds, as the added plugins name it (C, DLL, STATS for HellForge's kinds)
                    ["plugin_tags"] = (exists ? PluginFiles.Tags(m.Path, pluginHost) : new List<Dictionary<string, object>>()).Cast<object>().ToList(),
                    ["notes"] = AlteredNotes(check, m.Name).Concat(pn != null ? new[] { pn } : new Dictionary<string, object>[0])
                        .Concat(plugNotes).Cast<object>().ToList(),
                    // large asset protection: "deploy" or "session" for a protected mod, else null
                    ["protected"] = exists ? Protected.ModeOf(m.Path) : null,
                    // the version kept for a rollback (Versions), and the newest one skipped
                    ["previous"] = m.Previous == null ? null : new Dictionary<string, object>
                    {
                        ["version"] = m.Previous.Version, ["kept"] = m.Previous.Kept, ["path"] = m.Previous.Path,
                        ["exists"] = Directory.Exists(m.Previous.Path),
                        ["bytes"] = Directory.Exists(m.Previous.Path) ? LibraryBytes(new DirectoryInfo(m.Previous.Path)) : 0L,
                    },
                    ["skip"] = m.Skip,
                    ["off_with"] = m.OffWith,
                    ["auto_tags"] = (manifest?.Tags ?? new List<string>()).Cast<object>().ToList(),
                    // what it replaces, by game item ("Armor", "SR-24 Street Scout"), most resources first
                    ["replaces"] = (exists ? GameArchives.Replaces(PatchArchives(m), game) : new List<(string, string)>())
                        .Select(r => (object)new Dictionary<string, object> { ["category"] = r.Item1, ["name"] = r.Item2 }).ToList(),
                    ["error"] = error,
                });
            }
            Deploy.SaveHashes();
            var deletes = d != null ? d.Deletes.Concat(d.Replaced).ToList() : new List<string>();
            deletes.Sort(string.CompareOrdinal);
            var luaCheck = LuaBlock(lib, mods);
            // A coordinated start-up slot is still described, but is not an unresolved
            // resource conflict. Keep it separate from real conflicts between these mods.
            if (luaCheck != null && !Json.Bool(luaCheck, "pending"))
            {
                var owner = Json.Str(luaCheck, "boot_owner");
                var entries = mods.OfType<Dictionary<string, object>>().ToList();
                foreach (var c in clashes.Concat(allClashes).OfType<Dictionary<string, object>>())
                {
                    var resources = Json.List(c, "resources").OfType<Dictionary<string, object>>().ToList();
                    if (resources.Count != 1 || Json.Str(resources[0], "type") != "lua" ||
                        Json.Str(resources[0], "id") != LuaMods.BootId.ToString("x16")) continue;
                    var names = Json.List(c, "mods").OfType<string>().ToList();
                    bool coordinated = owner != null && names.Count > 1 && names.All(name =>
                    {
                        var m = entries.FirstOrDefault(x => Json.Str(x, "name") == name);
                        if (m == null) return false;
                        if (Json.Str(m, "id") == owner) return true;
                        var info = Json.Obj(m, "lua_info");
                        return info != null && (Json.Bool(info, "chef_runs") || Json.Bool(info, "guest") || Json.Bool(info, "helper"));
                    });
                    if (coordinated) c["managed_boot"] = true;
                }
            }
            return new Dictionary<string, object>
            {
                ["tool"] = "hd2-mod-cli", ["version"] = Version, ["game_dir"] = game, ["home"] = Store.Home, ["mods_dir"] = Store.ModsDir(),
                ["summary"] = summary, ["links"] = links, ["saved_bytes"] = Json.Long(record, "saved_bytes"),
                // the library differs from how the last deploy took it, and can go back (undo-changes)
                ["can_undo"] = Json.Obj(record, "library") is Dictionary<string, object> snap && !lib.Matches(snap)
                               && (lib.ProfilesOn ? Json.Str(snap, "profile") == lib.Active : Json.Str(snap, "profile") == null),
                ["deploys"] = Json.Long(record, "deploys"), ["deletes"] = deletes.Cast<object>().ToList(),
                ["mods"] = mods, ["conflicts"] = clashes, ["all_conflicts"] = allClashes, ["resource_names"] = ResourceNames.HaveNames, ["tags"] = lib.Tags.Cast<object>().ToList(), ["tags_ordered"] = lib.TagsOrdered,
                // the player's groups (Groups): shown only, in the order they were made
                ["groups"] = lib.Groups.Select(g => (object)new Dictionary<string, object> { ["id"] = g.Id, ["name"] = g.Name, ["parent"] = g.Parent }).ToList(),
                ["lua_check"] = luaCheck,
                // profiles: whether they are on, the one in use, all of them (Profiles)
                ["profiles_on"] = lib.ProfilesOn, ["profile"] = lib.ProfilesOn ? lib.Active : null,
                // the loader in effect, chosen for every profile alike (Loaders); null: none
                ["loader_choice"] = Loaders.Chosen(lib)?.Id,
                // the loaders going to the game beside it: MDL3 as its guest, Chef Shared Loader
                // helping with the mods made for Chef only
                ["loader_helpers"] = Loaders.Helpers(lib).Select(m => (object)m.Id).ToList(),
                ["profiles"] = lib.Profiles.Select(p => (object)p.Name).ToList(),
                ["deploying"] = Deploying(),
                // a session for the session-mode protected mods is open (Session), and whether its
                // files are still in the game
                ["session"] = Session.IsOpen(), ["session_files"] = Session.FilesDeployed(),
                ["check"] = CheckBlock(check),
                // where the library deploys (Targets): the one in use, the ones plugins offer, and
                // for a plugin's target what its plugin says (pending: changes a deploy would make)
                ["target"] = TargetBlock(lib, pluginHost),
                // whether mods with a script keep the version they had (Versions)
                ["keep_previous"] = Versions.KeepOn(),
                // with the mod each holds: an older version of a library mod ("of"), or a mod taken
                // out of the library, which the window offers to add back
                ["leftovers"] = Ops.Leftovers(lib, null).Select(d =>
                {
                    var (title, of) = Ops.LeftoverOf(d, lib);
                    return (object)new Dictionary<string, object>
                    {
                        ["path"] = d, ["name"] = System.IO.Path.GetFileName(d), ["bytes"] = LibraryBytes(new DirectoryInfo(d)),
                        ["title"] = title, ["of"] = of,
                    };
                }).ToList(),
            };
        }
    }
}
