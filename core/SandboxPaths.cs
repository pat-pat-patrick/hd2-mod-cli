namespace Hd2Mod
{
    /// <summary>Whether a path is really inside a root: both made full, the root separator-
    /// terminated so a sibling named like the root is not taken for inside it, and a drive root
    /// never a sandbox (with TEMP=C:\ every path would otherwise count as inside).</summary>
    public static class SandboxPaths
    {
        public static bool Inside(string path, string root)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return false;
                var r = System.IO.Path.GetFullPath(root).TrimEnd('\\') + "\\";
                if (System.IO.Path.GetPathRoot(r) == r) return false;
                return (System.IO.Path.GetFullPath(path).TrimEnd('\\') + "\\")
                    .StartsWith(r, System.StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }
}
