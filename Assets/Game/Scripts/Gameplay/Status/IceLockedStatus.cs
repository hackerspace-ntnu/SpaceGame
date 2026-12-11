using System;
using UnityEngine;

namespace SpaceGame.Gameplay.Status
{
    /// <summary>
    /// Locked in a frost bubble: the third chill a Frost Lance lands. Helpless where it stands for a
    /// few seconds, inside a dome of ice that thaws on its own or shatters at the first hit.
    ///
    /// <para>
    /// It is not <see cref="FrozenStatus"/> with a different look, although it holds the body the
    /// same way. A freeze is ten seconds that nothing shortens; this is short, and any hit ends it —
    /// which is the lance's payoff, not a way out for the victim: the shooter (or anyone) who breaks
    /// the ice spends that hit on the shatter. So it watches damage, which a freeze deliberately does
    /// not, and it can never kill on its own: the shatter is an ordinary hit, billed by whoever
    /// struck it (GDC-L1-MP-0002).
    /// </para>
    /// <para>
    /// <b>A thawed body is briefly warm.</b> For <see cref="warmSeconds"/> after the ice goes it
    /// cannot be chilled again, so a lance with five vials cannot chain one player from freeze to
    /// freeze (GDC-L1-BAL-0004 — the window after a lockdown is the victim's counterplay, the same
    /// rule <see cref="ShockedStatus"/>'s immunity keeps).
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class IceLockedStatus : DamageWatchingStatus
    {
        /// <summary>Three seconds: a beat to line up the shatter, not a turn sitting out of the fight.</summary>
        private const float DefaultDuration = 3f;

        public IceLockedStatus() : base(DefaultDuration) { }

        [Tooltip("A single hit of at least this much shatters the ice. 1 means any hit at all.")]
        [SerializeField] private int shatterDamage = 1;

        [Tooltip("Seconds after the ice goes, thawed or shattered, before this body can be chilled " +
                 "or locked again.")]
        [SerializeField] private float warmSeconds = 2.4f;

        private readonly BodyHold hold = new BodyHold();
        private float lastEnded = float.NegativeInfinity;

        public override StatusKind Kind => StatusKind.IceLocked;

        /// <summary>A body inside the ice does nothing at all until it is out.</summary>
        public override bool Suppresses => true;

        /// <summary>Is the body inside its warm window, where no chill takes? Deciding machine.</summary>
        public bool Warm => Time.time - lastEnded < warmSeconds;

        /// <summary>Once per lock, and never during the warm window. See the class summary.</summary>
        public override bool CanApply(StatusReceiver body, bool running) => !running && !Warm;

        public override void OnApplied(StatusReceiver body)
        {
            base.OnApplied(body);
            hold.TakeStanding(body);
            StatusShell.Ensure<FrostBubbleShell>(body);
        }

        public override void OnCleared(StatusReceiver body)
        {
            base.OnCleared(body);
            lastEnded = Time.time;
            hold.Release();
        }

        protected override void OnHit(StatusReceiver body, int amount)
        {
            if (amount >= shatterDamage) body.Clear(Kind);
        }

        /// <summary>Is <paramref name="body"/> warm from the ice it just left?</summary>
        public static bool IsWarm(StatusReceiver body) =>
            body != null && body.BehaviourOf(StatusKind.IceLocked) is IceLockedStatus ice && ice.Warm;
    }
}
