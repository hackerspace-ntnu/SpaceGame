namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// What takes a round. Chosen by the host on the arena rules page, carried in the lobby, and
    /// replicated in <c>ArenaMatchState</c>. Replicated and stored in the lobby as a number, so
    /// append only.
    /// </summary>
    public enum ArenaMode : byte
    {
        /// <summary>Last side standing. A death is out until the next round.</summary>
        Elimination = 0,

        /// <summary>
        /// One flag at the centre; the side that carries it into its own base takes the round. The
        /// dead come back at their base after a wait, and a round that runs out of time is a draw.
        /// </summary>
        CaptureTheFlag = 1
    }

    public static class ArenaModes
    {
        public const int Count = 2;

        /// <summary>A stored number read back as a mode. Unknown values (a newer build's mode) read as <see cref="ArenaMode.Elimination"/>.</summary>
        public static ArenaMode FromIndex(int index) =>
            index >= 0 && index < Count ? (ArenaMode)index : ArenaMode.Elimination;

        public static string DisplayName(this ArenaMode mode) =>
            mode == ArenaMode.CaptureTheFlag ? "Capture the flag" : "Elimination";
    }

    /// <summary>
    /// The mode the arena about to load was set up with, carried across the load from the lobby
    /// the way <c>VersusSession</c> carries the teams. Only the server reads it, once, when the
    /// match spawns; every other peer learns the mode from the replicated match state.
    /// </summary>
    public static class ArenaSession
    {
        public static bool HasMode { get; private set; }

        public static ArenaMode Mode { get; private set; }

        public static void Adopt(ArenaMode mode)
        {
            HasMode = true;
            Mode = mode;
        }

        public static void Clear()
        {
            HasMode = false;
            Mode = ArenaMode.Elimination;
        }
    }
}
