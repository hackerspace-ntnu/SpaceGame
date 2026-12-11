// Capture the flag: the second way an arena round is won (ArenaMode.CaptureTheFlag).
//
// One flag stands at the centre. Any living player who walks into it carries it; the carrier's side
// takes the round by bringing it into its own ArenaFlagBase. A carrier who dies drops it where they
// fell, and it goes home by itself if left lying. Nobody is eliminated: the dead come back at their
// base after respawnSeconds, so the round is decided by the capture, a side leaving, or the clock.
//
// The NPC standing in for an empty side never takes the part: it wanders and fights whoever it
// meets, and the part is the players' to carry.
//
// Everything here is the server's except the local death note the HUD's respawn countdown reads.
using UnityEngine;
using SpaceGame.Core;

namespace SpaceGame.Gameplay.Arena
{
    public partial class ArenaMatch
    {
        [Header("Capture the flag")]
        [Tooltip("Seconds a capture-the-flag round runs before it is called a draw and replayed.")]
        [SerializeField, Min(1f)] private float flagRoundSeconds = 180f;

        [Tooltip("Seconds a player killed in a capture-the-flag round waits before coming back at their base.")]
        [SerializeField, Min(0f)] private float respawnSeconds = 5f;

        [SerializeField] private ArenaFlag flag;

        [Tooltip("One per team, at that team's spawn.")]
        [SerializeField] private ArenaFlagBase[] flagBases = System.Array.Empty<ArenaFlagBase>();

        // Where the carrier stood at the last tick: where the flag falls if they are gone by the next.
        private Vector3 lastCarrierPosition;

        // Owner: server time this peer's own player died at, for the respawn countdown. Negative when alive.
        private double localDiedAt = -1d;

        public ArenaFlag Flag => flag;

        private bool IsFlagMatch => state.Value.Mode == ArenaMode.CaptureTheFlag;

        /// <summary>
        /// Seconds until this peer's own dead player comes back, as this peer reckons it; 0 in an
        /// elimination match or while alive. Counted from when the death reached this machine, so on
        /// a client it runs a little behind the server's — the revive itself is the server's call.
        /// </summary>
        public float LocalRespawnSecondsLeft
        {
            get
            {
                if (!IsSpawned || !IsFlagMatch || localDiedAt < 0d) return 0f;
                return Mathf.Max(0f, respawnSeconds - (float)(NetworkManager.ServerTime.Time - localDiedAt));
            }
        }

        private void NoteLocalDeath() => localDiedAt = IsSpawned ? NetworkManager.ServerTime.Time : -1d;

        /// <summary>
        /// Server, once, as the match spawns: the lobby's mode, or <see cref="modeWithoutLobby"/>
        /// when there was no lobby. A flag match in a scene with no flag or a missing base cannot be
        /// played, so it is refused loudly and played as elimination.
        /// </summary>
        private void ChooseMode()
        {
            ArenaMode mode = ArenaSession.HasMode ? ArenaSession.Mode : modeWithoutLobby;

            if (mode == ArenaMode.CaptureTheFlag && (flag == null || BaseOf(0) == null || BaseOf(1) == null))
            {
                Debug.LogError("[Arena] Capture the flag was chosen, but this arena has no ArenaFlag or " +
                               "is missing an ArenaFlagBase for a team — playing elimination instead.", this);
                mode = ArenaMode.Elimination;
            }

            ArenaMatchState next = state.Value;
            next.Mode = mode;
            state.Value = next;
        }

        /// <summary>
        /// Server, every tick of a flag match. The flag stands at the centre from the moment the
        /// match is up, not just from the first round, so players waiting can already see the goal —
        /// and is back there whenever the match falls to waiting, rather than left on the back of
        /// whoever captured it last. Retried every tick because the flag is its own scene object
        /// and may spawn after the match.
        /// </summary>
        private void KeepFlagInPlay(ArenaPhase phase)
        {
            ArenaFlagStatus status = flag.State.Status;

            if (status == ArenaFlagStatus.Absent || (phase == ArenaPhase.Waiting && status != ArenaFlagStatus.Home))
                flag.Deploy();
        }

        private ArenaFlagBase BaseOf(int team)
        {
            foreach (ArenaFlagBase flagBase in flagBases)
                if (flagBase != null && flagBase.Team == team) return flagBase;

            return null;
        }

        /// <summary>Server, every tick of a live flag round: respawns, the flag, then the verdict.</summary>
        private int EvaluateFlagRound(in ArenaMatchState next, double now, int playersTeam0, int playersTeam1)
        {
            RespawnTheDue(now);

            int capturedBy = MoveFlag(now);
            bool timeUp = next.PhaseEndsAt > 0d && now >= next.PhaseEndsAt;

            return ArenaRules.EvaluateFlagRound(capturedBy, playersTeam0, playersTeam1, timeUp);
        }

        /// <summary>
        /// Moves the flag along: a carrier who is no longer standing drops it, a carrier inside
        /// their own base captures it, and a loose flag goes to the first living player in reach or,
        /// left long enough, home. Returns the capturing team, or <see cref="ArenaRules.Undecided"/>.
        ///
        /// <para>
        /// A carrier "no longer standing" covers death and disconnect alike — a player who left is
        /// simply not found — which is why the drop lives here and not in the death handler.
        /// </para>
        /// </summary>
        private int MoveFlag(double now)
        {
            if (flag.State.Status == ArenaFlagStatus.Carried)
            {
                Contestant carrier = contestants.Find(c => !c.IsNpc && c.Standing &&
                                                           flag.IsCarriedBy(c.Identity.NetworkObject));

                if (carrier == null)
                {
                    flag.Drop(lastCarrierPosition, now);
                    return ArenaRules.Undecided;
                }

                lastCarrierPosition = carrier.Identity.transform.position;

                ArenaFlagBase home = BaseOf(carrier.Team);
                return home != null && home.Contains(lastCarrierPosition) ? carrier.Team : ArenaRules.Undecided;
            }

            flag.ReturnIfDue(now);
            if (!flag.IsLoose) return ArenaRules.Undecided;

            foreach (Contestant contestant in contestants)
            {
                if (contestant.IsNpc || !contestant.Standing) continue;

                Vector3 position = contestant.Identity.transform.position;
                if (!flag.InReach(position)) continue;

                flag.PickUp(contestant.Identity.NetworkObject);
                lastCarrierPosition = position;
                break;
            }

            return ArenaRules.Undecided;
        }

        private void ScheduleRespawn(Contestant contestant) =>
            contestant.RespawnAt = NetworkManager.ServerTime.Time + respawnSeconds;

        /// <summary>Brings back, at their base, everyone whose wait is over.</summary>
        private void RespawnTheDue(double now)
        {
            foreach (Contestant contestant in contestants)
            {
                if (contestant.RespawnAt <= 0d || now < contestant.RespawnAt) continue;

                contestant.RespawnAt = 0d;
                if (!contestant.InMatch || !contestant.CanBePlaced || contestant.Standing) continue;

                if (!TryGetSpawnPose(contestant.Team, out Vector3 position, out Quaternion rotation))
                {
                    Debug.LogError($"[Arena] No spawn for {VersusRules.TeamName(contestant.Team)} could take " +
                                   $"'{contestant.Name}' back — they stay down until the next " +
                                   "round. Is an ArenaTeamSpawn for that team authored, with ground under it?", this);
                    continue;
                }

                Place(contestant, position, rotation);
            }
        }
    }
}
