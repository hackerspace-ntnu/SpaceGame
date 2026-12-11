// A gun that fires a visible shot from a magazine of rounds: the Frost Lance and the Gravity
// Revolver. What the shot DOES is the shot's (a StraightShot); how the gun shows its rounds is the
// subclass's. This is the trigger, the count, the muzzle, and which machine flies which copy.
using SpaceGame.Audio;
using SpaceGame.Core;
using UnityEngine;

namespace SpaceGame.Items
{
    /// <summary>
    /// The press of a magazine-fed gun, split the way every artifact splits it.
    ///
    /// <list type="bullet">
    /// <item><b>Owner</b> (<see cref="OnRequestUse"/>): spends a round, or finds none, and sends the
    /// answer — <c>B</c> is <see cref="Shot"/> or <see cref="Dry"/> — with the muzzle in <c>P</c> and
    /// the aim in <c>R</c>. The holder's machine is the only one with a live aim and the only one
    /// whose count is the truth.</item>
    /// <item><b>Authority</b> (<see cref="Use"/>): flies the shot that decides things.</item>
    /// <item><b>Every machine</b> (<see cref="Present"/>): the report or the click, the muzzle
    /// flash, a cosmetic shot where the authority's is not, and a mirror of the count so the gun's
    /// own readout (vials, drum) is right in every hand.</item>
    /// </list>
    ///
    /// <para>
    /// <c>useSound</c> stays empty: <c>PlayUse</c> plays it on every press, the clicks on an empty
    /// gun included, so the report is <see cref="fireSound"/>, played only for a real shot — the
    /// basic gun's rule (Artifacts.md).
    /// </para>
    /// </summary>
    public abstract class MagazineGun : ToolItem
    {
        /// <summary><c>NetArg.B</c>: a round left the barrel.</summary>
        protected const int Shot = 1;

        /// <summary><c>NetArg.B</c>: the trigger was pulled on nothing.</summary>
        protected const int Dry = 0;

        public override UseAuthority Authority => UseAuthority.Server;

        [Header("Shot")]
        [Tooltip("The projectile. Instantiated LOCALLY by every machine, so it must NOT be in the " +
                 "network prefab list.")]
        [SerializeField] private StraightShot shotPrefab;

        [Tooltip("Where the shot leaves. Placed on the prefab at the model's muzzle marker.")]
        [SerializeField] protected Transform muzzle;

        [Tooltip("How far ahead the aim is resolved: the shot flies from the muzzle at whatever the " +
                 "crosshair covers within this, or at this distance along it.")]
        [SerializeField] private float aimRange = 60f;

        [Tooltip("Seconds between shots, however fast the trigger is pulled.")]
        [SerializeField] private float refireSeconds = 0.25f;

        [SerializeField] protected ShotMagazine magazine = new ShotMagazine();

        [Header("Muzzle")]
        [SerializeField] private ParticleSystem muzzleBurst;
        [SerializeField] private Light muzzleFlash;
        [SerializeField] private float flashSeconds = 0.08f;

        [Header("Glow")]
        [Tooltip("Renderers with glowing parts: they pulse at rest, flare on a shot and die down " +
                 "while the gun reloads. Only their slots that use Glow Material are driven, so a " +
                 "mesh whose trim glows keeps its metal dark.")]
        [SerializeField] private Renderer[] glowParts = System.Array.Empty<Renderer>();

        [Tooltip("The material of the parts that glow. Must have emission switched on: the glow " +
                 "only changes its emission colour, per renderer, through a property block.")]
        [SerializeField] private Material glowMaterial;

        [SerializeField, ColorUsage(false, true)] private Color glow = Color.white;

        [Tooltip("Glow at rest, after a shot, and while reloading, as multiples of the colour above.")]
        [SerializeField] private Vector3 restFlareReloading = new Vector3(0.6f, 2.5f, 0.08f);

        [Tooltip("Seconds a shot's flare takes to fade.")]
        [SerializeField] private float flareSeconds = 0.3f;

        [Tooltip("Pulses per second of the resting glow, and how deep each pulse is.")]
        [SerializeField] private float pulsesPerSecond = 0.5f;
        [SerializeField, Range(0f, 1f)] private float pulseDepth = 0.25f;

        [Header("Recoil")]
        [Tooltip("The part that kicks back when the gun fires — the model, usually.")]
        [SerializeField] private Transform kickPart;

        [Tooltip("How far the kick pushes it back along the barrel, in the prefab's own metres.")]
        [SerializeField] private float kickDistance = 0.03f;

        [Tooltip("How far the kick tips the muzzle up, in degrees.")]
        [SerializeField] private float kickDegrees = 9f;

        [Tooltip("Seconds the kick takes to settle.")]
        [SerializeField] private float kickSeconds = 0.18f;

        [Header("Sound")]
        [SerializeField] private SfxId fireSound = SfxId.WeaponEnergyFire;
        [SerializeField] private SfxId drySound = SfxId.WeaponGunEmpty;
        [SerializeField] private SfxId reloadSound = SfxId.WeaponGunReload;

        private float nextShot = float.NegativeInfinity;
        private float authorityNextShot = float.NegativeInfinity;
        private float flashEnds = float.NegativeInfinity;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock glowProperties;
        private (Renderer part, int slot)[] glowSlots;
        private Vector3 kickRestPosition;
        private Quaternion kickRestRotation;
        private bool kickRestCaptured;

        /// <summary>Seconds since the last shot this machine saw, for a kick or a glow.</summary>
        protected float SinceShot => Time.time - lastShotSeen;
        private float lastShotSeen = float.NegativeInfinity;

