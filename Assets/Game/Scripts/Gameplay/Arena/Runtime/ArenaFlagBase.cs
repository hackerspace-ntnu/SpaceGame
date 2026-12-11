using UnityEngine;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// Where one side brings the flag home in capture the flag: a carrier of this
    /// <see cref="Team"/> standing within <see cref="radius"/> of it takes the round.
    ///
    /// <para>
    /// Authored at the team's spawn, so the side that respawns there is the side that defends it.
    /// <see cref="Contains"/> is the server's test, asked by <see cref="ArenaMatch"/>. The base's
    /// <see cref="pedestal"/> — the same stone pedestal the ship part starts on, lit in the team's
    /// colour — stands on every peer, and only in a capture-the-flag match, so an elimination match
    /// keeps the spawn it was laid out with.
    /// </para>
    /// </summary>
    public class ArenaFlagBase : MonoBehaviour
    {
        [Tooltip("Whose base this is: 0 or 1.")]
        [SerializeField, Range(0, ArenaRules.TeamCount - 1)] private int team;

        [Tooltip("How close, across the ground, the carrier has to come to capture.")]
        [SerializeField, Min(0.5f)] private float radius = 4f;

        [Tooltip("How far above or below the base the carrier may be and still capture — a roof " +
                 "over the base does not count.")]
        [SerializeField, Min(0.5f)] private float height = 4f;

        [Tooltip("The pedestal marking the base, a child of this object standing on the ground. Lit in " +
                 "the team's colour.")]
        [SerializeField] private ArenaGlow pedestal;

        public int Team => team;

        /// <summary>Whether a carrier standing at <paramref name="position"/> is home.</summary>
        public bool Contains(Vector3 position)
        {
            Vector3 offset = position - transform.position;
            if (Mathf.Abs(offset.y) > height) return false;

            offset.y = 0f;
            return offset.sqrMagnitude <= radius * radius;
        }

        private void Awake()
        {
            if (pedestal == null)
                Debug.LogError($"[Arena] Flag base '{name}' has no pedestal, so nobody can see where to bring the flag.", this);
        }

        private void LateUpdate()
        {
            if (pedestal == null) return;

            ArenaMatch match = ArenaMatch.Instance;
            bool shown = match != null && match.IsSpawned && match.State.Mode == ArenaMode.CaptureTheFlag;

            if (pedestal.gameObject.activeSelf != shown) pedestal.gameObject.SetActive(shown);
            if (shown) pedestal.Show(ArenaTeamColors.Of(team), true);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
