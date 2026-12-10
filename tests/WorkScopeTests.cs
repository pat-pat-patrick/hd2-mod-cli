using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>One user operation is one scope: short steps accumulate into a single
    /// elapsed time, idle after the last step is not work, and a short grace bridges steps.</summary>
    public class WorkScopeTests
    {
        [Fact]
        public void First_note_starts_the_scope()
        {
            var work = new WorkScope();
            work.Note(1000);
            Assert.True(work.Active);
        }

        [Fact]
        public void Repeated_notes_accumulate_elapsed()
        {
            var work = new WorkScope();
            work.Note(1000);
            work.Note(1080);
            work.Note(1160);
            Assert.True(work.Active);
            Assert.Equal(160, work.ElapsedMs(1160));
        }

        [Fact]
        public void Idle_after_the_last_note_is_not_counted()
        {
            var work = new WorkScope();
            work.Note(1000);
            Assert.Equal(0, work.ElapsedMs(2000));
        }

        [Fact]
        public void Tick_ends_the_scope_after_the_gap()
        {
            var work = new WorkScope();
            work.Note(1000);
            work.Note(1100);
            work.Tick(1350, 250);
            Assert.False(work.Active);
            Assert.Equal(100, work.ElapsedMs(9999));
        }

        [Fact]
        public void Tick_keeps_the_scope_inside_the_gap()
        {
            var work = new WorkScope();
            work.Note(1000);
            work.Tick(1249, 250);
            Assert.True(work.Active);
        }

        [Fact]
        public void Reset_clears_the_scope()
        {
            var work = new WorkScope();
            work.Note(1000);
            work.Note(1100);
            work.Reset();
            Assert.False(work.Active);
            Assert.Equal(0, work.ElapsedMs(2000));
        }
    }
}
