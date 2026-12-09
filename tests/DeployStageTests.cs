using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>The deploy's 5/8 stage in parts: the diff's two check passes fill 0..¼ and
    /// ¼..½, the writes fill ½..1. The GUI's band and these tests read the same math.</summary>
    public class DeployStageTests
    {
        [Fact]
        public void Check_part_starts_at_zero()
        {
            Assert.Equal(0.0, DeployStage.CheckPart(0, 10, 0));
            Assert.Equal(0.0, DeployStage.CheckPart(0, 0, 0));   // n <= 0: an empty pass is the start
        }

        [Fact]
        public void Check_part_ends_the_first_pass_at_a_quarter()
        {
            Assert.Equal(0.25, DeployStage.CheckPart(10, 10, 0));
        }

        [Fact]
        public void Check_part_spans_the_second_pass_from_a_quarter_to_a_half()
        {
            Assert.Equal(0.25, DeployStage.CheckPart(0, 10, 1));   // n > 0, i = 0
            Assert.Equal(0.5, DeployStage.CheckPart(10, 10, 1));
            Assert.Equal(0.5, DeployStage.CheckPart(5, 5, 1));
            Assert.Equal(0.5, DeployStage.CheckPart(0, 0, 1));     // n <= 0: the pass is over at once
        }

        [Fact]
        public void File_part_spans_half_to_one()
        {
            Assert.Equal(0.5, DeployStage.FilePart(0, 10));
            Assert.Equal(1.0, DeployStage.FilePart(10, 10));
            Assert.Equal(0.5, DeployStage.FilePart(0, 0));         // n <= 0: no writes, the stage stays at half
        }
    }
}
