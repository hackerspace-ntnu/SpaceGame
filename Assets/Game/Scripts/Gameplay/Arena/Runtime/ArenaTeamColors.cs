using UnityEngine;
using SpaceGame.Characters;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// The colour each arena side wears on screen and in the world: the lobby's team colour, or —
    /// when the arena was entered by pressing Play, with no lobby and so no colours — the colours
    /// a fresh lobby would have handed out, so the two sides never come out the same.
    /// </summary>
    public static class ArenaTeamColors
    {
        private static readonly int[] DefaultSwatches =
            TeamColorRules.DefaultColors(ArenaRules.TeamCount, SuitPalette.Count);

        public static Color Of(int team)
        {
            if (VersusSession.IsActive) return SuitPalette.ColorOf(VersusSession.ColorOf(team));

            return team >= 0 && team < DefaultSwatches.Length
                ? SuitPalette.ColorOf(DefaultSwatches[team])
                : SuitPalette.ColorOf(0);
        }
    }
}
