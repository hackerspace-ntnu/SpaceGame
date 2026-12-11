// How fast a body may move under its own power, asked by every mover.
//
// GroundGrip's sibling, in the same leaf assembly for the same reason: the player is in
// Assembly-CSharp, NavMesh creatures are too, legged rigs are in SpaceGame.Locomotion, and a seam
// that lived with any one of them could be asked only by it.
using System.Collections.Generic;
using UnityEngine;

namespace SpaceGame.Gameplay
{
    /// <summary>
    /// The one place a mover asks "how much of my top speed may I use".
    ///
    /// <para>
    /// The slowest answer wins rather than the answers multiplying: two sources that each mean
    /// "you are at a third of your speed" are one state of the body, not a ninth.
    /// </para>
    /// </summary>
    public static class MoveSpeed
    {
        /// <summary>Unslowed. The answer for a body no source has anything to say about.</summary>
        public const float Full = 1f;

        private static readonly List<ISpeedSource> Sources = new List<ISpeedSource>();

        // Enter-play-mode options are on in this project, so a list left holding last session's
        // chills would answer for bodies that no longer exist. Same reset as GroundGrip's.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForNewSession() => Sources.Clear();

        public static void Add(ISpeedSource source)
        {
            if (source == null || Sources.Contains(source)) return;
            Sources.Add(source);
        }

        public static void Remove(ISpeedSource source)
        {
            if (source != null) Sources.Remove(source);
        }

        /// <summary>The share of its top speed <paramref name="body"/> may use right now, 0 to 1.</summary>
        public static float For(GameObject body)
        {
            if (body == null || Sources.Count == 0) return Full;

            float speed = Full;
            for (int i = 0; i < Sources.Count; i++)
            {
                float reported = Sources[i].SpeedFor(body);
                if (reported < speed) speed = reported;
            }

            return speed < 0f ? 0f : speed;
        }
    }
}
