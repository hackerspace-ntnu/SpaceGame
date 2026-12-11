using System.Collections.Generic;
using NUnit.Framework;
using SpaceGame.Gameplay.Arena;

namespace SpaceGame.Tests
{
    /// <summary>
    /// The arena's artifact draft: a hand is three different artifacts drawn by weight, a full
    /// loadout pushes out its oldest, keeping is only offered when full, and a player who runs out
    /// the clock is never left a pick behind nor robbed of one they chose.
    /// </summary>
    public class ArenaDraftTests
    {
        private static System.Func<double> Fixed(params double[] rolls)
        {
            int next = 0;
            return () => rolls[next++ % rolls.Length];
        }

        [Test]
        public void HandNeverRepeatsAnEntry()
        {
            var drawn = new List<int>();
            var random = new System.Random(80459);

            for (int run = 0; run < 200; run++)
            {
                WeightedDraw.Draw(new[] { 1f, 5f, 1f, 1f, 2f }, ArenaDraft.HandSize, random.NextDouble, drawn);

                Assert.AreEqual(ArenaDraft.HandSize, drawn.Count);
                CollectionAssert.AllItemsAreUnique(drawn);
            }
        }

        [Test]
        public void ZeroWeightIsNeverDrawn()
        {
            var drawn = new List<int>();
            WeightedDraw.Draw(new[] { 0f, 1f, 0f, 1f }, 3, Fixed(0d, 0.99d, 0.5d), drawn);

            CollectionAssert.AreEquivalent(new[] { 1, 3 }, drawn);
        }

        [Test]
        public void RollPicksInProportionToWeight()
        {
            var drawn = new List<int>();

            // Weights 1 and 3: the first quarter of the roll is entry 0, the rest entry 1.
            WeightedDraw.Draw(new[] { 1f, 3f }, 1, Fixed(0.2d), drawn);
            Assert.AreEqual(0, drawn[0]);

            WeightedDraw.Draw(new[] { 1f, 3f }, 1, Fixed(0.3d), drawn);
            Assert.AreEqual(1, drawn[0]);
        }

        [Test]
        public void RollOfOneLandsOnTheLastEntry()
        {
            var drawn = new List<int>();
            WeightedDraw.Draw(new[] { 1f, 1f, 0f }, 1, Fixed(1d), drawn);

            Assert.AreEqual(1, drawn[0]);
        }

        [Test]
        public void EmptyPoolDrawsNothing()
        {
            var drawn = new List<int> { 7 };
            WeightedDraw.Draw(new[] { 0f, 0f }, 3, Fixed(0.5d), drawn);

            Assert.IsEmpty(drawn);
        }

        [TestCase(0, 2, -1)]
        [TestCase(1, 2, -1)]
        [TestCase(2, 2, 0)]
        [TestCase(3, 2, 0)]
        [TestCase(1, 0, 0)]
        public void FullLoadoutReplacesItsOldest(int drafted, int capacity, int expected)
        {
            Assert.AreEqual(expected, ArenaDraft.Replaced(drafted, capacity));
        }

        [Test]
        public void KeepIsOnlyOfferedWithAFullLoadout()
        {
            Assert.IsTrue(ArenaDraft.IsValid(ArenaDraft.Keep, 3, loadoutFull: true));
            Assert.IsFalse(ArenaDraft.IsValid(ArenaDraft.Keep, 3, loadoutFull: false));
        }

        [Test]
        public void OnlyDealtCardsCanBePicked()
        {
            Assert.IsTrue(ArenaDraft.IsValid(2, 3, loadoutFull: false));
            Assert.IsFalse(ArenaDraft.IsValid(2, 2, loadoutFull: false));
            Assert.IsFalse(ArenaDraft.IsValid(-1, 3, loadoutFull: false));
        }

        [Test]
        public void TimeoutWithRoomTakesACard()
        {
            Assert.AreEqual(0, ArenaDraft.OnTimeout(3, loadoutFull: false, Fixed(0d)));
            Assert.AreEqual(2, ArenaDraft.OnTimeout(3, loadoutFull: false, Fixed(1d)));
        }

        [Test]
        public void TimeoutWithAFullLoadoutKeepsIt()
        {
            Assert.AreEqual(ArenaDraft.Keep, ArenaDraft.OnTimeout(3, loadoutFull: true, Fixed(0.5d)));
        }

        [Test]
        public void TimeoutWithNoCardsKeeps()
        {
            Assert.AreEqual(ArenaDraft.Keep, ArenaDraft.OnTimeout(0, loadoutFull: false, Fixed(0.5d)));
        }
    }
}
