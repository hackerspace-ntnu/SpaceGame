using System;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// The rules of the artifact draft: before every round each player is dealt
    /// <see cref="HandSize"/> cards and keeps the artifact on the one they pick for the rest of the
    /// match. A player holds at most a capacity of drafted artifacts; once they are at it, a new
    /// pick pushes out their oldest, or they keep what they have. Unity-free so the EditMode suite
    /// can pin it.
    /// </summary>
    public static class ArenaDraft
    {
        /// <summary>Cards in a hand. Also the number of card fields on the wire, so changing it changes the wire.</summary>
        public const int HandSize = 3;

        /// <summary>A hand nobody has chosen from yet.</summary>
        public const int Undecided = -1;

        /// <summary>The choice to take no card and keep the drafted artifacts already held. Only open with a full loadout.</summary>
        public const int Keep = -2;

        /// <summary>
        /// Which of a player's drafted artifacts, oldest first, a new pick replaces: the oldest
        /// (0) once they hold <paramref name="capacity"/> of them, or -1 while there is room.
        /// </summary>
        public static int Replaced(int drafted, int capacity) => drafted >= Math.Max(1, capacity) ? 0 : -1;

        /// <summary>
        /// Whether <paramref name="choice"/> may be taken from a hand of <paramref name="cards"/>:
        /// one of its cards, or <see cref="Keep"/> when the loadout is full. Keeping with room to
        /// spare would only throw a free artifact away, so it is not offered.
        /// </summary>
        public static bool IsValid(int choice, int cards, bool loadoutFull) =>
            (choice >= 0 && choice < cards) || (choice == Keep && loadoutFull);

        /// <summary>
        /// What a player who let the clock run out is given: a random card, so nobody starts a round
        /// a pick behind for being slow — unless their loadout is full, where any card would throw
        /// away an artifact they chose, so they keep what they have. A hand with no cards keeps too.
        /// </summary>
        /// <param name="random">A uniform number in [0, 1].</param>
        public static int OnTimeout(int cards, bool loadoutFull, Func<double> random)
        {
            if (loadoutFull || cards <= 0) return Keep;
            return Math.Min(cards - 1, (int)(random() * cards));
        }
    }
}
