using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>Whether a path is really inside the temp root the harnesses write in. The
    /// guard exists so a run without HD2MOD_HOME cannot clear the player's library; with
    /// TEMP=C:\ every path on the drive would otherwise count as inside it.</summary>
    public class SandboxPathsTests
    {
        [Fact]
        public void A_path_under_the_root_is_inside()
        {
            Assert.True(SandboxPaths.Inside(@"C:\Users\x\AppData\Local\Temp\sb\mods",
                                            @"C:\Users\x\AppData\Local\Temp"));
            Assert.True(SandboxPaths.Inside(@"C:\Users\x\AppData\Local\Temp\sb\mods\",
                                            @"C:\Users\x\AppData\Local\Temp\"));
            Assert.True(SandboxPaths.Inside(@"C:\Users\x\AppData\Local\Temp\sb\mods",
                                            @"C:\Users\x\AppData\Local\Temp\"));
            Assert.True(SandboxPaths.Inside(@"C:\Users\x\AppData\Local\Temp\sb\mods\",
                                            @"C:\Users\x\AppData\Local\Temp"));
        }

        [Fact]
        public void A_sibling_named_like_the_root_is_not_inside()
        {
            Assert.False(SandboxPaths.Inside(@"C:\Users\x\AppData\Local\Temp-evil\mods",
                                             @"C:\Users\x\AppData\Local\Temp"));
            Assert.False(SandboxPaths.Inside(@"C:\Users\x\AppData\Local\Temp-evil\mods",
                                             @"C:\Users\x\AppData\Local\Temp\"));
        }

        [Fact]
        public void A_drive_root_is_never_a_sandbox()
        {
            Assert.False(SandboxPaths.Inside(@"C:\Windows", @"C:\"));
            Assert.False(SandboxPaths.Inside(@"C:\", @"C:\"));
            Assert.False(SandboxPaths.Inside(@"C:\Windows", @"C:"));
        }

        [Fact]
        public void Empty_paths_are_not_inside()
        {
            Assert.False(SandboxPaths.Inside(null, @"C:\Temp"));
            Assert.False(SandboxPaths.Inside(@"", @"C:\Temp"));
            Assert.False(SandboxPaths.Inside(@"C:\Temp\a", ""));
            Assert.False(SandboxPaths.Inside(@"C:\Temp\a", null));
        }

        [Fact]
        public void The_root_itself_is_inside()
        {
            Assert.True(SandboxPaths.Inside(@"C:\Temp", @"C:\Temp"));
            Assert.True(SandboxPaths.Inside(@"C:\Temp\", @"C:\Temp"));
        }
    }
}
