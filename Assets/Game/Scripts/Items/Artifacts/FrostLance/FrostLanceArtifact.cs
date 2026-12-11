// The Frost Lance: an ice-bolt gun. Three bolts lock a body in ice; a fourth shatters it.
// The trigger, the count and the shot are MagazineGun's and FrostBolt's; this is how the gun shows
// its coolant.
using UnityEngine;

namespace SpaceGame.Items
{
    /// <summary>
    /// Five vials of coolant along the top of the gun, one per bolt. They come back one at a time
    /// once the trigger rests; empty them and the lance frost-locks while they all refill.
    ///
    /// <para>
    /// <b>The count is on the gun, not on a HUD.</b> The vials drain and refill, the gauge on the
    /// flank follows them, and the coils (MagazineGun's glow) dim while it is locked — so the
    /// holder reads the lance without looking away from the fight, and so does anybody watching
    /// them hold it (GDC-L1-UX-0003). Every part is driven off a rest pose captured in Awake, because the
    /// imported model's own transforms carry how it was seated.
    /// </para>
    /// </summary>
    public sealed class FrostLanceArtifact : MagazineGun
    {
        [Header("Coolant")]
        [Tooltip("The vial cores, first to last. Each is scaled along its own up axis by how full it is.")]
        [SerializeField] private Transform[] vialCores = System.Array.Empty<Transform>();

        [Tooltip("The charge gauge on the flank, scaled along its length by the rounds left.")]
        [SerializeField] private Transform gauge;

        [Header("Crystal")]
        [Tooltip("The emitter crystal at the muzzle. It turns about the barrel, faster just after a shot.")]
        [SerializeField] private Transform crystal;

        [Tooltip("Degrees per second at rest, and added just after a shot.")]
        [SerializeField] private Vector2 crystalSpin = new Vector2(70f, 900f);

        private Vector3[] coreRest;
        private int[] coreAxis;
        private Vector3 gaugeRest;
        private int gaugeAxis;
        private Quaternion crystalRest;
        private Vector3 crystalAxis;
        private float crystalAngle;

        private void Awake()
        {
            // "Up" and "along the barrel" in each part's own frame: the FBX's nodes keep Blender's
            // axes under the import's turn, so neither is a fixed local axis.
            Transform frame = transform;
            coreRest = new Vector3[vialCores.Length];
            coreAxis = new int[vialCores.Length];
            for (int i = 0; i < vialCores.Length; i++)
            {
                if (vialCores[i] == null) continue;
                coreRest[i] = vialCores[i].localScale;
                coreAxis[i] = DominantAxis(vialCores[i].InverseTransformDirection(frame.up));
            }

            if (gauge != null)
            {
                gaugeRest = gauge.localScale;
                gaugeAxis = DominantAxis(gauge.InverseTransformDirection(frame.forward));
            }

            if (crystal != null)
            {
                crystalRest = crystal.localRotation;
                crystalAxis = crystal.InverseTransformDirection(frame.forward).normalized;
            }

        }

        protected override void Update()
        {
            base.Update();

            float now = Time.time;
            int rounds = magazine.Rounds(now);
            bool locked = magazine.Reloading(now);

            ShowVials(now, rounds, locked);
            if (gauge != null)
            {
                float share = locked ? magazine.ReloadProgress(now) : rounds / (float)magazine.Capacity;
                gauge.localScale = Scaled(gaugeRest, gaugeAxis, share);
            }

            if (crystal != null)
            {
                crystalAngle += (crystalSpin.x + crystalSpin.y * Flare) * Time.deltaTime;
                crystal.localRotation = crystalRest * Quaternion.AngleAxis(crystalAngle, crystalAxis);
            }
        }

        /// <summary>Full vials for the rounds loaded, the next one filling; all of them refilling in a lock.</summary>
        private void ShowVials(float now, int rounds, bool locked)
        {
            float filling = magazine.TrickleProgress(now);
            float reload = magazine.ReloadProgress(now) * vialCores.Length;

            for (int i = 0; i < vialCores.Length; i++)
            {
                if (vialCores[i] == null) continue;

                float fill = locked ? Mathf.Clamp01(reload - i)
                           : i < rounds ? 1f
                           : i == rounds ? filling
                           : 0f;
                vialCores[i].localScale = Scaled(coreRest[i], coreAxis[i], fill);
            }
        }

        private static Vector3 Scaled(Vector3 rest, int axis, float share)
        {
            Vector3 scaled = rest;
            scaled[axis] = rest[axis] * Mathf.Max(share, 0.001f);
            return scaled;
        }

        private static int DominantAxis(Vector3 local)
        {
            Vector3 a = new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
            return a.x >= a.y && a.x >= a.z ? 0 : a.y >= a.z ? 1 : 2;
        }
    }
}
