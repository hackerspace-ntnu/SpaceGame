using System;
using UnityEngine;

namespace SpaceGame.Items
{
    /// <summary>
    /// A gun's rounds: how many are loaded, how they come back, and the reload when it runs dry. The
    /// Frost Lance's five coolant vials (one back at a time once the trigger rests, a frost lock when
    /// empty) and the Gravity Revolver's six chambers (all back at once after a reload) are the same
    /// rule with different numbers.
    ///
    /// <para>
    /// <b>A function of time, not a ticking counter.</b> It stores the rounds left after the last
    /// shot and when that was, and answers "how many now" from the clock — so nothing has to tick
    /// it, a copy that has not been looked at for a minute is still right, and two machines that saw
    /// the same shots agree.
    /// </para>
    /// <para>
    /// <b>The owner keeps the count that matters.</b> The holder's machine asks <see cref="TryFire"/>
    /// before the shot leaves and sends the answer with it; every other machine's copy only mirrors
    /// the shots it is told about, for the gun's own readout (the vials, the drum). That is the
    /// pellet gun's refire rule, with a count instead of a cooldown.
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class ShotMagazine
    {
        private const string RoundsKey = "rounds";
        private const string ReloadKey = "reload";

        [Tooltip("Rounds when full.")]
        [SerializeField, Min(1)] private int capacity = 6;

        [Tooltip("Seconds after the last shot before rounds start coming back one at a time.")]
        [SerializeField, Min(0f)] private float trickleDelay = 1f;

        [Tooltip("Seconds per round coming back while the trigger rests. 0 for a gun that only " +
                 "reloads when it is empty.")]
        [SerializeField, Min(0f)] private float trickleSeconds;

        [Tooltip("Seconds the gun cannot fire after its last round, before it is full again.")]
        [SerializeField, Min(0f)] private float reloadSeconds = 1.1f;

        private int roundsAfterShot = -1;
        private float lastShot = float.NegativeInfinity;
        private float reloadEnds = float.NegativeInfinity;

        public ShotMagazine() { }

        public ShotMagazine(int capacity, float trickleDelay, float trickleSeconds, float reloadSeconds)
        {
            this.capacity = Mathf.Max(1, capacity);
            this.trickleDelay = Mathf.Max(0f, trickleDelay);
            this.trickleSeconds = Mathf.Max(0f, trickleSeconds);
            this.reloadSeconds = Mathf.Max(0f, reloadSeconds);
        }

        public int Capacity => capacity;

        /// <summary>Is the gun in its reload at <paramref name="now"/>?</summary>
        public bool Reloading(float now) => now < reloadEnds;

        /// <summary>How far through the reload, 0 → 1, or 1 when not reloading.</summary>
        public float ReloadProgress(float now) =>
            !Reloading(now) || reloadSeconds <= 0f ? 1f : 1f - (reloadEnds - now) / reloadSeconds;

        /// <summary>Rounds loaded at <paramref name="now"/>.</summary>
        public int Rounds(float now)
        {
            if (roundsAfterShot < 0) return capacity;
            if (Reloading(now)) return 0;
            if (roundsAfterShot == 0) return capacity;   // the reload has finished

            if (trickleSeconds <= 0f) return roundsAfterShot;

            float resting = now - lastShot - trickleDelay;
            int back = resting > 0f ? Mathf.FloorToInt(resting / trickleSeconds) : 0;
            return Mathf.Min(capacity, roundsAfterShot + back);
        }

        /// <summary>
        /// How far the next round is through coming back, 0 → 1: a vial filling. 0 when full, empty
        /// or still inside the delay.
        /// </summary>
        public float TrickleProgress(float now)
        {
            if (trickleSeconds <= 0f || Reloading(now) || Rounds(now) >= capacity) return 0f;

            float resting = now - lastShot - trickleDelay;
            return resting <= 0f ? 0f : Mathf.Repeat(resting, trickleSeconds) / trickleSeconds;
        }

        /// <summary>Spend a round at <paramref name="now"/>. False, and nothing spent, when there is none.</summary>
        public bool TryFire(float now)
        {
            int rounds = Rounds(now);
            if (rounds <= 0) return false;

            roundsAfterShot = rounds - 1;
            lastShot = now;
            if (roundsAfterShot == 0) reloadEnds = now + reloadSeconds;
            return true;
        }

        /// <summary>
        /// Write what the gun holds into its slot. Saved as a count and seconds of reload left, never
        /// as clock times: the clock does not survive a load, and a reload is worth finishing.
        /// </summary>
        public void Capture(ItemState state, float now)
        {
            // Written even when full: the slot keeps what an earlier capture put there, and a full
            // gun left reading "two rounds" from last time would come back half empty.
            state.Set(RoundsKey, Rounds(now));
            state.Set(ReloadKey, Reloading(now) ? reloadEnds - now : 0f);
        }

        /// <summary>Take back what <see cref="Capture"/> wrote. A slot with nothing written is a full gun.</summary>
        public void Restore(ItemState state, float now)
        {
            if (state == null || !state.Has(RoundsKey)) return;

            float reload = state.GetFloat(ReloadKey);
            roundsAfterShot = Mathf.Clamp(state.GetInt(RoundsKey), 0, capacity);
            lastShot = now;
            reloadEnds = reload > 0f ? now + reload : float.NegativeInfinity;

            // Restored mid-nothing: a gun saved empty but not reloading is a gun about to reload.
            if (roundsAfterShot == 0 && reload <= 0f) roundsAfterShot = capacity;
        }
    }
}
