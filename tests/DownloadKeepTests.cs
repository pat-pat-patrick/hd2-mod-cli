using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>What a download refused by a busy window keeps: an unpacked update's folder is
    /// the mod, its archive a second copy; a member package has no folder, so the archive is it.</summary>
    public class DownloadKeepTests
    {
        [Fact]
        public void An_unpacked_update_keeps_the_folder_and_drops_the_zip()
        {
            Assert.Equal(("a_0123abcd", true), DownloadKeep.Of("a.zip", "a_0123abcd"));
        }

        [Fact]
        public void A_member_package_keeps_its_archive()
        {
            Assert.Equal(("a.member", false), DownloadKeep.Of("a.member", null));
        }
    }
}
