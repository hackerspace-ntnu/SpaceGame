using System;
using Unity.Netcode;

namespace SpaceGame.Gameplay.Arena
{
    /// <summary>
    /// Everything a peer needs to draw the arena's scoreboard, replicated whole by
    /// <see cref="ArenaMatch"/>. Small enough that sending all of it on every change is cheaper
    /// than reasoning about which part changed — and a late joiner gets it in the spawn payload.
    /// </summary>
    public struct ArenaMatchState : INetworkSerializable, IEquatable<ArenaMatchState>
    {
        public ArenaPhase Phase;

        /// <summary>What takes a round. Set by the server when the match spawns and never changed after.</summary>
        public ArenaMode Mode;

        /// <summary>Which round is being played or was just played, from 1. 0 before the first.</summary>
        public byte Round;

        public byte ScoreTeam0;
        public byte ScoreTeam1;

        public byte AliveTeam0;
        public byte AliveTeam1;

        /// <summary>
        /// Who took the round just decided: a team index, <see cref="ArenaRules.Draw"/>, or
        /// <see cref="ArenaRules.Undecided"/>. In <see cref="ArenaPhase.MatchOver"/> it is the match winner.
        /// </summary>
        public sbyte RoundWinner;

        /// <summary>
        /// Server time the current timed phase ends at — the countdown, the round result, and a
        /// capture-the-flag round's clock; 0 when untimed (an elimination round).
        /// </summary>
        public double PhaseEndsAt;

        public int ScoreOf(int team) => team == 0 ? ScoreTeam0 : ScoreTeam1;

        public int AliveOf(int team) => team == 0 ? AliveTeam0 : AliveTeam1;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Phase);
            serializer.SerializeValue(ref Round);
            serializer.SerializeValue(ref ScoreTeam0);
            serializer.SerializeValue(ref ScoreTeam1);
            serializer.SerializeValue(ref AliveTeam0);
            serializer.SerializeValue(ref AliveTeam1);
            serializer.SerializeValue(ref RoundWinner);
            serializer.SerializeValue(ref PhaseEndsAt);
            serializer.SerializeValue(ref Mode);
        }

        public bool Equals(ArenaMatchState other) =>
            Phase == other.Phase && Round == other.Round &&
            ScoreTeam0 == other.ScoreTeam0 && ScoreTeam1 == other.ScoreTeam1 &&
            AliveTeam0 == other.AliveTeam0 && AliveTeam1 == other.AliveTeam1 &&
            RoundWinner == other.RoundWinner && PhaseEndsAt.Equals(other.PhaseEndsAt) &&
            Mode == other.Mode;

        public override bool Equals(object obj) => obj is ArenaMatchState other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(HashCode.Combine(Phase, Round, ScoreTeam0, ScoreTeam1, AliveTeam0, AliveTeam1, RoundWinner),
                             PhaseEndsAt, Mode);
    }
}
