using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SpaceGame.Gameplay;
using SpaceGame.Gameplay.Status;
using SpaceGame.Items;
using UnityEngine;

namespace SpaceGame.EditorTests
{
    /// <summary>
    /// The Frost Lance and the Gravity Revolver: a magazine that empties, trickles back and
    /// reloads on a clock; chill that stacks into an ice lock, breaks on a hit and leaves the body
    /// warm; and a gravity bubble that soaks a fixed amount before it bursts.
    ///
    /// <para>
    /// Each rule here is one a player can feel the absence of: a lock that can be chained is a
    /// body that never moves again, a bubble that can be refreshed is a player kept in the air
    /// all round, and a magazine that forgets its reload on load is a free refill.
    /// </para>
    /// </summary>
    public class MagazineGunTests
    {
        private readonly List<GameObject> spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in spawned)
                if (go != null) Object.DestroyImmediate(go);

            spawned.Clear();
        }

        // ── The magazine ─────────────────────────────────────────────────────

        [Test]
        public void AnEmptiedMagazineReloadsAllAtOnce()
        {
            var magazine = new ShotMagazine(capacity: 3, trickleDelay: 0f, trickleSeconds: 0f, reloadSeconds: 1f);

            for (int shot = 0; shot < 3; shot++)
                Assert.IsTrue(magazine.TryFire(10f), $"Shot {shot + 1} of a full magazine did not fire.");

            Assert.IsFalse(magazine.TryFire(10.5f), "An empty magazine fired.");
            Assert.IsTrue(magazine.Reloading(10.5f), "Emptying the magazine did not start the reload.");
            Assert.AreEqual(3, magazine.Rounds(11.01f), "The reload did not bring back a full magazine.");
        }

        [Test]
        public void RoundsTrickleBackOnlyAfterARest()
        {
            var magazine = new ShotMagazine(capacity: 5, trickleDelay: 1f, trickleSeconds: 1.2f, reloadSeconds: 1.8f);
            magazine.TryFire(0f);
            magazine.TryFire(0f);

            Assert.AreEqual(3, magazine.Rounds(1.5f), "A round came back inside the rest delay.");
            Assert.AreEqual(4, magazine.Rounds(2.3f), "One trickle period after the delay did not return a round.");
            Assert.AreEqual(5, magazine.Rounds(60f), "Trickling went past capacity or stopped short of it.");
        }

        [Test]
        public void AReloadInProgressSurvivesASave()
        {
            var magazine = new ShotMagazine(capacity: 2, trickleDelay: 0f, trickleSeconds: 0f, reloadSeconds: 2f);
            magazine.TryFire(0f);
            magazine.TryFire(0f);

            var state = new ItemState();
            magazine.Capture(state, now: 0.5f);

            var loaded = new ShotMagazine(capacity: 2, trickleDelay: 0f, trickleSeconds: 0f, reloadSeconds: 2f);
            loaded.Restore(state, now: 100f);
            Assert.IsTrue(loaded.Reloading(101f), "A reload saved half done was forgotten on load: a free refill.");
            Assert.AreEqual(2, loaded.Rounds(101.6f), "The restored reload never finished.");
        }

        // ── Chill and ice ────────────────────────────────────────────────────

        [Test]
        public void ChillSlowsMoreWithEachStackAndLiftsWhenCleared()
        {
            StatusReceiver body = NewBody("target");

            body.Apply(StatusKind.Chilled, magnitude: 1f);
            float one = MoveSpeed.For(body.gameObject);
            body.Apply(StatusKind.Chilled, magnitude: 2f);
            float two = MoveSpeed.For(body.gameObject);

            Assert.AreEqual(2, ChilledStatus.StacksOn(body), "The second bolt did not stack.");
            Assert.Less(one, MoveSpeed.Full, "One stack of chill did not slow the body.");
            Assert.Less(two, one, "Two stacks slowed no more than one.");

            body.Clear(StatusKind.Chilled);
            Assert.AreEqual(MoveSpeed.Full, MoveSpeed.For(body.gameObject), "The slow outlived the chill.");
        }

        [Test]
        public void IceBreaksOnAHitAndLeavesTheBodyWarm()
        {
            StatusReceiver body = NewBody("target");
            body.Apply(StatusKind.IceLocked);
            Assert.IsTrue(body.Has(StatusKind.IceLocked), "The lock did not take.");
            Assert.IsTrue(body.Suppressed, "A body in the ice could still act.");

            body.Health.Damage(1, null);
            Assert.IsFalse(body.Has(StatusKind.IceLocked), "A hit did not shatter the ice.");

            body.Apply(StatusKind.Chilled, magnitude: 1f);
            body.Apply(StatusKind.IceLocked);
            Assert.IsFalse(body.Has(StatusKind.Chilled) || body.Has(StatusKind.IceLocked),
                           "A body fresh out of the ice was chilled or locked again: a lock that chains " +
                           "is a body that never moves.");
        }

        // ── The gravity bubble ───────────────────────────────────────────────

        [Test]
        public void TheBubbleSoaksItsShareThenBursts()
        {
            StatusReceiver body = NewBody("target");
            HealthComponent health = body.Health;
            int full = health.GetHealth;
            int soak = ((FloatingStatus)body.BehaviourOf(StatusKind.Floating)).BubbleHealth;

            body.Apply(StatusKind.Floating);
            health.Damage(soak - 1, null);
            Assert.AreEqual(full, health.GetHealth, "The bubble let damage through before it was spent.");

            health.Damage(11, null);
            Assert.AreEqual(full - 10, health.GetHealth, "The hit that burst the bubble did not carry its rest through.");

            Invoke(body, "Update");
            Assert.IsFalse(body.Has(StatusKind.Floating), "A burst bubble kept floating.");
        }

        [Test]
        public void ASecondBubbleDoesNotExtendTheFirst()
        {
            StatusReceiver body = NewBody("target");
            body.Apply(StatusKind.Floating, seconds: 4f);
            body.Apply(StatusKind.Floating, seconds: 60f);

            Assert.LessOrEqual(body.SecondsLeft(StatusKind.Floating), 4f,
                               "A second bubble pushed the float out: two revolvers would keep a player " +
                               "in the air all round.");
        }

        private StatusReceiver NewBody(string name)
        {
            var go = new GameObject(name, typeof(HealthComponent));
            spawned.Add(go);
            HealthComponent health = go.GetComponent<HealthComponent>();
            health.RestoreHealth(health.GetMaxHealth);
            return StatusReceiver.Ensure(go);
        }

        private static void Invoke(Component target, string method)
        {
            MethodInfo info = target.GetType().GetMethod(
                method, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy);

            Assert.IsNotNull(info, $"No '{method}' on {target.GetType().Name}.");
            info.Invoke(target, null);
        }
    }
}
