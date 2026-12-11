using System;
using Unity.Netcode;
using UnityEngine;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>Where the capture-the-flag flag is. Replicated as a byte, so append only.</summary>
    public enum ArenaFlagStatus : byte
    {
        /// <summary>Not in play: an elimination match, or before the first round.</summary>
        Absent = 0,

        /// <summary>Standing at the centre, where every round starts it.</summary>
        Home = 1,

        /// <summary>On a player's back.</summary>
        Carried = 2,

        /// <summary>On the ground where its carrier fell; goes home on its own if nobody takes it.</summary>
        Dropped = 3
    }

    /// <summary>
    /// Everything a peer needs to draw the flag and say where it is, replicated whole by
    /// <see cref="ArenaFlag"/>. A carried flag's position is not sent: every peer stands it on the
    /// carrier, whose body already replicates.
    /// </summary>
    public struct ArenaFlagState : INetworkSerializable, IEquatable<ArenaFlagState>
    {
        public ArenaFlagStatus Status;

        /// <summary>The carrier's player <c>NetworkObjectId</c> while <see cref="ArenaFlagStatus.Carried"/>.</summary>
        public ulong CarrierId;

        /// <summary>Where the flag stands while home or dropped.</summary>
        public Vector3 Position;

        /// <summary>Server time a dropped flag goes home at; 0 otherwise.</summary>
        public double ReturnsAt;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Status);
            serializer.SerializeValue(ref CarrierId);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref ReturnsAt);
        }

        public bool Equals(ArenaFlagState other) =>
            Status == other.Status && CarrierId == other.CarrierId &&
            Position == other.Position && ReturnsAt.Equals(other.ReturnsAt);

        public override bool Equals(object obj) => obj is ArenaFlagState other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Status, CarrierId, Position, ReturnsAt);
    }
}
