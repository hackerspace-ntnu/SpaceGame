using System;
using UnityEngine;

namespace SpaceGame.Gameplay.Status
{
    /// <summary>
    /// Wrapped in a Gravity Revolver's bubble: carried up off the ground and held there, bobbing,
    /// until the bubble pops on its own clock or is shot apart — and then dropped.
    ///
    /// <para>
    /// <b>The bubble takes the hits, not the body.</b> While it holds, damage aimed at the body is
    /// soaked into the bubble's own <see cref="BubbleHealth"/>; once that is gone the bubble bursts
    /// and the rest of the hit lands. So anybody can end it early — a teammate to bring a friend
    /// down before the drop gets long, an enemy to drop them onto the sand sooner — and the person
    /// inside is not a free target for ten seconds (GDC-L1-BAL-0004).
    /// </para>
    /// <para>
    /// <b>A floating player keeps their eyes and hands.</b> They cannot walk, jump or dash — the
    /// lift owns the body — but they can look round and use what they are holding, so the bubble is
    /// a bad position to be in, not a turn spent watching (GDC-L1-MP-0002). A creature, which has
    /// no such half-measure, is simply suppressed for the duration.
    /// </para>
    /// <para>
    /// The look and the lift are both derived from the flag on every machine, by
    /// <see cref="GravityBubbleShell"/> and <see cref="GravityLift"/>; nothing of either travels.
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class FloatingStatus : StatusBehaviour, IDamageFilter
    {
        /// <summary>Ten seconds, the revolver's whole promise.</summary>
        private const float DefaultDuration = 10f;

        public FloatingStatus() : base(DefaultDuration) { }

        [Tooltip("Damage the bubble soaks before it bursts and lets the rest of the hit through.")]
        [SerializeField] private int bubbleHealth = 50;

        /// <summary>The rise and bob a bubble carries its body through. Read by <see cref="GravityLift"/>.</summary>
        [Serializable]
        public struct Lift
        {
            [Tooltip("Metres above where the bubble closed that the body is carried to.")]
            public float height;

            [Tooltip("Time constant of the rise: about two thirds of the height after this many " +
                     "seconds. Eased in, so the body leaves the sand gently and then hangs.")]
            public float riseSeconds;

            [Tooltip("Half-height of the bob once the body hangs, in metres.")]
            public float bobHeight;

            [Tooltip("Seconds per bob.")]
            public float bobSeconds;

            [Tooltip("How hard the body is pulled onto the curve, per second of error.")]
            public float stiffness;

            [Tooltip("How fast any horizontal speed bleeds away, per second: the bubble drifts to rest.")]
            public float horizontalDamping;

            public static Lift Default => new Lift
            {
                height = 4.6f, riseSeconds = 2.6f, bobHeight = 0.18f, bobSeconds = 2.4f,
                stiffness = 6f, horizontalDamping = 2.5f,
            };

            /// <summary>Height above the closing point after <paramref name="seconds"/> in the bubble.</summary>
            public float HeightAt(float seconds)
            {
                if (riseSeconds <= 0f) return height;

                float rise = height * (1f - Mathf.Exp(-seconds / riseSeconds));
                float bobIn = Mathf.Clamp01(seconds / riseSeconds);
                float bob = bobSeconds > 0f ? Mathf.Sin(seconds * 2f * Mathf.PI / bobSeconds) : 0f;
                return rise + bobHeight * bobIn * bob;
            }
        }

        [Tooltip("How the bubble carries the body up. See GravityLift.")]
        [SerializeField] private Lift lift = Lift.Default;

        /// <summary>This body's lift. See <see cref="Lift"/>.</summary>
        public Lift Tuning => lift;

        /// <summary>How much damage the bubble takes for the body inside before it bursts.</summary>
        public int BubbleHealth => bubbleHealth;

        private HealthComponent shielded;
        private StatusReceiver floating;
        private int bubbleLeft;
        private bool burst;

        public override StatusKind Kind => StatusKind.Floating;

        /// <summary>A creature in a bubble does nothing; a player's own lift holds their legs.</summary>
        public override bool Suppresses => true;

        /// <summary>
        /// Never refreshed. A second bubble shot into a floating body would otherwise hand it ten
        /// more seconds in the air, and two revolvers could keep a player up for the whole round.
        /// </summary>
        public override bool CanApply(StatusReceiver body, bool running) => !running;

        public override void OnApplied(StatusReceiver body)
        {
            StatusShell.Ensure<GravityBubbleShell>(body);
            GravityLift.Ensure(body);

            // The soak is billed where damage is decided, and nowhere else: a client never runs
            // HealthComponent.Damage for a body it does not simulate.
            if (!body.Decides) return;

            floating = body;
            bubbleLeft = bubbleHealth;
            burst = false;
            shielded = body.Health;
            if (shielded != null) shielded.AddFilter(this);
        }

        public override void OnTick(StatusReceiver body, float deltaTime)
        {
            if (!body.Decides) return;

            // Popped from here rather than inside Filter: clearing there would take this filter out
            // of the component's list in the middle of the hit, and the next filter in line — the
            // arena's damage scale is one — would be skipped for the rest of that hit.
            bool dead = body.Health != null && !body.Health.Alive;
            if (burst || dead) body.Clear(Kind);
        }

        public override void OnCleared(StatusReceiver body)
        {
            if (shielded != null) shielded.RemoveFilter(this);
            shielded = null;
            floating = null;
        }

        public void Filter(HealthComponent victim, ref DamageHit hit)
        {
            if (floating == null || burst || hit.Amount <= 0) return;

            int soaked = Mathf.Min(hit.Amount, bubbleLeft);
            bubbleLeft -= soaked;
            hit.Amount -= soaked;

            if (bubbleLeft <= 0) burst = true;
        }
    }
}
