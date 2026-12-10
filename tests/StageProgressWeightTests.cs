using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>Stage weights: stages of unequal length fill the band by their own lengths, so a
    /// long stage takes most of the bar and a short one a sliver.</summary>
    public class StageProgressWeightTests
    {
        static int[] Weights(params int[] w) => w;

        [Fact]
        public void Equal_weights_keep_the_old_arithmetic()
        {
            var s = new StageProgress();
            s.Begin(Weights(1, 1, 1, 1));
            Assert.Equal(0, s.Done);
            Assert.Equal(4, s.Total);
            Assert.Equal(0, s.Share);
            s.Complete();
            Assert.Equal(0.25, s.Share);
            s.Complete();
            Assert.Equal(0.5, s.Share);
        }

        [Fact]
        public void A_long_stage_takes_most_of_the_bar()
        {
            // the deploy's shape: 1/8, 5/8, 1/8, 1/8
            var s = new StageProgress();
            s.Begin(Weights(1, 5, 1, 1));
            s.Complete();                       // stage 1 done: 1 of 8
            Assert.Equal(1 / 8.0, s.Share, 6);
            s.Complete();                       // stage 2 done: 6 of 8
            Assert.Equal(6 / 8.0, s.Share, 6);
            s.Complete();
            Assert.Equal(7 / 8.0, s.Share, 6);
            s.Complete();
            Assert.Equal(1.0, s.Share, 6);
        }

        [Fact]
        public void The_stage_in_hand_is_still_counted_in_stages()
        {
            var s = new StageProgress();
            s.Begin(Weights(1, 5, 1, 1));
            s.Complete();
            Assert.Equal(2, s.Current);
            Assert.Equal(4, s.Total);
        }

        [Fact]
        public void Zero_or_negative_weights_are_treated_as_one()
        {
            // (0, -3, 2) becomes (1, 1, 2): four units in all
            var s = new StageProgress();
            s.Begin(Weights(0, -3, 2));
            s.Complete();
            Assert.Equal(1 / 4.0, s.Share, 6);
            s.Complete();
            Assert.Equal(2 / 4.0, s.Share, 6);
            s.Complete();
            Assert.Equal(1.0, s.Share, 6);
        }

        [Fact]
        public void Completing_past_the_end_stays_full()
        {
            var s = new StageProgress();
            s.Begin(Weights(1, 5, 1, 1));
            for (int i = 0; i < 10; i++) s.Complete();
            Assert.Equal(4, s.Done);
            Assert.Equal(1.0, s.Share, 6);
        }

        [Fact]
        public void End_clears_the_piece()
        {
            var s = new StageProgress();
            s.Begin(Weights(1, 5, 1, 1));
            s.Complete();
            s.End();
            Assert.False(s.Active);
            Assert.Equal(0, s.Total);
            Assert.Equal(0, s.Share);
        }
    }
}
