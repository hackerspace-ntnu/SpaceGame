// The Gravity Revolver's shot: a small violet bubble drifting through the air that wraps whatever
// it touches and floats it up.
using SpaceGame.Audio;
using SpaceGame.Gameplay.Status;
using UnityEngine;

namespace SpaceGame.Items
{
    /// <summary>
    /// One gravity bubble in flight. Every machine flies one; the authority's decides.
    ///
    /// <para>
    /// <b>It deals no damage.</b> What hurts is the drop when the bubble pops, priced by the
    /// player's own fall table — so the revolver's damage is decided by height and by whoever chooses
    /// to burst the bubble early, which is the counterplay (GDC-L1-DESIGN-0002, GDC-L1-BAL-0004). It
    /// is slow on purpose: a bubble you can see drifting at you is one you can step out of the way
    /// of.
    /// </para>
    /// </summary>
    public sealed class GravityShot : StraightShot
    {
        [Header("Flight")]
        [Tooltip("How far the bubble wobbles off its line as it drifts, in metres.")]
        [SerializeField] private float bob = 0.05f;

        [Tooltip("Wobbles per second.")]
        [SerializeField] private float bobsPerSecond = 2.2f;

        [Tooltip("The bubble's own model, wobbled about the shot's line.")]
        [SerializeField] private Transform visual;

        [Header("Landing")]
        [Tooltip("The splash where a bubble bursts on something it cannot carry.")]
        [SerializeField] private ParticleSystem burst;

        [SerializeField] private SfxId burstSound = SfxId.PortalPaintSplat;

        protected override void Fly(float age)
        {
            if (visual == null) return;

            float phase = age * bobsPerSecond * 2f * Mathf.PI;
            visual.localPosition = new Vector3(Mathf.Sin(phase), Mathf.Cos(phase * 0.7f), 0f) * bob;
        }

        protected override void Land(RaycastHit hit)
        {
            StatusReceiver body = StatusReceiver.EnsureOnBody(hit.collider.gameObject);

            // A body is wrapped, and the wrapping is the bubble's own look (GravityBubbleShell):
            // only something it cannot carry gets a splash.
            if (body == null) Splash(burst, burstSound, hit.point, hit.normal);
            if (Cosmetic || body == null) return;

            body.Apply(StatusKind.Floating, source: Shooter);
        }

        protected override void Expire() => Splash(burst, burstSound, transform.position, -Direction);

        protected override void OnValidate()
        {
            base.OnValidate();
            bob = Mathf.Max(0f, bob);
            bobsPerSecond = Mathf.Max(0f, bobsPerSecond);
        }
    }
}
