using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>Which of a long run of counted items is worth saying: the first of each phase,
    /// each whole percent, and always the last item, so the line ends exact.</summary>
    public class PctGateTests
    {
        [Fact]
        public void The_first_item_of_a_phase_is_said()
        {
            Assert.True(new PctGate().Take(0.0, 0, 10, 0));
        }

        [Fact]
        public void Items_inside_one_percent_are_said_once()
        {
            var gate = new PctGate();
            for (int i = 1; i < 10; i++)
                Assert.Equal(i == 1, gate.Take(i / 1000.0, i, 100, 0));
        }

        [Fact]
        public void The_last_item_is_always_said()
        {
            var gate = new PctGate();
            Assert.True(gate.Take(0.5, 5, 10, 0));
            Assert.False(gate.Take(0.5, 6, 10, 0));
            Assert.True(gate.Take(0.5, 10, 10, 0));
        }

        /// <summary>2026-12-07: the deploy's second pass starts at the percent the first ended on;
        /// without this its first matched item was skipped and the line stalled.</summary>
        [Fact]
        public void A_new_phase_is_said_even_at_the_same_percent()
        {
            var gate = new PctGate();
            Assert.True(gate.Take(0.25, 10, 10, 0));
            Assert.True(gate.Take(0.25, 1, 10, 1));
        }

        [Fact]
        public void A_new_phase_suppresses_repeats_inside_its_first_percent()
        {
            var gate = new PctGate();
            Assert.True(gate.Take(0.25, 10, 10, 0));
            Assert.True(gate.Take(0.25, 1, 10, 1));
            Assert.False(gate.Take(0.251, 2, 10, 1));
        }
    }
}
