using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Hd2Mod
{
    /// <summary>One Lua script in a mod's patch archives.</summary>
    public class LuaScript
    {
        public ulong Id;
        /// <summary>"-- HD2-Addon: mods/a/b" (or -Boot, -Options, -Lang): the kind and the name.</summary>
        public string Header, Name;
        /// <summary>Whether Boot Mod Loader can find it: its pattern is stricter than Chef's.</summary>
        public bool BmlName;
        /// <summary>"-- HD2-Requires: chef-shared-loader" among its first lines.</summary>
        public bool ChefOnly;
        /// <summary>Compiled code rather than text; LuaJIT's cannot run on the game's Lua.</summary>
        public bool Bytecode, LuaJitBytecode;
        /// <summary>Where it does not compile on Lua 5.1, else null.</summary>
        public (int Line, string Message)? Error;
        /// <summary>What the error is, in words a player can follow: "luajit_number" (0x...ULL),
        /// "goto" (goto and labels), "new_operator" (//, &amp;, |, ~, &lt;&lt;, &gt;&gt;), "bom", "locals",
        /// "upvalues", else "syntax".</summary>
        public string ErrorKind;
        /// <summary>LuaJIT libraries it uses without a fallback: "ffi", "bit", "jit".</summary>
        public List<string> Jit = new List<string>();
        /// <summary>For the script "boot": whose it is ("bml", "chef_stub", "chef", "bsl", "mdl3", "uml", "other") and its version.</summary>
        public string BootKind, BootVersion;
        /// <summary>Whether it wraps the old menus' register calls (a translation pack does).</summary>
        public bool WrapsMenus;
        /// <summary>Takes Chef Shared Loader's interface as its own argument (local chef = ...)
        /// and uses it without testing for it: under any other loader the first chef.x fails
        /// (NarrowHUD 1.0.5 under Boot Mod Loader: "attempt to index local 'chef' (a
        /// nil value)").</summary>
        public bool ChefApi;
        /// <summary>Reads the global MDL3 or HD2Data (HD2 Data Hub, which ships with MDL3 and runs on
        /// it): MDL3's audio and data, which no other loader gives (SHH).</summary>
        public bool Mdl3Api;
        /// <summary>For a loader's boot or Chef's core: the feature markers its code carries (LoaderCaps.Markers).</summary>
        public List<string> Marks = new List<string>();
        /// <summary>The resource's size in its archive's row (the text and 8 bytes before it).</summary>
        public long Size;
        /// <summary>The settings window's lists it writes, by name (LuaMods.SettingsNames).</summary>
        public List<string> Settings = new List<string>();

        /// <summary>The same script as another loader's boot (what was read stays as it is).</summary>
        internal LuaScript AsBoot(string kind, string version)
        {
            var s = (LuaScript)MemberwiseClone();
            s.BootKind = kind;
            s.BootVersion = version;
            return s;
        }
    }

    /// <summary>What a mod's Lua is: its scripts, what it needs, what stops it.</summary>
    public class ModLua
    {
        public Mod Mod;
        public List<LuaScript> Scripts = new List<LuaScript>();
        /// <summary>A loader itself: "bml", "chef", "bsl", "mdl3", "uml"; null otherwise.</summary>
        public string Loader;
        /// <summary>"any" (Boot Mod Loader or Chef Shared Loader), "chef" (Chef Shared Loader
        /// only), null (no mod script).</summary>
        public string Needs;
        /// <summary>For Needs "chef": "declared" (HD2-Requires or HD2-Boot) or "name" (a name Boot
        /// Mod Loader's pattern does not take).</summary>
        public string NeedsWhy;
        public LuaScript Boot => Scripts.FirstOrDefault(s => s.Id == LuaMods.BootId);
        /// <summary>The loader's version, from its boot or Chef's core.</summary>
        public string LoaderVersion => Scripts.Select(s => s.BootVersion).FirstOrDefault(v => v != null) ?? ManifestVersion;
        /// <summary>A loader's version from its own manifest (Bingus Shared Loader: display_version).</summary>
        public string ManifestVersion;
        public IEnumerable<string> Addons => Scripts.Where(s => s.Name != null && (s.Header == "Addon" || s.Header == "Boot")).Select(s => s.Name).Distinct();
        /// <summary>A loader's capabilities (LoaderCaps), by its kind, version and code; none for a mod.</summary>
        public List<string> Caps => Loader == null ? new List<string>() : LoaderCaps.Of(Loader, LoaderVersion, Scripts.SelectMany(s => s.Marks).Distinct());
        /// <summary>A mod, not a loader, that reads MDL3 or HD2Data (LuaScript.Mdl3Api).</summary>
        public bool UsesMdl3 => Loader == null && Scripts.Any(s => s.Mdl3Api);
        /// <summary>The settings window's lists its scripts write (HD2 Mod Setting GUI's &lt;name&gt;_options.json).</summary>
        public IEnumerable<string> Settings => Scripts.SelectMany(s => s.Settings).Distinct();
        /// <summary>Its scripts Chef Shared Loader would start that are too big for it (ChefMaxLua).</summary>
        public IEnumerable<LuaScript> TooBigForChef => Scripts.Where(s => s.Size > LuaMods.ChefMaxLua && (s.Header == "Addon" || s.Header == "Boot"));
        /// <summary>The game in use runs LuaJIT (a deploy target whose game is older than the
        /// official game's 2026-10-20 update, such as HellForge's). Set by LuaMods.Of.</summary>
        public bool OnLuaJit;
        /// <summary>The scripts the game's Lua cannot run: on the official game's Lua 5.1 code that
        /// does not compile, LuaJIT bytecode and LuaJIT's libraries; on LuaJIT only code that does not
        /// compile there either (LuaJIT reads 0x...ULL numbers and goto; likely: the check compiles
        /// as Lua 5.1 and stops at the first error, so a later one is not seen).</summary>
        public IEnumerable<LuaScript> Broken => OnLuaJit
            ? Scripts.Where(s => s.Error != null && s.ErrorKind != "luajit_number" && s.ErrorKind != "goto")
            : Scripts.Where(s => s.Error != null || s.LuaJitBytecode || s.Jit.Count > 0);
        /// <summary>The mod it translates (by name, see LuaMods.Packs), else null.</summary>
        public Mod PackOf;
        public string PackOfName;
        /// <summary>Its boot only starts itself, and Boot Mod Loader runs it as a guest: a deploy
        /// takes it off the start-up slot (GuestBoots). Set by Check.</summary>
        public bool Guest;
        /// <summary>Chef Shared Loader or MDL3 helping Boot Mod Loader (Loaders.Helpers): no second loader, no
        /// boot in the way. Set by Check.</summary>
        public bool Helper;
        /// <summary>Its boot only starts itself, and Chef Shared Loader, in effect, runs it too (its
        /// log: "running another mod's boot script too"). Set by Check.</summary>
        public bool ChefRuns;
        /// <summary>Its boot only starts itself, and MDL3 3.0.0-dev.22 or later, in effect, runs it too
        /// (LoaderCaps.RunsBoots). Set by Check.</summary>
        public bool Mdl3Runs;
        /// <summary>Made for Chef Shared Loader, and MDL3 3.0.0-dev.22 or later, in effect, runs it in
        /// Chef's place, without what it draws on the screen for now. Set by Check.</summary>
        public bool Mdl3Chef;
    }

    /// <summary>A problem the load order gives the mods' scripts, in codes; the window and
    /// the command line say them in their own words.</summary>
    public class LuaIssue
    {
        /// <summary>"boot_conflict", "two_loaders", "no_loader", "needs_chef", "same_name",
        /// "cannot_run", "too_big_for_chef", "pack_alone".</summary>
        public string Kind;
        /// <summary>The mods it is about, the one that wins (or matters) first.</summary>
        public List<Mod> Mods = new List<Mod>();
        public string Detail;
    }

    /// <summary>The library's Lua before a deploy (several loaders take
    /// the game's boot, only one runs, and the player cannot tell why; the mod manager checks
    /// and says it, the player decides). Everything here is read from the mods' patch archives
    /// and the game's logs outside the game: nothing is changed, nothing runs in it.</summary>
    public static class LuaMods
    {
        /// <summary>The script the engine starts from (murmur64 of "boot").</summary>
        public const ulong BootId = 0xF476DF93691895FA;
        /// <summary>Chef Shared Loader's core, which its start-up stub loads (murmur64 of
        /// "mods/chef_shared_loader/core_1").</summary>
        public const ulong ChefCoreId = 0xC27789387E64579A;

        // the headers both loaders read (BML: the first line, its letters; Chef: also - and more parts)
        static readonly Regex HeaderRx = new Regex(@"^-- HD2-(Addon|Boot|Options|Lang): (mods/[A-Za-z0-9_\-]+/[A-Za-z0-9_\-/]*[A-Za-z0-9_\-])[ \t]*\r?\n");
        static readonly Regex BmlRx = new Regex(@"^-- HD2-Addon: mods/[A-Za-z0-9_]+/[A-Za-z0-9_/]+\r?\n");

        // ------------------------------------------------------------ one archive

        static readonly Dictionary<string, (string Sig, List<LuaScript> Scripts)> known =
            new Dictionary<string, (string, List<LuaScript>)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The window's: a state read takes only the archives already read (in this run
        /// or in lua_scan.json), so the list is never kept waiting; the rest is read in the
        /// background (Warm) and the state read again. Reading and checking every script
        /// held the list back at every start. The command line reads everything.</summary>
        public static bool Lazy;

        // what was found in each archive, kept between runs in lua_scan.json by the archive's
        // size and time; a new version of the checks reads every archive again
        const int ScanVersion = 12;     // 5: UsesChefApi reads scopes (HUDdle); 6: HD2FM1 data rows, guarded jit.off(); 7: MDL3, libraries in functions that take them; 8: Mdl3Api; 9: Marks; 10: Settings; 11: Settings, mod_id given by a variable; 12: UsesChefApi: a branch of a chef test that returns (Blast & Trajectory Markers)

        /// <summary>Chef Shared Loader 1.2.1 reads no Lua resource whose row size is over this
        /// (`MAX_LUA = 4 * 1024 * 1024`, `if size > MAX_LUA` in its core; its log: "Lua resource(s)
        /// over 4 MB not read"). Super Holo HUD's 8.8 MB script did not start under it.</summary>
        public const long ChefMaxLua = 4 * 1024 * 1024;
        static Dictionary<string, (string Sig, List<LuaScript> Scripts)> disk;
        static bool diskDirty;

        /// <summary>The Lua scripts of one patch archive, read once while it is unchanged; with
        /// knownOnly, null when it would have to be read now.</summary>
        public static List<LuaScript> Read(string path, bool knownOnly = false)
        {
            var scripts = ReadArchive(path, knownOnly);
            // a boot its text does not name, in an MDL3 package: MDL3's (dev.25 ships
            // it obfuscated, without the first line that named it)
            var boot = scripts?.FirstOrDefault(s => s.Id == BootId && s.BootKind == "other");
            if (boot == null || !(Mdl3Native.VersionOf(path) is string version)) return scripts;
            return scripts.Select(s => s == boot ? s.AsBoot("mdl3", version.Length > 0 ? version : null) : s).ToList();
        }

        static List<LuaScript> ReadArchive(string path, bool knownOnly)
        {
            var fi = new FileInfo(path);
            var sig = fi.Length + ":" + fi.LastWriteTimeUtc.Ticks;
            lock (known)
            {
                if (known.TryGetValue(path, out var k) && k.Sig == sig) return k.Scripts;
                LoadDisk();
                if (disk.TryGetValue(path, out var d) && d.Sig == sig) { known[path] = d; return d.Scripts; }
            }
            if (knownOnly) return null;
            var out_ = new List<LuaScript>();
            if (Deploy.Types(path).Contains(Deploy.LuaType))
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    foreach (var r in Deploy.Rows(path).Where(r => r.Type == Deploy.LuaType && r.Size > 8 && r.Size < 64 << 20))
                    {
                        var data = new byte[r.Size];
                        f.Seek((long)r.Off, SeekOrigin.Begin);
                        if (Deploy.Fill(f, data) < data.Length) continue;
                        int n = (int)Math.Min(BitConverter.ToUInt32(data, 0), (uint)(data.Length - 8));
                        var body = new byte[n];
                        Array.Copy(data, 8, body, 0, n);
                        // Some file-mod installers store configuration data in Lua-typed rows.
                        // Keep deploying the resource, but do not compile its binary payload.
                        if (r.Id != BootId && r.Id != ChefCoreId && FileModPayload(body)) continue;
                        var s = Look(r.Id, body);
                        s.Size = r.Size;
                        out_.Add(s);
                    }
            lock (known)
            {
                known[path] = (sig, out_);
                disk[path] = (sig, out_);
                diskDirty = true;
            }
            return out_;
        }

        static bool FileModPayload(byte[] body)
        {
            if (body.Length < 10 || Encoding.ASCII.GetString(body, 0, 6) != "HD2FM1") return false;
            uint length = BitConverter.ToUInt32(body, 6);
            if (length == 0 || length > 65536 || length > body.Length - 10) return false;
            string header;
            try { header = new UTF8Encoding(false, true).GetString(body, 10, (int)length); }
            catch (DecoderFallbackException) { return false; }
            if (header.IndexOf('\0') >= 0) return false;
            var lines = header.Split('\n').Select(x => x.TrimEnd('\r')).ToArray();
            string Field(string key)
            {
                var values = lines.Where(x => x.StartsWith(key + "=", StringComparison.Ordinal)).ToArray();
                return values.Length == 1 ? values[0].Substring(key.Length + 1) : null;
            }
            var name = Field("name");
            var target = Field("target");
            if (string.IsNullOrWhiteSpace(name) || target == null ||
                !target.StartsWith("data/game/", StringComparison.Ordinal) ||
                !target.EndsWith(".dl_bin", StringComparison.Ordinal) ||
                target.IndexOfAny(new[] { '\\', ':', '\0' }) >= 0 ||
                target.Split('/').Any(x => x.Length == 0 || x == "." || x == "..")) return false;
            return long.TryParse(Field("size"), NumberStyles.None, CultureInfo.InvariantCulture, out var size) &&
                   size > 0 && size == body.Length - 10L - length;
        }

        static void LoadDisk()
        {
            if (disk != null) return;
            disk = new Dictionary<string, (string, List<LuaScript>)>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, object> d;
            try { d = Store.Load("lua_scan.json"); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException) { return; }
            if (Json.Long(d, "version") != ScanVersion) return;
            var files = Json.Obj(d, "files");
            if (files == null) return;
            foreach (var kv in files)
            {
                if (!(kv.Value is Dictionary<string, object> f)) continue;
                var scripts = Json.List(f, "scripts").OfType<Dictionary<string, object>>().Select(x =>
                {
                    var s = new LuaScript
                    {
                        Id = ulong.Parse(Json.Str(x, "id") ?? "0", NumberStyles.HexNumber), Header = Json.Str(x, "header"), Name = Json.Str(x, "name"),
                        BmlName = Json.Bool(x, "bml"), ChefOnly = Json.Bool(x, "chef_only"), Bytecode = Json.Bool(x, "bytecode"),
                        LuaJitBytecode = Json.Bool(x, "luajit_bytecode"), BootKind = Json.Str(x, "boot_kind"), BootVersion = Json.Str(x, "version"),
                        WrapsMenus = Json.Bool(x, "wraps_menus"), ChefApi = Json.Bool(x, "chef_api"), Mdl3Api = Json.Bool(x, "mdl3_api"), Size = Json.Long(x, "size"),
                        Jit = Json.List(x, "jit").OfType<string>().ToList(), Marks = Json.List(x, "marks").OfType<string>().ToList(),
                        Settings = Json.List(x, "settings").OfType<string>().ToList(),
                    };
                    if (Json.Str(x, "error") != null) { s.Error = ((int)Json.Long(x, "line"), Json.Str(x, "error")); s.ErrorKind = Json.Str(x, "error_kind"); }
                    return s;
                }).ToList();
                disk[kv.Key] = (Json.Str(f, "sig"), scripts);
            }
        }

        /// <summary>What was read, kept for the next run; only the archives seen are kept.</summary>
        static void SaveDisk(HashSet<string> seen)
        {
            Dictionary<string, object> files;
            lock (known)
            {
                if (!diskDirty && (disk == null || disk.Keys.All(seen.Contains))) return;
                files = new Dictionary<string, object>();
                foreach (var kv in disk.Where(kv => seen.Contains(kv.Key)))
                    files[kv.Key] = new Dictionary<string, object>
                    {
                        ["sig"] = kv.Value.Sig,
                        ["scripts"] = kv.Value.Scripts.Select(s => (object)new Dictionary<string, object>
                        {
                            ["id"] = s.Id.ToString("x16"), ["header"] = s.Header, ["name"] = s.Name, ["bml"] = s.BmlName, ["chef_only"] = s.ChefOnly,
                            ["bytecode"] = s.Bytecode, ["luajit_bytecode"] = s.LuaJitBytecode, ["boot_kind"] = s.BootKind, ["version"] = s.BootVersion,
                            ["wraps_menus"] = s.WrapsMenus, ["chef_api"] = s.ChefApi, ["mdl3_api"] = s.Mdl3Api, ["size"] = s.Size, ["jit"] = s.Jit.Cast<object>().ToList(), ["marks"] = s.Marks.Cast<object>().ToList(), ["settings"] = s.Settings.Cast<object>().ToList(),
                            ["line"] = (long)(s.Error?.Line ?? 0), ["error"] = s.Error?.Message, ["error_kind"] = s.ErrorKind,
                        }).ToList(),
                    };
                diskDirty = false;
            }
            try { Store.Save("lua_scan.json", new Dictionary<string, object> { ["version"] = (long)ScanVersion, ["files"] = files }); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        /// <summary>Tests only: as if the program started again (what is on disk stays).</summary>
        internal static void ForgetRun()
        {
            lock (known) { known.Clear(); disk = null; diskDirty = false; }
        }

        /// <summary>Every archive read that was not yet, and kept: the window's background reading.</summary>
        public static void Warm(Library lib) => Of(lib, false, out _);

        /// <summary>One script's facts from its bytes.</summary>
        public static LuaScript Look(ulong id, byte[] body)
        {
            var s = new LuaScript { Id = id };
            if (body.Length > 0 && body[0] == 0x1B)
            {
                s.Bytecode = true;
                s.LuaJitBytecode = body.Length > 2 && body[1] == (byte)'L' && body[2] == (byte)'J';
                return s;
            }
            var head = Latin(body, 1400);
            var m = HeaderRx.Match(head);
            if (m.Success)
            {
                s.Header = m.Groups[1].Value;
                s.Name = m.Groups[2].Value;
                s.BmlName = BmlRx.IsMatch(head);
            }
            s.ChefOnly = head.Substring(0, Math.Min(head.Length, 1200)).IndexOf("\n-- HD2-Requires: chef-", StringComparison.Ordinal) >= 0;
            s.Error = LuaSyntax.Check(body);
            if (s.Error != null) s.ErrorKind = KindOf(s.Error.Value, body);
            if (s.Error == null)
            {
                var tokens = LuaSyntax.Tokens(body);
                if (tokens != null)
                {
                    s.Jit = JitUses(tokens);
                    s.ChefApi = UsesChefApi(tokens);
                    s.Mdl3Api = UsesMdl3(tokens);
                    s.Settings = SettingsNames(tokens, s.Name);
                    // the menus by name or as rawget(_G, "ModOptionsMenu"), as ActionCam简体中文 reads them
                    s.WrapsMenus = tokens.Any(t => t.Kind == LuaSyntax.T.Name && (t.Text == "register_option" || t.Text == "register_binding"))
                                && tokens.Any(t => (t.Kind == LuaSyntax.T.Name || t.Kind == LuaSyntax.T.String) && (t.Text == "ModOptionsMenu" || t.Text == "ModBindingsMenu"));
                }
            }
            if (id == BootId) (s.BootKind, s.BootVersion) = BootOf(Latin(body, 1 << 20));
            if (id == BootId || id == ChefCoreId)
            {
                var all = Latin(body, body.Length);
                s.Marks = LoaderCaps.Markers.Where(m => all.IndexOf(m, StringComparison.Ordinal) >= 0).ToList();
            }
            if (id == ChefCoreId)
            {
                var v = Regex.Match(Latin(body, 1 << 20), @"local VERSION = '(\d+\.\d+\.\d+)'");
                if (v.Success) s.BootVersion = v.Groups[1].Value;
            }
            return s;
        }

        /// <summary>The kind of a syntax error, from its message and the line it is on.</summary>
        static string KindOf((int Line, string Message) e, byte[] body)
        {
            var msg = e.Message;
            if (body.Length >= 3 && body[0] == 0xEF && body[1] == 0xBB && body[2] == 0xBF && e.Line == 1) return "bom";
            if (msg.Contains("local variables")) return "locals";
            if (msg.Contains("upvalues")) return "upvalues";
            if (msg.StartsWith("malformed number") && Regex.IsMatch(msg, @"(?i)\d[0-9a-f]*(u?ll|i)'$")) return "luajit_number";
            var lines = Encoding.UTF8.GetString(body).Split('\n');
            var line = e.Line >= 1 && e.Line <= lines.Length ? lines[e.Line - 1] : "";
            var code = Regex.Replace(line, @"--.*$|""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'", "");
            if (Regex.IsMatch(code, @"\bgoto\s+[A-Za-z_]|::[A-Za-z_]\w*::")) return "goto";
            if (Regex.IsMatch(code, @"//|<<|>>|[^~]~[^=]|(?<![A-Za-z0-9_\]\)\s])&|\s&\s|\s\|\s")) return "new_operator";
            return "syntax";
        }

        static string Latin(byte[] b, int max)
        {
            int n = Math.Min(b.Length, max);
            var sb = new StringBuilder(n);
            for (int i = 0; i < n; i++) sb.Append((char)b[i]);
            return sb.ToString();
        }

        /// <summary>Whose boot it is, by what each loader's boot says about itself.</summary>
        static (string, string) BootOf(string text)
        {
            // first: MDL3 (3.0.0-dev.18) also names CowboyBingusModLoader and Bingus's
            // boot 9ba626afa44a3aa3, for the mods made for that loader, and was taken for it
            var mdl3 = Regex.Match(text, @"^-- MDL3 (\d+\.\d+\.\d+[A-Za-z0-9.\-]*) game boot \(PUC Lua 5\.1\)");
            if (mdl3.Success) return ("mdl3", mdl3.Groups[1].Value);
            // Universal Mod Loader also names CowboyBingusModLoader and Bingus's boot 9ba626afa44a3aa3
            // (it gives Bingus's interface) and was taken for Bingus Shared Loader (issues 12, 23);
            // every version's boot opens with its own name (proven: v1.0.1, v2.0.0-v2.0.3 read)
            var uml = Regex.Match(text, @"^-- Universal Mod Loader v(\d+\.\d+\.\d+[A-Za-z0-9.\-]*)");
            if (uml.Success) return ("uml", uml.Groups[1].Value);
            var bml = Regex.Match(text, @"boot-mod-loader-(\d+\.\d+\.\d+)");
            if (text.StartsWith("-- Boot Mod Loader", StringComparison.Ordinal) || bml.Success)
                return ("bml", bml.Success ? bml.Groups[1].Value : null);
            var first = text.Split('\n')[0];
            if (first.Contains("--@@LOADER@@") && first.Contains("start-up stub")) return ("chef_stub", null);
            if (text.StartsWith("-- Chef Shared Loader", StringComparison.Ordinal))
            {
                var v = Regex.Match(text, @"local VERSION = '(\d+\.\d+\.\d+)'");
                return ("chef", v.Success ? v.Groups[1].Value : null);
            }
            if (text.Contains("CowboyBingusModLoader") && text.Contains("9ba626afa44a3aa3"))
            {
                var v = Regex.Match(text, @"revision = ""loader-v(\d+)""");
                return ("bsl", v.Success ? "v" + v.Groups[1].Value : null);
            }
            return ("other", null);
        }

        /// <summary>The LuaJIT libraries a script uses with nothing to fall back on: a require
        /// of ffi, jit or bit outside a pcall, or ffi.x / bit.x / jit.x on a name the script
        /// never defines and never tests. Comments and strings never count (the tokens have
        /// them resolved). Nothing inside a function that is handed the library counts
        /// (LibsGiven).</summary>
        public static List<string> JitUses(List<LuaSyntax.Token> t)
        {
            const int Name = LuaSyntax.T.Name, Str = LuaSyntax.T.String;
            var libs = new[] { "ffi", "jit", "bit" };
            var given = LibsGiven(t);
            bool Given(int i, string lib) => (given[i] & LibBit(lib)) != 0;
            var found = new SortedSet<string>(StringComparer.Ordinal);
            // inside the argument list of pcall( / xpcall(: a failure there is caught
            var guardedFrom = new Stack<int>();
            int depth = 0;
            var guardDepths = new HashSet<int>();
            for (int i = 0; i < t.Count; i++)
            {
                var k = t[i].Kind;
                if (k == '(')
                {
                    depth++;
                    if (i > 0 && t[i - 1].Kind == Name && (t[i - 1].Text == "pcall" || t[i - 1].Text == "xpcall")) guardDepths.Add(depth);
                }
                else if (k == ')') { guardDepths.Remove(depth); depth--; }
                else if (k == Name && t[i].Text == "require" && guardDepths.Count == 0 && (i == 0 || (t[i - 1].Kind != '.' && t[i - 1].Kind != ':')))
                {
                    string lib = null;
                    if (i + 1 < t.Count && t[i + 1].Kind == Str) lib = t[i + 1].Text;
                    else if (i + 3 < t.Count && t[i + 1].Kind == '(' && t[i + 2].Kind == Str && t[i + 3].Kind == ')') lib = t[i + 2].Text;
                    if (lib != null && libs.Contains(lib) && !Given(i, lib)) found.Add(lib);
                }
            }
            foreach (var lib in libs)
            {
                if (found.Contains(lib)) continue;
                bool used = false, defined = false, tested = false;
                for (int i = 0; i < t.Count; i++)
                {
                    if (t[i].Kind != Name || t[i].Text != lib || Given(i, lib)) continue;
                    int prev = i > 0 ? t[i - 1].Kind : -1, next = i + 1 < t.Count ? t[i + 1].Kind : -1;
                    if (prev == '.' || prev == ':') continue;                    // a field of something else
                    if (prev == LuaSyntax.T.Local || prev == LuaSyntax.T.Function || next == '=') defined = true;
                    else if (prev == ',' || prev == '(') { if (IsDeclared(t, i)) defined = true; }
                    if (prev == LuaSyntax.T.If || prev == LuaSyntax.T.Not || prev == LuaSyntax.T.And || prev == LuaSyntax.T.Or ||
                        prev == LuaSyntax.T.Eq || prev == LuaSyntax.T.Ne || prev == LuaSyntax.T.Elseif || prev == LuaSyntax.T.While ||
                        next == LuaSyntax.T.And || next == LuaSyntax.T.Or || next == LuaSyntax.T.Then || next == LuaSyntax.T.Eq || next == LuaSyntax.T.Ne)
                        tested = true;
                    if ((next == '.' || next == ':' || next == '[') && !(lib == "jit" && OptionalJitOff(t, i))) used = true;
                }
                if (used && !defined && !tested) found.Add(lib);
            }
            return found.ToList();
        }

        static int LibBit(string lib) => lib == "ffi" ? 1 : lib == "jit" ? 2 : lib == "bit" ? 4 : 0;

        /// <summary>For each token, the libraries (LibBit) a function around it is handed as a
        /// parameter: that function runs only where its caller has them, and its own uses and
        /// requires are not the script's (MDL3 3.0.0-dev.18's boot: `local bit =
        /// package.loaded.bit or require('bit')` inside `function M.resolve_slots(ffi, platform)`,
        /// called only on its FFI path, was taken for a boot that cannot run). Handed ffi or jit,
        /// the caller is on LuaJIT, which has all three; handed bit, only bit (Lua 5.1 with a bit
        /// library, or a table of the script's own). The parameter's name stands for the library:
        /// assumed, not read from the callers.</summary>
        static int[] LibsGiven(List<LuaSyntax.Token> t)
        {
            var given = new int[t.Count];
            // the blocks open now, innermost last: what each has been handed, its own and around it
            var blocks = new List<int> { 0 };
            for (int i = 0; i < t.Count; i++)
            {
                int kind = t[i].Kind, around = blocks[blocks.Count - 1];
                if (kind == LuaSyntax.T.Function)
                {
                    // its parameters, up to the closing bracket
                    int own = 0, k = i + 1;
                    while (k < t.Count && t[k].Kind != '(') k++;
                    for (k++; k < t.Count && t[k].Kind != ')'; k++)
                        if (t[k].Kind == LuaSyntax.T.Name)
                            own |= t[k].Text == "ffi" || t[k].Text == "jit" ? 7 : LibBit(t[k].Text);
                    blocks.Add(around | own);
                    given[i] = around;
                    continue;
                }
                if (kind == LuaSyntax.T.Do || kind == LuaSyntax.T.If || kind == LuaSyntax.T.Repeat) blocks.Add(around);
                else if ((kind == LuaSyntax.T.End || kind == LuaSyntax.T.Until) && blocks.Count > 1) blocks.RemoveAt(blocks.Count - 1);
                given[i] = blocks[blocks.Count - 1];
            }
            return given;
        }

        // Recognise the installer's optional jit.off() without treating a test elsewhere
        // in the script as protection for later, unconditional uses of the same global.
        static bool OptionalJitOff(List<LuaSyntax.Token> t, int i) =>
            i >= 8 && i + 4 < t.Count && t[i - 8].Kind == LuaSyntax.T.If &&
            t[i - 7].Kind == LuaSyntax.T.Name && t[i - 7].Text == "rawget" && t[i - 6].Kind == '(' &&
            t[i - 5].Kind == LuaSyntax.T.Name && t[i - 5].Text == "_G" && t[i - 4].Kind == ',' &&
            t[i - 3].Kind == LuaSyntax.T.String && t[i - 3].Text == "jit" && t[i - 2].Kind == ')' &&
            t[i - 1].Kind == LuaSyntax.T.Then && t[i + 1].Kind == '.' &&
            t[i + 2].Kind == LuaSyntax.T.Name && t[i + 2].Text == "off" &&
            t[i + 3].Kind == '(' && t[i + 4].Kind == ')';

        /// <summary>local chef = ... at the script's top (Chef Shared Loader hands its interface to
        /// the script as its argument), then chef.x / chef:x with that chef never tested (if chef,
        /// not chef, chef and, type(chef), chef == ...): nothing else gives that argument. A script
        /// that tests chef and returns in the branch that test chose turns itself off without Chef
        /// (Blast &amp; Trajectory Markers 1.5.0: it checks chef.despawn and chef.budget and returns
        /// an off stub, "off, needs Chef Shared Loader", when they are missing): it is made for Chef
        /// too. Scopes are followed: a chef a function or block of the script declares for itself
        /// (a parameter, a local) is another variable, and its tests say nothing of the script's
        /// (HUDdle 0.4.9, whose modules test their own chef, was taken for a mod that needs no Chef
        /// and failed under Boot Mod Loader: "attempt to index local 'chef' (a nil value)").</summary>
        public static bool UsesChefApi(List<LuaSyntax.Token> t)
        {
            const int Name = LuaSyntax.T.Name;
            bool IsChef(int k) => k >= 0 && k < t.Count && t[k].Kind == Name && t[k].Text == "chef";
            // the blocks open now, innermost last: whether each declares a chef of its own (from the
            // declaration on, which is where Lua's scope begins); for an if: reading its condition
            // (after if/elseif, up to then), whether that condition tests chef, and whether the
            // branch open now is one that test chose
            var blocks = new List<Block> { new Block() };
            bool takes = false, used = false, tested = false, bails = false;
            for (int i = 0; i < t.Count; i++)
            {
                int kind = t[i].Kind;
                if (kind == LuaSyntax.T.Function)
                {
                    // its parameters, up to the closing bracket
                    bool own = false;
                    int k = i + 1;
                    while (k < t.Count && t[k].Kind != '(') k++;
                    for (k++; k < t.Count && t[k].Kind != ')'; k++) if (IsChef(k)) own = true;
                    blocks.Add(new Block { Shadow = own });
                    continue;
                }
                if (kind == LuaSyntax.T.Do || kind == LuaSyntax.T.Repeat) { blocks.Add(new Block()); continue; }
                if (kind == LuaSyntax.T.If) { blocks.Add(new Block { IsIf = true, InCond = true }); continue; }
                if (kind == LuaSyntax.T.Elseif)
                {
                    var b = blocks[blocks.Count - 1];
                    if (b.IsIf) { b.InCond = true; b.CondChef = false; b.ChefBranch = false; }
                    continue;
                }
                if (kind == LuaSyntax.T.Then)
                {
                    var b = blocks[blocks.Count - 1];
                    if (b.IsIf && b.InCond) { b.InCond = false; b.ChefBranch = b.CondChef; }
                    continue;
                }
                if (kind == LuaSyntax.T.Else)
                {
                    var b = blocks[blocks.Count - 1];
                    if (b.IsIf) { b.InCond = false; b.ChefBranch = b.CondChef; }
                    continue;
                }
                if (kind == LuaSyntax.T.End || kind == LuaSyntax.T.Until) { if (blocks.Count > 1) blocks.RemoveAt(blocks.Count - 1); continue; }
                if (kind == LuaSyntax.T.Return)
                {
                    // a return in the branch a chef test chose: the script stops (turns itself off,
                    // or hands an off stub back) when Chef's interface is missing
                    var b = blocks[blocks.Count - 1];
                    if (b.IsIf && b.ChefBranch) bails = true;
                    continue;
                }
                if (kind == LuaSyntax.T.Local)
                {
                    // local function chef / local a, chef, b
                    var names = new List<int>();
                    int k = i + 1;
                    if (k < t.Count && t[k].Kind == LuaSyntax.T.Function) { if (IsChef(k + 1)) blocks[blocks.Count - 1].Shadow = true; continue; }
                    while (k < t.Count && t[k].Kind == Name) { names.Add(k); k++; if (k < t.Count && t[k].Kind == ',') k++; else break; }
                    if (!names.Any(IsChef)) continue;
                    // the script's own: alone, at its top, from its argument
                    if (!takes && blocks.Count == 1 && names.Count == 1 && k + 1 < t.Count && t[k].Kind == '=' && t[k + 1].Kind == LuaSyntax.T.Dots) takes = true;
                    else blocks[blocks.Count - 1].Shadow = true;
                    i = k - 1;
                    continue;
                }
                if (!takes || !IsChef(i) || blocks.Any(x => x.Shadow)) continue;
                int prev = i > 0 ? t[i - 1].Kind : -1, next = i + 1 < t.Count ? t[i + 1].Kind : -1;
                if (prev == '.' || prev == ':') continue;                    // a field of something else
                bool field = next == '.' || next == ':' || next == '[';
                if (field) used = true;
                else if (prev == LuaSyntax.T.If || prev == LuaSyntax.T.Not || prev == LuaSyntax.T.And || prev == LuaSyntax.T.Or ||
                         prev == LuaSyntax.T.Eq || prev == LuaSyntax.T.Ne || prev == LuaSyntax.T.Elseif || prev == LuaSyntax.T.While ||
                         next == LuaSyntax.T.And || next == LuaSyntax.T.Or || next == LuaSyntax.T.Then || next == LuaSyntax.T.Eq || next == LuaSyntax.T.Ne ||
                         (prev == '(' && next == ')' && i > 1 && t[i - 2].Kind == Name && t[i - 2].Text == "type"))
                {
                    tested = true;
                    var b = blocks[blocks.Count - 1];
                    if (b.IsIf && b.InCond) b.CondChef = true;
                }
            }
            return (used && !tested) || bails;
        }

        sealed class Block
        {
            public bool Shadow, IsIf, InCond, CondChef, ChefBranch;
        }

        /// <summary>Whether a script reads the global MDL3 or HD2Data: by name (MDL3.audio, _G.MDL3), or
        /// by a string in rawget(_G, "MDL3") or _G["MDL3"]; a field of something else (x.MDL3) and
        /// any other string are not.</summary>
        static readonly Regex SettingsName = new Regex(@"^[A-Za-z0-9_.\-]+$");

        /// <summary>The names of the lists a script writes for HD2 Mod Setting GUI, the settings
        /// window outside the game (its protocol: &lt;name&gt;_options.json beside the game's
        /// settings): a string "&lt;name&gt;_options.json"; the name = "&lt;name&gt;" given to the
        /// shared library's ModSettings.new{...} (Ammo Lamp,
        /// Stratagem Hotkeys), or a variable the script sets to one string and nothing else
        /// (BFV Kill Feedback: M.SW_NAME = "KillFeedback", name = M.SW_NAME); and for a script
        /// that registers with the old menus (register_option,
        /// register_binding), the lists Boot Mod Loader writes for it: mom_ and mbm_ with its
        /// mod_id (a string, or a variable set to one), else the last part of its name, lower case, other characters as _ (BML's
        /// MOM.group and MOM.sweep). A name only made at run time is not found.</summary>
        public static List<string> SettingsNames(List<LuaSyntax.Token> t, string header)
        {
            var out_ = new List<string>();
            void Add(string n) { if (!string.IsNullOrEmpty(n) && SettingsName.IsMatch(n) && !out_.Contains(n)) out_.Add(n); }
            const string Suffix = "_options.json";
            bool menus = false;
            string modId = null;
            bool Whole(int at) => at + 1 >= t.Count || t[at + 1].Kind != LuaSyntax.T.Concat;      // a string not joined to more
            // a.b.c starting at i (not a field of something before it): its path and where it ends
            (string Path, int End) Chain(int i)
            {
                if (t[i].Kind != LuaSyntax.T.Name || (i > 0 && (t[i - 1].Kind == '.' || t[i - 1].Kind == ':'))) return (null, i);
                var path = t[i].Text;
                int j = i + 1;
                while (j + 1 < t.Count && t[j].Kind == '.' && t[j + 1].Kind == LuaSyntax.T.Name) { path += "." + t[j + 1].Text; j += 2; }
                return (path, j);
            }
            // every variable set to a whole string: its values (one value: it can stand for it)
            var values = new Dictionary<string, HashSet<string>>();
            for (int i = 0; i < t.Count; i++)
            {
                var (path, end) = Chain(i);
                if (path == null || end + 1 >= t.Count || t[end].Kind != '=' || (end + 1 < t.Count && t[end + 1].Kind == '=')) continue;
                if (!values.TryGetValue(path, out var set)) values[path] = set = new HashSet<string>();
                if (t[end + 1].Kind == LuaSyntax.T.String && Whole(end + 1)) set.Add(t[end + 1].Text);
                else set.Add("\0");                                                               // set to something else too
            }
            string ValueAt(int at)
            {
                if (t[at].Kind == LuaSyntax.T.String) return Whole(at) ? t[at].Text : null;
                var (path, end) = Chain(at);
                if (path == null || (end < t.Count && t[end].Kind == LuaSyntax.T.Concat)) return null;
                return values.TryGetValue(path, out var set) && set.Count == 1 && !set.Contains("\0") ? set.First() : null;
            }
            for (int i = 0; i < t.Count; i++)
            {
                var k = t[i];
                if (k.Kind == LuaSyntax.T.String && k.Text.Length > Suffix.Length && k.Text.EndsWith(Suffix, StringComparison.Ordinal))
                    Add(k.Text.Substring(0, k.Text.Length - Suffix.Length));
                if (k.Kind != LuaSyntax.T.Name) continue;
                if (k.Text == "register_option" || k.Text == "register_binding") menus = true;
                // a string, or a variable set to one string (IntegratedHUD-MDL 0.9.4: mod_id = OWNER)
                if (k.Text == "mod_id" && modId == null && i + 2 < t.Count && t[i + 1].Kind == '=') modId = ValueAt(i + 2);
                // ModSettings.new{ ... }, ModSettings.new({ ... }), pcall(ModSettings.new, { ... })
                if (k.Text != "ModSettings" || i + 2 >= t.Count || t[i + 1].Kind != '.' || t[i + 2].Kind != LuaSyntax.T.Name || t[i + 2].Text != "new") continue;
                int j = i + 3;
                while (j < t.Count && j < i + 6 && t[j].Kind != '{') j++;
                if (j >= t.Count || t[j].Kind != '{') continue;
                for (int depth = 0; j < t.Count; j++)
                {
                    if (t[j].Kind == '{') depth++;
                    else if (t[j].Kind == '}' && --depth == 0) break;
                    else if (depth == 1 && t[j].Kind == LuaSyntax.T.Name && t[j].Text == "name" && j + 2 < t.Count
                             && t[j + 1].Kind == '=') Add(ValueAt(j + 2));
                }
            }
            if (menus)
            {
                var tail = modId ?? (header != null ? Regex.Match(header, @"([A-Za-z0-9_]+)$").Groups[1].Value : null);
                var b = tail == null ? "" : Regex.Replace(tail.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
                if (b.Length > 0) { Add("mom_" + b); Add("mbm_" + b); }
            }
            return out_;
        }

        public static bool UsesMdl3(List<LuaSyntax.Token> t)
        {
            bool Global(string s) => s == "MDL3" || s == "HD2Data";
            for (int i = 0; i < t.Count; i++)
            {
                if (!Global(t[i].Text)) continue;
                int prev = i > 0 ? t[i - 1].Kind : -1;
                if (t[i].Kind == LuaSyntax.T.Name)
                {
                    if (prev != '.' && prev != ':') return true;
                    if (prev == '.' && i > 1 && t[i - 2].Kind == LuaSyntax.T.Name && t[i - 2].Text == "_G") return true;
                }
                else if (t[i].Kind == LuaSyntax.T.String && (prev == ',' || prev == '[')) return true;
            }
            return false;
        }

        /// <summary>Whether the name at i stands in a local list or a parameter list.</summary>
        static bool IsDeclared(List<LuaSyntax.Token> t, int i)
        {
            for (int j = i - 1; j >= 0; j--)
            {
                var k = t[j].Kind;
                if (k == ',' || k == LuaSyntax.T.Name) continue;
                if (k == LuaSyntax.T.Local) return true;
                if (k == '(') return j > 0 && (t[j - 1].Kind == LuaSyntax.T.Function || (t[j - 1].Kind == LuaSyntax.T.Name && j > 1 && t[j - 2].Kind == LuaSyntax.T.Function));
                return false;
            }
            return false;
        }

        // ------------------------------------------------------------ the library

        /// <summary>Each mod's Lua, from the folders a deploy would take (its chosen options),
        /// whether it is on or not. Mods with no Lua at all are left out.</summary>
        public static List<ModLua> Of(Library lib) => Of(lib, false, out _);

        /// <summary>The Lua the game of the target in use runs: "luajit" when its plugin says so
        /// (PluginTargets), null for the official game's Lua 5.1 (since its 2026-10-20 update).</summary>
        public static string GameLua(Library lib)
        {
            var now = Targets.Current(lib);
            if (now == Targets.Official) return null;
            return PluginTargets.All(PluginHost.Make()).FirstOrDefault(o => o.Id == now)?.Lua;
        }

        /// <summary>The same; with knownOnly, the archives not yet read are left out and counted
        /// in missing (the answer is then incomplete, and not to be shown).</summary>
        public static List<ModLua> Of(Library lib, bool knownOnly, out int missing)
        {
            missing = 0;
            var luajit = GameLua(lib) == "luajit";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var out_ = new List<ModLua>();
            foreach (var m in lib.Mods)
            {
                if (!Directory.Exists(m.Path)) continue;
                List<string> folders;
                try { folders = Deploy.IncludedFolders(m); }
                catch (ModError) { continue; }
                var ml = new ModLua { Mod = m, OnLuaJit = luajit };
                foreach (var folder in folders.Where(Directory.Exists))
                    foreach (var f in Deploy.List(folder).Where(f => Deploy.Patch.IsMatch(f)))
                        try
                        {
                            var path = Paths.Join(folder, f);
                            seen.Add(path);
                            var scripts = Read(path, knownOnly);
                            if (scripts == null) missing++;
                            else ml.Scripts.AddRange(scripts);
                        }
                        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                var bsl = File.Exists(Paths.Join(m.Path, Loaders.BslManifest));
                if (ml.Scripts.Count == 0 && !bsl) continue;
                var boot = ml.Boot;
                if (ml.Scripts.Any(s => s.Id == ChefCoreId) || boot?.BootKind == "chef") ml.Loader = "chef";
                else if (boot?.BootKind == "bml") ml.Loader = "bml";
                else if (boot?.BootKind == "bsl" || boot?.BootKind == "mdl3" || boot?.BootKind == "uml") ml.Loader = boot.BootKind;
                else if (bsl) { ml.Loader = "bsl"; ml.ManifestVersion = Loaders.BslVersion(m); }
                if (ml.Loader == null)
                {
                    var mods = ml.Scripts.Where(s => s.Header == "Addon" || s.Header == "Boot").ToList();
                    if (mods.Count > 0)
                    {
                        ml.Needs = mods.Any(s => s.ChefOnly || s.Header == "Boot" || !s.BmlName || s.ChefApi) ? "chef" : "any";
                        if (ml.Needs == "chef")
                            ml.NeedsWhy = mods.Any(s => s.ChefOnly || s.Header == "Boot") ? "declared" : mods.Any(s => s.ChefApi) ? "api" : "name";
                    }
                }
                out_.Add(ml);
            }
            Packs(out_);
            if (!knownOnly) SaveDisk(seen);
            return out_;
        }

        // a translation pack's name: the mod's own name and a language or "translation"
        static readonly Regex PackSuffix = new Regex(@"^(.+?)[_\-](zh_cn|zh_tw|zh_hans|zh_hant|zh|cn|chs|cht|tw|ru|ja|jp|ko|kr|de|fr|es|pt|pt_br|br|pl|it|tr|uk|ua|cs|translation|translations|lang|i18n|l10n)$",
                                                          RegexOptions.IgnoreCase);

        /// <summary>A translation pack and the mod it translates: in the same author's folder, its
        /// name the mod's name and a language, and it wraps the old menus' register calls (as
        /// ActionCam简体中文 does). Only that: a mod that only looks like one is not marked.</summary>
        static void Packs(List<ModLua> all)
        {
            var byName = new Dictionary<string, ModLua>(StringComparer.Ordinal);
            foreach (var ml in all)
                foreach (var n in ml.Addons)
                    if (!byName.ContainsKey(n)) byName[n] = ml;
            foreach (var ml in all)
            {
                var addons = ml.Addons.ToList();
                if (addons.Count != 1 || !ml.Scripts.Any(s => s.WrapsMenus)) continue;
                var m = PackSuffix.Match(addons[0]);
                if (!m.Success) continue;
                ml.PackOfName = m.Groups[1].Value;
                if (byName.TryGetValue(ml.PackOfName, out var original) && original != ml) ml.PackOf = original.Mod;
            }
        }

        /// <summary>The scripts the load order gives the game: whose boot runs, which loader that
        /// is, and the problems, the enabled mods only.</summary>
        public static (ModLua BootOwner, List<ModLua> BootMods, string Running, List<LuaIssue> Issues) Check(Library lib, List<ModLua> all) =>
            Check(lib, all, Loaders.Chosen(lib), true);

        /// <summary>Check, had this loader been chosen (null: none). Only mark sets the mods' flags
        /// (Helper, Guest, ChefRuns); the window asks every choice beside the one in effect.</summary>
        public static (ModLua BootOwner, List<ModLua> BootMods, string Running, List<LuaIssue> Issues) Check(Library lib, List<ModLua> all, Mod chosen, bool mark)
        {
            // what a deploy puts in the game, in its order: the last one wins; of the loaders only
            // the one in effect, last (Loaders)
            var order = Loaders.DeployOrderFor(lib, chosen).Select((m, i) => (m.Id, i)).ToDictionary(x => x.Id, x => x.i);
            var on = all.Where(x => order.ContainsKey(x.Mod.Id)).OrderBy(x => order[x.Mod.Id]).ToList();
            var issues = new List<LuaIssue>();
            // Chef helping Boot Mod Loader: its boot comes before the loader's and is its own stub;
            // MDL3 as Boot Mod Loader's guest: its boot is off the slot (Loaders.HelpersFor)
            var helper = Loaders.HelperFor(lib, chosen);
            var helpers = Loaders.HelpersFor(lib, chosen).Select(m => m.Id).ToList();
            bool IsHelper(ModLua x) => helpers.Contains(x.Mod.Id);
            var bootMods = on.Where(x => x.Boot != null && !IsHelper(x)).ToList();
            // a boot that only starts its own mod is run by Boot Mod Loader as a guest, off the
            // slot: it takes nothing from the loader and is in no conflict
            var guests = GuestBoots.Guests(bootMods.Select(x => (x.Boot.BootKind, x.Boot.BootVersion, x.Boot.Bytecode, x.Boot.Marks)).ToList())
                                   .Select(i => bootMods[i]).ToList();
            bootMods = bootMods.Where(x => !guests.Contains(x)).ToList();
            // a loader in effect that runs the boots deployed before it (Chef Shared Loader: its log,
            // "running another mod's boot script too ... patch_91"; MDL3 3.0.0-dev.22 and
            // later) leaves them in no conflict either: the boots Boot Mod Loader takes as guests
            var lastBoot = bootMods.LastOrDefault();
            var lastCaps = lastBoot == null ? new List<string>() :
                lastBoot.Boot.BootKind == "chef_stub" ? (on.LastOrDefault(x => x.Loader == "chef")?.Caps ?? new List<string>()) : lastBoot.Caps;
            var runs = lastCaps.Contains(LoaderCaps.RunsBoots)
                ? bootMods.Where(x => x != lastBoot && x.Boot.BootKind == "other" && !x.Boot.Bytecode).ToList() : new List<ModLua>();
            bootMods = bootMods.Where(x => !runs.Contains(x)).ToList();
            var runner = lastBoot?.Boot.BootKind == "chef_stub" ? "chef" : lastBoot?.Loader;
            // a loader other than Chef that runs the mods made for Chef in its place (MDL3 3.0.0-dev.22 and later)
            bool StartsChef(ModLua x, List<string> caps) => caps.Contains(LoaderCaps.ChefMods) && (x.NeedsWhy != "name" || caps.Contains(LoaderCaps.ChefNames));
            if (mark)
                foreach (var x in all)
                {
                    x.Helper = IsHelper(x);
                    x.Guest = guests.Contains(x);
                    x.ChefRuns = runner == "chef" && runs.Contains(x);
                    x.Mdl3Runs = runner == "mdl3" && runs.Contains(x);
                    x.Mdl3Chef = runner != "chef" && on.Contains(x) && x.Needs == "chef" && StartsChef(x, lastCaps);
                }
            var owner = bootMods.LastOrDefault();
            string running;
            if (owner == null) running = null;
            else
            {
                var kind = owner.Boot.BootKind;
                if (kind == "chef_stub") running = on.Any(x => x.Scripts.Any(s => s.Id == ChefCoreId)) ? "chef" : null;
                else if (kind == "other") running = "other";
                else running = kind;
            }
            // Bingus Shared Loader runs without the start-up slot: it has no boot script and starts
            // from a game script of its own (proven: v20's archive replaces 9ba626afa44a3aa3's Lua,
            // LuaJIT bytecode, no boot), so deployed it runs whoever holds the slot
            if (running == null && on.Any(x => x.Loader == "bsl" && x.Boot == null && !IsHelper(x))) running = "bsl";
            if (bootMods.Count > 1)
                issues.Add(new LuaIssue { Kind = "boot_conflict", Mods = Enumerable.Reverse(bootMods).Select(x => x.Mod).ToList() });
            var loaders = on.Where(x => x.Loader != null && !IsHelper(x)).ToList();
            if (loaders.Select(x => x.Loader).Distinct().Count() > 1)
                issues.Add(new LuaIssue { Kind = "two_loaders", Mods = loaders.OrderByDescending(x => x == owner).Select(x => x.Mod).ToList(), Detail = running });
            var wanting = on.Where(x => x.Needs != null).ToList();
            var runningCaps = running == null || running == "other" ? new List<string>() : (on.LastOrDefault(x => x.Loader == running)?.Caps ?? lastCaps);
            if (wanting.Count > 0 && !runningCaps.Contains(LoaderCaps.Addons))
                issues.Add(new LuaIssue { Kind = "no_loader", Mods = (owner != null ? new[] { owner.Mod } : new Mod[0]).Concat(wanting.Select(x => x.Mod)).ToList(),
                                          Detail = owner != null ? "other" : null });
            else if (helper == null)
            {
                // the mods made for Chef that the loader in effect does not start (LoaderCaps)
                var chefOnly = wanting.Where(x => x.Needs == "chef" && !StartsChef(x, runningCaps)).ToList();
                if (chefOnly.Count > 0) issues.Add(new LuaIssue { Kind = "needs_chef", Mods = chefOnly.Select(x => x.Mod).ToList(), Detail = running });
            }
            // two mods with the same name: the later one (a higher patch) runs
            var names = new Dictionary<string, List<ModLua>>(StringComparer.Ordinal);
            foreach (var x in on)
                foreach (var n in x.Addons)
                {
                    if (!names.TryGetValue(n, out var l)) names[n] = l = new List<ModLua>();
                    if (!l.Contains(x)) l.Add(x);
                }
            foreach (var kv in names.Where(kv => kv.Value.Count > 1))
                issues.Add(new LuaIssue { Kind = "same_name", Mods = Enumerable.Reverse(kv.Value).Select(x => x.Mod).ToList(), Detail = kv.Key });
            foreach (var x in on.Where(x => x.Broken.Any()))
                issues.Add(new LuaIssue { Kind = "cannot_run", Mods = { x.Mod } });
            // started by Chef Shared Loader (in effect, or helping with the mods made for it) but too big for it
            foreach (var x in on.Where(x => x.TooBigForChef.Any() && (running == "chef" || (helper != null && x.Needs == "chef"))))
                issues.Add(new LuaIssue { Kind = "too_big_for_chef", Mods = { x.Mod }, Detail = x.TooBigForChef.Max(s => s.Size).ToString() });
            // a pack whose mod is not installed; one whose mod is off is not an issue: turning the
            // mod off turns its packs off too
            foreach (var x in on.Where(x => x.PackOfName != null && x.PackOf == null))
                issues.Add(new LuaIssue { Kind = "pack_alone", Mods = { x.Mod }, Detail = x.PackOfName });
            return (owner, bootMods, running, issues);
        }

        /// <summary>One reason mods would not start under a choice of loader.</summary>
        public class Outcome
        {
            /// <summary>"no_loader", "needs_chef", "too_big_for_chef", "boot_off".</summary>
            public string Why;
            public List<Mod> Mods = new List<Mod>();
            /// <summary>boot_off: the mod whose boot runs instead.</summary>
            public Mod Over;
        }

        /// <summary>For every choice of loader the library has, and for none (key null): the enabled
        /// mods that would not start under it, and why. The same question for each choice, so the
        /// window can say the same thing under each. Reasons that do
        /// not depend on the choice (cannot_run, same_name, pack_alone) are not in it.</summary>
        public static List<(Mod Choice, List<Outcome> Outcomes)> Outcomes(Library lib, List<ModLua> all)
        {
            var byId = all.ToDictionary(x => x.Mod.Id);
            var at = lib.Mods.Select((m, n) => (m.Id, n)).ToDictionary(x => x.Id, x => x.n);
            var out_ = new List<(Mod, List<Outcome>)>();
            foreach (var choice in Loaders.Of(lib).Concat(new Mod[] { null }))
            {
                var (owner, _, _, issues) = Check(lib, all, choice, false);
                var seen = new HashSet<string>();
                var list = new List<Outcome>();
                void Add(string why, IEnumerable<Mod> mods, Mod over = null)
                {
                    var o = new Outcome { Why = why, Over = over };
                    foreach (var m in mods) if (seen.Add(m.Id)) o.Mods.Add(m);
                    if (o.Mods.Count > 0) list.Add(o);
                }
                // the order: the reason that stops a mod outright first; a mod is said once
                foreach (var i in issues.Where(i => i.Kind == "no_loader"))
                    Add("no_loader", i.Mods.Where(m => byId.TryGetValue(m.Id, out var x) && x.Needs != null));
                foreach (var i in issues.Where(i => i.Kind == "needs_chef")) Add("needs_chef", i.Mods);
                Add("too_big_for_chef", issues.Where(i => i.Kind == "too_big_for_chef").SelectMany(i => i.Mods));
                foreach (var i in issues.Where(i => i.Kind == "boot_conflict")) Add("boot_off", i.Mods.Skip(1), i.Mods[0]);
                foreach (var o in list) o.Mods = o.Mods.OrderBy(m => at.TryGetValue(m.Id, out var n) ? n : int.MaxValue).ToList();
                out_.Add((choice, list));
            }
            return out_;
        }

        // ------------------------------------------------------------ the last session

        /// <summary>One mod in Boot Mod Loader's log of the last session.</summary>
        public class Started
        {
            public string Name, State, Why;
            public int Ms;
        }

        public class Session
        {
            public DateTime When;
            public string Loader;
            public int StartedCount = -1, Total = -1;
            public List<Started> Mods = new List<Started>();
        }

        /// <summary>The game's own folder of logs and dumps. HD2QD_GAME_LOGS names another, for a
        /// demo library's pictures, which must show none of the player's sessions or crashes.</summary>
        public static string GameFolder =>
            Environment.GetEnvironmentVariable("HD2QD_GAME_LOGS") is string said && said.Length > 0 ? said
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Arrowhead", "Helldivers2");

        /// <summary>Tests only: the folder of the game's logs and dumps.</summary>
        public static string GameFolderOverride;

        static string Folder => GameFolderOverride ?? GameFolder;

        static readonly Regex Loaded = new Regex(@"^\d\d:\d\d:\d\d (mods/\S+) \(patch_\d+, \d+ bytes\): loaded in (\d+) ms");
        static readonly Regex Failed = new Regex(@"^\d\d:\d\d:\d\d (mods/\S+) \(patch_\d+\): FAILED: (.*)$");
        static readonly Regex NoCompile = new Regex(@"^\d\d:\d\d:\d\d (mods/\S+) \(patch_\d+\): does not compile on Lua 5\.1: (.*)$");
        static readonly Regex StartedRx = new Regex(@"^\d\d:\d\d:\d\d started (\d+) of (\d+) mods");
        static readonly Regex Head = new Regex(@"^\d\d:\d\d:\d\d == (boot-mod-loader-\S+) (\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)");

        /// <summary>Boot Mod Loader's last session, from its log: its block from the last
        /// "== boot-mod-loader-" line. Null when there is no log. Read only.</summary>
        static (string Stamp, Session Value) sessionKnown;
        static (string Stamp, List<(string, DateTime)> Value) crashesKnown;

        public static Session LastSession()
        {
            var path = Path.Combine(Folder, "boot_mod_loader.log");
            if (!File.Exists(path)) return null;
            var fi = new FileInfo(path);
            var stamp = path + ":" + fi.Length + ":" + fi.LastWriteTimeUtc.Ticks;
            lock (Folder) if (sessionKnown.Stamp == stamp) return sessionKnown.Value;
            var read = ReadSession(path);
            lock (Folder) sessionKnown = (stamp, read);
            return read;
        }

        static Session ReadSession(string path)
        {
            string[] lines;
            try
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(f, Encoding.UTF8))
                    lines = r.ReadToEnd().Split('\n');
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
            int start = -1;
            for (int i = lines.Length - 1; i >= 0; i--)
                if (lines[i].Contains(" == boot-mod-loader-")) { start = i; break; }
            if (start < 0) return null;
            var s = new Session();
            var h = Head.Match(lines[start].TrimEnd('\r'));
            if (h.Success)
            {
                s.Loader = h.Groups[1].Value;
                DateTime.TryParseExact(h.Groups[2].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out s.When);
            }
            // a failure's stack follows on the lines after it, which carry no time
            Started last = null;
            for (int i = start + 1; i < lines.Length; i++)
            {
                var line = lines[i].TrimEnd('\r');
                Match m;
                if ((m = Loaded.Match(line)).Success) s.Mods.Add(last = new Started { Name = m.Groups[1].Value, State = "loaded", Ms = int.Parse(m.Groups[2].Value) });
                else if ((m = Failed.Match(line)).Success) s.Mods.Add(last = new Started { Name = m.Groups[1].Value, State = "failed", Why = m.Groups[2].Value });
                else if ((m = NoCompile.Match(line)).Success) s.Mods.Add(last = new Started { Name = m.Groups[1].Value, State = "no_compile", Why = m.Groups[2].Value });
                else if ((m = StartedRx.Match(line)).Success) { s.StartedCount = int.Parse(m.Groups[1].Value); s.Total = int.Parse(m.Groups[2].Value); last = null; }
                else if (last != null && last.State == "failed" && line.Length > 0 && !Regex.IsMatch(line, @"^\d\d:\d\d:\d\d ")) last.Why += "\n" + line;
                else last = null;
            }
            return s;
        }

        // ------------------------------------------------------------ crashes

        /// <summary>The game's crash dumps (dumps\dump-*.dmp), newest first, by when the file was
        /// written: the time in its name is when the game started, not when it crashed.</summary>
        public static List<(string File, DateTime When)> Crashes(int max = 20)
        {
            var dir = Path.Combine(Folder, "dumps");
            if (!Directory.Exists(dir)) return new List<(string, DateTime)>();
            try
            {
                var di = new DirectoryInfo(dir);
                var stamp = dir + ":" + di.LastWriteTimeUtc.Ticks + ":" + max;
                if (crashesKnown.Stamp == stamp) return crashesKnown.Value;
                var found = di.EnumerateFiles("dump-*.dmp")
                    .Select(f => (f.Name, f.LastWriteTime))
                    .OrderByDescending(x => x.LastWriteTime).Take(max).ToList();
                crashesKnown = (stamp, found);
                return found;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return new List<(string, DateTime)>(); }
        }

        /// <summary>The mods a deploy of this program had put in the game at a time: the last
        /// deploy before it (deploy_history.json); null when none is recorded that early.</summary>
        public static (DateTime When, List<string> Mods)? DeployedAt(DateTime when)
        {
            var list = Json.List(Store.Load("deploy_history.json"), "deploys").OfType<Dictionary<string, object>>()
                .Select(d => (When: DateTimeOffset.FromUnixTimeSeconds(Json.Long(d, "time")).LocalDateTime, Mods: Json.List(d, "mods").OfType<string>().ToList()))
                .Where(d => d.When <= when).OrderBy(d => d.When).ToList();
            if (list.Count == 0) return null;
            return list[list.Count - 1];
        }

        /// <summary>The mods the deploy at a time put in the game that the deploy before it had
        /// not (a new mod, or a new version: names carry versions); null when either is not
        /// recorded.</summary>
        public static List<string> AddedAt(DateTime when)
        {
            var list = Json.List(Store.Load("deploy_history.json"), "deploys").OfType<Dictionary<string, object>>()
                .Select(d => (When: DateTimeOffset.FromUnixTimeSeconds(Json.Long(d, "time")).LocalDateTime, Mods: Json.List(d, "mods").OfType<string>().ToList()))
                .Where(d => d.When <= when).OrderBy(d => d.When).ToList();
            if (list.Count < 2) return null;
            var before = new HashSet<string>(list[list.Count - 2].Mods, StringComparer.Ordinal);
            return list[list.Count - 1].Mods.Where(m => !before.Contains(m)).ToList();
        }

        // ------------------------------------------------------------ where a crash happened

        /// <summary>How many of the newest dumps a crash's place is compared with, and how often
        /// it must appear there to be one the game has all the time: a card for it says nothing
        /// (for example, helldivers2.exe+0x664D86, on the
        /// renderer thread, and the card only listed the mods).</summary>
        public const int Recent = 50, Common = 3;

        static Dictionary<string, object> sitesKnown;
        // a site read since crash_sites.json was last written
        static bool sitesDirty;

        /// <summary>Where a dump's crash happened: the module and the offset of the faulting
        /// address (helldivers2.exe+0x664D86), read from its exception and module streams; kept
        /// by file name in crash_sites.json (a dump does not change). Null when it cannot be read.</summary>
        public static string SiteOf(string file)
        {
            var name = Path.GetFileName(file);
            lock (Folder)
            {
                if (sitesKnown == null)
                {
                    try { sitesKnown = Json.Obj(Store.Load("crash_sites.json"), "sites") ?? new Dictionary<string, object>(); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException) { sitesKnown = new Dictionary<string, object>(); }
                }
                if (sitesKnown.TryGetValue(name, out var v)) return v as string;
            }
            string site = null;
            try { site = ReadSite(file); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
            lock (Folder) { sitesKnown[name] = site; sitesDirty = true; }
            return site;
        }

        /// <summary>crash_sites.json written only when a site was read since: written on every state
        /// read, it woke the window's watcher, which read the state again, every few seconds, for as
        /// long as the window was open.</summary>
        static void SaveSites()
        {
            lock (Folder)
            {
                if (sitesKnown == null || !sitesDirty) return;
                sitesDirty = false;
                try { Store.Save("crash_sites.json", new Dictionary<string, object> { ["sites"] = sitesKnown }); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
        }

        static string ReadSite(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096))
            {
                var head = new byte[32];
                if (Deploy.Fill(f, head) < 32 || BitConverter.ToUInt32(head, 0) != 0x504D444D) return null;     // "MDMP"
                uint count = BitConverter.ToUInt32(head, 8), dirAt = BitConverter.ToUInt32(head, 12);
                if (count > 1000) return null;
                f.Seek(dirAt, SeekOrigin.Begin);
                var dir = new byte[count * 12];
                if (Deploy.Fill(f, dir) < dir.Length) return null;
                uint exAt = 0, modAt = 0;
                for (int i = 0; i < count; i++)
                {
                    uint type = BitConverter.ToUInt32(dir, i * 12), at = BitConverter.ToUInt32(dir, i * 12 + 8);
                    if (type == 6) exAt = at;          // the exception
                    if (type == 4) modAt = at;         // the modules
                }
                if (exAt == 0) return null;
                var rec = new byte[24];                // after the thread id: code, flags, record, address
                f.Seek(exAt + 8, SeekOrigin.Begin);
                if (Deploy.Fill(f, rec) < 24) return null;
                ulong address = BitConverter.ToUInt64(rec, 16);
                if (modAt != 0)
                {
                    var n = new byte[4];
                    f.Seek(modAt, SeekOrigin.Begin);
                    if (Deploy.Fill(f, n) < 4) return null;
                    uint mods = Math.Min(BitConverter.ToUInt32(n, 0), 4096u);
                    var table = new byte[mods * 108];
                    int got = Deploy.Fill(f, table);
                    for (int i = 0; i + 108 <= got; i += 108)
                    {
                        ulong b = BitConverter.ToUInt64(table, i);
                        uint size = BitConverter.ToUInt32(table, i + 8), nameAt = BitConverter.ToUInt32(table, i + 20);
                        if (address < b || address >= b + size) continue;
                        f.Seek(nameAt, SeekOrigin.Begin);
                        if (Deploy.Fill(f, n) < 4) break;
                        var chars = new byte[Math.Min(BitConverter.ToUInt32(n, 0), 1024u)];
                        Deploy.Fill(f, chars);
                        var module = Path.GetFileName(Encoding.Unicode.GetString(chars));
                        return module + "+0x" + (address - b).ToString("X");
                    }
                }
                return "0x" + address.ToString("X");
            }
        }

        /// <summary>The newest dump's place, and how many of the newest Recent dumps crashed at it.</summary>
        public static (string Site, int Times, int Of) SiteCount(string newest)
        {
            var site = SiteOf(Path.Combine(Folder, "dumps", newest));
            var recent = Crashes(Recent);
            int times = site == null ? 0 : recent.Count(c => SiteOf(Path.Combine(Folder, "dumps", c.File)) == site);
            SaveSites();
            return (site, times, recent.Count);
        }

        /// <summary>A deploy recorded: when, and the mods it put in the game, in load order.</summary>
        public static void Record(IEnumerable<string> mods)
        {
            var d = Store.Load("deploy_history.json");
            var list = Json.List(d, "deploys").OfType<Dictionary<string, object>>().Cast<object>().ToList();
            list.Add(new Dictionary<string, object> { ["time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ["mods"] = mods.Distinct().Cast<object>().ToList() });
            if (list.Count > 50) list = list.Skip(list.Count - 50).ToList();
            d["deploys"] = list;
            Store.Save("deploy_history.json", d);
        }
    }
}
