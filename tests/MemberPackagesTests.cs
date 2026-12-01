using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Hd2Mod;
using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>Member packages (MemberPackages): a mod its author's site hands this
    /// member, free or paid, is checked there and updated from there; one not installed is never downloaded
    /// here. The plugin's two calls are stood in for by TestList
    /// and TestFetch.</summary>
    public class MemberPackagesTests : Fixture
    {
        const string G = "5b8e2c41-9d37-4f6a-b0e3-7c14a9d2f685";
        const string Key = "9df0ab47911f1c0565c2b8e1f1afa6af077b38b305ed288d10d4f1f6ed45aea58decd77ce17f1d75029dec1f9e8612c67a988f90ea50acbf6d913b468dd77d86f442d7b2884db33684ec1549379d4ec1428ac762cd636bf80d35af9cdbb744fadd974efdf692d1e77aab67055e092411d0a26ebbd0f857a4c82e00cb1391a7b16216bb1377eb52794643c2497a33ab289c1164b4bd63f8eecd20cf324d0fd6026b12ac2e7db9bb08ca34e5c5b6d70a26c1edf820df872375be20a7c9226f9e3171b2f7bb9ea3bdf7d2019c58f153d94adf1184f81c2fac091d1d4429f81cb982a0c5f01e6f597ad4a330548ee285d1beffe94de4ebdd11896197dd3e1073a055";
        readonly List<string> fetched = new List<string>();
        string offered = "1.2.0";

        public MemberPackagesTests()
        {
            MemberPackages.TestList = () => offered == null ? new List<Dictionary<string, object>>() : new List<Dictionary<string, object>>
            {
                new Dictionary<string, object>
                {
                    ["guid"] = G, ["name"] = "Super Holo HUD", ["version"] = offered, ["file"] = "Super Holo HUD v" + offered + " sealed keyed (Patreon).zip",
                    ["size"] = 100L, ["issuer"] = "license.example.org",
                },
            };
            MemberPackages.TestFetch = (guid, folder, progress) =>
            {
                fetched.Add(guid);
                var path = Path.Combine(folder, "Super Holo HUD v" + offered + " sealed keyed (Patreon).zip");
                WriteZip(path, offered);
                progress?.Invoke(100, 100);
                return path;
            };
        }

        public override void Dispose()
        {
            MemberPackages.TestList = null;
            MemberPackages.TestFetch = null;
            Recipes.TestText = null;
            base.Dispose();
        }

        static string Manifest(string guid, string targets = null) =>
            "{\"Version\":1,\"Guid\":\"" + guid + "\",\"Name\":\"Super Holo HUD\"" + (targets == null ? "" : ",\"Targets\":[\"" + targets + "\"]") + "}";

        static string License => Json.Write(new Dictionary<string, object> { ["protocol"] = 1L, ["issuer"] = "license.example.org", ["name"] = "Author", ["key"] = Key });

        void WriteZip(string path, string version)
        {
            using (var fs = File.Create(path))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var (name, bytes) in new[] { ("manifest.json", Bytes(Manifest(G))), ("hd2_license.json", Bytes(License)),
                                                      (A + ".patch_0", Archive((1, 7)) ), ("version.txt", Bytes(version)) })
                    using (var s = z.CreateEntry(name).Open()) s.Write(bytes, 0, bytes.Length);
            }
        }

        /// <summary>A member mod in the library, its version in its folder's name.</summary>
        Mod AddMember(string version, bool license = true, string guid = G, string targets = null)
        {
            var files = new Dictionary<string, byte[]> { [A + ".patch_0"] = Archive((1, 7)) };
            if (license) files["hd2_license.json"] = Bytes(License);
            Cli("add", Mod("Super Holo HUD v" + version + " sealed keyed (Patreon)", files, Manifest(guid, targets)), "--name", "Super Holo HUD v" + version);
            return Library.Load().Mods.Last();
        }

        [Fact]
        public void A_member_mod_is_checked_on_its_authors_site_and_updated_from_there()
        {
            var m = AddMember("1.0.0");
            var u = Updates.One(m);
            Assert.Equal(MemberPackages.Channel, u.Channel);
            Assert.Equal("update", u.Status);
            Assert.Equal("1.0.0", u.Current);
            Assert.Equal("1.2.0", u.Latest);

            var said = Cli("update", m.Id);
            Assert.Contains("updated", said);
            Assert.Equal(new[] { G }, fetched);
            var now = Library.Load().Mods.Single();
            Assert.Equal(m.Id, now.Id);                                      // the same mod, in its place
            Assert.Equal("1.2.0", File.ReadAllText(Path.Combine(now.Path, "version.txt")));
            Assert.Contains("v1.2.0", Path.GetFileName(now.Path));
            Assert.Empty(Directory.GetFiles(Store.ModsDir(), "*.zip"));     // the download is not kept
            Assert.Equal("current", Updates.One(now).Status);
        }

        [Fact]
        public void The_same_version_is_current_and_a_newer_one_installed_is_too()
        {
            Assert.Equal("current", Updates.One(AddMember("1.2.0")).Status);
            offered = "1.1.9";
            Assert.Equal("current", Updates.One(Library.Load().Mods.Single()).Status);
        }

        [Fact]
        public void A_mod_the_site_does_not_hand_this_member_is_not_checked_there()
        {
            // a build of the same mod for another game only (HellForge) shares the Guid
            var plain = AddMember("1.0.0", license: false, targets: "HellForge");
            Assert.Equal("hellforge", plain.For);
            Assert.NotEqual(MemberPackages.Channel, Updates.One(plain).Channel);
            // another author's member mod
            var other = AddMember("1.0.1", guid: "1f5366a3-557d-40ad-a821-553220c8588d");
            Assert.NotEqual(MemberPackages.Channel, Updates.One(other).Channel);
            // not signed in: the site lists nothing
            offered = null;
            Cli("remove", plain.Id);
            var mine = AddMember("1.0.2");
            var u = Updates.One(mine);
            Assert.NotEqual(MemberPackages.Channel, u.Channel);
            Assert.Equal("no_source", u.Status);
            Assert.Empty(fetched);
        }

        [Fact]
        public void A_free_mod_the_site_lists_is_updated_from_there_too()
        {
            // must-pass: a free mod (no license) of the official game
            var free = AddMember("1.0.0", license: false);
            var u = Updates.One(free);
            Assert.Equal(MemberPackages.Channel, u.Channel);
            Assert.Equal("update", u.Status);
            Assert.Contains("updated", Cli("update", free.Id));
            Assert.Equal(new[] { G }, fetched);
            // also when it says it is for the official game
            Cli("remove", free.Id);
            Assert.Equal(MemberPackages.Channel, Updates.One(AddMember("1.0.0", license: false, targets: "Official")).Channel);
        }

        [Fact]
        public void A_refusal_of_the_plugin_is_said_in_its_words()
        {
            var m = AddMember("1.0.0");
            MemberPackages.TestFetch = (g, f, p) => throw new ModError("Sign in as a member first.", "member_refused");
            Assert.Equal("member_refused", Refused("update", m.Id));
            Assert.Equal(m.Path, Library.Load().Mods.Single().Path);         // nothing changed
        }

        const string Plan = @"{""recipes"":[{""id"":""super-holo-hud"",""title"":""Super Holo HUD"",""steps"":[
            {""name"":""Member licenses plugin"",""plugin"":""HD2QD.License.dll""},
            {""name"":""Super Holo HUD"",""guid"":""" + G + @""",""main"":true}]}]}";

        [Fact]
        public void A_member_mod_not_installed_is_never_downloaded_here()
        {
            // update only (the user, 2026-12-01): an install list's step of a member mod is not got
            // from the members' site, though the plugin offers the package and the member is signed in
            Recipes.TestText = Plan;
            var hud = Recipes.Kept().Single().Steps.Single(s => s.Guid == G);
            Assert.DoesNotContain(MemberPackages.Channel, Recipes.AutoSites(hud));
            Assert.Empty(Recipes.AutoSites(hud));
            Assert.Empty(fetched);
        }
    }
}
