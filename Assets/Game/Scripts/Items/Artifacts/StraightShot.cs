// A shot that flies in a straight line at a speed you can see, and does something where it lands.
//
// The Frost Lance's bolt and the Gravity Revolver's bubble are both this. Like the bazooka's rocket,
// it is NEVER a network prefab: every machine instantiates its own copy from Present() and flies it,
// and only the copy launched with cosmetic = false — the authority's — decides anything.
using SpaceGame.Audio;
using SpaceGame.Characters;
using UnityEngine;

namespace SpaceGame.Items
{
    /// <summary>
    /// The flight, the sweep and the end of a straight, slow-enough-to-dodge projectile.
    ///
    /// <para>
    /// <b>It is a projectile rather than a trace because the flight is the counterplay.</b> A bolt
    /// you can see coming is one you can strafe; the target who does is the one who earned not being
    /// hit (GDC-L1-BAL-0004). The cost is that each machine's copy may land a frame apart from the
    /// others, which only the picture notices: what the shot DOES is decided once, on the authority.
    /// </para>
    /// </summary>
    public abstract class StraightShot : MonoBehaviour
    {
        [Header("Flight")]
        [Tooltip("Metres per second along the aim.")]
        [SerializeField] private float speed = 20f;

        [Tooltip("Radius of the sweep that decides a hit: aim forgiveness and the shot's own size " +
                 "(GDC-L1-FEEL-0003).")]
        [SerializeField] private float hitRadius = 0.15f;

        [Tooltip("Seconds before a shot that hit nothing ends on its own.")]
        [SerializeField] private float lifetime = 1.6f;

        [Tooltip("What the shot can hit. Triggers are always ignored.")]
        [SerializeField] private LayerMask hitMask = ~0;

        [Tooltip("Effects that ride with the shot and are cut loose, still playing, when it ends — a " +
                 "trail that vanished with the shot would erase the one thing it leaves behind.")]
        [SerializeField] private ParticleSystem[] lingering = System.Array.Empty<ParticleSystem>();

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private Transform shooter;
        private Vector3 direction;
        private float age;
        private bool spent;

        /// <summary>
        /// True for every copy but the authority's. A cosmetic copy draws everything and decides
        /// nothing.
        /// </summary>
        public bool Cosmetic { get; private set; }

        /// <summary>Who fired it, for damage attribution and the own-body filter. May be null.</summary>
        protected Transform Shooter => shooter;

        /// <summary>The way the shot is flying, unit length.</summary>
        protected Vector3 Direction => direction;

        public void Launch(GameObject firedBy, Vector3 from, Vector3 along, bool cosmetic)
        {
            shooter = firedBy != null ? firedBy.transform : null;
            direction = along.sqrMagnitude > 1e-6f ? along.normalized : Vector3.forward;
            Cosmetic = cosmetic;
            age = 0f;
            spent = false;

            transform.SetPositionAndRotation(from, Quaternion.LookRotation(direction));
            foreach (ParticleSystem effect in lingering)
                if (effect != null) effect.Play(withChildren: true);

            Launched();
        }

        /// <summary>The shot has just left the muzzle.</summary>
        protected virtual void Launched() { }

        /// <summary>
        /// The shot struck <paramref name="hit"/>. Runs on every machine; anything that changes the
        /// world belongs behind <see cref="Cosmetic"/>.
        /// </summary>
        protected abstract void Land(RaycastHit hit);

        /// <summary>The shot ran out of time without hitting anything.</summary>
        protected virtual void Expire() { }

        /// <summary>Every frame of flight, after the shot has moved.</summary>
        protected virtual void Fly(float age) { }

        private void Update()
        {
            if (spent) return;

            float step = speed * Time.deltaTime;
            Vector3 from = transform.position;

            if (TrySweep(from, step, out RaycastHit hit))
            {
                transform.position = hit.point;
                End(() => Land(hit));
                return;
            }

            transform.position = from + direction * step;
            age += Time.deltaTime;
            Fly(age);

            if (age >= lifetime) End(Expire);
        }

        /// <summary>The nearest thing in the way this frame that is not the shooter or their mount.</summary>
        private bool TrySweep(Vector3 from, float distance, out RaycastHit nearest)
        {
            nearest = default;
            int count = Physics.SphereCastNonAlloc(from, hitRadius, direction, Hits, distance, hitMask,
                                                   QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = Hits[i];
                if (AimProvider.IsOwnOrRidden(candidate.collider.transform, shooter)) continue;

                // A sweep that starts inside a collider reports it at distance 0 with no point; it
                // is the thing the shot left, not the thing it hit.
                if (candidate.distance <= 0f && candidate.point == Vector3.zero) continue;

                if (found && candidate.distance >= nearest.distance) continue;
                nearest = candidate;
                found = true;
            }

            return found;
        }

        private void End(System.Action ending)
        {
            spent = true;
            ending();

            foreach (ParticleSystem effect in lingering) ParticleHandoff.Detach(effect);
            Destroy(gameObject);
        }

        /// <summary>
        /// A one-shot landing effect: <paramref name="effect"/> cut loose from the shot, stood at
        /// <paramref name="at"/> facing out along <paramref name="normal"/> and played there, with
        /// <paramref name="sound"/>. The effect destroys itself when it has finished.
        /// </summary>
        protected static void Splash(ParticleSystem effect, SfxId sound, Vector3 at, Vector3 normal)
        {
            Sfx.Play(sound, at);
            if (effect == null) return;

            effect.transform.SetPositionAndRotation(at, Quaternion.LookRotation(normal));
            ParticleHandoff.Detach(effect);
            effect.Play(withChildren: true);
        }

        protected virtual void OnValidate()
        {
            speed = Mathf.Max(0.1f, speed);
            hitRadius = Mathf.Max(0.01f, hitRadius);
            lifetime = Mathf.Max(0.05f, lifetime);
        }
    }
}
