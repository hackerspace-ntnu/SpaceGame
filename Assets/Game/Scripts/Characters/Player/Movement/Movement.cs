using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using SpaceGame.Core;
using SpaceGame.Gameplay;
using SpaceGame.Gameplay.Ragdoll;
using SpaceGame.Presentation;
using PlayerInputManager = SpaceGame.Core.PlayerInputManager;

namespace SpaceGame.Characters
{
    [RequireComponent(typeof(Rigidbody))]
    public class PlayerMovement : MonoBehaviour
    {
        private PlayerInputManager inputs; 
    
        [Header("Movement")]
        [Tooltip("Ordinary walking speed, and the one every other stance is measured against.")]
        [SerializeField] private float moveSpeed = 6f;

        [Tooltip("Speed while sprinting — double-tap forward and hold. See PlayerStance.")]
        [SerializeField] private float sprintSpeed = 9f;

        [Tooltip("Speed while crouched.")]
        [SerializeField] private float crouchSpeed = 2.6f;


        [SerializeField, Range(0f, 1f)] private float airControl = 0.3f;

        [Tooltip("Upward speed, in m/s, above which a carried fling still counts as in flight — " +
                 "see SteerWithoutBraking. Big enough to ignore the jitter of standing on a " +
                 "collider, small enough that any real launch clears it.")]
        [SerializeField] private float momentumRiseThreshold = 0.5f;

        [Tooltip("Sideways acceleration available while hanging from a rope, in m/s². Steering " +
                 "only — see SteerTether. It can turn a swing and pump it, never slow one.")]
        [SerializeField] private float tetherAcceleration = 22f;

        [Header("Jumping")]
        [Tooltip("Upward speed a jump starts with, m/s. Jump height grows with its square.")]
        [SerializeField] private float jumpForce = 7f;

        [Tooltip("Seconds after a jump before the next one, under the ordinary rules. A game mode " +
                 "may replace this with ready-on-landing — see SetJumpRules.")]
        [SerializeField] private float jumpCooldown = 0.6f;
        [SerializeField] private float groundCheckDistance = 0.2f;
        [SerializeField] private LayerMask groundMask = ~0;

        [Header("Animation matching")]
        [Tooltip("Ground speed the Move tree's run clip was authored to travel at. Above this " +
                 "the whole cycle is played proportionally faster, so a sprint puts down more " +
                 "steps instead of skating on the same ones.")]
        [SerializeField] private float runClipSpeed = 7.2f;

        [Tooltip("The same figure for the Crouch tree's walk clip.")]
        [SerializeField] private float crouchClipSpeed = 1.6f;

        [Tooltip("How quickly the replicated animator floats (SpeedX, SpeedY, FallSpeed) follow " +
                 "the body, in seconds. Damped here rather than by the Animator so the value can " +
                 "come to rest — see DampedAnimatorFloat.")]
        [SerializeField] private float animatorDampTime = 0.1f;

        [Tooltip("Step size the replicated animator floats are written in. Below this a change is " +
                 "not worth a network message; 0.05 m/s is invisible in the blend trees.")]
        [SerializeField] private float animatorFloatQuantum = 0.05f;

        private DampedAnimatorFloat speedX;
        private DampedAnimatorFloat speedY;
        private DampedAnimatorFloat fallSpeed;

        [Header("Dash")]
        [SerializeField] private float dashSpeed = 10f;
        [SerializeField] private GameObject playerCamera;

        [SerializeField] private Rigidbody rb;
        [SerializeField] private Animator animator;
        [SerializeField] private CapsuleCollider playerCollider;
        private PlayerStance stance;
        private LedgeClimber ledgeClimber;
        private Vector2 moveInput;
        private float jumpCooldownTimer;
        private bool jumpOnCooldown;
        private bool groundSnapEnabled = true;

        // The ordinary rules until a game mode says otherwise; see SetJumpRules.
        private float jumpHeightScale = 1f;
        private bool jumpReadyOnLanding;
        private float jumpBufferSeconds;
        private float bufferedJumpUntil = float.NegativeInfinity;
    
        [Header("Fall Damage")]
        [SerializeField] private float minFallSpeed = -5f;
        [SerializeField] private float maxFallSpeed = -30f;
        [SerializeField] private int maxFallDamage = 100;

        private float lastYVelocity;
        private bool wasGrounded;

        // Movement already computes the exact edges audio needs — the grounded transition, the
        // successful jump, the dash — and all of it from private state. Exposing them as events is
        // cheaper and far less brittle than a second component re-deriving grounded-ness with its
        // own raycast, which would drift from this one the moment either is tuned.
        /// <summary>Raised when a jump actually leaves the ground, not merely when the key is pressed.</summary>
        public event Action OnJumped;

        /// <summary>Raised on touchdown, carrying the vertical speed at impact (negative when falling).</summary>
        public event Action<float> OnLanded;

        /// <summary>Raised on a dash that was allowed to happen.</summary>
        public event Action OnDashed;

