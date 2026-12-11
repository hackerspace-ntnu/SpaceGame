using System;
using System.Collections.Generic;
using UnityEngine;
using SpaceGame.Items;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// The artifacts the arena's draft deals as cards, what each card calls its artifact and says it does, and
    /// how often each turns up. Data rather than a list in code, for the reason the weapon table is:
    /// which artifacts are on offer is a balance decision per arena.
    ///
    /// <para>
    /// Read on every peer — the server deals from it, and every screen draws a card's line of text
    /// from <see cref="BlurbOf"/> — so it has to be referenced from the scene, never loaded on one
    /// machine only.
    /// </para>
    /// </summary>
    [CreateAssetMenu(menuName = "SpaceGame/Arena/Draft Pool", fileName = "ArenaDraft")]
    public class ArenaDraftPool : ScriptableObject
    {
        [Serializable]
        private struct Entry
        {
            [Tooltip("The artifact on the card. It goes into a hotbar slot, so it must be a hand item " +
                     "from Resources/Items — a gauntlet or anything worn does nothing from the hotbar.")]
            public InventoryItem item;

            [Tooltip("The name on the card. Empty uses the item's own name, which is not always " +
                     "written for a player to read.")]
            public string title;

            [Tooltip("The card's line under the name: what the artifact does in a fight, in a few words.")]
            [TextArea(2, 4)] public string blurb;

            [Tooltip("Relative chance against the other entries. 0 takes it out of the pool.")]
            [Min(0f)] public float weight;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        private readonly List<float> weights = new();
        private readonly List<int> drawn = new();

        /// <summary>
        /// Fills <paramref name="into"/> with up to <paramref name="count"/> different artifacts,
        /// weighted. Fewer when the pool has fewer usable entries.
        /// </summary>
        public void Deal(int count, List<InventoryItem> into)
        {
            weights.Clear();
            foreach (Entry entry in entries)
                weights.Add(IsUsable(entry) ? entry.weight : 0f);

            WeightedDraw.Draw(weights, count, () => UnityEngine.Random.value, drawn);

            into.Clear();
            foreach (int index in drawn) into.Add(entries[index].item);
        }

        /// <summary>The name on <paramref name="item"/>'s card: the entry's title, or else the item's own name.</summary>
        public string TitleOf(InventoryItem item)
        {
            if (item == null) return string.Empty;

            foreach (Entry entry in entries)
                if (entry.item == item && !string.IsNullOrEmpty(entry.title)) return entry.title;

            return item.itemName;
        }

        /// <summary>The card text for <paramref name="item"/>, or empty when it is not in the pool.</summary>
        public string BlurbOf(InventoryItem item)
        {
            foreach (Entry entry in entries)
                if (entry.item == item) return entry.blurb ?? string.Empty;

            return string.Empty;
        }

        // A card travels as the item's registry id and is turned back into the item on every peer,
        // so an item without one could be dealt but never shown or granted.
        private static bool IsUsable(in Entry entry) =>
            entry.item != null && !string.IsNullOrEmpty(entry.item.ID) && entry.weight > 0f;
    }
}
