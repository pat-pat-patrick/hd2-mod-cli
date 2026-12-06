using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>A stage count for work whose length is known: the piece in hand is the
    /// stage after the finished ones, the share is what is done of the whole, and a
    /// stage past the total is still the total.</summary>
    public class StageProgressTests
    {
        [Fact]
        public void Begin_starts_at_stage_one_with_zero_share()
        {
            var stage = new StageProgress();
            stage.Begin(4);
            Assert.True(stage.Active);
            Assert.Equal(4, stage.Total);
            Assert.Equal(0, stage.Done);
            Assert.Equal(1, stage.Current);
            Assert.Equal(0, stage.Share);
        }

        [Fact]
        public void Complete_advances_stage_and_share()
        {
            var stage = new StageProgress();
            stage.Begin(4);
            stage.Complete();
            Assert.Equal(1, stage.Done);
            Assert.Equal(2, stage.Current);
            Assert.Equal(0.25, stage.Share);
        }

        [Fact]
        public void Completing_past_total_stays_at_total()
        {
            var stage = new StageProgress();
            stage.Begin(4);
            for (int i = 0; i < 4; i++) stage.Complete();
            Assert.Equal(4, stage.Done);
            Assert.Equal(4, stage.Current);
            Assert.Equal(1, stage.Share);

            stage.Complete();
            Assert.Equal(4, stage.Done);
            Assert.Equal(4, stage.Current);
            Assert.Equal(1, stage.Share);
        }

        [Fact]
        public void End_clears_active_state()
        {
            var stage = new StageProgress();
            stage.Begin(4);
            stage.Complete();
            stage.End();
            Assert.False(stage.Active);
            Assert.Equal(0, stage.Current);
        }
    }
}
