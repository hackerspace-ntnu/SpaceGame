using UnityEngine;

namespace SpaceGame.Gameplay
{
    /// <summary>
    /// Something that scales how fast a body may travel under its own power.
    ///
    /// <para>
    /// The second question every mover asks beside <see cref="IGripSource"/>'s, and asked the same
    /// way for the same reasons: a condition on the body (the Frost Lance's chill) answers it, the
    /// machine that owns the mover reads it on the frame it moves, and nothing ever writes a
    /// velocity from outside. Grip is what a foot can push against; this is how hard the legs can
    /// push at all — a chilled body still stops and turns on a sixpence, it just cannot get up to
    /// speed.
    /// </para>
    /// </summary>
    public interface ISpeedSource
    {
        /// <summary>
        /// The share of its normal top speed <paramref name="body"/> keeps, as a multiplier.
        /// Return <see cref="MoveSpeed.Full"/> for a body this source has nothing to say about —
        /// every source is asked about every mover, so "not mine" must be cheap.
        /// </summary>
        float SpeedFor(GameObject body);
    }
}