        /// <summary>Horizontal speed in m/s. Used to pace footsteps.</summary>
        public float HorizontalSpeed
        {
            get
            {
                if (rb == null) return 0f;
                Vector3 v = rb.linearVelocity;
                return new Vector3(v.x, 0f, v.z).magnitude;
            }
        }

        /// <summary>
        /// Top speed under the player's own power, in m/s. Read by the leash as the "how hard can
        /// it haul" half of a pull strength — so it is the authored ceiling, not the current speed.
        /// </summary>
        public float SprintSpeed => sprintSpeed;

        /// <summary>The ordinary walk, in m/s: what a carried load slows the player down from.</summary>
        public float WalkSpeed => moveSpeed;

        /// <summary>
        /// Where the player is asking to go, in world space, normalised — zero when they are not
        /// asking. The same vector the move solve builds; exposed so the leash can tell a struggle
        /// against the rope from a stroll along it.
        /// </summary>
        public Vector3 WishDirection
        {
            get
            {
                Vector3 move = transform.right * moveInput.x + transform.forward * moveInput.y;
                return move.sqrMagnitude > 1e-4f ? move.normalized : Vector3.zero;
            }
        }

        /// <summary>
        /// The body's own capsule — the authored one, or the first under the player when none is.
        /// Ask this rather than searching: the ragdoll puts more capsules on the bones.
        /// </summary>
        public CapsuleCollider BodyCapsule =>
            playerCollider != null ? playerCollider : GetComponentInChildren<CapsuleCollider>();

        /// <summary>Whether the player was on the ground as of the last physics step.</summary>
        public bool IsOnGround => wasGrounded;

        /// <summary>
        /// Replaces the jump's rules for as long as this body lives — a game mode's call, made on
        /// the machine that owns the player, because that is the machine that moves them.
        ///
        /// <para>
        /// <paramref name="heightScale"/> multiplies the jump's HEIGHT, not its speed: height grows
        /// with the square of the take-off speed, so the speed is scaled by its square root.
        /// </para>
        /// <para>
        /// <paramref name="readyOnLanding"/> drops the timed cooldown. The next jump is allowed the
        /// moment the body is on the ground and no longer rising — the rising test is what stops a
        /// second press in the take-off step from stacking a second launch on the first, which is
        /// all the timer was ever there to prevent. A jump that lands on a crate half-way through
        /// the timer no longer waits out the rest of it. Every jump also leaves at full speed,
        /// however fast the body was still falling when the press arrived — see
        /// <see cref="TryJump"/>.
        /// </para>
        /// <para>
        /// <paramref name="bufferSeconds"/> keeps a press that arrives that long before touchdown
        /// and spends it on landing (GDC-L1-FEEL-0003 — read the intent, not the frame). Without it
        /// a hop pressed a frame early is simply lost, which feels exactly like a landing cooldown.
        /// </para>
        /// </summary>
        public void SetJumpRules(float heightScale, bool readyOnLanding, float bufferSeconds)
        {
            jumpHeightScale = Mathf.Max(0f, heightScale);
            jumpReadyOnLanding = readyOnLanding;
            jumpBufferSeconds = Mathf.Max(0f, bufferSeconds);
        }

        /// <summary>Take-off speed under the current rules, m/s.</summary>
        private float JumpSpeed => jumpForce * Mathf.Sqrt(jumpHeightScale);

        /// <summary>
        /// The body, resolved on demand. <see cref="rb"/> is the authored reference; this is here so
        /// <see cref="EnsureMovableBody"/> can be called on a bare GameObject — a test, a
        /// script-built player — without the serialized field having been filled in.
        /// </summary>
        private Rigidbody Body => rb != null ? rb : rb = GetComponent<Rigidbody>();

        /// <summary>Logged once per player, not once per physics step. See EnsureMovableBody.</summary>
        private bool warnedAboutKinematicBody;

