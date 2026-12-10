namespace Hd2Mod
{
    /// <summary>What a download refused by a busy window keeps, and whether its archive goes:
    /// an unpacked update's folder is the mod and the archive is a second copy; a member package
    /// has no folder, so the archive itself is the kept mod.</summary>
    public static class DownloadKeep
    {
        public static (string Kept, bool DropArchive) Of(string archive, string unpacked)
            => unpacked != null ? (unpacked, true) : (archive, false);
    }
}
