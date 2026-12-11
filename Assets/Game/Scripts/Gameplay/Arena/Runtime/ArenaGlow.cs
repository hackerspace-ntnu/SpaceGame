using UnityEngine;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// The light, particles and glowing inlays that mark something in a capture-the-flag match:
    /// a pedestal, or the ship part itself. Passive — whoever owns it calls <see cref="Show"/> every
    /// frame with the colour of the moment, or <see cref="Hide"/>, off replicated state, so every
    /// peer draws the same thing without anything of its own on the wire.
    ///
    /// <para>
    /// <see cref="Show"/> has two strengths: <i>bright</i>, for "the ship part is here, come and take
    /// it", and dim, for a pedestal whose part has been taken — the light is still there so the
    /// spot reads, but it stops calling attention to itself and the particles stop.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public class ArenaGlow : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Glowing parts of the model, drawn with an unlit material whose colour is replaced here.")]
        [SerializeField] private Renderer[] inlays = new Renderer[0];

        [Tooltip("HDR multiplier on the inlay colour, so bloom picks it up.")]
        [SerializeField, Min(0f)] private float inlayIntensity = 3f;

        [SerializeField] private Light glowLight;

        [SerializeField, Min(0f)] private float lightIntensity = 4f;

        [Tooltip("Rising motes, ground ripples, a trail. Their start colour is replaced; they emit only while bright.")]
        [SerializeField] private ParticleSystem[] emitters = new ParticleSystem[0];

        [Tooltip("Seconds per breath of the light and inlays.")]
        [SerializeField, Min(0.1f)] private float pulseSeconds = 1.6f;

        [Tooltip("How far the breath dips, as a fraction of full strength.")]
        [SerializeField, Range(0f, 1f)] private float pulseDepth = 0.3f;

        [Tooltip("Strength of a dim glow, as a fraction of a bright one.")]
        [SerializeField, Range(0f, 1f)] private float dimStrength = 0.15f;

        private MaterialPropertyBlock block;
        private bool hidden;

        private void Awake()
        {
            block = new MaterialPropertyBlock();

            if (glowLight == null && emitters.Length == 0 && inlays.Length == 0)
                Debug.LogError($"[Arena] Glow '{name}' has no light, particles or inlays, so it shows nothing.", this);
        }

        /// <summary>Lights it in <paramref name="colour"/>, at full strength when <paramref name="bright"/>.</summary>
        public void Show(Color colour, bool bright)
        {
            hidden = false;
            float breath = 1f - pulseDepth * (0.5f + 0.5f * Mathf.Sin(Time.time * 2f * Mathf.PI / pulseSeconds));
            float strength = (bright ? 1f : dimStrength) * breath;

            if (glowLight != null)
            {
                glowLight.enabled = true;
                glowLight.color = colour;
                glowLight.intensity = lightIntensity * strength;
            }

            Color inlay = colour * (inlayIntensity * strength);
            inlay.a = 1f;
            block.SetColor(BaseColorId, inlay);
            foreach (Renderer inlayRenderer in inlays)
            {
                if (inlayRenderer != null) inlayRenderer.SetPropertyBlock(block);
            }

            foreach (ParticleSystem emitter in emitters)
            {
                if (emitter == null) continue;

                ParticleSystem.MainModule main = emitter.main;
                main.startColor = colour;
                Emit(emitter, bright);
            }
        }

        /// <summary>Puts it out: no light, dark inlays, and the particles already in the air fade out.</summary>
        public void Hide()
        {
            if (hidden) return;
            hidden = true;

            if (glowLight != null) glowLight.enabled = false;

            block.SetColor(BaseColorId, Color.black);
            foreach (Renderer inlayRenderer in inlays)
            {
                if (inlayRenderer != null) inlayRenderer.SetPropertyBlock(block);
            }

            foreach (ParticleSystem emitter in emitters)
            {
                if (emitter != null) Emit(emitter, false);
            }
        }

        private static void Emit(ParticleSystem emitter, bool on)
        {
            if (on && !emitter.isEmitting) emitter.Play();
            else if (!on && emitter.isEmitting) emitter.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}
