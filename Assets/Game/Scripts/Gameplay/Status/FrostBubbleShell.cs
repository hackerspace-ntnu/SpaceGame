// How a body locked in Frost Lance ice looks, on one machine. Helplessness is IceLockedStatus's;
// fitting, holding the pose and taking the shell down are StatusShell's. This is the ice.
using SpaceGame.Audio;
using UnityEngine;

namespace SpaceGame.Gameplay.Status
{
    /// <summary>
    /// The dome of ice round a body in <see cref="StatusKind.IceLocked"/>: the Frost Lance's freeze
    /// bubble model (shell, crystals at its foot, a disc of rime on the ground), sized to the body
    /// and standing on the ground under it.
    ///
    /// <para>
    /// <b>It ends one of two ways, and says which.</b> Cleared with time left, the ice was struck:
    /// it bursts into shards with a crack. Run down, it thaws: a puff of mist and nothing violent.
    /// Both are read off the condition (see <see cref="StatusShell"/>), so every machine draws the
    /// same ending without being told. The last half second of a thaw trembles, so the shooter can
    /// see the moment the target is about to move again (GDC-L1-UX-0003).
    /// </para>
    /// </summary>
    public sealed class FrostBubbleShell : StatusShell
    {
        private const string ShellPath = "Status/FrostBubble";
        private const string ShatterPath = "Status/FrostShatter";
        private const string ThawPath = "Status/FrostThaw";

        /// <summary>How much taller than the body the dome stands.</summary>
        private const float Padding = 1.15f;

        /// <summary>Seconds the ice takes to close.</summary>
        private const float CloseSeconds = 0.18f;

        /// <summary>How far past its size the ice swells as it closes, then settles back.</summary>
        private const float CloseOvershoot = 0.12f;

        /// <summary>Seconds before the thaw over which the ice trembles.</summary>
        private const float TrembleSeconds = 0.5f;

        /// <summary>How far the ice trembles, as a share of its size.</summary>
        private const float Tremble = 0.012f;

        private static GameObject shellLook, shatterLook, thawLook;
        private static bool shellMissing, shatterMissing, thawMissing;

        private Transform ice;
        private float fittedScale;
        private Vector3 fitted;
        private Vector3 restPosition;

        protected override StatusKind Kind => StatusKind.IceLocked;

        protected override GameObject BuildShell(Bounds body)
        {
            GameObject look = LoadLook(ShellPath, ref shellLook, ref shellMissing);
            if (look == null) return null;

            GameObject shell = Instantiate(look, Vector3.zero, Quaternion.identity);
            shell.name = "FrostBubble";
            Bounds native = RenderedBounds(shell);

            // Uniform: ice is not squashed to fit a short body. Tall enough for the body, and wide
            // enough that a body with its arms out is still inside.
            float scale = Mathf.Max(body.size.y * Padding / Mathf.Max(native.size.y, 0.01f),
                                    Mathf.Max(body.size.x, body.size.z) * Padding /
                                    Mathf.Max(Mathf.Min(native.size.x, native.size.z), 0.01f));

            Adopt(shell);
            ice = shell.transform;
            ice.SetPositionAndRotation(new Vector3(body.center.x, body.min.y, body.center.z),
                                       Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            fittedScale = scale;
            fitted = native.size * scale;
            SetWorldScale(ice, Vector3.one * scale);
            restPosition = ice.localPosition;

            Sfx.Play(SfxId.ImpactShield, body.center);
            return shell;
        }

        protected override void Animate(float age, float remaining)
        {
            float close = Mathf.Clamp01(age / CloseSeconds);
            float swell = 1f + CloseOvershoot * Mathf.Sin(close * Mathf.PI);
            SetWorldScale(ice, Vector3.one * (fittedScale * Mathf.Max(close * swell, 0.001f)));

            float secondsLeft = Receiver.SecondsLeft(Kind);
            Vector3 shake = secondsLeft < TrembleSeconds
                ? Random.insideUnitSphere * (Tremble * fitted.y * (1f - secondsLeft / TrembleSeconds))
                : Vector3.zero;
            ice.localPosition = restPosition + shake;
        }

        protected override void OnEnded(bool early)
        {
            GameObject effect = early
                ? LoadLook(ShatterPath, ref shatterLook, ref shatterMissing)
                : LoadLook(ThawPath, ref thawLook, ref thawMissing);

            Vector3 at = ice != null ? ice.position + Vector3.up * (fitted.y * 0.5f) : transform.position;
            Leave(effect, at, fitted);
            if (early) Sfx.Play(SfxId.ImpactCritical, at);
        }
    }
}
