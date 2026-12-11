// How a body in a gravity bubble looks, on one machine. The lift is GravityLift's; fitting and
// taking the shell down are StatusShell's. This is the soap film.
using SpaceGame.Audio;
using UnityEngine;

namespace SpaceGame.Gameplay.Status
{
    /// <summary>
    /// The violet soap film round a body in <see cref="StatusKind.Floating"/>: the Gravity Revolver's
    /// bubble model, drawn with the stasis shimmer shader and carried up with the body.
    ///
    /// <para>
    /// Round, not fitted: a soap bubble is a sphere whatever is inside it, so it is sized to the
    /// body's largest dimension. It turns slowly and breathes, and the shader's last quarter flickers
    /// — two and a half seconds of warning before the drop, for the person inside and for anybody
    /// deciding whether to shoot it first (GDC-L1-UX-0003). It does not hold the body's pose: a
    /// player inside keeps looking and shooting.
    /// </para>
    /// </summary>
    public sealed class GravityBubbleShell : StatusShell
    {
        private const string ShellPath = "Status/GravityBubble";
        private const string PopPath = "Status/GravityPop";

        /// <summary>How much wider than the body's largest dimension the film is.</summary>
        private const float Padding = 1.15f;

        /// <summary>Seconds the film takes to wrap the body.</summary>
        private const float WrapSeconds = 0.35f;

        /// <summary>Degrees per second the film turns.</summary>
        private const float SpinDegrees = 28f;

        /// <summary>How much the film breathes, as a share of its size, and how fast.</summary>
        private const float Breath = 0.025f;
        private const float BreathsPerSecond = 0.7f;

        private static GameObject shellLook, popLook;
        private static bool shellMissing, popMissing;

        private Transform film;
        private Renderer[] renderers;
        private MaterialPropertyBlock properties;
        private float fittedScale;
        private float worldDiameter;

        protected override StatusKind Kind => StatusKind.Floating;

        /// <summary>A player in a bubble keeps their eyes and hands; see <see cref="FloatingStatus"/>.</summary>
        protected override bool HoldsPose => false;

        protected override GameObject BuildShell(Bounds body)
        {
            GameObject look = LoadLook(ShellPath, ref shellLook, ref shellMissing);
            if (look == null) return null;

            GameObject shell = Instantiate(look, body.center, Random.rotation);
            shell.name = "GravityBubble";
            Bounds native = RenderedBounds(shell);
            worldDiameter = Mathf.Max(body.size.x, body.size.y, body.size.z) * Padding;
            fittedScale = worldDiameter / Mathf.Max(native.size.x, native.size.y, native.size.z, 0.01f);

            Adopt(shell);
            film = shell.transform;
            renderers = shell.GetComponentsInChildren<Renderer>();
            properties = new MaterialPropertyBlock();

            Sfx.Play(SfxId.AmbAntigravity, body.center);
            return shell;
        }

        protected override void Animate(float age, float remaining)
        {
            float wrap = Mathf.Clamp01(age / WrapSeconds);
            float breath = 1f + Breath * Mathf.Sin(age * BreathsPerSecond * 2f * Mathf.PI);
            SetWorldScale(film, Vector3.one * (fittedScale * Mathf.Max(wrap * breath, 0.001f)));
            film.Rotate(Vector3.up, SpinDegrees * Time.deltaTime, Space.World);

            foreach (Renderer part in renderers)
            {
                part.GetPropertyBlock(properties);
                properties.SetFloat(StasisShell.AppearId, wrap);
                properties.SetFloat(StasisShell.RemainingId, remaining);
                part.SetPropertyBlock(properties);
            }
        }

        protected override void OnEnded(bool early)
        {
            if (film == null) return;

            Vector3 at = film.position;
            Leave(LoadLook(PopPath, ref popLook, ref popMissing), at, Vector3.one * worldDiameter);
            Sfx.Play(SfxId.PortalPaintSplat, at);
        }
    }
}
