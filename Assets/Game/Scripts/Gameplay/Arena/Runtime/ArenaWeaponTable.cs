using System;
using System.Collections.Generic;
using UnityEngine;
using SpaceGame.Items;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// The weapons an arena's pads hand out, and how often each one turns up. Which artifacts are
    /// in the pool is a balance decision per arena, so it is data rather than a list in code.
    /// </summary>
    [CreateAssetMenu(menuName = "SpaceGame/Arena/Weapon Table", fileName = "ArenaWeapons")]
    public class ArenaWeaponTable : ScriptableObject
    {
        [Serializable]
        private struct Entry
        {
            [Tooltip("The item a pad puts down. Its itemPrefab must be a registered network prefab — " +
                     "every InventoryItem's already is.")]
            public InventoryItem item;

            [Tooltip("Relative chance against the other entries. 0 takes it out of the pool.")]
            [Min(0f)] public float weight;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        private readonly List<float> weights = new();
        private readonly List<int> drawn = new();

        /// <summary>A weighted pick, or null when the table has nothing with a prefab and a weight.</summary>
        public InventoryItem Pick()
        {
            weights.Clear();
            foreach (Entry entry in entries)
                weights.Add(IsUsable(entry) ? entry.weight : 0f);

            WeightedDraw.Draw(weights, 1, () => UnityEngine.Random.value, drawn);
            return drawn.Count > 0 ? entries[drawn[0]].item : null;
        }

        private static bool IsUsable(in Entry entry) =>
            entry.item != null && entry.item.itemPrefab != null && entry.weight > 0f;
    }
}