        /// <summary>
        /// Insists that a player who is meant to be walking has a body physics can move.
        ///
        /// A kinematic Rigidbody silently discards every <c>linearVelocity</c> write, so a player in
        /// that state stands still while everything upstream looks perfect: input arrives, this
        /// component runs to the end of FixedUpdate, the animator plays a walk. Only the body is
        /// missing from the conversation. That is not a state worth being tolerant of — there is no
        /// reading of it in which the player is having a good time — so it is corrected here rather
        /// than diagnosed later.
        ///
        /// Two things are allowed to hold the body and are left alone.
        ///
        ///   * A rider being carried. <c>MountModule</c> makes the body kinematic on purpose and
        ///     parents the player into the mount, and freeing it would drop them through their own
        ///     seat. Asked of <c>CarriedBody</c>, which every carrier registers with, plus the older
        ///     "has a parent" test for anything that carries by parenting without saying so.
        ///     <para>
        ///     The parent test alone was not enough, and the arrival is why. A player strapped into
        ///     a ship's seat for the crash landing is NOT parented — the player's NetworkTransform is
        ///     owner-authoritative and world-space, so a rider is carried by having their pose
        ///     written every frame — and is therefore kinematic with no parent, which is precisely
        ///     the shape this method exists to break. It duly broke it, every physics step, for the
        ///     whole descent.
        ///     </para>
        ///   * Somebody else's player. Netcode keeps a remote body kinematic deliberately, and this
        ///     component is disabled on those anyway — the ownership test is what makes that a rule
        ///     rather than a coincidence.
        ///
        /// It warns the first time it fires, because a body that reaches this state has come from a
        /// bug somewhere else and a silent repair would hide it. <c>RigidbodySaveable</c> was that
        /// bug once; the warning is what makes the next one findable.
        /// </summary>
        public void EnsureMovableBody()
        {
            if (Body == null || !Body.isKinematic) return;
            if (transform.parent != null) return;
            if (SpaceGame.Agents.CarriedBody.IsHeld(gameObject)) return;
            if (!Network.Owns(this)) return;

            Body.isKinematic = false;

            if (warnedAboutKinematicBody) return;
            warnedAboutKinematicBody = true;

            Debug.LogWarning(
                $"[PlayerMovement] {name} was driving a kinematic body, so nothing it was told to " +
                "do could move it. Released it. Something handed this player a body it does not " +
                "own — check whatever last touched isKinematic.", this);
        }

        /// <summary>
        /// How fast the player may travel right now.
        ///
        /// <para>
        /// The stance is asked rather than tracked, so there is exactly one component that decides
        /// whether the player is crouched — and it is the one that also shortened the capsule and
        /// dropped the camera. A player with no PlayerStance on them simply walks, which is what
        /// every caller wants from a body that has no stance to be in.
        /// </para>
        /// </summary>
        private float CurrentMoveSpeed
        {
            get
            {
                // A chill on the body takes its share off whatever the stance allows, read here on
                // the machine that owns this body — the same split as the ground grip below.
                float slowed = MoveSpeed.For(gameObject);
                if (stance != null && stance.IsCrouching) return Mathf.Min(crouchSpeed * slowed, haulSpeedCap);
                if (stance == null) return Mathf.Min(moveSpeed * slowed, haulSpeedCap);
                return Mathf.Min((stance.IsSprinting ? sprintSpeed : moveSpeed) * slowed, haulSpeedCap);
            }
        }

        private float haulSpeedCap = float.PositiveInfinity;
        private int haulEndedFrame = -1;

        /// <summary>
        /// Takes both hands and a heavy load: speed is held to <paramref name="maxSpeed"/>, and jumping and dashing are off. The
        /// caller must give it back with <see cref="StopHauling"/> — it is reached from a release, a death and a teardown alike.
        /// </summary>
        public void StartHauling(float maxSpeed) => haulSpeedCap = Mathf.Max(0.1f, maxSpeed);

        /// <summary>Gives the body its speed and its jump back. The press that let go of the load does not also jump.</summary>
        public void StopHauling()
        {
            if (!IsHauling) return;

            haulSpeedCap = float.PositiveInfinity;
            haulEndedFrame = Time.frameCount;
        }

        /// <summary>Whether something heavy is in both hands.</summary>
        public bool IsHauling => haulSpeedCap < float.PositiveInfinity;

        // Jumping and dashing are off while hauling, and on the frame it ends: the press that lets go is not also a jump.
        private bool HaulingBlocksActions => IsHauling || Time.frameCount == haulEndedFrame;

        private void Awake()
        {
            stance = GetComponent<PlayerStance>();
            ledgeClimber = GetComponent<LedgeClimber>();
            PlayerPace.Report(moveSpeed);
        }

        private void Start()
        {
            inputs = GetComponent<PlayerController>().Input;
            inputs.OnJumpPressed += OnJump;
            inputs.OnDashPressed += OnDash;

            // No hurt or death animation from here: the flinch is the server's (HurtReaction, on
            // every machine) and death is the ragdoll's.
        }

