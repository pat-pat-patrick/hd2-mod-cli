using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Hd2Mod
{
    /// <summary>A member mod's own zip, from its author's site, through the plugin that holds the
    /// member's sign-in (the Member licenses plugin 1.16.0 and later: Packages and PackageFetch).
    /// So a member's mods of that author that the library has, free or paid, are updated here as
    /// any other mod is. Update only: a mod not installed is never downloaded here, and install
    /// lists and their dependency checks are unchanged. Nothing here when no added plugin offers
    /// packages, or the member is not signed in: updated by hand, as before.</summary>
    public static class MemberPackages
    {
        /// <summary>The channel an update check names (UpdateInfo.Channel).</summary>
        public const string Channel = "Members";

        /// <summary>The added plugin that offers packages, or null.</summary>
        static Type Offerer() =>
            PluginFiles.All().Where(p => p.Type != null).Select(p => p.Type)
                .FirstOrDefault(t => t.GetMethod("Packages") != null && t.GetMethod("PackageFetch") != null);

        /// <summary>Set by tests: the packages, and the download, in the plugin's place.</summary>
        public static Func<List<Dictionary<string, object>>> TestList;
        public static Func<string, string, Action<long, long>, string> TestFetch;

        /// <summary>Whether an added plugin can download member packages (no request is made).</summary>
        public static bool Offered() => TestList != null || Offerer() != null;

        /// <summary>The packages the member signed in here may download, by manifest Guid (lower
        /// case), each {guid, name, version, file, size, issuer}. Asks the author's site (the plugin
        /// keeps an answer for a few minutes). Empty when no plugin offers them or the member is not
        /// signed in. Blocks: never on the window's thread.</summary>
        public static Dictionary<string, Dictionary<string, object>> List()
        {
            var by = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            List<Dictionary<string, object>> list = null;
            if (TestList != null) list = TestList();
            else if (Offerer() is Type t)
                try { list = PluginFiles.Call(t, "Packages", PluginHost.Make()) as List<Dictionary<string, object>>; }
                catch (Exception e) { ManagerLog.Warn("member packages: " + e.Message); }
            foreach (var p in list ?? new List<Dictionary<string, object>>())
                if (Json.Str(p, "guid") is string g && Json.Str(p, "version") != null && !by.ContainsKey(g)) by[g] = p;
            return by;
        }

        /// <summary>A mod of the library the author's site may update: any of the official game,
        /// free or paid, update only, whichever site it came from; the site lists only the author's published mods. Not a build
        /// for a plugin's target only (HellForge): those share the official build's Guid, and the
        /// site's zips are the official game's.</summary>
        public static bool MayUpdate(Mod m) =>
            !string.IsNullOrEmpty(m.Path) && (m.For == null || string.Equals(m.For, "official", StringComparison.OrdinalIgnoreCase));

        /// <summary>Whether the site lists this mod (its manifest Guid) for this member.</summary>
        public static bool Has(Mod m, Dictionary<string, Dictionary<string, object>> list)
        {
            try { return Manifest.Read(m.Path)?.Guid is string g && list.ContainsKey(g); }
            catch (Exception e) when (e is ModError || e is IOException || e is UnauthorizedAccessException || e is FormatException) { return false; }
        }

        /// <summary>A member mod's update check: the newest version its author's site hands this
        /// member against the version the mod's name or folder says. "no_source" when the site lists
        /// none of this mod for this member (not signed in, or another author's).</summary>
        public static void Check(Mod m, UpdateInfo u, Dictionary<string, Dictionary<string, object>> list)
        {
            var guid = Manifest.Read(m.Path)?.Guid;
            if (guid == null || !list.TryGetValue(guid, out var p)) { u.Status = "no_source"; return; }
            u.Channel = Channel;
            u.Latest = Json.Str(p, "version");
            u.LatestAsset = Json.Str(p, "file");
            u.Download = guid;
            var mine = Origins.VersionOf(m).Version;
            u.Current = mine;
            if (mine == null) u.Status = "unknown";
            else u.Status = Recipes.CompareVersion(mine.TrimStart('v', 'V'), u.Latest) < 0 ? "update" : "current";
            if (u.Status == "current") { u.Latest = null; u.Download = null; }
        }

        /// <summary>The newest zip of the mod of this manifest Guid, downloaded into folder by the
        /// plugin, its SHA-256 checked there. Its path. A refusal (not signed in, not a member, the
        /// download cut off) is a ModError "member_refused" with the plugin's words.</summary>
        public static string Fetch(string guid, string folder, Action<long, long> progress)
        {
            Directory.CreateDirectory(folder);
            if (TestFetch != null) return TestFetch(guid, folder, progress);
            var t = Offerer() ?? throw new ModError("no plugin downloads member mods: add the Member licenses plugin", "member_no_plugin");
            try { return PluginFiles.Call(t, "PackageFetch", guid, folder, progress, PluginHost.Make()) as string ?? throw new ModError("the plugin gave no file", "member_refused"); }
            catch (InvalidOperationException e) { throw new ModError(e.Message, "member_refused"); }
        }

        /// <summary>A downloaded member package put in the place of the library's mod (replace: its
        /// place in the order, on/off and options kept). What replace said.</summary>
        public static string Put(string modId, string file)
        {
            var said = new StringWriter();
            int code = Commands.Run(new[] { "replace", modId, file }, said, said, out var refused);
            if (refused != null) throw refused;
            if (code != 0) throw new ModError(said.ToString().Trim(), "replace_failed", file);
            return said.ToString().Trim();
        }

        /// <summary>A member mod updated: its newest package downloaded and put in its place; the
        /// download is not kept. What replace said.</summary>
        public static string Apply(string modId, string guid, Action<long, long> progress = null)
        {
            var file = Fetch(guid, Store.ModsDir(), progress);
            try { return Put(modId, file); }
            finally { try { File.Delete(file); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }
        }
    }
}