        public override void OnRequestUse(ref NetArg arg)
        {
            float now = Time.time;
            if (muzzle == null || now < nextShot || !magazine.TryFire(now))
            {
                arg.B = Dry;
                return;
            }

            nextShot = now + refireSeconds;

            Ray ray = HolderAimRay();
            Vector3 aimPoint = aimProvider != null && aimProvider.TryGetAimHit(aimRange, out RaycastHit hit)
                ? hit.point
                : ray.GetPoint(aimRange);

            Vector3 along = aimPoint - muzzle.position;
            if (along.sqrMagnitude < MinAimDistanceSqr) along = ray.direction;

            arg.B = Shot;
            arg.P = muzzle.position;
            arg.R = Quaternion.LookRotation(along.normalized);
        }

        protected override void Use()
        {
            // A click on an empty gun changes nothing in the world and costs nothing. So does a
            // shot faster than the gun can fire, which only a modified client could send — the
            // owner's own refire already held it back.
            if (UseArg.B != Shot || Time.time < authorityNextShot)
            {
                CancelUse();
                return;
            }

            authorityNextShot = Time.time + refireSeconds * 0.5f;
            Launch(cosmetic: false);
        }

        protected override void Present()
        {
            if (UseArg.B != Shot)
            {
                Sfx.Play(drySound, transform.position);
                Presented(fired: false);
                return;
            }

            float now = Time.time;
            lastShotSeen = now;

            // The owner already spent the round in OnRequestUse; everybody else mirrors it.
            if (!OwnerIsLocal()) magazine.TryFire(now);

            // The authority flew the real shot in Use. Asked of the OWNER's object, not of this
            // item: an equipped item's NetworkObject is never spawned, so Simulates(this) is true on
            // every machine and would leave every peer watching a gun that fires nothing — the
            // bazooka's trap (DragonBazookaArtifact.Present).
            if (owner != null && !Network.Simulates(owner.transform)) Launch(cosmetic: true);

            Sfx.Play(fireSound, transform.position);
            if (magazine.Reloading(now)) Sfx.Play(reloadSound, transform.position);

            if (muzzleBurst != null) muzzleBurst.Play(withChildren: true);
            if (muzzleFlash != null)
            {
                muzzleFlash.enabled = true;
                flashEnds = now + flashSeconds;
            }

            Presented(fired: true);
        }

        /// <summary>A shot or a click was just shown on this machine. For the gun's own moving parts.</summary>
        protected virtual void Presented(bool fired) { }

        private void Launch(bool cosmetic)
        {
            if (shotPrefab == null) return;

            StraightShot shot = Instantiate(shotPrefab);
            shot.Launch(owner, UseArg.P, UseArg.R * Vector3.forward, cosmetic);
        }

        protected virtual void Update()
        {
            if (muzzleFlash != null && muzzleFlash.enabled && Time.time >= flashEnds) muzzleFlash.enabled = false;
            Kick();
            Glow();
        }

        /// <summary>How much of a shot's flare is left, 1 on the shot → 0.</summary>
        protected float Flare => flareSeconds > 0f ? 1f - Mathf.Clamp01(SinceShot / flareSeconds) : 0f;

        private void Glow()
        {
            glowSlots ??= FindGlowSlots();
            if (glowSlots.Length == 0) return;

            float now = Time.time;
            float pulse = 1f + pulseDepth * Mathf.Sin(now * pulsesPerSecond * 2f * Mathf.PI);
            float strength = magazine.Reloading(now)
                ? restFlareReloading.z
                : Mathf.Lerp(restFlareReloading.x * pulse, restFlareReloading.y, Flare);

            glowProperties ??= new MaterialPropertyBlock();
            foreach ((Renderer part, int slot) in glowSlots)
            {
                if (part == null) continue;
                part.GetPropertyBlock(glowProperties, slot);
                glowProperties.SetColor(EmissionId, glow * strength);
                part.SetPropertyBlock(glowProperties, slot);
            }
        }

        private (Renderer, int)[] FindGlowSlots()
        {
            var slots = new System.Collections.Generic.List<(Renderer, int)>();
            foreach (Renderer part in glowParts)
            {
                if (part == null || glowMaterial == null) continue;

                Material[] materials = part.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] == glowMaterial) slots.Add((part, i));
            }

            return slots.ToArray();
        }

        /// <summary>
        /// Back and up, then home, off the rest pose captured once — never assigned outright, which
        /// would undo whatever rotation the imported model was seated with (Artifacts.md).
        /// </summary>
        private void Kick()
        {
            if (kickPart == null) return;
            if (!kickRestCaptured)
            {
                kickRestPosition = kickPart.localPosition;
                kickRestRotation = kickPart.localRotation;
                kickRestCaptured = true;
            }

            float k = kickSeconds > 0f ? 1f - Mathf.Clamp01(SinceShot / kickSeconds) : 0f;
            k *= k;
            kickPart.localPosition = kickRestPosition + Vector3.back * (kickDistance * k);
            kickPart.localRotation = Quaternion.AngleAxis(-kickDegrees * k, Vector3.right) * kickRestRotation;
        }

        public override void OnEquipped(GameObject holder)
        {
            base.OnEquipped(holder);
            if (muzzleFlash != null) muzzleFlash.enabled = false;
        }

        public override void CaptureItemState(ItemState state)
        {
            base.CaptureItemState(state);
            if (state != null) magazine.Capture(state, Time.time);
        }

        public override void RestoreItemState(ItemState state)
        {
            base.RestoreItemState(state);
            magazine.Restore(state, Time.time);
        }
    }
}