        private void FixedUpdate()
        {
            // Before anything is computed, because everything below is written into this body and a
            // kinematic one throws all of it away without complaining.
            EnsureMovableBody();

            moveInput = inputs.MoveInput;
            HandleJumpCooldown();
            SpendBufferedJump();

            if (!groundSnapEnabled)
            {
                return;
            }
        
            bool grounded = IsGrounded();

            // Deliberately skipped while on a rope. A swing on a 20 m tether passes the bottom of
            // its arc at around 19 m/s downward under this project's -18 gravity, which the fall
            // table prices at over half the player's health — so a grapple used to survive a drop
            // would bill them for the swing that saved them. The edge is still consumed: wasGrounded
            // is written below either way, so releasing over ground does not then fire a phantom
            // landing for a fall that already finished.
            // Skipped under a wing for the same reason, and one more: a glide's arrival is priced
            // on CLOSING speed by the suit itself, so letting the fall table charge for it too
            // would bill one landing twice. See WingsuitFlight.CheckForLanding for why the edge is
            // still consumed correctly on the frame the glide ends.
            if (!tethered && !gliding && !climbing && !floating) HandleFallDamage(grounded);

            // Under a wing this component is a passenger. Everything above still runs — the probe,
            // the grounded edge, the animator below — and only the two things the wing owns are
            // skipped: the horizontal write, and the fall damage above. This is deliberately not
            // an early return at the top of FixedUpdate: that is what DisableGroundSnap does, and
            // a player with no grounded state and no animator updates for the whole flight is the
            // bug the tether was written to stop repeating.
            if (gliding || climbing || floating)
            {
                lastYVelocity = rb.linearVelocity.y;
                wasGrounded = grounded;
                UpdateAnimatorParameters(rb.linearVelocity, grounded);
                return;
            }

            Vector3 move = transform.right * moveInput.x + transform.forward * moveInput.y;
            move = Vector3.ClampMagnitude(move, 1f);
            Vector3 desiredHorizontal = move * CurrentMoveSpeed;

            Vector3 velocity = rb.linearVelocity;
            Vector3 currentHorizontal = new Vector3(velocity.x, 0f, velocity.z);

            Vector3 newHorizontal;
            if (tethered)
            {
                newHorizontal = SteerTether(currentHorizontal, move);
            }
            else
            {
                // Grip is what the ground is able to do to this body, so it scales the pull toward
                // the walk target and nothing else. At the slick film's 0.05 the player still
                // steers and still has gravity; what they lose is the ability to accelerate or
                // brake, which is what being on a frictionless surface IS.
                //
                // Asked only while grounded — a body in mid-air must not read the patch below it,
                // or a jump clean over a slick pool skids through the air.
                //
                // Read HERE, on the machine that owns this body, and never written by the server:
                // the server owns the flag (GDC-L1-MP-0004) and a server-side write to a remote
                // player's velocity is overwritten within a tick with nothing in the console, while
                // reading it locally puts the skid on the frame the player is looking at
                // (GDC-L1-FEEL-0002). Wheeled and legged movers ask GroundGrip the same question.
                float control = grounded ? GroundGrip.For(gameObject, groundPoint) : airControl;
                newHorizontal = Vector3.Lerp(currentHorizontal, desiredHorizontal, control);
            }
            newHorizontal = SteerWithoutBraking(currentHorizontal, newHorizontal, grounded);

            velocity.x = newHorizontal.x;
            velocity.z = newHorizontal.z;
            rb.linearVelocity = velocity;
        
            lastYVelocity = rb.linearVelocity.y;
            wasGrounded = grounded;

            UpdateAnimatorParameters(velocity, grounded);
        }
    
        /// <summary>
        /// Momentum this component did not produce and must not throw away.
        ///
        /// Set by <see cref="CarryMomentum"/> and cleared the moment the player
        /// lands or slows to a walk, so it is off for all of ordinary movement.
        /// "Lands" is stricter than the ground probe — see <see cref="SteerWithoutBraking"/>.
        /// </summary>
        private bool carryingMomentum;

        /// <summary>
        /// Keep whatever horizontal speed the body has until it lands.
        ///
        /// Called by anything that flings the player faster than they can run —
        /// today that is coming out of a portal. Without it the aim of
        /// "speedy thing goes in, speedy thing comes out" cannot survive
        /// <see cref="FixedUpdate"/>: the lerp below pulls horizontal velocity
        /// 30% of the way toward a 6 m/s walk fifty times a second, which turns
        /// a 40 m/s exit into a stroll in about a fifth of a second. The player
        /// sees the fling start and then be visibly confiscated.
        /// </summary>
        public void CarryMomentum() => carryingMomentum = true;

        /// <summary>
        /// True while something else is doing the moving on a rope — today the grappling hook.
        /// Unlike <see cref="carryingMomentum"/> this never expires on its own: the thing holding
        /// the rope is the only one that knows when it let go.
        /// </summary>
        private bool tethered;

        /// <summary>
        /// Hand the body over to a rope, or take it back.
        ///
        /// <para>
        /// This replaces what the grappling hook used to do, which was call
        /// <see cref="DisableGroundSnap"/> for 999 seconds. That name undersells it — a disabled
        /// ground snap makes <see cref="FixedUpdate"/> return before it does anything at all, so a
        /// grappling player had no steering, no animator updates and no grounded state for the whole
        /// swing. It also began at the press rather than at the hit, which is why firing the hook
        /// felt like being dragged before it had caught anything: control was gone the moment the
        /// trigger came down, while the rope was still in the air.
        /// </para>
        /// <para>
        /// A tether keeps every one of those running and changes only how the move input is applied.
        /// The caller MUST clear it — see the grappling hook's StopGrapple, which is reached from
        /// its release, its arrival, and its teardown alike.
        /// </para>
        /// </summary>
        public void SetTethered(bool value) => tethered = value;

        /// <summary>Whether a rope currently owns this body's horizontal motion.</summary>
        public bool IsTethered => tethered;

