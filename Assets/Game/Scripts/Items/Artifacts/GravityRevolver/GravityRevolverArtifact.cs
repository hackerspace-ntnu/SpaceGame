// The Gravity Revolver: a six-gun whose rounds are bubbles that float a player up for ten seconds
// and drop them. The trigger, the count and the shot are MagazineGun's and GravityShot's; this is
// the drum.
using UnityEngine;

namespace SpaceGame.Items
{
    /// <summary>
    /// Six chambers in a drum that turns a sixth of a revolution per shot and spins round once while
    /// the gun reloads — the count, read off the gun itself (GDC-L1-UX-0003).
    ///
    /// <para>
    /// The drum is turned off the rotation it was imported with, captured in Awake and never
    /// replaced, about the barrel's own line in the drum's frame — the FBX's nodes keep Blender's
    /// axes, so "the barrel" is not a fixed local axis.
    /// </para>
    /// </summary>
    public sealed class GravityRevolverArtifact : MagazineGun
    {
        [Header("Drum")]
        [Tooltip("The cylinder. Its pivot is on its own axis in the FBX.")]
        [SerializeField] private Transform drum;

        [Tooltip("Seconds the drum takes to index to the next chamber.")]
        [SerializeField] private float indexSeconds = 0.12f;

        private Quaternion drumRest;
        private Vector3 drumAxis;
        private float drumAngle;
        private float drumTarget;
        private bool wasReloading;

        private void Awake()
        {
            if (drum == null) return;

            drumRest = drum.localRotation;
            drumAxis = drum.InverseTransformDirection(transform.forward).normalized;
        }

        protected override void Presented(bool fired)
        {
            if (fired) drumTarget += 360f / magazine.Capacity;
        }

        protected override void Update()
        {
            base.Update();
            if (drum == null) return;

            float now = Time.time;
            bool reloading = magazine.Reloading(now);

            // The spin's full turn is kept when it ends, or the drum would wind back through it.
            if (wasReloading && !reloading) drumTarget = drumAngle = drumTarget + 360f;
            wasReloading = reloading;

            float indexSpeed = 360f / magazine.Capacity / Mathf.Max(indexSeconds, 0.01f);
            drumAngle = reloading
                ? drumTarget + 360f * magazine.ReloadProgress(now)
                : Mathf.MoveTowards(drumAngle, drumTarget, indexSpeed * Time.deltaTime);

            drum.localRotation = drumRest * Quaternion.AngleAxis(drumAngle, drumAxis);
        }
    }
}
