using System.Collections.Generic;
using System.Linq;
using Hd2Mod;
using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>A state read reports its own four passes with real counts, so the window's band
    /// moves inside the read (the conflict pass, its archive scan, the cards, the per-mod
    /// details) instead of sitting still on its stage.</summary>
    public class StateProgressTests : Fixture
    {
        [Fact]
        public void Build_reports_its_four_passes_with_real_counts()
        {
            Cli("add", Mod("One", new Dictionary<string, byte[]> { [A + ".patch_0"] = Archive(Bytes("one's own"), (1, 101)) }));
            Cli("add", Mod("Two", new Dictionary<string, byte[]> { [A + ".patch_0"] = Archive(Bytes("two's own"), (1, 101)) }));

            var events = new List<(int Step, int Done, int All)>();
            StateDoc.Progress = (s, d, a) => events.Add((s, d, a));
            var json = StateDoc.Build(Library.Load(), Game);
            StateDoc.Progress = null;

            Assert.NotNull(json);
            Assert.Equal(new[] { 0, 1, 2, 3 }, events.Select(e => e.Step).Distinct().OrderBy(s => s).ToArray());
            foreach (var step in events.GroupBy(e => e.Step))
            {
                Assert.Equal(step.Last().All, step.Last().Done);
                for (int i = 1; i < step.Count(); i++)
                    Assert.True(step.ElementAt(i).Done >= step.ElementAt(i - 1).Done,
                                "step " + step.Key + ": " + step.ElementAt(i - 1).Done + " then " + step.ElementAt(i).Done);
            }
            Assert.Equal(2, events.Last(e => e.Step == 3).All);      // two mods read
        }
    }
}