        /// <summary>
        /// True while a wing owns this body's motion entirely — today the wingsuit.
        ///
        /// <para>
        /// Wider than <see cref="tethered"/>, which only changes how the move input is applied: a
        /// wing writes all three axes and its own gravity, so this component must write none of
        /// them. Narrower than <see cref="DisableGroundSnap"/>, which stops the probe and the
        /// animator too — those are still wanted, because the wing asks this component where the
        /// ground is and the body still has to be animated while it flies.
        /// </para>
        /// <para>
        /// Like the tether it never expires on its own. The wing is the only thing that knows when
        /// it folded, and <c>WingsuitFlight.End</c> is reached from the fold, the landing and the
        /// teardown alike.
        /// </para>
        /// </summary>
        public void SetGliding(bool value) => gliding = value;

        /// <summary>Whether a wing currently owns this body.</summary>
        public bool IsGliding => gliding;

        /// <summary>See <see cref="SetGliding"/>. Owner-side only; nothing replicates it.</summary>
        private bool gliding;

        /// <summary>
        /// True while a ladder owns this body — <c>LadderClimber</c>. Treated exactly as a glide is:
        /// the climber writes all three axes with gravity off, so this component writes none of
        /// them, bills no fall damage for the slide down, and keeps the probe and the animator
        /// running. It also steps aside for Jump, which on a ladder means "climb", not "leap".
        /// The climber is the only thing that knows when it let go, and must clear it.
        /// </summary>
        public void SetClimbing(bool value) => climbing = value;

        /// <summary>Whether a ladder currently owns this body.</summary>
        public bool IsClimbing => climbing;

        /// <summary>True while a gravity bubble carries this body — see <see cref="SetFloating"/>.</summary>
        private bool floating;

        /// <summary>
        /// Hand the body to a gravity bubble's lift, or take it back.
        ///
        /// <para>
        /// A passenger state like <see cref="SetClimbing"/>: the ground probe, the grounded edge and
        /// the animator keep running, while the horizontal write, jumping, dashing and fall damage
        /// are the lift's to skip — a walk target pulled toward fifty times a second would drag the
        /// body back down the bubble's own drift, and the rise is not a fall to be billed. Fall
        /// damage comes back with the body, so the drop after a pop is priced like any other.
        /// </para>
        /// <para>
        /// Owner-side only, like every other state here: the lift that calls it runs on the machine
        /// that owns this body. The caller MUST clear it; <c>GravityLift</c> does from every way it
        /// can end.
        /// </para>
        /// </summary>
        public void SetFloating(bool value) => floating = value;

        /// <summary>Whether a gravity bubble owns this body's motion.</summary>
        public bool IsFloating => floating;

        /// <summary>See <see cref="SetClimbing"/>. Owner-side only; nothing replicates it.</summary>
        private bool climbing;

        /// <summary>
        /// Outward normal of whatever the ground probe last found, or up when it found nothing.
        ///
        /// <para>
        /// Exposed because a landing has to be priced against the surface it happened on: gliding
        /// down a dune face at the angle of the dune is an arrival at almost no closing speed,
        /// and assuming a level normal would charge for the whole descent. Read from the same
        /// sphere cast <see cref="IsOnGround"/> answers from, so the two can never disagree.
        /// </para>
        /// </summary>
        public Vector3 GroundNormal => groundNormal;

        private Vector3 groundNormal = Vector3.up;

        /// <summary>
        /// Where the ground probe last touched down, which is where this body is standing for the
        /// purpose of asking <see cref="GroundGrip"/> what is underfoot. Taken from the same sphere
        /// cast <see cref="groundNormal"/> comes from, so the two can never describe different
        /// surfaces; the body's own position would be a metre above the sand and, on a slope,
        /// somewhere else entirely.
        /// </summary>
        private Vector3 groundPoint;

        /// <summary>
        /// True while the player is riding something sprung — today the jumping rod.
        ///
        /// <para>
        /// Deliberately much narrower than <see cref="tethered"/>, and the narrowness is the point.
        /// A tether takes over horizontal motion; this changes nothing about how the player moves.
        /// It does two things and no more.
        /// </para>
        /// <para>
        /// It suppresses <b>fall damage</b>, because the whole business of a pogo stick is arriving
        /// hard and leaving harder: at this project's -18 gravity a three-metre hop lands at about
        /// -11 m/s, which the fall table prices at a fifth of the player's health — so a rod that
        /// bounced you well would kill you in five bounces.
        /// </para>
        /// <para>
        /// And it hands over the <b>Jump button</b>: <see cref="OnJump"/> steps aside, leaving the
        /// press to whatever is doing the bouncing. On the rod a press means the landing boost, and
        /// a 7 m/s leg jump firing underneath it would overwrite an 11 m/s hop.
        /// </para>
        /// <para>
        /// The rod is left to write <c>linearVelocity.y</c> directly rather than being given a
        /// method here, because <see cref="FixedUpdate"/> only ever writes x and z: the vertical
        /// axis is already free for anything that wants it, and a second jump API would be a second
        /// thing to keep in step with this one.
        /// </para>
        /// </summary>
        public void SetBouncing(bool value) => bouncing = value;

