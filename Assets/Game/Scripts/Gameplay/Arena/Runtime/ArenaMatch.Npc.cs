// The NPC that stands in for a side with no players, so a match always has two sides: one person
// alone gets an opponent and plays a real, scored match, and a side whose players all left is still
// fought for.
//
// It is a contestant like any player — counted in its side's numbers, revived at its side's spawn at
// every round reset (and after respawnSeconds in capture the flag), its shots filtered and scaled by
// the match — but it is not on the player roster, so the match seats and dismisses it itself:
//
//   seated     between rounds, once everyone connected has arrived, when ArenaRules.SideForNpc names
//              a side — that is, after FillEmptySide has split anyone it could;
//   dismissed  the moment a player stands on its side, or nobody at all is left.
//
// It has no body until a revive puts one down. A dead NPC's body is taken off the field at once,
// as a dead player's is hidden, and the next revive puts down a fresh one at its spawn. Its body is
// parked (AgentController.Offstage) outside a live round, so it does not run off or shoot while the
// players draft and count down.
//
// Who it attacks is its prefab's faction's business. Whenever it stands in, every player is on the
// other side, so a faction hostile to HumansFaction is all it needs; the match is never asked.
//
// Server only. Its body is an ordinary networked NPC (NpcSpawn), seen by every peer like any other.
using SpaceGame.Agents;
using SpaceGame.Core;
using UnityEngine;

namespace SpaceGame.Gameplay.Arena
{
    public partial class ArenaMatch
    {
        [Header("Stand-in NPC")]
        [Tooltip("Who fights for a side with no players. It must be a registered network prefab whose " +
                 "faction is hostile to the players' (HumansFaction): whenever it stands in, every " +
                 "player is on the other side.")]
        [SerializeField] private GameObject npcPrefab;

        /// <summary>Server, as the match spawns: without a prefab a player alone has nobody to play.</summary>
        private void CheckNpcPrefab()
        {
            if (npcPrefab == null)
                Debug.LogError("[Arena] No stand-in NPC prefab is set on the ArenaMatch, so a player alone " +
                               "waits for an opponent forever.", this);
        }

        /// <summary>
        /// Server, every tick. Dismisses an NPC whose side now has a player (or that has nobody left to
        /// fight), and seats one for a side with no players once everyone connected has arrived.
        /// Seating waits for <paramref name="betweenRounds"/>; a dismissal never does, so a player who
        /// joins its side of a live capture-the-flag round never has it as a teammate.
        /// </summary>
        private void StandInForEmptySide(int players0, int players1, bool betweenRounds)
        {
            int side = ArenaRules.SideForNpc(players0, players1);
            bool seated = false;

            for (int i = contestants.Count - 1; i >= 0; i--)
            {
                Contestant contestant = contestants[i];
                if (!contestant.IsNpc) continue;

                if (contestant.Team == side)
                {
                    seated = true;
                    continue;
                }

                Debug.Log($"[Arena] Dismissing {contestant.Name}: its side has a player now, or nobody " +
                          "is left to fight.", this);
                RemoveNpcBody(contestant);
                contestants.RemoveAt(i);
            }

            if (seated || side < 0 || !betweenRounds || npcPrefab == null ||
                !EveryoneHasArrived(players0 + players1))
                return;

            contestants.Add(new Contestant { IsNpc = true, NpcTeam = side });
            Debug.Log($"[Arena] Nobody plays for {VersusRules.TeamName(side)}, so an NPC stands in.", this);
        }

        /// <summary>Puts a fresh NPC body down at a pose, taking away whatever body it had.</summary>
        private void PlaceNpc(Contestant npc, Vector3 position, Quaternion rotation)
        {
            RemoveNpcBody(npc);

            npc.NpcBody = NpcSpawn.Create(npcPrefab, position, rotation, this);
            npc.Health = npc.NpcBody != null ? npc.NpcBody.GetComponent<HealthComponent>() : null;

            if (npc.NpcBody != null && npc.Health == null)
                Debug.LogError($"[Arena] Stand-in NPC '{npcPrefab.name}' has no HealthComponent, so it can " +
                               "never be beaten.", npcPrefab);

            Watch(npc);
        }

        private void RemoveNpcBody(Contestant npc)
        {
            Release(npc);
            NpcSpawn.Remove(npc.NpcBody);

            npc.NpcBody = null;
            npc.Health = null;
        }

        /// <summary>
        /// Server, every tick: takes a dead NPC's body off the field, and keeps a living one parked
        /// outside a live round.
        /// </summary>
        private void TendNpcs(ArenaPhase phase)
        {
            foreach (Contestant contestant in contestants)
            {
                if (!contestant.IsNpc || contestant.NpcBody == null) continue;

                if (contestant.Health == null || !contestant.Health.Alive)
                {
                    RemoveNpcBody(contestant);
                    continue;
                }

                if (contestant.NpcBody.TryGetComponent(out AgentController agent))
                    agent.Offstage = phase != ArenaPhase.Fighting;
            }
        }
    }
}
