using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hd2Mod;
using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>The deploy's diff reports its two real passes before any file is written, so the
    /// window's stage fills while the library is being checked, not only when the files land.</summary>
    public class DeployCheckProgress : Fixture
    {
        [Fact]
        public void Compute_counts_the_planned_files_then_the_pending_ones()
        {
            Cli("add", Mod("Scope", Files((A + ".patch_0", "one"), (B + ".patch_0", "two"))));
            var events = new List<(int Done, int All, int Phase)>();
            var d = Deploy.Compute(Library.Load(), Game, false, null, (i, n, phase) => events.Add((i, n, phase)));

            var planned = events.Where(e => e.Phase == 0).ToList();
            Assert.Equal((0, d.All.Count, 0), planned.First());
            Assert.Equal((d.All.Count, d.All.Count, 0), planned.Last());
            for (int i = 1; i < planned.Count; i++) Assert.Equal(planned[i - 1].Done + 1, planned[i].Done);

            int todo = d.Moves.Count + d.Writes.Count;
            var matching = events.Where(e => e.Phase == 1).ToList();
            Assert.Equal((0, todo, 1), matching.First());
            Assert.Equal((todo, todo, 1), matching.Last());
        }

        [Fact]
        public void The_checks_are_reported_before_the_writes()
        {
            Cli("add", Mod("Scope", Files((A + ".patch_0", "one"))));
            var said = new List<string>();
            Deploy.Run(Library.Load(), Game,
                       progress: (i, n) => said.Add("write"),
                       check: (i, n, phase) => said.Add("check" + phase));

            int firstWrite = said.IndexOf("write");
            Assert.True(firstWrite > 0);
            Assert.DoesNotContain(said.Skip(firstWrite), x => x.StartsWith("check"));
            Assert.Contains("check0", said);
            Assert.Contains("check1", said);
        }

        /// <summary>A rename goes through a temp name, so it is two touches: the footer's last
        /// count is the work's end, never past it ("2 of 1 files written").</summary>
        [Fact]
        public void A_move_counts_its_two_touches_so_the_progress_ends_at_all()
        {
            Cli("add", Mod("One", Files((A + ".patch_0", "one"))));
            Cli("add", Mod("Two", Files((A + ".patch_0", "two"))));
            Cli("deploy");
            Cli("disable", "One");
            var said = new List<(int Done, int All)>();
            var r = Deploy.Run(Library.Load(), Game, progress: (i, n) => said.Add((i, n)));

            Assert.True(r.Moved > 0, "the deploy renamed a file");
            Assert.Equal(said.Last().All, said.Last().Done);
        }

        /// <summary>Deleting mods from the disk names each folder as it goes, so the window's
        /// footer can say which mod's folder is being deleted (3/8: name).</summary>
        [Fact]
        public void DeleteMods_names_each_folder_as_it_goes()
        {
            Cli("add", Mod("One", Files((A + ".patch_0", "one"))));
            Cli("add", Mod("Two", Files((B + ".patch_0", "two"))));
            Deploy.Run(Library.Load(), Game);
            var lib = Library.Load();
            var going = lib.Mods.ToList();
            var said = new List<(int Done, int All)>();
            var (_, bytes, failed) = Ops.DeleteMods(lib, going, Game, (i, n) => said.Add((i, n)));

            Assert.Empty(failed);
            Assert.True(bytes > 0);
            Assert.Equal(new[] { (0, 2), (1, 2), (2, 2) }, said);
            Assert.False(Directory.Exists(going[0].Path));
            Assert.False(Directory.Exists(going[1].Path));
        }
    }
}