        /// <summary>Whether something sprung is absorbing this player's landings.</summary>
        public bool IsBouncing => bouncing;

        /// <summary>See <see cref="SetBouncing"/>. Owner-side only; nothing replicates it.</summary>
        private bool bouncing;

        /// <summary>
        /// Air steering for a player hanging on a rope.
        ///
        /// The ordinary air lerp cannot be used here, for the same reason
        /// <see cref="CarryMomentum"/> had to exist: it pulls horizontal velocity 30% of the way
        /// toward a 6 m/s walk fifty times a second, so a 25 m/s swing is confiscated in about a
        /// fifth of a second and the pendulum dies before it completes one pass.
        ///
        /// So this pushes instead of blending toward a target. The player can turn the arc and pump
        /// it, and nothing they press can brake it. The ceiling is whichever is greater of the speed
        /// they already had and a walk — steering can never itself become a source of speed, and a
        /// slow hang near the anchor is still nudgeable at walking pace.
        ///
        /// <para>
        /// Used whether or not the player is on the ground. Excluding the grounded case was the
        /// obvious-looking call — on your feet you should walk normally — and it was wrong. On the
        /// ground the ordinary branch runs at <c>control = 1</c>, which sets horizontal velocity
        /// straight to the input target, and with no input that target is ZERO. So a winch pulling
        /// toward anything near horizontal had its entire effect deleted fifty times a second while
        /// the player stood there; and because the distance to the anchor then never changed, the
        /// hook's own stall guard dropped the rope a moment later. Standing on the ground was a hard
        /// counter to the grappling hook.
        /// </para>
        /// <para>
        /// Nothing is given up by including it: with no move input this returns the current velocity
        /// unchanged, so ground friction, gravity and the rope all still do exactly what they did.
        /// </para>
        /// </summary>
        private Vector3 SteerTether(Vector3 current, Vector3 move)
        {
            Vector3 steered = current + move * (tetherAcceleration * Time.fixedDeltaTime);

            float ceiling = Mathf.Max(current.magnitude, CurrentMoveSpeed);
            return steered.magnitude > ceiling ? steered.normalized * ceiling : steered;
        }

        /// <summary>
        /// While momentum is being carried, air control may TURN the flight but
        /// never slow it.
        ///
        /// Preserving the magnitude rather than skipping the lerp is what keeps
        /// the player steerable in mid-air, which is the half of air control
        /// that was always wanted. It ends by itself: on touchdown, because the
        /// ground is where speed is supposed to be given back, and at walking
        /// pace, because below that there is no fling left to protect.
        ///
        /// <para>
        /// "On touchdown" cannot be read off <see cref="IsGrounded"/> alone, which is why
        /// <paramref name="grounded"/> is qualified by whether the body is still RISING. That probe
        /// sphere-casts a 0.45 m sphere from the capsule's centre over the full half-height plus
        /// the ground check distance, so with the authored capsule it keeps answering "grounded"
        /// for roughly the first 0.6 m of clearance. A fling leaves at up to ~10 m/s of vertical,
        /// which is 0.2 m of rise per physics step — so the launch is still "grounded" for the
        /// next several ticks, and the unqualified clause cleared the latch on the very first one.
        /// The horizontal half was then handed to the ordinary <c>control = 1</c> lerp, whose
        /// target with no input is ZERO: a standing victim popped straight up and landed on the
        /// spot, and the gauntlet's own recoil died the same way.
        /// </para>
        /// <para>
        /// Rising is not an escape hatch. Gravity spends the launch in well under a second, after
        /// which a grounded body clears the latch exactly as before; and the walking-pace clause
        /// is untouched, so it still ends a carry that has nothing left to protect.
        /// </para>
        /// </summary>
        private Vector3 SteerWithoutBraking(Vector3 current, Vector3 steered, bool grounded)
        {
            if (!carryingMomentum) return steered;

            float carried = current.magnitude;
            bool rising = rb != null && rb.linearVelocity.y > momentumRiseThreshold;
            if (ShouldEndCarry(grounded, rising, carried, CurrentMoveSpeed))
            {
                carryingMomentum = false;
                return steered;
            }

            return steered.sqrMagnitude > 1e-6f ? steered.normalized * carried : current;
        }

        /// <summary>
        /// Whether a carried fling is finished — the decision <see cref="SteerWithoutBraking"/>
        /// makes, pulled out as pure arithmetic so it can be pinned by a test without a physics
        /// scene, and so the reasoning above lives next to something checkable.
        ///
        /// <para>
        /// A body that is still rising has not landed, whatever the ground probe says; and a body
        /// down to walking pace has no fling left to protect, whether or not it is in the air.
        /// </para>
        /// </summary>
        public static bool ShouldEndCarry(bool grounded, bool rising, float carriedSpeed, float moveSpeed)
            => (grounded && !rising) || carriedSpeed <= moveSpeed;

