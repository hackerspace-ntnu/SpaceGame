// The artifact draft: before every round, the first included, each player is dealt three cards and
// picks one (ArenaPhase.Drafting). The artifact on it goes into their hotbar at once and comes back
// at the start of every round after, for the rest of the match. They are never dropped on death —
// they are the player's own, not the floor's.
//
// A player keeps at most maxDrafted of them, so the hotbar always has room for a pad's weapon too.
// Once they hold that many, every card names the oldest one it would replace and they may keep what
// they have instead.
//
// Everyone drafts every round, winners and losers alike, so the draft itself adds no snowball
// (GDC-L1-SYS-0004); the hand is three different artifacts, each saying what it does
// (GDC-L1-DESIGN-0002). Players only: the NPC fights with the weapon it was rolled.
//
// The server deals, takes the picks and fills the hotbars; every peer reads the replicated hands.
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using SpaceGame.Core;
using SpaceGame.Items;

namespace SpaceGame.Gameplay.Arena
{
    public partial class ArenaMatch
    {
        [Header("Artifact draft")]
        [Tooltip("The artifacts dealt as cards, and what each card says. Without one, rounds go " +
                 "straight to the countdown and nobody drafts.")]
        [SerializeField] private ArenaDraftPool draftPool;

        [Tooltip("Seconds everyone has to pick a card before every round, the first included. The " +
                 "draft ends early once everyone has picked.")]
        [SerializeField, Min(1f)] private float draftSeconds = 10f;

        [Tooltip("How many drafted artifacts a player holds at once. Past this a pick replaces their " +
                 "oldest. Keep it below the hotbar's size, so a pad's weapon still fits.")]
        [SerializeField, Min(1)] private int maxDrafted = 2;

        private readonly NetworkList<ArenaDraftHand> hands = new();
        private readonly List<InventoryItem> dealt = new();
        private readonly List<InventoryItem> undropped = new();

        /// <summary>Every peer: where the card texts come from. Null when this arena has no draft.</summary>
        public ArenaDraftPool DraftPool => draftPool;

        public float DraftSeconds => draftSeconds;

        public int HandCount => hands.Count;

        public ArenaDraftHand HandAt(int index) => hands[index];

        public bool TryGetHand(ulong clientId, out ArenaDraftHand hand)
        {
            int index = HandIndexOf(clientId);
            hand = index >= 0 ? hands[index] : default;
            return index >= 0;
        }

