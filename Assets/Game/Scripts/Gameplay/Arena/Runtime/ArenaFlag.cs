using Unity.Netcode;
using UnityEngine;
using SpaceGame.Core;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// The one flag of a capture-the-flag match — a ship part floating over a stone pedestal at the
    /// centre when a round starts. It rides above the head of whoever walks into it, falls where its
    /// carrier dies, and goes home by itself if nobody takes it back within <see cref="returnSeconds"/>.
    ///
    /// <para>
    /// <b>Server</b>: owns <see cref="State"/>. It does not decide anything on its own —
    /// <see cref="ArenaMatch"/> asks it to <see cref="Deploy"/>, <see cref="PickUp"/>,
    /// <see cref="Drop"/> and <see cref="ReturnIfDue"/>, because only the match knows who is in it,
    /// who is alive and whether the round is live.
    /// </para>
    ///
    /// <para>
    /// <b>Every peer</b>: draws the authored <see cref="part"/>, its own <see cref="partGlow"/> and
    /// the home <see cref="pedestal"/> off the replicated state. The pedestal glows bright while the
    /// part sits on it and dims once it is taken; the part's light and trail take the carrier's team
    /// colour, so everyone can tell at a glance which side has it. A carried part is stood over the
    /// carrier every frame rather than parented to them, for two reasons: the carrier's body already
    /// replicates, so nothing about the part needs to move on the wire; and an eliminated arena body
    /// hides every renderer under it (<see cref="ArenaEliminatedBody"/>), which would take a parented
    /// part with it.
    /// </para>
    ///
    /// <para>
    /// A scene-placed <c>NetworkObject</c> in the arena scene, standing on the ground at the centre
    /// with its pedestal: that spot is home. The pedestal only stands while the part is in play, so
    /// an elimination match keeps the open centre it was laid out with. Nothing here is saved — a match is a single session.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public class ArenaFlag : NetworkBehaviour
    {
        [Header("Play")]
        [Tooltip("How close, across the ground, a player has to come to take the flag. Wider than the " +
                 "pedestal, so walking up against its drum is enough.")]
        [SerializeField, Min(0.1f)] private float pickupRadius = 2.5f;

        [Tooltip("How far above or below the flag a player may be and still take it.")]
        [SerializeField, Min(0.1f)] private float pickupHeight = 2.5f;

        [Tooltip("Seconds a dropped flag lies untouched before it goes back to the centre. Keeps a " +
                 "flag dropped somewhere awkward from stalling the round.")]
        [SerializeField, Min(0f)] private float returnSeconds = 15f;

        [Tooltip("What a dropped flag can come to rest on. Players are skipped whatever their layer: " +
                 "the carrier's own body is still where they fell for a moment.")]
        [SerializeField] private LayerMask groundLayers = 1;

        [Header("Look")]
        [Tooltip("The ship part, a child of this object with its centre at its origin. Moved every frame " +
                 "to wherever the flag is.")]
        [SerializeField] private Transform part;

        [Tooltip("The part's own light and trail, a child of the part: the resting colour while it lies " +
                 "loose, the carrier's team colour while it is carried.")]
        [SerializeField] private ArenaGlow partGlow;

        [Tooltip("The pedestal the part floats over at home, a child of this object standing on the ground. " +
                 "Shown only while the part is in play; bright while the part is on it, dim once it is taken.")]
        [SerializeField] private ArenaGlow pedestal;

        [Tooltip("The colour of the part and its pedestal while nobody carries it. Pale cyan, so it stands " +
                 "apart from the orange sand and cliffs and from both team colours.")]
        [SerializeField] private Color restingColour = new(0.45f, 0.9f, 1f);

        [Tooltip("Height of the part's centre over the ground at home: just clear of the pedestal's clamps.")]
        [SerializeField, Min(0f)] private float homeHover = 2.6f;

        [Tooltip("Height of the part's centre over the ground where it was dropped.")]
        [SerializeField, Min(0f)] private float droppedHover = 1f;

        [Tooltip("Where the part's centre rides on a carrier, in the carrier's own space. The player's " +
                 "origin is at hip height and their eye camera about 1.45 m above it: this keeps the whole " +
                 "part clear above the camera, so it never fills the carrier's own view.")]
        [SerializeField] private Vector3 carryOffset = new(0f, 2.3f, 0f);

        [Tooltip("The part's size while carried, as a fraction of its size on the ground — big enough to " +
                 "read across the arena, small enough not to hide the carrier.")]
        [SerializeField, Range(0.1f, 1f)] private float carriedScale = 0.6f;

        [Tooltip("Degrees per second the part turns while it lies loose, so it reads as something to " +
                 "take rather than scenery.")]
        [SerializeField] private float idleSpinDegreesPerSecond = 40f;

        [Tooltip("How far the part bobs up and down while it floats, in metres either way.")]
        [SerializeField, Min(0f)] private float bobHeight = 0.12f;

        [SerializeField, Min(0.1f)] private float bobSeconds = 2.5f;

        [Tooltip("The ship part's picture, on the HUD badge its carrier sees.")]
        [SerializeField] private Sprite icon;

        private const float GroundProbeHeight = 1.5f;
        private const float GroundProbeDistance = 60f;

        private static readonly RaycastHit[] GroundHits = new RaycastHit[16];

        private readonly NetworkVariable<ArenaFlagState> state = new(
            new ArenaFlagState { Status = ArenaFlagStatus.Absent },
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private Vector3 home;
        private Vector3 partScale;

        public ArenaFlagState State => state.Value;

        /// <summary>The ship part's picture, for the HUD. May be null.</summary>
        public Sprite Icon => icon;

        /// <summary>Seconds until a dropped flag goes home, as this peer reckons server time; 0 otherwise.</summary>
        public float SecondsUntilReturn
        {
            get
            {
                if (!IsSpawned || state.Value.Status != ArenaFlagStatus.Dropped) return 0f;
                return Mathf.Max(0f, (float)(state.Value.ReturnsAt - NetworkManager.ServerTime.Time));
            }
        }

        private void Awake()
        {
            home = transform.position;

            if (part == null)
                Debug.LogError($"[Arena] Flag '{name}' has no ship part, so nobody will see it.", this);
            else
                partScale = part.localScale;

            if (pedestal == null)
                Debug.LogError($"[Arena] Flag '{name}' has no pedestal, so its home cannot be seen.", this);
        }

        // ──────────────────────────────────────────────────────────────── server

        /// <summary>Server. Stands the flag at the centre — every round starts with it there.</summary>
        public void Deploy() => Write(new ArenaFlagState { Status = ArenaFlagStatus.Home, Position = home });

        /// <summary>Server. Takes the flag out of play: an elimination match has none.</summary>
        public void Withdraw() => Write(new ArenaFlagState { Status = ArenaFlagStatus.Absent });

        /// <summary>Whether the flag is lying somewhere, at home or dropped, for anyone to take.</summary>
        public bool IsLoose =>
            state.Value.Status == ArenaFlagStatus.Home || state.Value.Status == ArenaFlagStatus.Dropped;

        /// <summary>Whether <paramref name="player"/> is the one carrying it.</summary>
        public bool IsCarriedBy(NetworkObject player) =>
            player != null && state.Value.Status == ArenaFlagStatus.Carried &&
            state.Value.CarrierId == player.NetworkObjectId;

        /// <summary>Whether someone standing at <paramref name="position"/> is close enough to take the loose flag.</summary>
        public bool InReach(Vector3 position)
        {
            Vector3 offset = position - state.Value.Position;
            if (Mathf.Abs(offset.y) > pickupHeight) return false;

            offset.y = 0f;
            return offset.sqrMagnitude <= pickupRadius * pickupRadius;
        }

        /// <summary>Server. Puts the flag on <paramref name="player"/>'s back.</summary>
        public void PickUp(NetworkObject player) =>
            Write(new ArenaFlagState { Status = ArenaFlagStatus.Carried, CarrierId = player.NetworkObjectId });

        /// <summary>
        /// Server. Lets the flag fall from a carrier who stood at <paramref name="where"/>: onto the
        /// ground under that spot, or onto the spot itself when there is no ground to find. It goes
        /// home on its own after <see cref="returnSeconds"/>.
        /// </summary>
        public void Drop(Vector3 where, double now)
        {
            Write(new ArenaFlagState
            {
                Status = ArenaFlagStatus.Dropped,
                Position = GroundUnder(where),
                ReturnsAt = now + returnSeconds
            });
        }

        /// <summary>
        /// The nearest ground below <paramref name="where"/> that is not part of a player — players
        /// share the Default layer with the ground, and the dead carrier's bones are still standing
        /// there. <paramref name="where"/> itself when nothing is found.
        /// </summary>
        private Vector3 GroundUnder(Vector3 where)
        {
            int count = Physics.RaycastNonAlloc(where + Vector3.up * GroundProbeHeight, Vector3.down, GroundHits,
                                                GroundProbeDistance, groundLayers, QueryTriggerInteraction.Ignore);

            Vector3 rest = where;
            float nearest = float.PositiveInfinity;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = GroundHits[i];
                if (hit.distance >= nearest || hit.collider.GetComponentInParent<PlayerIdentity>() != null) continue;

                nearest = hit.distance;
                rest = hit.point;
            }

            return rest;
        }

        /// <summary>Server. Sends a dropped flag home once it has lain untouched long enough.</summary>
        public void ReturnIfDue(double now)
        {
            if (state.Value.Status == ArenaFlagStatus.Dropped && now >= state.Value.ReturnsAt) Deploy();
        }

        private void Write(ArenaFlagState next)
        {
            if (!IsServer) return;
            if (!next.Equals(state.Value)) state.Value = next;
        }

        // ──────────────────────────────────────────────────────────────── every peer

        private void LateUpdate()
        {
            ArenaFlagState current = IsSpawned ? state.Value : default;
            ShowPedestal(current.Status);

            switch (current.Status)
            {
                case ArenaFlagStatus.Home:
                    Float(current.Position + Vector3.up * homeHover, 1f, restingColour);
                    return;

                case ArenaFlagStatus.Dropped:
                    Float(current.Position + Vector3.up * droppedHover, 1f, restingColour);
                    return;

                case ArenaFlagStatus.Carried when TryGetCarrier(current.CarrierId, out NetworkObject carrier):
                    PlayerIdentity identity = carrier.GetComponent<PlayerIdentity>();
                    Color colour = identity != null ? ArenaTeamColors.Of(identity.Team) : restingColour;
                    Float(carrier.transform.TransformPoint(carryOffset), carriedScale, colour);
                    return;

                default:
                    if (part != null && part.gameObject.activeSelf) part.gameObject.SetActive(false);
                    return;
            }
        }

        /// <summary>Stands the pedestal while the part is in play — bright while the part is on it.</summary>
        private void ShowPedestal(ArenaFlagStatus status)
        {
            if (pedestal == null) return;

            bool inPlay = status != ArenaFlagStatus.Absent;
            if (pedestal.gameObject.activeSelf != inPlay) pedestal.gameObject.SetActive(inPlay);
            if (inPlay) pedestal.Show(restingColour, status == ArenaFlagStatus.Home);
        }

        /// <summary>Floats the part, spinning and bobbing, around <paramref name="centre"/>.</summary>
        private void Float(Vector3 centre, float scale, Color colour)
        {
            if (part == null) return;

            if (!part.gameObject.activeSelf) part.gameObject.SetActive(true);

            float bob = bobHeight * Mathf.Sin(Time.time * 2f * Mathf.PI / bobSeconds);
            part.SetPositionAndRotation(centre + Vector3.up * bob,
                                        Quaternion.Euler(0f, Time.time * idleSpinDegreesPerSecond, 0f));
            part.localScale = partScale * scale;

            if (partGlow != null) partGlow.Show(colour, true);
        }

        /// <summary>The carrier's player object, on any peer. False for a carrier who has just left.</summary>
        public bool TryGetCarrier(ulong carrierId, out NetworkObject carrier)
        {
            carrier = null;
            return NetworkManager != null && NetworkManager.SpawnManager != null &&
                   NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(carrierId, out carrier) &&
                   carrier != null;
        }
    }
}