        private void HandleFallDamage(bool grounded)
        {
            // Detect landing (was in air, now grounded)
            if (!wasGrounded && grounded)
            {
                // Fired for every landing, including harmless ones — audio wants the soft touchdowns
                // too, and the impact speed lets a listener pick between a step and a thud.
                OnLanded?.Invoke(lastYVelocity);

                // A sprung landing costs nothing. The event above still fires — the landing did
                // happen and audio still wants it — but the arrival was absorbed by something the
                // player is deliberately standing on rather than by their legs.
                if (bouncing) return;

                // Only apply if falling fast enough
                if (lastYVelocity < minFallSpeed)
                {
                    float t = Mathf.InverseLerp(minFallSpeed, maxFallSpeed, lastYVelocity);
                    int damage = Mathf.RoundToInt(t * maxFallDamage);

                    ApplyFallDamage(damage);
                }
            }
        }
    
        private void ApplyFallDamage(int damage)
        {
            // A landing too soft to round to any damage is not a fall worth falling over for.
            if (damage <= 0) return;

            var health = GetComponent<HealthComponent>();
            if (health)
            {
                // The landing knocks the player flat for exactly the fall's time; the damage that
                // follows costs health only — damage never knocks a body down on its own.
                RagdollController.RequestFallKnockdown(this);

                // Only the owner measures its own fall, but the server owns the health that
                // results — otherwise a client's landing hurts nobody but their own screen.
                NetDamage.Apply(health.gameObject, damage);
            }
        }

        private void UpdateAnimatorParameters(Vector3 velocity, bool grounded)
        {
            if (!animator || animator.runtimeAnimatorController == null) return;

            Vector3 localVelocity = transform.worldToLocalMatrix.MultiplyVector(velocity);
            bool crouching = stance != null && stance.IsCrouching;

            // SpeedX/SpeedY feed two blend trees that were authored in different units. The
            // standing Move tree places its clips at the ground speed each one travels at — walk
            // at 4, run at 7.2 — so it wants metres per second. The Crouch tree places its four
            // clips on a unit square, so it wants a direction. Handing both the same number is
            // what pins the crouch blend to full stride the instant the player nudges the stick.
            float blendScale = crouching ? 1f / Mathf.Max(0.01f, crouchSpeed) : 1f;

            // Damped and quantised on this side rather than by SetFloat's own damping, because
            // ClientNetworkAnimator sends any float that differs from last frame's, reliably, and
            // the Animator's damping never quite stops moving. These four are what a standing
            // player used to replicate every frame.
            animator.SetFloat("SpeedX", speedX.Step(localVelocity.x * blendScale, animatorDampTime,
                                                    Time.deltaTime, animatorFloatQuantum));
            animator.SetFloat("SpeedY", speedY.Step(localVelocity.z * blendScale, animatorDampTime,
                                                    Time.deltaTime, animatorFloatQuantum));
            animator.SetFloat("FallSpeed", fallSpeed.Step(velocity.y, animatorDampTime,
                                                          Time.deltaTime, animatorFloatQuantum));
            animator.SetFloat("MoveAnimSpeed", DampedAnimatorFloat.Quantise(
                StrideRate(localVelocity, crouching), animatorFloatQuantum));
            animator.SetBool("IsGrounded", grounded);
            animator.SetBool("IsImmobalized", !groundSnapEnabled);
        }

        /// <summary>
        /// How fast to play the walk cycle so the feet keep up with the ground.
        ///
        /// <para>
        /// A blend tree picks WHICH clip plays, never how fast; the clip runs at the pace it was
        /// authored at whatever the body is doing. So the tree's fastest anchor is also the fastest
        /// the legs can honestly go, and a sprint past it is a run animation sliding along the
        /// floor. Above that anchor the state's whole playback rate is scaled by however far past
        /// it the player is, which is the only field that actually changes stride length.
        /// </para>
        /// <para>
        /// Below the anchor it returns exactly 1, so ordinary walking is untouched — and so is the
        /// idle at the centre of the tree, which a rate derived from speed would otherwise freeze
        /// solid the moment the player stood still.
        /// </para>
        /// </summary>
        private float StrideRate(Vector3 localVelocity, bool crouching)
        {
            float clipSpeed = crouching ? crouchClipSpeed : runClipSpeed;
            return HumanoidParams.StrideRate(new Vector2(localVelocity.x, localVelocity.z).magnitude, clipSpeed);
        }

        public void ForceIdleAnimation()
        {
            if (!animator)
            {
                return;
            }

            speedX.Reset(0f);
            speedY.Reset(0f);
            fallSpeed.Reset(0f);

            animator.SetFloat("SpeedX", 0f);
            animator.SetFloat("SpeedY", 0f);
            animator.SetFloat("FallSpeed", 0f);
            animator.SetFloat("MoveAnimSpeed", 1f);
            animator.SetBool("IsGrounded", IsGrounded());
            animator.SetBool("IsImmobalized", true);
        }

