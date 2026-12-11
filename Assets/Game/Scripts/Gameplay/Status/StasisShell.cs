// How a body in stasis looks, on one machine.
//
// It owns nothing about being in stasis except the LOOK. Helplessness is StasisStatus, read off
// StatusReceiver.Suppressed by AgentController and by BodyHold. This is the shell and the held pose;
// how a shell is fitted, held and taken down is StatusShell's.
using UnityEngine;

namespace SpaceGame.Gameplay.Status
{
    /// <summary>
    /// The shimmering shell round one body in stasis, and the pose it holds while inside.
    ///
    /// <para>
    /// The shell is an ellipsoid fitted to the body's renderers at the moment it is applied, so a
    /// knee-high sprite and a witch both read as "inside a bubble" rather than one of them wearing a
    /// sphere sized for the other. It flickers as the time runs out — the thaw is telegraphed, so
    /// the player who froze something can see when it will move again (GDC-L1-UX-0003).
    /// </para>
    /// </summary>
    public sealed class StasisShell : StatusShell
    {
        /// <summary>
        /// The shell material, under a Resources folder because this component is added at runtime
        /// to whatever was frozen and has no prefab to be handed one by.
        /// </summary>
        private const string MaterialPath = "Status/StasisShell";

        /// <summary>How much larger than the body's bounds the shell is, so it never clips a limb.</summary>
        private const float Padding = 1.25f;

        /// <summary>Seconds the shell takes to swell into place.</summary>
        private const float AppearSeconds = 0.2f;

        /// <summary>The shimmer shader's swell-in, 0 → 1. Shared with every shell drawn with it.</summary>
        internal static readonly int AppearId = Shader.PropertyToID("_Appear");
        /// <summary>The shimmer shader's time left, 1 → 0; its last quarter flickers.</summary>
        internal static readonly int RemainingId = Shader.PropertyToID("_Remaining");

        private static Material sharedMaterial;
        private static bool materialMissingReported;

        private Renderer shellRenderer;
        private MaterialPropertyBlock properties;

        /// <summary>The shell on <paramref name="body"/>, making it if it has none.</summary>
        public static StasisShell Ensure(StatusReceiver body) => Ensure<StasisShell>(body);

        protected override StatusKind Kind => StatusKind.Stasis;

        protected override GameObject BuildShell(Bounds body)
        {
            Material material = LoadLook(MaterialPath, ref sharedMaterial, ref materialMissingReported);
            if (material == null) return null;

            GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shell.name = "StasisShell";
            Adopt(shell);

            shell.transform.position = body.center;
            shell.transform.rotation = Quaternion.identity;
            SetWorldScale(shell.transform, body.size * Padding);

            shellRenderer = shell.GetComponent<Renderer>();
            shellRenderer.sharedMaterial = material;
            return shell;
        }

        protected override void Animate(float age, float remaining)
        {
            properties ??= new MaterialPropertyBlock();
            shellRenderer.GetPropertyBlock(properties);
            properties.SetFloat(AppearId, Mathf.Clamp01(age / AppearSeconds));
            properties.SetFloat(RemainingId, remaining);
            shellRenderer.SetPropertyBlock(properties);
        }
    }
}
