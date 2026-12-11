// The Frost Lance's bolt: a shard of ice that chills what it hits, locks it in ice on the third
// chill, and shatters ice it finds already there.
using SpaceGame.Audio;
using SpaceGame.Gameplay;
using SpaceGame.Gameplay.Status;
using UnityEngine;

namespace SpaceGame.Items
{
    /// <summary>
    /// One ice bolt. Every machine flies one; the authority's decides.
    ///
    /// <para>
    /// <b>The rhythm is three and one.</b> Each bolt deals a little damage and stacks a chill —
    /// slower, then much slower — and the third stack locks the body in ice instead
    /// (<see cref="IceLockedStatus"/>). A bolt that finds the ice already closed shatters it for
    /// <see cref="shatterDamage"/>: the lance's payoff, spent on purpose, and the reason a freeze is
    /// never a kill by itself (GDC-L1-MP-0002). A body still warm from its last ice takes the damage
    /// and nothing else (GDC-L1-BAL-0004).
    /// </para>
    /// </summary>
    public sealed class FrostBolt : StraightShot
    {
        [Header("What it does")]
        [Tooltip("Damage of an ordinary bolt.")]
        [SerializeField] private int damage = 8;

        [Tooltip("Damage of the bolt that shatters a body out of its ice.")]
        [SerializeField] private int shatterDamage = 35;

        [Tooltip("Chill stacks at which the body locks in ice instead of chilling further.")]
        [SerializeField, Min(1)] private int stacksToLock = 3;

        [Header("Landing")]
        [Tooltip("Ice spray where the bolt lands. Detached and played there; destroys itself.")]
        [SerializeField] private ParticleSystem impact;

        [SerializeField] private SfxId impactSound = SfxId.ImpactProjectile;

        protected override void Land(RaycastHit hit)
        {
            // On every machine, before the cosmetic check: a receiver the authority invented alone
            // is a body whose chill nobody else would ever see (StatusReceiver.EnsureOnBody).
            StatusReceiver body = StatusReceiver.EnsureOnBody(hit.collider.gameObject);

            Splash(impact, impactSound, hit.point, hit.normal);
            if (Cosmetic || body == null) return;

            if (body.Has(StatusKind.IceLocked))
            {
                // The hit itself breaks the ice: IceLockedStatus watches damage.
                NetDamage.Apply(hit.collider.gameObject, shatterDamage, Shooter);
                return;
            }

            NetDamage.Apply(hit.collider.gameObject, damage, Shooter);
            if (IceLockedStatus.IsWarm(body)) return;

            int stacks = ChilledStatus.StacksOn(body) + 1;
            if (stacks < stacksToLock)
            {
                body.Apply(StatusKind.Chilled, magnitude: stacks, source: Shooter);
                return;
            }

            body.Clear(StatusKind.Chilled);
            body.Apply(StatusKind.IceLocked, source: Shooter);
        }

        protected override void Expire() => Splash(impact, impactSound, transform.position, -Direction);
    }
}