        public void OnJump()
        {
            if (!TryJump() && jumpBufferSeconds > 0f) bufferedJumpUntil = Time.time + jumpBufferSeconds;
        }

        /// <summary>A jump press, now: a ledge climb, a jump, or nothing. True when it did something.</summary>
        private bool TryJump()
        {
            if (rb == null || !isActiveAndEnabled || rb.isKinematic)
            {
                return false;
            }

            // Something sprung owns Jump while it is carrying this player — see SetBouncing. Not
            // merely tidiness: the leg jump is 7 m/s and it SETS the vertical axis, so pressing it
            // in the same physics step as the jumping rod's 11 m/s hop would overwrite the hop with
            // a smaller number and the player would go lower for having timed it well.
            if (bouncing || climbing || floating || HaulingBlocksActions)
            {
                return false;
            }

            // A wall too tall to jump onto is climbed instead. Asked here, before the leg jump, rather
            // than by a second Jump subscriber: two subscribers fire in no defined order, and the jump
            // would leave the ground in the same step the climb took the body.
            if (ledgeClimber != null && ledgeClimber.TryClimb())
            {
                return true;
            }

            if (!IsGrounded() || jumpOnCooldown) return false;

            // Written straight into the velocity rather than added as a force, so the take-off is
            // visible to the very next read — the ready-on-landing test asks whether the body is
            // still rising, and a queued force would answer "no" for one step.
            //
            // Under ready-on-landing the jump REPLACES what is left of the fall instead of adding
            // to it. The ground probe reaches about half a metre below the feet, so a press just
            // before touchdown counts as grounded while the body is still dropping at nearly the
            // jump's own speed — added together they made a jump of almost nothing, which then
            // read as the next jump being ready, and a held key launched twice per landing.
            Vector3 v = rb.linearVelocity;
            v.y = jumpReadyOnLanding ? JumpSpeed : Mathf.Min(v.y, 0f) + JumpSpeed;
            rb.linearVelocity = v;
            jumpOnCooldown = true;
            bufferedJumpUntil = float.NegativeInfinity;

            OnJumped?.Invoke();
            return true;
        }

        /// <summary>A press kept from just before touchdown, spent as soon as it can be. See SetJumpRules.</summary>
        private void SpendBufferedJump()
        {
            if (Time.time <= bufferedJumpUntil) TryJump();
        }

        public void OnDash()
        {
            if (rb == null || !isActiveAndEnabled || rb.isKinematic || floating || HaulingBlocksActions)
            {
                return;
            }

            Vector3 dashDirection = transform.forward;
            if (playerCamera)
            {
                dashDirection = playerCamera.transform.forward;
            }

            dashDirection.y = 0f;
            dashDirection.Normalize();

            Vector3 velocity = rb.linearVelocity;
            velocity = dashDirection * dashSpeed + Vector3.up * velocity.y;
            rb.linearVelocity = velocity;

            OnDashed?.Invoke();
        }

        public void DisableGroundSnap(float duration = 0.2f)
        {
            groundSnapEnabled = false;
            CancelInvoke(nameof(EnableGroundSnap));
            Invoke(nameof(EnableGroundSnap), duration);
        }

        private void EnableGroundSnap()
        {
            groundSnapEnabled = true;
        }

        private bool IsGrounded()
        {
            CapsuleCollider colliderToUse = BodyCapsule;
            if (colliderToUse == null)
            {
                Vector3 rayOrigin = transform.position;
                bool rayHit = Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit flat,
                                              groundCheckDistance, groundMask,
                                              QueryTriggerInteraction.Ignore);
                groundNormal = rayHit ? flat.normal : Vector3.up;
                groundPoint = rayHit ? flat.point : transform.position;
                return rayHit;
            }

            Bounds bounds = colliderToUse.bounds;
            float radius = Mathf.Max(0.05f, bounds.extents.x * 0.9f);
            Vector3 origin = bounds.center + Vector3.up * 0.05f;
            float distance = bounds.extents.y + groundCheckDistance;

            bool hit = Physics.SphereCast(origin, radius, Vector3.down, out RaycastHit ground,
                                          distance, groundMask, QueryTriggerInteraction.Ignore);

            // Up when nothing was found, rather than a stale normal from the last surface: a body
            // in the air is not standing on the slope it left.
            groundNormal = hit ? ground.normal : Vector3.up;
            groundPoint = hit ? ground.point : transform.position;
            return hit;
        }

        private void HandleJumpCooldown()
        {
            if (!jumpOnCooldown) return;

            if (jumpReadyOnLanding)
            {
                if (IsGrounded() && rb.linearVelocity.y <= momentumRiseThreshold) jumpOnCooldown = false;
                return;
            }

            jumpCooldownTimer += Time.deltaTime;
            if (jumpCooldownTimer >= jumpCooldown)
            {
                jumpOnCooldown = false;
                jumpCooldownTimer = 0f;
            }
        }
    }
}
