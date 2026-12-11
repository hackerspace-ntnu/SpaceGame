using System;
using System.Collections.Generic;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// Weighted picks from a list of weights, without replacement: what a weapon pad rolls when it
    /// puts a weapon down (one pick), and what the artifact draft deals as a hand of cards (several,
    /// never the same one twice). Unity-free, with the random source passed in, so the EditMode
    /// suite can pin it.
    /// </summary>
    public static class WeightedDraw
    {
        /// <summary>
        /// Fills <paramref name="into"/> with up to <paramref name="count"/> distinct indices into
        /// <paramref name="weights"/>, each drawn in proportion to its weight among those not yet
        /// drawn. A weight of zero or less is never drawn. Fewer than <paramref name="count"/> come
        /// back when fewer entries than that can be drawn at all.
        /// </summary>
        /// <param name="random">A uniform number in [0, 1]. 1 is allowed and lands on the last entry.</param>
        public static void Draw(IReadOnlyList<float> weights, int count, Func<double> random, List<int> into)
        {
            into.Clear();

            for (int n = 0; n < count; n++)
            {
                double total = 0d;
                for (int i = 0; i < weights.Count; i++)
                    if (CanDraw(weights, i, into)) total += weights[i];

                if (total <= 0d) return;

                double roll = random() * total;
                int drawn = -1;

                for (int i = 0; i < weights.Count; i++)
                {
                    if (!CanDraw(weights, i, into)) continue;

                    // Rounding can leave a sliver of the roll past the last bucket; it belongs to
                    // the last entry that could be drawn.
                    drawn = i;
                    roll -= weights[i];
                    if (roll < 0d) break;
                }

                into.Add(drawn);
            }
        }

        private static bool CanDraw(IReadOnlyList<float> weights, int index, List<int> drawn) =>
            weights[index] > 0f && !drawn.Contains(index);
    }
}