        /// <summary>
        /// This peer's player picks: a card index, or <see cref="ArenaDraft.Keep"/>. The server checks
        /// it against the hand it dealt; a pick that arrives after the draft closed is ignored.
        /// </summary>
        public void Choose(int choice)
        {
            if (IsSpawned) ChooseServerRpc((sbyte)choice);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void ChooseServerRpc(sbyte choice, RpcParams rpcParams = default)
        {
            // A click that crossed the draft's end on the wire. The server already chose for them.
            if (state.Value.Phase != ArenaPhase.Drafting) return;

            ulong sender = rpcParams.Receive.SenderClientId;
            int index = HandIndexOf(sender);
            Contestant contestant = contestants.Find(c => c.Identity != null && c.Identity.OwnerClientId == sender);
            if (index < 0 || contestant == null || hands[index].Decided) return;

            ArenaDraftHand hand = hands[index];
            if (!ArenaDraft.IsValid(choice, hand.CardCount, hand.LoadoutFull))
            {
                Debug.LogWarning($"[Arena] '{contestant.Identity.DisplayName}' asked for draft choice " +
                                 $"{choice}, which their hand does not offer.", this);
                return;
            }

            Choose(contestant, index, choice);
        }

        // ──────────────────────────────────────────────────────────────── server

        private bool Drafts => draftPool != null;

        /// <summary>Deals everyone in the match a fresh hand and puts the round on the draft's clock.</summary>
        private void OpenDraft(ref ArenaMatchState next, double now)
        {
            hands.Clear();

            foreach (Contestant contestant in contestants)
                if (contestant.Drafts) Deal(contestant);

            next.Phase = ArenaPhase.Drafting;
            next.PhaseEndsAt = now + draftSeconds;
        }

        /// <summary>
        /// Deals anyone who arrived since the draft opened, and closes it once everyone has picked
        /// or the clock is out — choosing for whoever has not (<see cref="ArenaDraft.OnTimeout"/>).
        /// </summary>
        private void TickDraft(ref ArenaMatchState next, double now)
        {
            bool everyoneChose = true;

            foreach (Contestant contestant in contestants)
            {
                if (!contestant.Drafts) continue;

                int index = HandIndexOf(contestant.Identity.OwnerClientId);
                if (index < 0)
                {
                    Deal(contestant);
                    everyoneChose = false;
                }
                else if (!hands[index].Decided)
                {
                    everyoneChose = false;
                }
            }

            if (!everyoneChose && now < next.PhaseEndsAt) return;

            foreach (Contestant contestant in contestants)
            {
                int index = contestant.Drafts ? HandIndexOf(contestant.Identity.OwnerClientId) : -1;
                if (index < 0 || hands[index].Decided) continue;

                ArenaDraftHand hand = hands[index];
                Choose(contestant, index, ArenaDraft.OnTimeout(hand.CardCount, hand.LoadoutFull, () => Random.value));
            }

            next.Phase = ArenaPhase.Countdown;
            next.PhaseEndsAt = now + countdownSeconds;
        }

        private void Deal(Contestant contestant)
        {
            draftPool.Deal(ArenaDraft.HandSize, dealt);

            if (dealt.Count == 0)
                Debug.LogWarning($"[Arena] Draft pool '{draftPool.name}' has nothing to deal — every " +
                                 "entry is missing its item or has no weight.", draftPool);

            var hand = new ArenaDraftHand
            {
                ClientId = contestant.Identity.OwnerClientId,
                Choice = ArenaDraft.Undecided
            };

            for (int card = 0; card < dealt.Count; card++)
                hand.SetCard(card, new FixedString64Bytes(dealt[card].ID));

            int replaced = ArenaDraft.Replaced(contestant.Drafted.Count, maxDrafted);
            if (replaced >= 0) hand.Replaces = new FixedString64Bytes(contestant.Drafted[replaced].ID);

            hands.Add(hand);
        }

        private void Choose(Contestant contestant, int handIndex, int choice)
        {
            ArenaDraftHand hand = hands[handIndex];

            if (choice >= 0) Take(contestant, Registry<InventoryItem>.Get(hand.CardAt(choice).Value));

            hand.Choice = (sbyte)choice;
            hands[handIndex] = hand;
        }

        /// <summary>Adds a drafted artifact to the player's loadout and hotbar, pushing out their oldest when full.</summary>
        private void Take(Contestant contestant, InventoryItem item)
        {
            if (item == null)
            {
                Debug.LogError($"[Arena] A card dealt to '{contestant.Identity.DisplayName}' names an item " +
                               "the registry does not know. Is it outside Resources/Items?", this);
                return;
            }

            int replaced = ArenaDraft.Replaced(contestant.Drafted.Count, maxDrafted);
            if (replaced >= 0)
            {
                TakeOffHotbar(contestant, contestant.Drafted[replaced]);
                contestant.Drafted.RemoveAt(replaced);
            }

            contestant.Drafted.Add(item);

            if (contestant.Inventory != null && !contestant.Inventory.TryAddItem(item))
                Debug.LogWarning($"[Arena] '{contestant.Identity.DisplayName}' drafted {item.itemName} with " +
                                 "no hotbar slot free, so it arrives at the next round. Is maxDrafted at " +
                                 "least the hotbar's size?", this);
        }

        /// <summary>Hands a player every artifact they have drafted, after the round reset emptied their hotbar.</summary>
        private void GiveDrafted(Contestant contestant)
        {
            if (contestant.Inventory == null) return;

            foreach (InventoryItem item in contestant.Drafted)
                contestant.Inventory.TryAddItem(item);
        }

        /// <summary>
        /// Drops everything a dead player carried except what they drafted. Matched by item, one
        /// slot per drafted copy, so a pad's weapon of the same kind as a drafted one still drops.
        /// </summary>
        private void DropUndrafted(Contestant contestant)
        {
            undropped.Clear();
            undropped.AddRange(contestant.Drafted);

            for (int slot = 0; slot < contestant.Inventory.GetInventorySize(); slot++)
            {
                InventoryItem item = contestant.Inventory.GetSlot(slot)?.Item;
                if (item != null && undropped.Remove(item)) continue;

                contestant.Inventory.DropSlot(slot);
            }
        }

        private static void TakeOffHotbar(Contestant contestant, InventoryItem item)
        {
            if (contestant.Inventory == null) return;

            for (int slot = 0; slot < contestant.Inventory.GetInventorySize(); slot++)
            {
                if (contestant.Inventory.GetSlot(slot)?.Item != item) continue;

                contestant.Inventory.TryRemoveItem(slot);
                return;
            }
        }

        private int HandIndexOf(ulong clientId)
        {
            for (int i = 0; i < hands.Count; i++)
                if (hands[i].ClientId == clientId) return i;

            return -1;
        }
    }
}
