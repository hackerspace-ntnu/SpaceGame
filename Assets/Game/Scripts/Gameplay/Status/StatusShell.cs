// A shell drawn round a body for as long as one condition holds it: the stasis shimmer, the Frost
// Lance's ice, the Gravity Revolver's bubble.
//
// It owns nothing about the condition except the LOOK. EVERY MACHINE HAS ITS OWN, put there by the
// condition's OnApplied, which runs wherever the status message lands — the host, every peer and a
// late joiner told about it on connect. It sends nothing.
using UnityEngine;

namespace SpaceGame.Gameplay.Status
{
    /// <summary>
    /// The shape every status shell shares: fitted to the body's renderers when it first draws,
    /// removed the first frame its condition is no longer on the body, optionally holding the body's
    /// pose while it stands.
    ///
    /// <para>
    /// <b>The condition is read every frame and never stored.</b> A machine that missed the end of a
    /// condition must not draw it forever, and a machine that missed the start still draws it the
    /// frame the restated flag arrives. So a shell asks the receiver, and takes itself down.
    /// </para>
    /// <para>
    /// <b>How it ended is derived too.</b> A condition cleared with time still on the clock ended
    /// EARLY — shattered, burst — and one that ran down did not; the shell tells the two apart from
    /// the time left on the last frame it saw, so the "shattered" picture needs no message of its
    /// own.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public abstract class StatusShell : MonoBehaviour
    {
        /// <summary>
        /// Seconds of the condition that must still have been left for its end to count as early.
        /// Wider than a frame or two, so a condition that ran out between two frames is not read as
        /// broken.
        /// </summary>
        private const float EarlyEndSeconds = 0.15f;

        private StatusReceiver receiver;
        private Animator animator;
        private GameObject shell;
        private float restSpeed = 1f;
        private bool posed;
        private bool built;
        private float age;
        private float lastSecondsLeft;

        /// <summary>Which condition this shell draws.</summary>
        protected abstract StatusKind Kind { get; }

        /// <summary>Does the body hold the pose it was caught in while the shell stands?</summary>
        protected virtual bool HoldsPose => true;

        /// <summary>
        /// Build the shell for a body whose renderers fill <paramref name="body"/> (world space).
        /// Return null when the shell cannot be drawn; the condition still holds, and the subclass
        /// has said why.
        /// </summary>
        protected abstract GameObject BuildShell(Bounds body);

        /// <summary>Every frame the shell stands. <paramref name="remaining"/> runs 1 → 0.</summary>
        protected virtual void Animate(float age, float remaining) { }

        /// <summary>
        /// The condition ended — <paramref name="early"/> when it was cleared with time left. The
        /// shell is still in place, so its last position and size can be read; it is destroyed
        /// straight after.
        /// </summary>
        protected virtual void OnEnded(bool early) { }

        /// <summary>The shell on <paramref name="body"/>, making it if it has none.</summary>
        public static T Ensure<T>(StatusReceiver body) where T : StatusShell
        {
            if (body == null) return null;

            T existing = body.GetComponent<T>();
            return existing != null ? existing : body.gameObject.AddComponent<T>();
        }

        /// <summary>The shell's root, once it has been built.</summary>
        protected GameObject Shell => shell;

        /// <summary>The receiver this shell reads.</summary>
        protected StatusReceiver Receiver => receiver != null ? receiver : receiver = GetComponent<StatusReceiver>();

        private void LateUpdate()
        {
            if (Receiver == null || !Receiver.Has(Kind))
            {
                OnEnded(early: lastSecondsLeft > EarlyEndSeconds);
                Destroy(this);
                return;
            }

            lastSecondsLeft = Receiver.SecondsLeft(Kind);

            if (HoldsPose) HoldPose();
            if (!built)
            {
                built = true;
                shell = BuildShell(BodyBounds());
            }

            age += Time.deltaTime;
            if (shell != null) Animate(age, Receiver.RemainingShare(Kind));
        }

        private void OnDestroy()
        {
            // A body torn down mid-condition — killed, streamed out — must not leave its animator
            // stopped for good or a shell floating where it stood.
            if (posed && animator != null) animator.speed = restSpeed;
            posed = false;

            if (shell != null) Destroy(shell);
        }

        /// <summary>
        /// Stop the clip where it stands. The speed is captured and given back rather than assumed
        /// to be one, and never written anywhere a save reads.
        /// </summary>
        private void HoldPose()
        {
            if (posed) return;

            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null) return;

            restSpeed = animator.speed;
            animator.speed = 0f;
            posed = true;
        }

        /// <summary>Everything the body draws, the shell excepted (it does not exist yet).</summary>
        private Bounds BodyBounds() => RenderedBounds(gameObject);

        /// <summary>
        /// Everything <paramref name="root"/> draws, in world space — mesh renderers only, since a
        /// particle, trail or line renderer idles wherever it was last told to be. A unit box at the
        /// pivot for a root that draws nothing.
        /// </summary>
        protected static Bounds RenderedBounds(GameObject root)
        {
            bool any = false;
            Bounds bounds = new Bounds(root.transform.position, Vector3.one);

            foreach (Renderer part in root.GetComponentsInChildren<Renderer>())
            {
                if (!part.enabled || part is ParticleSystemRenderer || part is TrailRenderer || part is LineRenderer)
                    continue;

                if (!any) bounds = part.bounds;
                else bounds.Encapsulate(part.bounds);
                any = true;
            }

            return bounds;
        }

        /// <summary>
        /// Parent <paramref name="child"/> to this body, with no collider of its own: a shell that
        /// could be shot or stood on would be a second body; it is a picture.
        /// </summary>
        protected void Adopt(GameObject child)
        {
            foreach (Collider part in child.GetComponentsInChildren<Collider>()) Destroy(part);
            foreach (Renderer part in child.GetComponentsInChildren<Renderer>())
            {
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                part.receiveShadows = false;
            }

            child.transform.SetParent(transform, worldPositionStays: true);
        }

        /// <summary>Scale a child so its WORLD size is <paramref name="size"/>, whatever its parents are scaled by.</summary>
        protected static void SetWorldScale(Transform child, Vector3 size)
        {
            Vector3 parent = child.parent != null ? child.parent.lossyScale : Vector3.one;
            child.localScale = new Vector3(
                parent.x != 0f ? size.x / parent.x : size.x,
                parent.y != 0f ? size.y / parent.y : size.y,
                parent.z != 0f ? size.z / parent.z : size.z);
        }

        /// <summary>
        /// A look loaded from a Resources folder — the shell is added at runtime to whatever was hit
        /// and has no prefab to be handed one by. Missing, the body is still held but draws nothing,
        /// and one error per session says so.
        /// </summary>
        protected static T LoadLook<T>(string path, ref T cache, ref bool missingReported) where T : Object
        {
            if (cache != null) return cache;

            cache = Resources.Load<T>(path);
            if (cache == null && !missingReported)
            {
                missingReported = true;
                Debug.LogError($"[StatusShell] No {typeof(T).Name} at Resources/{path} — the condition holds but draws nothing.");
            }

            return cache;
        }

        /// <summary>
        /// A one-shot effect left where the shell was: shards, a puff, a pop. Loaded like the shell,
        /// spawned in world space, and expected to destroy itself (its particle systems' stop
        /// action).
        /// </summary>
        protected static void Leave(GameObject effect, Vector3 at, Vector3 size)
        {
            if (effect == null) return;

            GameObject left = Instantiate(effect, at, Quaternion.identity);
            left.transform.localScale = Vector3.one * Mathf.Max(size.x, size.y, size.z);
        }
    }
}
