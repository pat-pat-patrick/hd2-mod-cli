namespace Hd2Mod
{
    /// <summary>The deploy's 5/8 stage in parts: the diff's two check passes fill 0..¼ and ¼..½,
    /// the writes fill ½..1. One home, so the GUI and its tests cannot drift.</summary>
    public static class DeployStage
    {
        public static double CheckPart(int i, int n, int phase)
            => phase == 0 ? (n <= 0 ? 0 : 0.25 * i / (double)n)
                          : (n <= 0 ? 0.5 : 0.25 + 0.25 * i / (double)n);

        public static double FilePart(int i, int n) => 0.5 + (n <= 0 ? 0 : 0.5 * i / (double)n);
    }
}
