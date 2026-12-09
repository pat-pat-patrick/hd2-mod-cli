using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>Where the state read's own passes sit inside stage 3 of the band: each step
    /// takes a slice, the count fills it, and the steps meet end to end. The boundaries are
    /// compared to ten places: they are literals, and the arithmetic is the same formula.</summary>
    public class StageReadTests
    {
        static void Is(double expected, double actual) => Assert.Equal(expected, actual, 10);

        [Fact]
        public void Each_step_starts_where_the_previous_ends()
        {
            Is(0.10, StageRead.Share(0, 0, 10));
            Is(0.45, StageRead.Share(0, 10, 10));
            Is(0.45, StageRead.Share(1, 0, 10));
            Is(0.65, StageRead.Share(1, 10, 10));
            Is(0.65, StageRead.Share(2, 0, 10));
            Is(0.72, StageRead.Share(2, 10, 10));
            Is(0.72, StageRead.Share(3, 0, 10));
            Is(0.95, StageRead.Share(3, 10, 10));
        }

        [Fact]
        public void Share_is_monotonic_inside_a_step()
        {
            double last = StageRead.Share(3, 0, 10);
            for (int i = 1; i <= 10; i++)
            {
                double share = StageRead.Share(3, i, 10);
                Assert.True(share > last, "share fell at " + i);
                Assert.InRange(share, 0.72, 0.95);
                last = share;
            }
        }

        [Fact]
        public void Zero_denominator_is_the_start_of_the_step()
        {
            Is(0.45, StageRead.Share(1, 5, 0));
        }

        [Fact]
        public void Unknown_steps_clamp_to_the_last_slice()
        {
            Is(0.95, StageRead.Share(9, 10, 10));
        }
    }
}
