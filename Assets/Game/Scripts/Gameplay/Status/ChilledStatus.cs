using System;
using UnityEngine;

namespace SpaceGame.Gameplay.Status
{
    /// <summary>
    /// Chilled by Frost Lance bolts: slower, for a few seconds after the last one landed. The
    /// condition's magnitude is how many bolts have stacked — one or two — and a third is not a
    /// stronger chill but a different condition, <see cref="IceLockedStatus"/>, which the lance
    /// applies instead.
    ///
    /// <para>
    /// <b>The slow is a warning before it is a penalty.</b> Two stacks leave a third of the body's
    /// speed, so a chilled player knows the next bolt freezes them and has the few seconds the
    /// chill lasts to break line of sight (GDC-L1-MP-0002 — a disabling hit must be telegraphed to
    /// the person it lands on). Being slower is also what makes that next bolt easier to land, which
    /// is the lance's whole rhythm: commit three hits, get a freeze.
    /// </para>
    /// <para>
    /// <b>The status does not push the body.</b> It registers an answer with <see cref="MoveSpeed"/>
    /// and waits to be asked, on whichever machine owns the mover — the same split as
    /// <see cref="SlickStatus"/>, for the same reason: a server-side write to an owner-authoritative
    /// player's velocity is overwritten within a tick.
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class ChilledStatus : StatusBehaviour, ISpeedSource
    {
        /// <summary>
        /// Three seconds from the last bolt: long enough that a steady stream of shots stacks, short
        /// enough that one stray bolt is forgotten before the next fight.
        /// </summary>
        private const float DefaultDuration = 3f;

        public ChilledStatus() : base(DefaultDuration) { }

        [Tooltip("Share of normal top speed kept at one stack of chill, then at two.")]
        [SerializeField] private float[] speedPerStack = { 0.62f, 0.32f };

        private StatusReceiver chilled;

        public override StatusKind Kind => StatusKind.Chilled;

        /// <summary>
        /// Not on a body still in the ice, nor in the warm window after it — see
        /// <see cref="IceLockedStatus"/>. A refresh is otherwise always allowed: that is the stack.
        /// </summary>
        public override bool CanApply(StatusReceiver body, bool running) =>
            !body.Has(StatusKind.IceLocked) && !IceLockedStatus.IsWarm(body);

        public override void OnApplied(StatusReceiver body)
        {
            chilled = body;
            MoveSpeed.Add(this);
        }

        public override void OnCleared(StatusReceiver body)
        {
            MoveSpeed.Remove(this);
            chilled = null;
        }

        /// <summary>How many stacks <paramref name="body"/> carries: 0 when not chilled.</summary>
        public static int StacksOn(StatusReceiver body) =>
            body != null && body.Has(StatusKind.Chilled)
                ? Mathf.Max(1, Mathf.RoundToInt(body.MagnitudeOf(StatusKind.Chilled)))
                : 0;

        public float SpeedFor(GameObject body)
        {
            if (chilled == null || body == null || !body.transform.IsChildOf(chilled.transform))
                return MoveSpeed.Full;

            int stacks = StacksOn(chilled);
            if (stacks <= 0 || speedPerStack == null || speedPerStack.Length == 0) return MoveSpeed.Full;

            return speedPerStack[Mathf.Min(stacks, speedPerStack.Length) - 1];
        }
    }
}
