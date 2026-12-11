namespace SpaceGame.Gameplay.Arena
{
    /// <summary>Where an arena match stands. Replicated as a byte, so append only.</summary>
    public enum ArenaPhase : byte
    {
        /// <summary>Not every side has someone on it yet. Nobody can be hurt.</summary>
        Waiting = 0,

        /// <summary>Everyone is stood at their team's spawn; the round starts when the clock runs out.</summary>
        Countdown = 1,

        /// <summary>
        /// The round is live: damage lands, and a death is an elimination — or, in capture the
        /// flag, a wait at the base.
        /// </summary>
        Fighting = 2,

        /// <summary>A round was decided; the result is on screen before the next countdown.</summary>
        RoundOver = 3,

        /// <summary>A team reached the round target. Terminal — the match ends when people leave.</summary>
        MatchOver = 4,

        /// <summary>
        /// Before every round, the first included: everyone is stood at their spawn picking one of
        /// three artifact cards (<see cref="ArenaDraft"/>). The countdown follows when the clock
        /// runs out or everyone has picked. Nobody can be hurt.
        /// </summary>
        Drafting = 5
    }

    /// <summary>
    /// The arithmetic of an arena match: two teams, rounds of last-team-standing or of capture the
    /// flag (<see cref="ArenaMode"/>), first to a round target wins. Unity-free so the EditMode
    /// suite can pin it without a scene.
    /// </summary>
    public static class ArenaRules
    {
        /// <summary>An arena is always two sides — the lobby forces it, and every per-team array here is this long.</summary>
        public const int TeamCount = 2;

        /// <summary>What <see cref="EvaluateRound"/> answers when the round is not decided yet.</summary>
        public const int Undecided = -1;

        /// <summary>What <see cref="EvaluateRound"/> answers when both sides went down together.</summary>
        public const int Draw = -2;

        /// <summary>
        /// Decides a live round from how many players each side still has standing.
        ///
        /// Returns the winning team's index when exactly one side has anyone left,
        /// <see cref="Draw"/> when nobody is left at all — a rocket that took the last of both
        /// teams, say — and <see cref="Undecided"/> while both sides still have someone.
        /// </summary>
        public static int EvaluateRound(int aliveTeam0, int aliveTeam1)
        {
            bool zeroStanding = aliveTeam0 > 0;
            bool oneStanding = aliveTeam1 > 0;

            if (zeroStanding && oneStanding) return Undecided;
            if (zeroStanding) return 0;
            if (oneStanding) return 1;
            return Draw;
        }

        /// <summary>
        /// Decides a live capture-the-flag round. Nobody is eliminated in this mode, so the alive
        /// counts do not enter into it — only who has captured, who is still here, and the clock.
        ///
        /// <para>
        /// <paramref name="capturedBy"/> is the team that just carried the flag into its own base,
        /// or <see cref="Undecided"/>. A side with nobody left in the arena forfeits to the other;
        /// a round with nobody at all, or one that ran out of time, is a <see cref="Draw"/>.
        /// </para>
        /// </summary>
        public static int EvaluateFlagRound(int capturedBy, int playersTeam0, int playersTeam1, bool timeUp)
        {
            bool captured = capturedBy == 0 || capturedBy == 1;

            if (captured) return capturedBy;
            if (playersTeam0 == 0 && playersTeam1 == 0) return Draw;
            if (playersTeam0 == 0) return 1;
            if (playersTeam1 == 0) return 0;
            return timeUp ? Draw : Undecided;
        }

        /// <summary>
        /// The team whose score has reached <paramref name="roundsToWin"/>, or -1 when nobody has.
        /// A target below one is read as one, so a misconfigured match still ends.
        /// </summary>
        public static int MatchWinner(int scoreTeam0, int scoreTeam1, int roundsToWin)
        {
            int target = roundsToWin < 1 ? 1 : roundsToWin;

            if (scoreTeam0 >= target) return 0;
            if (scoreTeam1 >= target) return 1;
            return -1;
        }

        /// <summary>
        /// Whether a round can start: both sides need at least one contestant in the arena, a
        /// player or the NPC standing in for one (<see cref="SideForNpc"/>).
        /// </summary>
        public static bool CanStartRound(int contestantsTeam0, int contestantsTeam1) =>
            contestantsTeam0 > 0 && contestantsTeam1 > 0;

        /// <summary>
        /// The side someone has to be moved to before a round can start, or -1 when nobody needs
        /// moving: everyone is on one side and there are enough of them to split.
        ///
        /// <para>
        /// The lobby leaves anyone who never clicked a team on team 0, so a host and a friend who
        /// both just pressed Ready arrive on the same side — and a match with an empty side can
        /// never start. One person alone is left where they are, and gets an NPC to fight
        /// (<see cref="SideForNpc"/>).
        /// </para>
        /// </summary>
        public static int SideToFill(int playersTeam0, int playersTeam1)
        {
            if (playersTeam0 + playersTeam1 < 2) return -1;
            if (playersTeam1 == 0) return 1;
            if (playersTeam0 == 0) return 0;
            return -1;
        }

        /// <summary>
        /// The side that needs an NPC to stand in for its players, or -1 when none does: someone
        /// is in the arena, and every one of them is on the other side. Asked after
        /// <see cref="SideToFill"/> has split anyone it could, so it answers only for a player
        /// with nobody to spare — one person alone, or a side whose players all left.
        /// </summary>
        public static int SideForNpc(int playersTeam0, int playersTeam1)
        {
            if (playersTeam0 + playersTeam1 == 0) return -1;
            if (playersTeam1 == 0) return 1;
            if (playersTeam0 == 0) return 0;
            return -1;
        }
    }
}
