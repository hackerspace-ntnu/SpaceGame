using System;
using Unity.Collections;
using Unity.Netcode;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// One player's cards in the artifact draft, replicated to every peer in
    /// <see cref="ArenaMatch"/>'s list of hands: the owner draws its cards from it, and teammates see
    /// whether they have picked yet and what. Cards travel as item registry ids
    /// (<c>Registry&lt;InventoryItem&gt;</c>), the way a hotbar slot does.
    /// </summary>
    public struct ArenaDraftHand : INetworkSerializable, IEquatable<ArenaDraftHand>
    {
        public ulong ClientId;

        // ArenaDraft.HandSize cards. Empty ids past the end of a short hand.
        public FixedString64Bytes Card0;
        public FixedString64Bytes Card1;
        public FixedString64Bytes Card2;

        /// <summary>
        /// The drafted artifact any card taken from this hand pushes out, because the player already
        /// holds as many as they may keep. Empty while there is room — and only when it is set may
        /// the player <see cref="ArenaDraft.Keep"/> instead.
        /// </summary>
        public FixedString64Bytes Replaces;

        /// <summary>A card index, <see cref="ArenaDraft.Keep"/>, or <see cref="ArenaDraft.Undecided"/>.</summary>
        public sbyte Choice;

        public bool Decided => Choice != ArenaDraft.Undecided;

        public bool LoadoutFull => !Replaces.IsEmpty;

        public int CardCount => Card0.IsEmpty ? 0 : Card1.IsEmpty ? 1 : Card2.IsEmpty ? 2 : 3;

        public FixedString64Bytes CardAt(int index) => index switch
        {
            0 => Card0,
            1 => Card1,
            2 => Card2,
            _ => default
        };

        public void SetCard(int index, FixedString64Bytes id)
        {
            switch (index)
            {
                case 0: Card0 = id; break;
                case 1: Card1 = id; break;
                case 2: Card2 = id; break;
                default: throw new ArgumentOutOfRangeException(nameof(index), index, "A hand holds three cards.");
            }
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref Card0);
            serializer.SerializeValue(ref Card1);
            serializer.SerializeValue(ref Card2);
            serializer.SerializeValue(ref Replaces);
            serializer.SerializeValue(ref Choice);
        }

        public bool Equals(ArenaDraftHand other) =>
            ClientId == other.ClientId && Card0.Equals(other.Card0) && Card1.Equals(other.Card1) &&
            Card2.Equals(other.Card2) && Replaces.Equals(other.Replaces) && Choice == other.Choice;

        public override bool Equals(object obj) => obj is ArenaDraftHand other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(ClientId, Card0, Card1, Card2, Replaces, Choice);
    }
}
